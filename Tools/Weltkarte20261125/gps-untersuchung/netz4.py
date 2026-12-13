import sys, math
exec(open(sys.argv[3], encoding='utf-8').read().split("if __name__")[0])
F = reach(4055, out)
print('--- Kreisel bei (1600,-2300): Spuren im Umkreis 45 m')
for i, l in enumerate(lanes):
    p = l['points']
    if min(math.hypot(q[0]-1600, q[2]+2300) for q in (p[0], p[-1])) > 45: continue
    r = roads[l['road']]
    d0 = math.hypot(p[0][0]-1600, p[0][2]+2300); d1 = math.hypot(p[-1][0]-1600, p[-1][2]+2300)
    art = 'RING' if r['kind'] == '1' else ('ZUFAHRT' if d1 < d0 else 'AUSFAHRT')
    print(f"{art:8s} {i} {l['id']} len={length(l):.1f} ({p[0][0]:.1f},{p[0][2]:.1f})->({p[-1][0]:.1f},{p[-1][2]:.1f}) in={inc.get(i, [])} out={out.get(i, [])} erreichbar={i in F}")
print('--- alle Kreisel: Arme ohne Ausfahrt aus dem Ring')
rings = {}
for k, r in enumerate(roads):
    if r['kind'] == '1': rings.setdefault(r['sourceId'], []).append(k)
ringlane = {i for i, l in enumerate(lanes) if roads[l['road']]['kind'] == '1'}
total = 0
for src, ks in sorted(rings.items()):
    ls = [i for i in ringlane if lanes[i]['road'] in ks]
    cx = sum(p[0] for i in ls for p in lanes[i]['points']) / sum(len(lanes[i]['points']) for i in ls); cz = sum(p[2] for i in ls for p in lanes[i]['points']) / sum(len(lanes[i]['points']) for i in ls)
    ent = [i for i in range(len(lanes)) if i not in ringlane and any(o in ls for o in out.get(i, []))]
    ext = [i for i in range(len(lanes)) if i not in ringlane and any(o in ls for o in inc.get(i, []))]
    er = {lanes[i]['road'] for i in ent}; xr = {lanes[i]['road'] for i in ext}
    miss = [roads[k]['id'] for k in er - xr if roads[k]['oneWay'] == '0']; miss2 = [roads[k]['id'] for k in xr - er if roads[k]['oneWay'] == '0']
    total += len(miss)
    print(f"({cx:7.0f},{cz:7.0f}) {src}: Zufahrten {len(er)}, Ausfahrten {len(xr)}", 'ohne Ausfahrt:', miss, 'ohne Zufahrt:', miss2)
print('fehlende Ausfahrten', total)
un = [i for i in range(len(lanes)) if i not in F and roads[lanes[i]['road']]['sourceId'].startswith('map:')]
print('unerreichbare Kartenspuren', len(un), 'Laenge km', round(sum(length(lanes[i]) for i in un)/1000, 1), 'davon > 100 m:', sum(1 for i in un if length(lanes[i]) > 100))
# Ziele, deren naechster Treffer unerreichbar ist, obwohl im 12-m-Fenster etwas Erreichbares liegt
pts = {}
def scan(p, reachable, pen):
    for k in range(1, len(p)):
        ax, ay, az = p[k-1]; bx, by, bz = p[k]
        for c in {(int(ax//32), int(az//32)), (int(bx//32), int(bz//32))}: pts.setdefault(c, []).append((ax, az, bx, bz, reachable, pen, pen2))
import random
for pen2, coll in ((0, [(l['points'], i in F) for i, l in enumerate(lanes)]), (1, [(m['points'], int(m['from']) in F) for m in moves])):
    for p, ok in coll: scan(p, ok, 0)
def test(x, z):
    best = None; any_ok = False
    cx, cz = int(x//32), int(z//32)
    for gx in (-1, 0, 1):
        for gz in (-1, 0, 1):
            for ax, az, bx, bz, ok, pen, art in pts.get((cx+gx, cz+gz), []):
                dx, dz = bx-ax, bz-az; q = dx*dx+dz*dz
                if q < 1e-6: continue
                t = max(0, min(1, ((x-ax)*dx+(z-az)*dz)/q)); d = math.hypot(ax+dx*t-x, az+dz*t-z)
                if d > 12: continue
                any_ok |= ok
                if best is None or d < best[0]: best = (d, ok, art)
    return best, any_ok
bad = n = badm = 0
for i, l in enumerate(lanes):
    if not roads[l['road']]['sourceId'].startswith('map:'): continue
    p = l['points']
    for k in range(0, len(p), 6):
        x, _, z = p[k]; n += 1
        b, ok = test(x, z)
        if b and not b[1] and ok:
            bad += 1; badm += b[2] == 1
print('Stichproben auf Fahrspuren', n, 'naechster Treffer unerreichbar trotz Alternative', bad, 'davon auf Kreuzungsverbindung', badm)
