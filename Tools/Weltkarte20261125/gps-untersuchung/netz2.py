import sys
sys.argv = sys.argv
exec(open(sys.argv[3], encoding='utf-8').read().split("if __name__")[0])
def show(i, tag=''):
    l = lanes[i]; r = roads[l['road']]; p = l['points']
    print(f"{tag} lane {i} {l['id']} w={r['width']} len={length(l):.1f} ({p[0][0]:.1f},{p[0][2]:.1f})->({p[-1][0]:.1f},{p[-1][2]:.1f}) in={inc.get(i, [])} out={out.get(i, [])} back={len(reach(i, inc))} fwd={len(reach(i, out))}")
print('--- alle Spuren mit Ende/Start im Umkreis (1680,-2000) 35 m')
import math
for i, l in enumerate(lanes):
    p = l['points']
    for q, tag in ((p[0], 'start'), (p[-1], 'end')):
        if math.hypot(q[0]-1680, q[2]+2000) < 35: show(i, tag)
print('--- Quelle 68e380ef5d62, alle Teile')
for k, r in enumerate(roads):
    if '68e380ef5d62' in r['sourceId']:
        print(k, r['id'], r['start'], '->', r['end'], [tuple(round(v,1) for v in r['points'][0]), tuple(round(v,1) for v in r['points'][-1])])
        for i, l in enumerate(lanes):
            if l['road'] == k: show(i, '    ')
print('--- 3980/5044 rueckwaerts')
for s in (3980, 5044, 3982):
    print(s, sorted(reach(s, inc)))
    for q in sorted(reach(s, inc)): show(q, '     ')
