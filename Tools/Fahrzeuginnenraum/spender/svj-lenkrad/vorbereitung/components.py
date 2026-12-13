# connected components (welded by position) of donor triangles near the wheel centre
import sys, os, pickle, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render import render
parts = pickle.load(open(sys.argv[1], 'rb')); out = sys.argv[2]
C = (0.301, -0.29, 0.60)
skip = ('Window_Glass', 'Body', 'Carbon', 'Undercarriage')
comps = []
for p in parts:
    if p['mat'] in skip: continue
    P, I = p['pos'], p['idx']
    key = {}; par = {}
    def find(a):
        while par[a] != a: par[a] = par[par[a]]; a = par[a]
        return a
    vid = {}
    for i, v in enumerate(P):
        k = (round(v[0], 5), round(v[1], 5), round(v[2], 5)); vid[i] = key.setdefault(k, len(key))
    for k in range(len(key)): par[k] = k
    for ti in p['tris']:
        a, b, c = (vid[i] for i in I[3 * ti:3 * ti + 3])
        ra, rb, rc = find(a), find(b), find(c); par[rb] = ra; par[find(c)] = find(a)
    groups = {}
    for ti in p['tris']: groups.setdefault(find(vid[I[3 * ti]]), []).append(ti)
    for g, tl in groups.items():
        pts = [P[i] for ti in tl for i in I[3 * ti:3 * ti + 3]]
        mn = [min(q[k] for q in pts) for k in range(3)]; mx = [max(q[k] for q in pts) for k in range(3)]
        ctr = [(mn[k] + mx[k]) / 2 for k in range(3)]
        comps.append(dict(p, tris=tl, mn=mn, mx=mx, ctr=ctr, dist=math.dist(ctr, C)))
near = [c for c in comps if c['dist'] < .3 and max(c['mx'][k] - c['mn'][k] for k in range(3)) < .5]
near.sort(key=lambda c: c['dist'])
for i, c in enumerate(near):
    c['cid'] = i
    print(i, c['name'], c['mat'], len(c['tris']), 'ctr', [round(x, 3) for x in c['ctr']], 'size', [round(c['mx'][k] - c['mn'][k], 3) for k in range(3)], 'd', round(c['dist'], 3))
pickle.dump(near, open(out + '.pkl', 'wb'))
random.seed(3); cols = {c['cid']: (random.randint(60, 255), random.randint(60, 255), random.randint(60, 255)) for c in near}
eye = (0.301, 0.1, 0.86)
render(near, eye, (0.301, -0.8, 0.58), out + '-farben.png', fov=50, colour_by=lambda p: cols[p['cid']])
