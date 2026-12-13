"""Grafik-Paket 2 Teil B (03.12.2026): game levels of the Poly Haven jacaranda (CC0, 3.86 million triangles).

Stage 1 (python -I jacaranda_lods.py prepare <gltf> <work>):
  - trunk and the larger branch pieces as OBJ for the Blender decimation (blender_decimate.py),
  - every leaf sprig (116,000 bent cards of 10-46 triangles) as one flat card: the affine map from texture
    to object space of the sprig, its photographed rectangle as the corners,
  - a street-tree crown lift: sprigs and twigs below CrownLift metres (source scale) are cut, so the scaled
    tree keeps about 2.7 m of clearance at the crown edge (cars and the pavement stay free).
  - LeavesRGBA.png: the leaf photograph has a black background instead of alpha (JPEG); the alpha comes from
    the brightness, the colour is spread into the background so mip levels get no black fringes.
Stage 2 (python -I jacaranda_lods.py pack <work> <out.bytes>):
  - reads the decimated OBJs, picks the leaf cards per level (random subset, enlarged to keep the crown
    density), converts glTF (right-handed, y up, v down) to Unity (x mirrored, v up, clockwise front faces),
    scales to street-tree size and writes one binary for the bundle project (Paket2Build.JacarandaMeshes).
"""
import json
import struct
import sys
from pathlib import Path

import numpy as np

Scale = .42            # source 19.3 m -> about 8.1 m tall, crown about 10 x 8 m
CrownLift = 6.5        # source metres: lower sprigs and twigs are cut (about 2.7 m after scaling)
# Branch pieces per level by length (source metres); the twigs are hidden by the leaf cards.
BranchLength = {"L0": 1.6, "L1": 2.5}
# Leaf cards per level and how much each kept card is enlarged (linear).
Levels = [("L0", 16000, None), ("L1", 4800, None), ("L2", 1300, None)]
Density = .62          # share of the original leaf area kept (the crown is far denser than it looks)

TYPES = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}
COMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def load(path):
    g = json.loads(path.read_text())
    blob = (path.parent / g["buffers"][0]["uri"]).read_bytes()

    def acc(i):
        a = g["accessors"][i]; v = g["bufferViews"][a["bufferView"]]
        off = v.get("byteOffset", 0) + a.get("byteOffset", 0); c = COMP[a["type"]]
        arr = np.frombuffer(blob, dtype=TYPES[a["componentType"]], count=a["count"] * c, offset=off)
        return arr.reshape(a["count"], c) if c > 1 else arr

    parts = {}
    for prim in g["meshes"][0]["primitives"]:
        name = g["materials"][prim["material"]]["name"].replace("jacaranda_tree_", "")
        at = prim["attributes"]
        parts[name] = dict(p=acc(at["POSITION"]).astype(np.float64), n=acc(at["NORMAL"]).astype(np.float64),
                           uv=acc(at["TEXCOORD_0"]).astype(np.float64), i=acc(prim["indices"]).astype(np.int64).reshape(-1, 3))
    return parts


def islands(part):
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    idx = part["i"]; n = len(part["p"])
    rows = np.concatenate([idx[:, 0], idx[:, 1]]); cols = np.concatenate([idx[:, 1], idx[:, 2]])
    count, labels = connected_components(coo_matrix((np.ones(len(rows)), (rows, cols)), shape=(n, n)), directed=False)
    return count, labels


def write_obj(path, p, n, uv, tri):
    with open(path, "w", newline="\n") as f:
        f.write("o part\n")
        np.savetxt(f, p, fmt="v %.5f %.5f %.5f")
        np.savetxt(f, uv, fmt="vt %.5f %.5f")
        np.savetxt(f, n, fmt="vn %.4f %.4f %.4f")
        t = tri + 1
        np.savetxt(f, np.repeat(t, 3, axis=1).reshape(-1, 9), fmt="f %d/%d/%d %d/%d/%d %d/%d/%d")


def subset(part, keep_tri):
    tri = part["i"][keep_tri]
    used, inverse = np.unique(tri, return_inverse=True)
    return part["p"][used], part["n"][used], part["uv"][used], inverse.reshape(-1, 3)


