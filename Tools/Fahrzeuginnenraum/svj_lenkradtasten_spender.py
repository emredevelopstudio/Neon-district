"""svj_lenkradtasten_spender.py <near/k1.pkl> <donorF.pkl> <oursF.pkl> <Interior_baseColor.png> <ausgabe-ordner>

Owner 27.11.2026: "dann such das originale SVJ Lenkrad". The SVJ model's wheel has plain spokes. The real car has on
each side of the airbag a gloss-black block: left up/thumbwheel/down + MODE, right volume +/thumbwheel/- + voice.
Donor: "Lamborghini Aventador with Interior" by BlackCube (sketchfab.com/blackcube4), CC-BY-4.0, interior part
originally from ultramirage10's Aventador SVJ. Only the two button blocks are taken (cut by box in wheel coordinates,
a = driver's right, b = up, c = towards the driver), scaled by the rim radius ratio and laid onto our wheel's frame.

Output (glTF movsteer_0 / movsteer_0_SUB4 mesh frame, right-handed; NeonCabinSvj negates x and flips the winding
like glTFast does):  lamborghini_svj-lenkradtasten.txt  +  lamborghini_svj-lenkradtasten.png (donor atlas)
Preparation scripts (gl.py, find_wheel.py, components.py, frame.py) live in Tools/Fahrzeuginnenraum/spender/svj-lenkrad.
"""
import sys, os, pickle, math, shutil
from PIL import Image
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'spender', 'svj-lenkrad'))
from frame import dot, cross
near = pickle.load(open(sys.argv[1], 'rb')); FD = pickle.load(open(sys.argv[2], 'rb')); FO = pickle.load(open(sys.argv[3], 'rb'))
atlas = sys.argv[4]; out = sys.argv[5]; os.makedirs(out, exist_ok=True)
DZ = 0.0
s = FO['R'] / FD['R']
BOX = {'links': (-.1135, -.0695, -.0355, .0120), 'rechts': (.0695, .1135, -.0355, .0120)}
SKIP = (15, 17, 20, 21)            # shift paddles / stalk parts behind the wheel: our model has its own
tex = Image.open(atlas).convert('RGB'); tw, th = tex.size; tp = tex.load()
def wd(p): d = [p[k] - FD['C'][k] for k in range(3)]; return (dot(d, FD['right']), dot(d, FD['up']), dot(d, FD['N']))
def wn(n): return (dot(n, FD['right']), dot(n, FD['up']), dot(n, FD['N']))
def po(a, b, c): return [FO['C'][k] + FO['right'][k] * a * s + FO['up'][k] * b * s + FO['N'][k] * (c * s + DZ) for k in range(3)]
def no(a, b, c):
    v = [FO['right'][k] * a + FO['up'][k] * b + FO['N'][k] * c for k in range(3)]; l = math.sqrt(dot(v, v)) or 1; return [x / l for x in v]
lines = ['# NeonCabinSvj Lenkradtasten - aus "Lamborghini Aventador with Interior" von BlackCube (sketchfab.com/blackcube4), CC-BY-4.0',
         '# Rahmen: glTF movsteer_0 (rechtshaendig); Skalierung %.4f, Spender-R %.4f, unser R %.4f' % (s, FD['R'], FO['R'])]
total = 0; cyan = 0
for side, (a0, a1, b0, b1) in BOX.items():
    V = []; F = []; vmap = {}
    for c in near:
        if c['cid'] >= 30 or c['cid'] in SKIP or not c['uv']: continue
        for ti in c['tris']:
            ids = c['idx'][3 * ti:3 * ti + 3]; W = [wd(c['pos'][i]) for i in ids]
            if not all(a0 <= w[0] <= a1 and b0 <= w[1] <= b1 for w in W): continue
            if sum(w[2] for w in W) / 3 < -.045: continue
            u = sum(c['uv'][i][0] for i in ids) / 3; v = sum(c['uv'][i][1] for i in ids) / 3
            r, g, b = tp[int(u % 1 * tw) % tw, int(v % 1 * th) % th]
            if b > 150 and r < 120: cyan += 1; continue      # light-blue strip under the blocks: not on the real car
            tri = []
            for i, w in zip(ids, W):
                key = (c['cid'], i)
                if key not in vmap:
                    vmap[key] = len(V); V.append((po(*w), no(*wn(c['nrm'][i])), c['uv'][i]))
                tri.append(vmap[key])
            pa, pb, pc = (V[t][0] for t in tri)
            fn = cross([pb[k] - pa[k] for k in range(3)], [pc[k] - pa[k] for k in range(3)])
            nav = [sum(V[t][1][k] for t in tri) for k in range(3)]
            if dot(fn, nav) < 0: tri = [tri[0], tri[2], tri[1]]
            F.append(tri)
    lines.append('teil %s %d %d' % (side, len(V), len(F)))
    for p, n, uv in V: lines.append('v %.6f %.6f %.6f %.5f %.5f %.5f %.6f %.6f' % (p[0], p[1], p[2], n[0], n[1], n[2], uv[0], uv[1]))
    for t in F: lines.append('f %d %d %d' % tuple(t))
    total += len(F); print(side, len(V), 'verts', len(F), 'tris')
open(os.path.join(out, 'lamborghini_svj-lenkradtasten.txt'), 'w', encoding='utf-8', newline='\n').write('\n'.join(lines) + '\n')
shutil.copyfile(atlas, os.path.join(out, 'lamborghini_svj-lenkradtasten.png'))
print('fertig', total, 'tris, cyan weggelassen', cyan)
