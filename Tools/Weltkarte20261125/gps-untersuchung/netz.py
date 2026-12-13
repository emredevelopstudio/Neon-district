import sys, re, pickle, pathlib, math
src = pathlib.Path(sys.argv[1]); cache = pathlib.Path(sys.argv[2])
def load():
    if cache.exists(): return pickle.loads(cache.read_bytes())
    roads, lanes, moves = [], [], []
    cur = None; target = None; pts = None
    rx = re.compile(r'\{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}')
    with src.open(encoding='utf-8') as f:
        for line in f:
            s = line.rstrip('\n')
            if s == '  roads:': target = roads; continue
            if s == '  lanes:': target = lanes; continue
            if s == '  movements:': target = moves; continue
            if target is None: continue
            if s.startswith('    - {'):
                m = rx.search(s); cur['points'].append((float(m[1]), float(m[2]), float(m[3]))); continue
            if s.startswith('  - '):
                cur = {'points': []}; target.append(cur); s = '    ' + s[4:]
            k, _, v = s.strip().partition(':')
            if k != 'points' and cur is not None: cur[k] = v.strip().strip("'\"")
    data = (roads, lanes, moves)
    cache.write_bytes(pickle.dumps(data)); return data
roads, lanes, moves = load()
for l in lanes: l['road'] = int(l['road'])
out = {}; inc = {}
for m in moves:
    a, b = int(m['from']), int(m['to']); out.setdefault(a, []).append(b); inc.setdefault(b, []).append(a)
def near(x, z, limit):
    res = []
    for i, l in enumerate(lanes):
        best = 1e9; at = None; p = l['points']
        for k in range(1, len(p)):
            ax, ay, az = p[k-1]; bx, by, bz = p[k]; dx, dz = bx-ax, bz-az; q = dx*dx+dz*dz
            if q < 1e-9: continue
            t = max(0, min(1, ((x-ax)*dx+(z-az)*dz)/q)); d = math.hypot(ax+dx*t-x, az+dz*t-z)
            if d < best: best = d; at = (ax+dx*t, az+dz*t, ay+(by-ay)*t)
        if best <= limit: res.append((best, i, at))
    return sorted(res)
def length(l):
    p = l['points']; return sum(math.dist(p[k-1], p[k]) for k in range(1, len(p)))
def reach(start, graph):
    seen = {start}; todo = [start]
    while todo:
        n = todo.pop()
        for q in graph.get(n, []):
            if q not in seen: seen.add(q); todo.append(q)
    return seen
if __name__ == '__main__':
    print('roads', len(roads), 'lanes', len(lanes), 'movements', len(moves))
    tx, tz = 1682.5, -1955.0
    print('--- Spuren nahe Ziel', tx, tz)
    for d, i, at in near(tx, tz, 25):
        l = lanes[i]; r = roads[l['road']]
        print(f"{d:6.2f} m lane {i} {l['id']} kind={r['kind']} src={r['sourceId']} w={r['width']} in={len(inc.get(i, []))} out={len(out.get(i, []))} len={length(l):.1f} at=({at[0]:.1f},{at[1]:.1f}) start=({l['points'][0][0]:.1f},{l['points'][0][2]:.1f}) end=({l['points'][-1][0]:.1f},{l['points'][-1][2]:.1f}) back={len(reach(i, inc))} fwd={len(reach(i, out))}")
    print('--- Spuren nahe Teststart 0,0')
    for d, i, at in near(0, 0, 12.5)[:6]:
        l = lanes[i]; r = roads[l['road']]
        print(f"{d:6.2f} m lane {i} {l['id']} src={r['sourceId']} in={len(inc.get(i, []))} out={len(out.get(i, []))} fwd={len(reach(i, out))}")
    print('--- Privatzufahrten (access:)')
    for k, r in enumerate(roads):
        if 'access' in r['sourceId'] or 'destination' in r['sourceId']:
            ls = [i for i, l in enumerate(lanes) if l['road'] == k]
            print(r['id'], r['sourceId'], 'kind', r['kind'], 'lanes', [(i, 'in', len(inc.get(i, [])), 'out', len(out.get(i, [])), 'back', len(reach(i, inc)), 'fwd', len(reach(i, out))) for i in ls], r['points'][0], r['points'][-1], r['start'], r['end'])
