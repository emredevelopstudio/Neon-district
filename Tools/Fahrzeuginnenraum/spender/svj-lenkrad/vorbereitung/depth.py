# per button-block vertex: height above our wheel's front surface (ray along -N from the driver side)
import sys, os, pickle, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from frame import dot
from render import sub, cross
blocks = pickle.load(open(sys.argv[1], 'rb')); FO = pickle.load(open(sys.argv[2], 'rb')); ours = pickle.load(open(sys.argv[3], 'rb'))
N = FO['N']
T = []
for nm, p in ours.items():
    for k in range(0, len(p['idx']), 3): T.append([p['pos'][i] for i in p['idx'][k:k + 3]])
def surf(q):
    o = [q[k] + N[k] * .3 for k in range(3)]; d = [-x for x in N]; best = None
    for a, b, c in T:
        e1 = sub(b, a); e2 = sub(c, a); pv = cross(d, e2); det = dot(e1, pv)
        if abs(det) < 1e-12: continue
        inv = 1 / det; tv = sub(o, a); u = dot(tv, pv) * inv
        if u < 0 or u > 1: continue
        qv = cross(tv, e1); v = dot(d, qv) * inv
        if v < 0 or u + v > 1: continue
        t = dot(e2, qv) * inv
        if t > 0 and (best is None or t < best): best = t
    return None if best is None else .3 - best   # height of the surface above q along N
for bl in blocks:
    P = bl['pos']; uniq = {tuple(v) for v in P}
    hs = []
    for q in uniq:
        h = surf(q)
        if h is not None: hs.append(-h)   # >0: vertex above our surface
    hs.sort(); n = len(hs)
    print(bl['name'], 'verts', len(uniq), 'hit', n, 'min %.4f p10 %.4f p50 %.4f p90 %.4f max %.4f' % (hs[0], hs[n // 10], hs[n // 2], hs[9 * n // 10], hs[-1]))
    print('  below surface: %d, >2mm above: %d' % (sum(1 for h in hs if h < -0.0005), sum(1 for h in hs if h > 0.002)))
