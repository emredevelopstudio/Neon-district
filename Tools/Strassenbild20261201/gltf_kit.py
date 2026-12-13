"""Poly Haven modular glTF kits -> one runtime kit file per kit for NeonTownhouses.

gltf_kit.py <download folder> <out folder>

Writes <out>/<short name>.nsk (facade, fireescape, aircon, gutter, airduct) plus short-named textures.
Unlike gltf_props.py every top-level node stays its own module, in its own local frame
(node rotation/scale applied, translation dropped), converted to Unity axes (x mirrored,
winding flipped, v = 1 - v). Facade modules then span x 0..3 m, y 0..3 m, outward +z.

Flat wall modules (wall_*) are tessellated very finely in the source (up to 9k triangles for a
plane). They are rebuilt as a few quads: the 3 x 3 m rectangle minus the window/door holes found
by rasterising the source triangles, with the source UV mapping refitted as an affine map. The
holes are stored with the module (rectangles in module space) so cheap distance versions can
close them with a glass quad. Glass in window/door modules gets one 0..1 UV across the whole
opening so the game's room shader shows one room behind each window.

File layout (little endian): "NSK1", int materials, per material: string name, string diffuse,
string normal, string arm, float metallic, float smoothness; int modules, per module: string
name, float3 min, float3 max, int holes, float4 hole (x0, y0, x1, y1)[], int parts, per part:
int material, int vertices, int indices, float3 position[], float3 normal[], float4 tangent[],
float2 uv[], int index[]. Strings are int length + UTF-8. Poly Haven assets are CC0 1.0.
"""
import json
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image

src, out = Path(sys.argv[1]), Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)
# Short file names: the probe copies live deep in Buildkopien and Windows paths stop at 260 characters.
SHORT = {"modular_urban_apartments_facade": "facade", "modular_fire_escape": "fireescape", "exterior_aircon_unit": "aircon",
         "modular_metal_gutter": "gutter", "modular_airduct_rectangular_01": "airduct"}
TYPES = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
DTYPES = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}
# kit name, resolution, texture size per material (None = keep), modules to keep (prefix filter)
KITS = [
    ("modular_urban_apartments_facade", "2k", {"plaster": 1024, "objects": 1024, "trim_01": 1024, "trim_02": 1024}, lambda n: "angled" not in n),
    ("modular_fire_escape", "2k", {"": 1024}, lambda n: True),
    ("exterior_aircon_unit", "1k", {"": 1024}, lambda n: True),
    ("modular_metal_gutter", "1k", {"": 512}, lambda n: True),
    ("modular_airduct_rectangular_01", "1k", {"": 512}, lambda n: True),
]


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


