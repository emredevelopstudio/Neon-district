"""kabmat.py <materialien.txt> - aktive Renderer im Kabinenbereich mit Materialwerten (nach Dreiecken)."""
import sys,re,collections
L=open(sys.argv[1],encoding='utf-8').read().splitlines(); eye=[float(x) for x in re.findall(r'-?\d+\.\d+',L[0])]
rows=[]; cur=None
for l in L[1:]:
    if l.startswith('R|'):
        m=re.match(r'R\|(.*)\|on=(\w+)\|c=\(([^)]*)\)\|s=\(([^)]*)\)\|tris=(\d+)',l)
        c=[float(x) for x in m.group(3).split(', ')]; s=[float(x) for x in m.group(4).split(', ')]
        ok=m.group(2)=='True' and abs(c[0])<.9 and abs(c[1]-eye[1])<.85 and abs(c[2]-eye[2])<1.4
        cur=[m.group(1).split('/')[-1],c,s,int(m.group(5)),[]] if ok else None
        if cur: rows.append(cur)
    elif cur is not None and l.strip().startswith('M'):
        q=l.strip().split('|'); cur[4].append(q[1]+' '+' '.join(x for x in q[3:] if not x.startswith('_') and not x.startswith('normalTexture_scale') and not x.startswith('occlusionTexture_s')))
agg=collections.OrderedDict()
for r in sorted(rows,key=lambda r:-r[3]):
    for m in r[4]:
        e=agg.setdefault(m,[0,0,r[0],r[2]]); e[0]+=1; e[1]+=r[3]
for k,v in sorted(agg.items(),key=lambda kv:-kv[1][1])[:int(sys.argv[2]) if len(sys.argv)>2 else 25]:
    print(f'{v[1]:7d} {v[0]:3d}x  {k[:200]}  [{v[2][:40]} {v[3]}]')
