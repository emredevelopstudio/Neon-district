"""Poly Haven glTF props -> compact runtime files for NeonStreetProps.

gltf_props.py <download folder> <out folder>

For every ph-<name>/<name>_1k.gltf: bakes the node transforms, converts to Unity axes
(x mirrored, winding flipped, v = 1 - v), merges primitives per material and writes
<out>/<name>.nsp plus the material textures (diffuse JPG, OpenGL normal JPG). Metallic and
smoothness become constants averaged from the ARM map (no extra shader keyword at run time).

File layout (little endian): "NSP1", int materials, per material: string name, string diffuse,
string normal, float metallic, float smoothness, int glass; int parts, per part: int material,
int vertices, int indices, float3 position[], float3 normal[], float4 tangent[], float2 uv[],
int index[]. Strings are int length + UTF-8. Poly Haven assets are CC0 1.0.
"""
import json
import shutil
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image

src, out = Path(sys.argv[1]), Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)
NAMES = ["rollershutter_door", "rollershutter_window_01", "outdoor_table_chair_set_01", "standing_chalkboard_01",
         "industrial_wall_lamp", "security_camera_01", "utility_box_01"]
SHORT = {"industrial_wall_lamp": "walllamp", "outdoor_table_chair_set_01": "cafe", "rollershutter_door": "shutterdoor",
         "rollershutter_window_01": "shutterwin", "security_camera_01": "camera", "standing_chalkboard_01": "chalkboard",
         "utility_box_01": "utilbox"}
TYPES = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
DTYPES = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}


def accessor(g, buffers, index):
    a = g["accessors"][index]
    view = g["bufferViews"][a["bufferView"]]
    data = buffers[view.get("buffer", 0)]
    comp = TYPES[a["type"]]; dt = DTYPES[a["componentType"]]
    start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
    stride = view.get("byteStride", 0) or comp * np.dtype(dt).itemsize
    raw = np.frombuffer(data, np.uint8, count=stride * (a["count"] - 1) + comp * np.dtype(dt).itemsize, offset=start)
    rows = np.lib.stride_tricks.as_strided(raw, shape=(a["count"], comp * np.dtype(dt).itemsize), strides=(stride, 1))
    return np.frombuffer(rows.copy().tobytes(), dt).reshape(a["count"], comp).astype(np.float64 if dt == np.float32 else np.int64)