def rotation_scale(n):
    if "matrix" in n:
        m = np.array(n["matrix"], np.float64).reshape(4, 4).T; m[:3, 3] = 0; return m
    x, y, z, w = n.get("rotation", [0, 0, 0, 1])
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                  [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                  [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    s = np.array(n.get("scale", [1, 1, 1]), np.float64)
    m = np.eye(4); m[:3, :3] = r * s
    return m


def wstr(f, text):
    b = text.encode("utf-8"); f.write(struct.pack("<i", len(b))); f.write(b)


def texture(folder, file, target, size, normal=False):
    im = Image.open(folder / file).convert("RGB")
    if size and im.width > size:
        im = im.resize((size, size), Image.LANCZOS)
    im.save(out / target, quality=92)
    return target


def rebuild_wall(parts):
    """Flat wall -> quads around rectangular holes, affine UV refit."""
    pos = np.concatenate([p[0] for p in parts]); uv = np.concatenate([p[3] for p in parts])
    tri = np.concatenate([p[4] + o for p, o in zip(parts, np.cumsum([0] + [len(p[0]) for p in parts[:-1]]))]).reshape(-1, 3)
    if np.ptp(pos[:, 2]) > 0.01:
        return None, [], float(np.ptp(pos[:, 2]))
    x0, x1, y0, y1 = pos[:, 0].min(), pos[:, 0].max(), pos[:, 1].min(), pos[:, 1].max()
    # Affine UV: u = a*x + b*y + c (least squares over all vertices).
    A = np.c_[pos[:, 0], pos[:, 1], np.ones(len(pos))]
    cu, *_ = np.linalg.lstsq(A, uv[:, 0], rcond=None); cv, *_ = np.linalg.lstsq(A, uv[:, 1], rcond=None)
    residual = max(np.abs(A @ cu - uv[:, 0]).max(), np.abs(A @ cv - uv[:, 1]).max())
    # Rasterise coverage at 2 cm.
    res = 0.02
    W, H = int(round((x1 - x0) / res)), int(round((y1 - y0) / res))
    gx = x0 + (np.arange(W) + .5) * res; gy = y0 + (np.arange(H) + .5) * res
    X, Y = np.meshgrid(gx, gy)
    covered = np.zeros((H, W), bool)
    for t in tri:
        p = pos[t][:, :2]
        bx0, by0 = p.min(0); bx1, by1 = p.max(0)
        i0, i1 = max(0, int((bx0 - x0) / res) - 1), min(W, int((bx1 - x0) / res) + 2)
        j0, j1 = max(0, int((by0 - y0) / res) - 1), min(H, int((by1 - y0) / res) + 2)
        if i1 <= i0 or j1 <= j0:
            continue
        px, py = X[j0:j1, i0:i1], Y[j0:j1, i0:i1]
        d = lambda a, b: (b[0] - a[0]) * (py - a[1]) - (b[1] - a[1]) * (px - a[0])
        e0, e1, e2 = d(p[0], p[1]), d(p[1], p[2]), d(p[2], p[0])
        inside = ((e0 >= -1e-9) & (e1 >= -1e-9) & (e2 >= -1e-9)) | ((e0 <= 1e-9) & (e1 <= 1e-9) & (e2 <= 1e-9))
        covered[j0:j1, i0:i1] |= inside
    # Holes: connected uncovered regions -> bounding rectangles.
    holes = []
    seen = np.zeros_like(covered)
    for j in range(H):
        for i in range(W):
            if covered[j, i] or seen[j, i]:
                continue
            stack = [(j, i)]; seen[j, i] = True; cells = []
            while stack:
                a, b = stack.pop(); cells.append((a, b))
                for da, db in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    na, nb = a + da, b + db
                    if 0 <= na < H and 0 <= nb < W and not covered[na, nb] and not seen[na, nb]:
                        seen[na, nb] = True; stack.append((na, nb))
            if len(cells) < 20:
                continue
            c = np.array(cells)
            holes.append((x0 + c[:, 1].min() * res, y0 + c[:, 0].min() * res, x0 + (c[:, 1].max() + 1) * res, y0 + (c[:, 0].max() + 1) * res))
    # Quads: grid from hole edges, keep cells outside every hole.
    xs = sorted({x0, x1, *[h[0] for h in holes], *[h[2] for h in holes]})
    ys = sorted({y0, y1, *[h[1] for h in holes], *[h[3] for h in holes]})
    P, N, T, U, I = [], [], [], [], []
    tdir = np.array([cu[0], cu[1], 0.0]); tdir /= max(np.linalg.norm(tdir), 1e-9)
    vdir = np.array([cv[0], cv[1], 0.0])
    w = 1.0 if np.dot(np.cross([0, 0, 1.0], tdir), vdir) >= 0 else -1.0
    for a in range(len(xs) - 1):
        for b in range(len(ys) - 1):
            cx, cy = (xs[a] + xs[a + 1]) / 2, (ys[b] + ys[b + 1]) / 2
            if any(h[0] <= cx <= h[2] and h[1] <= cy <= h[3] for h in holes):
                continue
            k = len(P)
            for (qx, qy) in ((xs[a], ys[b]), (xs[a], ys[b + 1]), (xs[a + 1], ys[b + 1]), (xs[a + 1], ys[b])):
                P.append((qx, qy, 0.0)); N.append((0, 0, 1.0)); T.append((*tdir, w))
                U.append((cu[0] * qx + cu[1] * qy + cu[2], cv[0] * qx + cv[1] * qy + cv[2]))
            # Facing +z in Unity (left-handed): clockwise seen from +z.
            I += [k, k + 3, k + 2, k, k + 2, k + 1]
    mat = parts[0][5]
    return [(np.array(P), np.array(N), np.array(T), np.array(U), np.array(I), mat)], holes, residual


for name, res, sizes, keep in KITS:
    folder = src / f"ph-{name}"
    g = json.loads((folder / f"{name}_{res}.gltf").read_text(encoding="utf-8"))
    buffers = [(folder / b["uri"]).read_bytes() for b in g["buffers"]]
    images = [im["uri"] for im in g["images"]]
    tex = lambda i: images[g["textures"][i]["source"]]
    mats = []
    for mi, m in enumerate(g["materials"]):
        pbr = m.get("pbrMetallicRoughness", {})
        key = next((k for k in sizes if k and k in m.get("name", "")), "")
        size = sizes.get(key, 1024)
        files = []
        for kind, ref in (("diff", pbr.get("baseColorTexture")), ("nor", m.get("normalTexture")), ("arm", pbr.get("metallicRoughnessTexture"))):
            if ref is None:
                files.append(""); continue
            file = tex(ref["index"])
            files.append(texture(folder, file, f"{SHORT[name]}_{Path(file).stem.replace(name + '_', '').rsplit('_', 1)[0]}.jpg", size))
        metal, smooth = pbr.get("metallicFactor", 1.0), 1 - pbr.get("roughnessFactor", 1.0)
        if files[2]:
            arm = np.asarray(Image.open(out / files[2]).convert("RGB"), np.float32) / 255
            metal = float(arm[..., 2].mean()) * pbr.get("metallicFactor", 1.0)
            smooth = float(1 - arm[..., 1].mean() * pbr.get("roughnessFactor", 1.0))
        mats.append((m.get("name", f"m{mi}"), files[0], files[1], files[2], metal, max(0.0, min(.95, smooth))))
    modules = []
    for root in g["scenes"][g.get("scene", 0)]["nodes"]:
        n = g["nodes"][root]; mname = n.get("name", f"node{root}")
        if "mesh" not in n or not keep(mname):
            continue
        world = rotation_scale(n)
        parts = []
        for p in g["meshes"][n["mesh"]]["primitives"]:
            a = p["attributes"]
            pos = accessor(g, buffers, a["POSITION"]); nor = accessor(g, buffers, a["NORMAL"])
            uv = accessor(g, buffers, a["TEXCOORD_0"]) if "TEXCOORD_0" in a else np.zeros((len(pos), 2))
            tan = accessor(g, buffers, a["TANGENT"]) if "TANGENT" in a else np.tile([1.0, 0, 0, 1], (len(pos), 1))
            idx = accessor(g, buffers, p["indices"]).reshape(-1)
            pos = (np.c_[pos, np.ones(len(pos))] @ world.T)[:, :3]
            nor = nor @ np.linalg.inv(world[:3, :3]); nor /= np.maximum(np.linalg.norm(nor, axis=1, keepdims=True), 1e-9)
            t3 = tan[:, :3] @ world[:3, :3].T; t3 /= np.maximum(np.linalg.norm(t3, axis=1, keepdims=True), 1e-9)
            pos[:, 0] *= -1; nor[:, 0] *= -1; t3[:, 0] *= -1
            tw = -tan[:, 3]
            uv = np.c_[uv[:, 0], 1 - uv[:, 1]]
            tri = idx.reshape(-1, 3)[:, [0, 2, 1]].reshape(-1)
            parts.append([pos, nor, np.c_[t3, tw], uv, tri, p.get("material", 0)])
        holes = []
        if name == "modular_urban_apartments_facade" and mname.startswith("wall_") and "pier" not in mname and "corner" not in mname:
            rebuilt, holes, residual = rebuild_wall(parts)
            if rebuilt is None:
                print(f"  {mname}: not flat (depth {residual:.2f} m), kept {sum(len(p[4]) for p in parts) // 3} triangles")
            else:
                before = sum(len(p[4]) for p in parts) // 3
                parts = [list(r) for r in rebuilt]
                print(f"  {mname}: wall {before} -> {sum(len(p[4]) for p in parts) // 3} triangles, holes {len(holes)}, uv residual {residual:.4f}")
        if name == "modular_urban_apartments_facade":
            glass = [p for p in parts if mats[p[5]][0].endswith("_glass")]
            if glass:
                gp = np.concatenate([p[0] for p in glass])
                lo, hi = gp[:, :2].min(0), gp[:, :2].max(0)
                for p in glass:
                    p[3] = np.c_[(p[0][:, 0] - lo[0]) / max(hi[0] - lo[0], 1e-6), (p[0][:, 1] - lo[1]) / max(hi[1] - lo[1], 1e-6)]
                    p[2] = np.tile([1.0, 0, 0, 1.0], (len(p[0]), 1))
        allp = np.concatenate([p[0] for p in parts])
        modules.append((mname, allp.min(0), allp.max(0), holes, parts))
    target = out / f"{SHORT[name]}.nsk"
    with open(target, "wb") as f:
        f.write(b"NSK1"); f.write(struct.pack("<i", len(mats)))
        for (mname, diffuse, normal, arm, metal, smooth) in mats:
            wstr(f, mname); wstr(f, diffuse); wstr(f, normal); wstr(f, arm); f.write(struct.pack("<ff", metal, smooth))
        f.write(struct.pack("<i", len(modules)))
        total = 0
        for (mname, lo, hi, holes, parts) in modules:
            wstr(f, mname); f.write(struct.pack("<6f", *lo, *hi)); f.write(struct.pack("<i", len(holes)))
            for h in holes:
                f.write(struct.pack("<4f", *h))
            merged = {}
            for p in parts:
                merged.setdefault(p[5], []).append(p)
            f.write(struct.pack("<i", len(merged)))
            for mat, chunks in merged.items():
                pos = np.concatenate([c[0] for c in chunks]); nor = np.concatenate([c[1] for c in chunks])
                tan = np.concatenate([c[2] for c in chunks]); uv = np.concatenate([c[3] for c in chunks])
                offs = np.cumsum([0] + [len(c[0]) for c in chunks[:-1]])
                idx = np.concatenate([np.asarray(c[4]) + o for c, o in zip(chunks, offs)])
                f.write(struct.pack("<iii", mat, len(pos), len(idx)))
                for arr in (pos, nor, tan, uv):
                    f.write(np.asarray(arr, np.float64).astype("<f4").tobytes())
                f.write(idx.astype("<i4").tobytes())
                total += len(idx) // 3
    print(f"{name}: materials {len(mats)}, modules {len(modules)}, triangles {total}, {target.stat().st_size // 1024} KB")
