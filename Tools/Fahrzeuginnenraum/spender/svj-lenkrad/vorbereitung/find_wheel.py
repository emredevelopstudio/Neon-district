import sys, os, pickle
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gl import G
g = G(sys.argv[1]); out = sys.argv[2]
C = (0.36, -0.5, 0.65); R = 0.3
keep = []
for m in g.meshes():
    P = m['pos']; I = m['idx']; tris = []
    for k in range(0, len(I), 3):
        a, b, c = P[I[k]], P[I[k + 1]], P[I[k + 2]]
        cx, cy, cz = (a[0] + b[0] + c[0]) / 3, (a[1] + b[1] + c[1]) / 3, (a[2] + b[2] + c[2]) / 3
        if abs(cx - C[0]) < R and abs(cy - C[1]) < R and abs(cz - C[2]) < R: tris.append(k // 3)
    if tris:
        print(m['name'], m['mat'], len(tris), 'of', len(I) // 3)
        keep.append(dict(m, tris=tris))
pickle.dump(keep, open(out, 'wb'))
