# map the donor button blocks onto our wheel (offline, glTF movsteer_0 frame) and preview both together
import sys, os, pickle, math, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from frame import dot
from render import render
near = pickle.load(open(sys.argv[1], 'rb')); FD = pickle.load(open(sys.argv[2], 'rb')); FO = pickle.load(open(sys.argv[3], 'rb'))
ours = pickle.load(open(sys.argv[4], 'rb')); gl = json.load(open(sys.argv[5], encoding='utf-8')); out = sys.argv[6]
DZ = float(sys.argv[7]) if len(sys.argv) > 7 else 0.0     # extra lift along the axis (m)
s = FO['R'] / FD['R']
box = {'links': (-.1135, -.0695, -.0355, .0120), 'rechts': (.0695, .1135, -.0355, .0120)}
def wd(p): d = [p[k] - FD['C'][k] for k in range(3)]; return (dot(d, FD['right']), dot(d, FD['up']), dot(d, FD['N']))
def to_ours(a, b, c): return [FO['C'][k] + FO['right'][k] * a * s + FO['up'][k] * b * s + FO['N'][k] * (c * s + DZ) for k in range(3)]
blocks = []
for side, (a0, a1, b0, b1) in box.items():
    P = []; UV = []; I = []
    for c in near:
        if c['cid'] >= 30 or c['cid'] in (15, 17, 20, 21): continue
        for ti in c['tris']:
            ids = c['idx'][3 * ti:3 * ti + 3]; V = [wd(c['pos'][i]) for i in ids]
            if not all(a0 <= v[0] <= a1 and b0 <= v[1] <= b1 for v in V): continue
            if sum(v[2] for v in V) / 3 < -.045: continue
            for i, v in zip(ids, V): I.append(len(P)); P.append(to_ours(*v)); UV.append(c['uv'][i])
    blocks.append(dict(name='tasten ' + side, mat='Interior', pos=P, uv=UV, idx=I, tris=list(range(len(I) // 3))))
    print(side, len(I) // 3, 'tris')
pickle.dump(blocks, open(out + '.pkl', 'wb'))
mats = {'Interior': 'textures/Interior_baseColor.png'}
cols = {'movsteer_0_SUB3': (70, 60, 55), 'movsteer_0_SUB4': (60, 70, 90), 'movsteer_0_SUB5': (90, 90, 90), 'movsteer_0_SUB6': (200, 200, 60), 'movsteer_0_SUB0': (220, 160, 40), 'movsteer_0_SUB2': (200, 60, 200), 'movsteer_0_SUB1': (240, 240, 240)}
L = [dict(p, name=nm, tris=list(range(len(p['idx']) // 3)), uv=None) for nm, p in ours.items()] + blocks
td = os.path.dirname(sys.argv[5])
cb = lambda p: cols.get(p['name'], (255, 0, 0))
eye = [FO['C'][k] + FO['N'][k] * .8 for k in range(3)]
render(L, eye, FO['C'], out + '-front.png', W=800, H=800, fov=32, texdir=td, mats=mats, colour_by=cb)
# driver's eye: about 0.55 m behind the hub, 0.12 m above
eye2 = [FO['C'][k] + FO['N'][k] * .55 + FO['up'][k] * .12 for k in range(3)]
render(L, eye2, FO['C'], out + '-fahrer.png', W=800, H=800, fov=40, texdir=td, mats=mats, colour_by=cb)
# side view to judge depth (from the driver's right, slightly behind)
for side, sg in (('links', -1), ('rechts', 1)):
    tc = [FO['C'][k] + FO['right'][k] * sg * .12 * FO['R'] / .1846 - FO['up'][k] * .01 for k in range(3)]
    e3 = [tc[k] + FO['right'][k] * sg * .25 + FO['N'][k] * .12 for k in range(3)]
    render(L, e3, tc, out + '-seite-' + side + '.png', W=600, H=600, fov=22, texdir=td, mats=mats, colour_by=cb)
