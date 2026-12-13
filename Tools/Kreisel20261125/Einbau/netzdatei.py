"""Schreibt die Netzdatei fuer NeonNavigationPatch aus ExactNavigationBake.asset.
python netzdatei.py <netz.py> <neues Bake.asset> <altes Bake.asset> <Ausgabeordner>"""
import sys,struct,hashlib,re,pathlib,io
netz,neu,alt,out=sys.argv[1:5]
def head(p):
    t=open(p,encoding='utf-8').read(4000); return {k:re.search(r'^  '+k+r': (\S+)',t,re.M)[1] for k in('networkGeometrySha256','mapSha256')}
hn,ha=head(neu),head(alt); assert hn['mapSha256']==ha['mapSha256']
cache=pathlib.Path(out)/'cache.tmp'; pathlib.Path(out).mkdir(parents=True,exist_ok=True)
ns={'sys':type('S',(),{'argv':['x',neu,str(cache)]})}
exec(open(netz,encoding='utf-8').read().split("if __name__")[0].replace('import sys, re','import re'),ns); cache.unlink()
roads,lanes,moves=ns['roads'],ns['lanes'],ns['moves']
def s(v):
    b=v.encode('utf-8'); n=len(b); p=b''
    while n>=128: p+=bytes([n&127|128]); n>>=7
    return p+bytes([n])+b
f=lambda v:struct.pack('<f',float(v)); i=lambda v:struct.pack('<i',int(v)); b=lambda v:bytes([1 if str(v)=='1' else 0])
def pts(p): return i(len(p))+b''.join(struct.pack('<fff',*map(float,q)) for q in p)
o=io.BytesIO(); d=io.BytesIO()
o.write(s('NEONNAV1')+s(ha['networkGeometrySha256'])+s(hn['mapSha256'])+s(hn['networkGeometrySha256']))
o.write(i(len(roads))); d.write(i(len(roads)))
for r in roads:
    o.write(s(r['id'])+s(r['sourceId'])+s(r['start'])+s(r['end'])+i(r['kind'])+f(r['width'])+f(r['laneWidth'])+i(r['laneCount'])+b(r['oneWay'])+pts(r['points']))
    d.write(s(r['id'])+s(r['sourceId'])+s(r['start'])+s(r['end'])+i(r['kind'])+f(r['width'])+f(r['laneWidth'])+i(r['laneCount'])+b(r['oneWay'])+pts(r['points']))
o.write(i(len(lanes))); d.write(i(len(lanes)))
for l in lanes:
    o.write(s(l['id'])+s(l['start'])+s(l['end'])+i(l['road'])+i(l['index'])+b(l['forward'])+pts(l['points']))
    d.write(s(l['id'])+s(roads[int(l['road'])]['id'])+s(l['start'])+s(l['end'])+b(l['forward'])+i(l['index'])+pts(l['points']))
o.write(i(len(moves))); d.write(i(len(moves)))
for m in moves:
    o.write(i(m['from'])+i(m['to'])+i(m['direction'])+i(m['rule'])+pts(m['points']))
    a,c=lanes[int(m['from'])]['id'],lanes[int(m['to'])]['id']
    d.write(s(a+'>'+c)+s(a)+s(c)+i(m['direction'])+i(m['rule'])+pts(m['points']))
digest=hashlib.sha256(d.getvalue()).hexdigest()
print('Digest nachgerechnet',digest==hn['networkGeometrySha256'],digest[:8],'ersetzt',ha['networkGeometrySha256'][:8],len(roads),len(lanes),len(moves))
assert digest==hn['networkGeometrySha256']
t=pathlib.Path(out)/('Navigation-'+ha['networkGeometrySha256'][:8]+'.bytes'); t.write_bytes(o.getvalue()); print(t.name,len(o.getvalue()),hashlib.sha256(o.getvalue()).hexdigest()[:16])