def prepare(gltf, work):
    work.mkdir(parents=True, exist_ok=True)
    parts = load(gltf)
    trunk = parts["trunk"]
    base = trunk["p"][trunk["p"][:, 1] < trunk["p"][:, 1].min() + .3]
    origin = np.array([base[:, 0].mean(), 0.0, base[:, 2].mean()])
    print("trunk base centre", origin.round(3))
    for part in parts.values():
        part["p"] = part["p"] - origin
    # Trunk: whole (Blender decimates it).
    write_obj(work / "trunk.obj", trunk["p"], trunk["n"], trunk["uv"], trunk["i"])
    # Branches: drop twigs and everything below the crown lift.
    br = parts["branches"]; count, labels = islands(br)
    tri_label = labels[br["i"][:, 0]]
    tris = np.bincount(tri_label, minlength=count)
    lo = np.full((count, 3), np.inf); hi = np.full((count, 3), -np.inf)
    np.minimum.at(lo, labels, br["p"]); np.maximum.at(hi, labels, br["p"])
    diag = np.linalg.norm(hi - lo, axis=1); centre_y = (lo[:, 1] + hi[:, 1]) / 2
    # Per level only the longer limbs: each piece is an open tube that cannot collapse below about ten triangles.
    for level, reach in BranchLength.items():
        keep = (diag >= reach) & (centre_y >= CrownLift - .5)
        print(f"branches {level}: {count} pieces, kept {keep.sum()} of at least {reach} m with {tris[keep].sum()} triangles")
        write_obj(work / f"branches_src_{level}.obj", *subset(br, keep[tri_label]))
    # Leaves: one flat card per sprig.
    lv = parts["leaves"]; count, labels = islands(lv)
    order = np.argsort(labels, kind="stable"); starts = np.searchsorted(labels[order], np.arange(count + 1))
    cards = []
    for k in range(count):
        v = order[starts[k]:starts[k + 1]]
        p = lv["p"][v]; uv = lv["uv"][v]
        if (p[:, 1].max() + p[:, 1].min()) / 2 < CrownLift: continue
        m = np.c_[uv, np.ones(len(uv))]
        A, res, rank, _ = np.linalg.lstsq(m, p, rcond=None)
        if rank < 3: continue
        u0, v0 = uv.min(0); u1, v1 = uv.max(0)
        corners = np.array([[u0, v0, 1], [u1, v0, 1], [u1, v1, 1], [u0, v1, 1]]) @ A
        normal = lv["n"][v].mean(0); length = np.linalg.norm(normal)
        if length < 1e-6: continue
        cards.append(np.concatenate([corners.ravel(), normal / length, [u0, v0, u1, v1], A[0], A[1]]))
    cards = np.array(cards)
    print(f"leaves: {count} sprigs, {len(cards)} cards above the crown lift")
    np.save(work / "cards.npy", cards)


def leaves_rgba(src, out):
    from PIL import Image
    from scipy import ndimage
    rgb = np.asarray(Image.open(src).convert("RGB")).astype(np.float32) / 255
    bright = rgb.max(2)
    alpha = np.clip((bright - .045) / (.13 - .045), 0, 1)
    alpha = alpha * alpha * (3 - 2 * alpha)
    # Spread the leaf colour into the background (nearest opaque texel), so no mip level gets dark rims.
    solid = alpha > .5
    _, (iy, ix) = ndimage.distance_transform_edt(~solid, return_indices=True)
    fill = rgb[iy, ix]
    colour = np.where(solid[..., None], rgb, fill)
    img = np.dstack([colour, alpha])
    Image.fromarray((img * 255 + .5).astype(np.uint8), "RGBA").save(out)
    print("leaves alpha coverage", round(float(alpha.mean()), 3))


def bloom_rgba(src, out):
    """Flowering variant: the leaf sprigs coloured like jacaranda blossom (lilac), photographed detail kept.
    The scan shows the tree in leaf; in bloom the crown reads lilac from a distance (Grafik-Paket 2 Teil B)."""
    from PIL import Image
    im = np.asarray(Image.open(src)).astype(np.float32) / 255
    rgb, alpha = im[..., :3], im[..., 3]
    lum = rgb @ np.array([.2126, .7152, .0722])
    detail = np.clip(lum / max(float(np.median(lum[alpha > .5])), 1e-3), .45, 1.6) ** .85
    y, x = np.mgrid[0:rgb.shape[0], 0:rgb.shape[1]] / rgb.shape[0]
    shade = .5 + .5 * np.sin(x * 23.0 + np.sin(y * 17.0) * 2.0)          # lilac to violet across the sprigs
    # Baum-B: .60/.48/.86 and .47/.34/.78 rendered deep blue-violet under the sky light; lighter lavender now.
    lilac = np.array([.74, .62, .92]); violet = np.array([.62, .49, .86])
    colour = (lilac * (1 - shade[..., None]) + violet * shade[..., None]) * detail[..., None]
    colour = np.clip(colour * .88 + rgb * .12, 0, 1)                     # a little green of the leaflets stays
    Image.fromarray((np.dstack([colour, alpha]) * 255 + .5).astype(np.uint8), "RGBA").save(out)
    print("bloom mean colour", colour[alpha > .5].mean(0).round(3))


def read_obj(path):
    vs, vts, vns, faces = [], [], [], []
    for line in open(path):
        if line.startswith("v "): vs.append(line.split()[1:4])
        elif line.startswith("vt "): vts.append(line.split()[1:3])
        elif line.startswith("vn "): vns.append(line.split()[1:4])
        elif line.startswith("f "): faces.append([c.split("/") for c in line.split()[1:4]])
    vs = np.array(vs, float); vts = np.array(vts, float); vns = np.array(vns, float)
    f = np.array(faces, int) - 1  # (tri, corner, [v, vt, vn])
    keys, inverse = np.unique(f.reshape(-1, 3), axis=0, return_inverse=True)
    return vs[keys[:, 0]], vns[keys[:, 2]], vts[keys[:, 1]], inverse.reshape(-1, 3)


