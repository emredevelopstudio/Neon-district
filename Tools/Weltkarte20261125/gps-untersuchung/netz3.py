import sys, math
exec(open(sys.argv[3], encoding='utf-8').read().split("if __name__")[0])
n = len(lanes)
# Groesste stark zusammenhaengende Menge: von einer Kernspur aus vor- und rueckwaerts
core = reach(4055, out) & reach(4055, inc)
print('Spuren', n, 'Kern', len(core))
F = reach(4055, out); B = reach(4055, inc)
print('nicht erreichbar', len([i for i in range(n) if i not in F]), 'ohne Rueckweg', len([i for i in range(n) if i not in B]))
print('--- vom Netz aus nicht erreichbar (ohne private Grundstuecke)')
for i in range(n):
    if i in F: continue
    l = lanes[i]; r = roads[l['road']]; p = l['points']
    print(f"{i:5d} {r['sourceId']:<48} {l['id'].split('/')[-1]:<34} kind={r['kind']} len={length(l):6.1f} ({p[0][0]:.0f},{p[0][2]:.0f})->({p[-1][0]:.0f},{p[-1][2]:.0f}) in={inc.get(i, [])} out={len(out.get(i, []))}")
# Zielprojektion wie im Spiel: Spuren (0) und Bewegungen (gerade 0, sonst 2 m Aufschlag)
def project(x, z):
    best = []
    def scan(p, tag, pen):
        for k in range(1, len(p)):
            ax, ay, az = p[k-1]; bx, by, bz = p[k]; dx, dz = bx-ax, bz-az; q = dx*dx+dz*dz
            if q < 1e-6: continue
            t = max(0, min(1, ((x-ax)*dx+(z-az)*dz)/q)); d = math.hypot(ax+dx*t-x, az+dz*t-z)
            if d <= 12: best.append((d+pen, d, tag))
    for i, l in enumerate(lanes): scan(l['points'], ('Spur', i), 0)
    for k, m in enumerate(moves): scan(m['points'], ('Bewegung', k), 0 if m['direction'] == '0' else 2)
    best.sort(key=lambda e: e[0]); seen = set(); res = []
    for s, d, tag in best:
        if tag in seen: continue
        seen.add(tag); res.append((s, d, tag))
    return res
print('--- Projektion des Ziels Gleis 7 (1682.5,-1955)')
for s, d, (art, k) in project(1682.5, -1955)[:9]:
    if art == 'Spur': print(f"{s:6.2f} {d:6.2f} Spur {k} {lanes[k]['id']} erreichbar={k in F} Gruppe={roads[lanes[k]['road']]['sourceId']}")
    else:
        m = moves[k]; a, b = int(m['from']), int(m['to']); print(f"{s:6.2f} {d:6.2f} Bewegung {a}->{b} Richtung={m['direction']} erreichbar={a in F} Gruppe=(keine)")