def node_matrix(n):
    if "matrix" in n:
        return np.array(n["matrix"], np.float64).reshape(4, 4).T
    t = np.array(n.get("translation", [0, 0, 0]), np.float64)
    x, y, z, w = n.get("rotation", [0, 0, 0, 1])
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                  [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                  [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    s = np.array(n.get("scale", [1, 1, 1]), np.float64)
    m = np.eye(4); m[:3, :3] = r * s; m[:3, 3] = t
    return m


def wstr(f, text):
    b = text.encode("utf-8"); f.write(struct.pack("<i", len(b))); f.write(b)


for name in NAMES:
    folder = src / f"ph-{name}"
    g = json.loads((folder / f"{name}_1k.gltf").read_text(encoding="utf-8"))
    buffers = [(folder / b["uri"]).read_bytes() for b in g["buffers"]]
    images = [im["uri"] for im in g["images"]]
    tex = lambda i: images[g["textures"][i]["source"]]
    mats = []
    for mi, m in enumerate(g["materials"]):
        pbr = m.get("pbrMetallicRoughness", {})
        diffuse = tex(pbr["baseColorTexture"]["index"]) if "baseColorTexture" in pbr else ""
        normal = tex(m["normalTexture"]["index"]) if "normalTexture" in m else ""
        metal, smooth = pbr.get("metallicFactor", 1.0), 1 - pbr.get("roughnessFactor", 1.0)
        if "metallicRoughnessTexture" in pbr:
            arm = np.asarray(Image.open(folder / tex(pbr["metallicRoughnessTexture"]["index"])).convert("RGB"), np.float32) / 255
            metal = float(arm[..., 2].mean()) * pbr.get("metallicFactor", 1.0)
            smooth = float(1 - arm[..., 1].mean() * pbr.get("roughnessFactor", 1.0))
        glass = 1 if m.get("alphaMode") == "BLEND" else 0
        copied = []
        for file in (diffuse, normal):
            if not file:
                copied.append(""); continue
            # Short names (see props_short_names.py): deep copies must stay under 260 path characters.
            stem = Path(file).stem.replace(name + "_", "", 1).rsplit("_", 1)[0]
            target = f"{SHORT[name]}_{stem}.jpg"
            shutil.copy2(folder / file, out / target); copied.append(target)
        mats.append((m.get("name", f"m{mi}"), copied[0], copied[1], metal, max(0.0, min(.95, smooth)), glass))
    parts = {}
    def walk(index, parent):
        n = g["nodes"][index]; world = parent @ node_matrix(n)
        if "mesh" in n:
            for p in g["meshes"][n["mesh"]]["primitives"]:
                a = p["attributes"]
                pos = accessor(g, buffers, a["POSITION"]); nor = accessor(g, buffers, a["NORMAL"])
                uv = accessor(g, buffers, a["TEXCOORD_0"]) if "TEXCOORD_0" in a else np.zeros((len(pos), 2))
                tan = accessor(g, buffers, a["TANGENT"]) if "TANGENT" in a else np.tile([1.0, 0, 0, 1], (len(pos), 1))
                idx = accessor(g, buffers, p["indices"]).reshape(-1)
                pos = (np.c_[pos, np.ones(len(pos))] @ world.T)[:, :3]
                inv = np.linalg.inv(world[:3, :3]).T
                nor = nor @ inv.T; nor /= np.maximum(np.linalg.norm(nor, axis=1, keepdims=True), 1e-9)
                t3 = tan[:, :3] @ world[:3, :3].T; t3 /= np.maximum(np.linalg.norm(t3, axis=1, keepdims=True), 1e-9)
                # glTF right-handed -> Unity left-handed: mirror x, flip winding and tangent handedness, flip v.
                pos[:, 0] *= -1; nor[:, 0] *= -1; t3[:, 0] *= -1
                tw = -tan[:, 3]
                uv = np.c_[uv[:, 0], 1 - uv[:, 1]]
                tri = idx.reshape(-1, 3)[:, [0, 2, 1]].reshape(-1)
                parts.setdefault(p.get("material", 0), []).append((pos, nor, np.c_[t3, tw], uv, tri))
        for c in n.get("children", []):
            walk(c, world)
    for root in g["scenes"][g.get("scene", 0)]["nodes"]:
        walk(root, np.eye(4))
    with open(out / f"{name}.nsp", "wb") as f:
        f.write(b"NSP1"); f.write(struct.pack("<i", len(mats)))
        for (mname, diffuse, normal, metal, smooth, glass) in mats:
            wstr(f, mname); wstr(f, diffuse); wstr(f, normal); f.write(struct.pack("<ffi", metal, smooth, glass))
        f.write(struct.pack("<i", len(parts)))
        total = 0
        for mat, chunks in parts.items():
            pos = np.concatenate([c[0] for c in chunks]); nor = np.concatenate([c[1] for c in chunks])
            tan = np.concatenate([c[2] for c in chunks]); uv = np.concatenate([c[3] for c in chunks])
            offs = np.cumsum([0] + [len(c[0]) for c in chunks[:-1]])
            idx = np.concatenate([c[4] + o for c, o in zip(chunks, offs)])
            f.write(struct.pack("<iii", mat, len(pos), len(idx)))
            for arr in (pos, nor, tan, uv):
                f.write(arr.astype("<f4").tobytes())
            f.write(idx.astype("<i4").tobytes())
            total += len(idx) // 3
    lo, hi = None, None
    print(f"{name}: materials {len(mats)}, parts {len(parts)}, triangles {total}, {(out / (name + '.nsp')).stat().st_size // 1024} KB")
