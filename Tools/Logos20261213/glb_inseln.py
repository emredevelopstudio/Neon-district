# glb_inseln.py <glb> <out-prefix> [--nodes REGEX] [--max 0.35] [--scale 1]
# Sizes (--max, size=) are in metres after rescaling the whole model to 4.6 m length.
# Splits the meshes of a GLB into connected islands (triangles sharing welded vertices) and draws
# four orthographic views (+Z, -Z, +X, -X of the glTF scene). Islands smaller than --max (scene metres)
# are coloured and numbered; <out-prefix>-inseln.txt lists them with their box in MESH space
# (glTF coordinates, before node transforms) so NeonNoBadges can cut them out at runtime.
import json, struct, sys, re, argparse, colorsys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ap = argparse.ArgumentParser()
ap.add_argument("glb"); ap.add_argument("out")
ap.add_argument("--nodes", default="."); ap.add_argument("--max", type=float, default=0.35)
ap.add_argument("--size", type=int, default=1400)
ap.add_argument("--views", default="+Z,-Z,+X,-X"); ap.add_argument("--window", default="0,0,1,1")
a = ap.parse_args()

d = open(a.glb, "rb").read()
jl = struct.unpack_from("<I", d, 12)[0]; j = json.loads(d[20:20 + jl])
binoff = 20 + jl + 8
CT = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
NC = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}

def acc(i):
    ac = j["accessors"][i]; bv = j["bufferViews"][ac["bufferView"]]
    dt = np.dtype(CT[ac["componentType"]]); n = NC[ac["type"]]
    o = binoff + bv.get("byteOffset", 0) + ac.get("byteOffset", 0)
    stride = bv.get("byteStride", 0) or dt.itemsize * n
    raw = np.frombuffer(d, dtype=np.uint8, count=stride * (ac["count"] - 1) + dt.itemsize * n, offset=o)
    out = np.lib.stride_tricks.as_strided(raw, shape=(ac["count"], dt.itemsize * n), strides=(stride, 1)).copy()
    return out.view(dt).reshape(ac["count"], n)

def mat(node):
    m = np.eye(4)
    if "matrix" in node: return np.array(node["matrix"]).reshape(4, 4).T
    t = node.get("translation", [0, 0, 0]); r = node.get("rotation", [0, 0, 0, 1]); s = node.get("scale", [1, 1, 1])
    x, y, z, w = r
    R = np.array([[1 - 2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1 - 2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1 - 2*(x*x+y*y)]])
    m[:3, :3] = R * np.array(s); m[:3, 3] = t
    return m

world = {}
def walk(i, parent):
    world[i] = parent @ mat(j["nodes"][i])
    for c in j["nodes"][i].get("children", []): walk(c, world[i])
for r in j["scenes"][j.get("scene", 0)]["nodes"]: walk(r, np.eye(4))

pat = re.compile(a.nodes, re.I)
tris_all = []   # (world tri verts 3x3, island key)
islands = []
for ni, node in enumerate(j["nodes"]):
    if "mesh" not in node or ni not in world: continue
    name = node.get("name", f"node{ni}")
    mesh = j["meshes"][node["mesh"]]
    for pi, prim in enumerate(mesh["primitives"]):
        pos = acc(prim["attributes"]["POSITION"]).astype(np.float64)
        idx = acc(prim["indices"]).reshape(-1).astype(np.int64) if "indices" in prim else np.arange(len(pos))
        tri = idx.reshape(-1, 3)
        W = world[ni]; wp = pos @ W[:3, :3].T + W[:3, 3]
        mname = j["materials"][prim["material"]].get("name", "") if "material" in prim else ""
        sel = bool(pat.search(name) or pat.search(mname))
        if not sel:   # context geometry only: one grey block, no island split
            isl = dict(id=-1, node=name, prim=pi, mat=mname, tris=len(tri), lo=None, hi=None, wc=None, ws=99.0, sel=False)
            tris_all.append((wp[tri], isl)); continue
        # weld vertices by position, union-find over triangles
        key = np.round(pos / 1e-4).astype(np.int64)
        _, weld = np.unique(key, axis=0, return_inverse=True); weld = weld.reshape(-1)
        parent = np.arange(weld.max() + 1)
        def find(x):
            while parent[x] != x:
                parent[x] = parent[parent[x]]; x = parent[x]
            return x
        for t in weld[tri]:
            ra, rb, rc = find(t[0]), find(t[1]), find(t[2])
            parent[rb] = ra; parent[find(rc)] = ra
        root = np.array([find(w) for w in weld[tri[:, 0]]])
        for rr in np.unique(root):
            tsel = tri[root == rr]
            vv = pos[np.unique(tsel)]; ww = wp[np.unique(tsel)]
            lo, hi = vv.min(0), vv.max(0); wlo, whi = ww.min(0), ww.max(0)
            isl = dict(id=len(islands), node=name, prim=pi, mat=mname, tris=len(tsel), lo=lo, hi=hi,
                       wc=(wlo + whi) / 2, ws=float(np.linalg.norm(whi - wlo)), sel=sel)
            islands.append(isl)
            tris_all.append((wp[tsel], isl))

