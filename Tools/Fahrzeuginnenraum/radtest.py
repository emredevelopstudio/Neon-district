import re,sys,glob,os,statistics as st
def wheels(f,id):
    g={}
    for l in open(f,encoding='utf-8',errors='replace'):
        if not l.startswith('R|Selected car - '+id+'/') or 'on=True' not in l: continue
        m=re.search(r'/([^/|]*(?:steering pivot|wheel steer|[Ww]heel pivot)[^/|]*\d)/',l.split('|')[1]+'/')
        if not m: continue
        c=re.search(r'c=\((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\)',l); s=re.search(r's=\((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\)',l)
        if not c or not s: continue
        if float(s[2])<.5: continue                       # rims/tyres only
        g.setdefault(m[1],[]).append(float(c[2]))
    return {k:round(st.median(v),2) for k,v in sorted(g.items())}
def body(f,id):
    v=[float(re.search(r'c=\(-?[\d.]+, (-?[\d.]+),',l)[1]) for l in open(f,encoding='utf-8',errors='replace') if l.startswith('R|Selected car - '+id+'/') and 'steer' not in l and 'heel' not in l and 'tris=' in l and re.search(r'c=\(-?[\d.]+, (-?[\d.]+),',l)]
    return round(st.median(v),3) if v else None
a=sys.argv[1]
for f in sorted(glob.glob(a+'/*-materialien.txt')):
    id=os.path.basename(f)[:-len('-materialien.txt')]; b='qa-flotte/'+id+'-materialien.txt'
    w,o=wheels(f,id),(wheels(b,id) if os.path.exists(b) else {})
    d=[round(w[k]-o[k],2) for k in w if k in o]
    print(id.ljust(26),'Raeder',list(w.values()),'diff zu Flotte',d,'Karosserie',body(f,id),body(b,id) if os.path.exists(b) else None)