def to_unity(p, n, uv, tri):
    p = p * Scale; p[:, 0] = -p[:, 0]
    n = n.copy(); n[:, 0] = -n[:, 0]
    uv = uv.copy(); uv[:, 1] = 1 - uv[:, 1]
    return p, n, uv, tri[:, [0, 2, 1]]


def card_level(cards, count, rng):
    pick = rng.choice(len(cards), size=min(count, len(cards)), replace=False)
    c = cards[pick]
    grow = np.sqrt(Density * len(cards) / len(pick))
    corners = c[:, :12].reshape(-1, 4, 3)
    centre = corners.mean(1, keepdims=True)
    corners = centre + (corners - centre) * grow
    normal = c[:, 12:15]; u0, v0, u1, v1 = c[:, 15], c[:, 16], c[:, 17], c[:, 18]
    du = c[:, 19:22]; dv = c[:, 22:25]
    uv = np.stack([np.c_[u0, v0], np.c_[u1, v0], np.c_[u1, v1], np.c_[u0, v1]], 1)
    p = corners.reshape(-1, 3); n = np.repeat(normal, 4, 0); uvs = uv.reshape(-1, 2)
    base = np.arange(len(c))[:, None] * 4
    tri = np.concatenate([base + [0, 1, 2], base + [0, 2, 3]], 1).reshape(-1, 3)
    # Unity coordinates first, then the winding that faces the normal, then tangents from du (dP/du).
    p, n, uvs, tri = to_unity(p, n, uvs, tri)
    a, b, cc = p[tri[:, 0]], p[tri[:, 1]], p[tri[:, 2]]
    facing = np.einsum("ij,ij->i", np.cross(b - a, cc - a), n[tri[:, 0]])
    tri[facing < 0] = tri[facing < 0][:, [0, 2, 1]]
    du = du * Scale; du[:, 0] = -du[:, 0]; dv = dv * Scale; dv[:, 0] = -dv[:, 0]; dv = -dv  # v flipped
    t = du - np.einsum("ij,ij->i", du, normal * [-1, 1, 1])[:, None] * (normal * [-1, 1, 1])
    t /= np.maximum(np.linalg.norm(t, axis=1, keepdims=True), 1e-9)
    w = np.sign(np.einsum("ij,ij->i", np.cross(normal * [-1, 1, 1], t), dv)); w[w == 0] = 1
    tangents = np.repeat(np.c_[t, w], 4, 0)
    return p, n, uvs, tri, tangents, grow


def pack(work, out):
    rng = np.random.default_rng(20261203)
    cards = np.load(work / "cards.npy")
    meshes = []
    for level, count, _ in Levels:
        p, n, uv, tri, tangents, grow = card_level(cards, count, rng)
        meshes.append((f"Jacaranda {level} leaves", p, n, uv, tri, tangents))
        print(f"{level} leaves: {len(tri)} triangles, cards enlarged x{grow:.2f}")
        for part in ("trunk", "branches"):
            path = work / f"{part}_{level}.obj"
            if not path.exists(): continue
            p, n, uv, tri = to_unity(*read_obj(path))
            meshes.append((f"Jacaranda {level} {part}", p, n, uv, tri, None))
            print(f"{level} {part}: {len(tri)} triangles")
    with open(out, "wb") as f:
        f.write(struct.pack("<ii", 1, len(meshes)))
        for name, p, n, uv, tri, tangents in meshes:
            raw = name.encode(); f.write(struct.pack("<i", len(raw))); f.write(raw)
            f.write(struct.pack("<iii", len(p), tri.size, 1 if tangents is not None else 0))
            f.write(p.astype("<f4").tobytes()); f.write(n.astype("<f4").tobytes()); f.write(uv.astype("<f4").tobytes())
            if tangents is not None: f.write(tangents.astype("<f4").tobytes())
            f.write(tri.astype("<u4").tobytes())
    lo = min(m[1][:, 1].min() for m in meshes); hi = max(m[1][:, 1].max() for m in meshes)
    xs = np.concatenate([m[1][:, 0] for m in meshes]); zs = np.concatenate([m[1][:, 2] for m in meshes])
    print(f"packed {len(meshes)} meshes, height {lo:.2f}..{hi:.2f} m, x {xs.min():.2f}..{xs.max():.2f}, z {zs.min():.2f}..{zs.max():.2f} -> {out}")


if __name__ == "__main__":
    if sys.argv[1] == "prepare": prepare(Path(sys.argv[2]), Path(sys.argv[3]))
    elif sys.argv[1] == "leaves": leaves_rgba(Path(sys.argv[2]), Path(sys.argv[3]))
    elif sys.argv[1] == "bloom": bloom_rgba(Path(sys.argv[2]), Path(sys.argv[3]))
    elif sys.argv[1] == "pack": pack(Path(sys.argv[2]), Path(sys.argv[3]))