# scene extent from all geometry; sizes are rescaled so the car is 4.6 m long (GLB units vary)
allv = np.concatenate([t.reshape(-1, 3) for t, _ in tris_all])
lo, hi = allv.min(0), allv.max(0); c = (lo + hi) / 2; ext = (hi - lo).max() * 0.55
k = 4.6 / (hi - lo).max()
for i in islands: i["ws"] *= k
S = a.size
VIEWS = {"+Z": (0, 1, 2, 1), "-Z": (0, 1, 2, -1), "+X": (2, 1, 0, 1), "-X": (2, 1, 0, -1)}
font = ImageFont.truetype("arial.ttf", 13)
# --views "+Z,-X" or with own windows "+Z@0.3,0.3,0.7,0.6;-Z@0.2,0.2,0.8,0.7" (one picture each, numbered)
shots = [] if a.views == "none" else [s.split("@") for s in a.views.replace(",+", ";+").replace(",-", ";-").split(";")] if "@" in a.views else [[v] for v in a.views.split(",")]
for si, shot in enumerate(shots):
    vn = shot[0]; win = shot[1] if len(shot) > 1 else a.window
    ax, ay, az, sg = VIEWS[vn]
    flip = -sg if az == 2 else sg               # screen x direction so the view is not mirrored
    u0, v0, u1, v1 = (float(x) for x in win.split(","))
    # window in fractions of the model's extent on the two screen axes (u: left->right, v: top->bottom)
    U = lambda w: ((w - c[ax]) * flip / (hi[ax] - lo[ax]) + .5 - u0) / (u1 - u0)
    V = lambda w: (.5 - (w - c[ay]) / (hi[ay] - lo[ay]) - v0) / (v1 - v0)
    asp = ((u1 - u0) * (hi[ax] - lo[ax])) / ((v1 - v0) * (hi[ay] - lo[ay]))
    Wd, Ht = (S, int(S / asp)) if asp >= 1 else (int(S * asp), S)
    im = Image.new("RGB", (Wd, Ht), (30, 30, 30)); dr = ImageDraw.Draw(im)
    polys = []
    for tv, isl in tris_all:
        depth = tv[:, :, az].mean(1) * sg
        for q in range(len(tv)): polys.append((depth[q], tv[q], isl))
    polys.sort(key=lambda p: p[0])   # far first (viewer at +sg on az)
    for _, tv, isl in polys:
        xs = U(tv[:, ax]) * Wd; ys = V(tv[:, ay]) * Ht
        if xs.max() < 0 or xs.min() > Wd or ys.max() < 0 or ys.min() > Ht: continue
        if isl["sel"] and isl["ws"] < a.max:
            h = (isl["id"] * 0.618) % 1; col = tuple(int(v * 255) for v in colorsys.hsv_to_rgb(h, .85, 1))
        else:
            col = (120, 120, 120) if isl["sel"] else (70, 70, 70)
        dr.polygon(list(zip(xs, ys)), fill=col, outline=(40, 40, 40) if col[0] == 70 else None)
    for isl in islands:
        if not (isl["sel"] and isl["ws"] < a.max) or (isl["wc"][az] - c[az]) * sg < 0: continue
        x = U(isl["wc"][ax]) * Wd; y = V(isl["wc"][ay]) * Ht
        if 0 <= x < Wd and 0 <= y < Ht:
            dr.text((x + 2, y - 7), str(isl["id"]), fill=(255, 255, 255), font=font, stroke_width=2, stroke_fill=(0, 0, 0))
    dr.text((8, 8), vn, fill=(255, 255, 0), font=font)
    im.save(f"{a.out}-{vn.replace('+', 'p').replace('-', 'm')}{si if len(shots) > 1 and '@' in a.views else ''}.png")
small = [i for i in islands if i["sel"] and i["ws"] < a.max]
with open(a.out + "-inseln.txt", "w", encoding="utf-8") as f:
    for i in small:
        f.write(f"{i['id']:5d} tris={i['tris']:6d} size={i['ws']:.3f} world=({i['wc'][0]:.3f},{i['wc'][1]:.3f},{i['wc'][2]:.3f}) "
                f"mesh_lo=({i['lo'][0]:.5f},{i['lo'][1]:.5f},{i['lo'][2]:.5f}) mesh_hi=({i['hi'][0]:.5f},{i['hi'][1]:.5f},{i['hi'][2]:.5f}) "
                f"| {i['node']} | prim {i['prim']} | {i['mat']}\n")
print(len(islands), "islands,", len(small), "small selected; scene lo", lo.round(3), "hi", hi.round(3))
