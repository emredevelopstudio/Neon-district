"""mats.py <materialien.txt> - aktive Kabinen-Renderer und ihre Materialien zusammenfassen."""
import sys,re,collections
L=open(sys.argv[1],encoding='utf-8').read().splitlines()
eye=[float(x) for x in re.findall(r'-?\d+\.\d+',L[0])]
cur=None; mats=collections.OrderedDict()
for l in L[1:]:
    if l.startswith('R|'):
        p=l.split('|'); c=[float(x) for x in re.findall(r'-?\d+\.\d+',p[3])]; s=[float(x) for x in re.findall(r'-?\d+\.\d+',p[4])]
        on='on=True' in l
        inside = on and abs(c[0])<.85 and abs(c[1]-eye[1])<.75 and abs(c[2]-eye[2])<1.4
        cur=(p[1],inside,int(p[5].split('=')[1]))
    elif cur and cur[1]:
        q=l.strip().split('|'); key=q[1]+' | '+q[2].replace('Shader Graphs/','SG/').replace('Universal Render Pipeline/','URP/')
        extra=' '.join(x for x in q[3:] if not x.startswith('_'))
        tex=' '.join(x.split('=')[0]+'@'+x.split('@')[-1] for x in q[3:] if x.startswith('_'))
        e=mats.setdefault(key,[0,0,extra,tex,cur[0].split('/')[-1]]); e[0]+=1; e[1]+=cur[2]
for k,v in mats.items(): print(f'{v[0]:3d} {v[1]:7d}  {k[:70]:70s} {v[2][:60]:60s} {v[3][:90]}  e.g. {v[4][:40]}')
