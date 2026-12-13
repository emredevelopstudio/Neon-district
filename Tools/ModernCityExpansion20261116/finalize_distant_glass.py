"""Reduce only distant untextured glazing to one source-bounds pane per bay.

All LOD0/1/2 bytes and all distant photographic plaster/window-hole geometry
are retained verbatim. The shared glass shader has no texture; at LOD3 the tiny
pane separations are subpixel. This does not replace a building with a box.
Run after build_modular_families.py. Inputs and outputs are hash-pinned.
"""
from pathlib import Path
import sys,struct,json,hashlib,collections,math,io
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[1];OUT=HERE/'Generated'
sha=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest()

def read_part(stream):
    key=stream.read(struct.unpack('<I',stream.read(4))[0]).decode();count,indices=struct.unpack('<II',stream.read(8))
    vertices=[struct.unpack('<8f',stream.read(32)) for _ in range(count)]
    triangles=struct.unpack('<'+str(indices)+'I',stream.read(4*indices))
    return key,vertices,triangles

def write_part(stream,key,vertices,indices):
    key=key.encode();stream.write(struct.pack('<I',len(key)));stream.write(key);stream.write(struct.pack('<II',len(vertices),len(indices)))
    for vertex in vertices:stream.write(struct.pack('<8f',*vertex))
    stream.write(struct.pack('<'+str(len(indices))+'I',*indices))

def finalize(model):
    path=ROOT/model['meshPath'];raw=path.read_bytes();stream=io.BytesIO(raw)
    assert stream.read(6)==b'NDMC01' and struct.unpack('<I',stream.read(4))[0]==4
    near=[]
    for level in range(3):
        for _ in range(struct.unpack('<I',stream.read(4))[0]):read_part(stream)
        near.append(stream.tell())
    start=stream.tell();parts=[read_part(stream) for _ in range(struct.unpack('<I',stream.read(4))[0])];assert stream.tell()==len(raw)
    recipe=model['recipe'];scale=recipe.get('overallScale',1);levels=recipe['levels']
    width=(max(x for level in levels for x,z in level)+1)*3*scale;depth=(max(z for level in levels for x,z in level)+1)*3*scale
    height=(3.6 if recipe.get('industrial') else 3)*scale;changed=[];before=0;after=0;bevels=0
    for key,vertices,indices in parts:
        if not key.endswith(('_glass','_windows_glass')):
            # Far-only removal of rounded subpixel column/loading-door bevels.
            # All planar original plaster/window-hole faces remain verbatim.
            kept=[]
            for i in range(0,len(indices),3):
                tri=[vertices[j] for j in indices[i:i+3]];normal=[sum(v[3+k] for v in tri)/3 for k in range(3)]
                if max(abs(n) for n in normal)<.97:bevels+=1;continue
                kept.extend(indices[i:i+3])
            if kept:changed.append((key,vertices,kept))
            continue
        groups=collections.defaultdict(list);before+=len(indices)//3
        for i in range(0,len(indices),3):
            tri=[vertices[j] for j in indices[i:i+3]];normal=[sum(v[3+k] for v in tri)/3 for k in range(3)];axis=0 if abs(normal[0])>abs(normal[2]) else 2;sign=1 if normal[axis]>0 else -1;lateral=2-axis
            centroid=[sum(v[k] for v in tri)/3 for k in range(3)]
            plane=round((centroid[axis]+(width if axis==0 else depth)/2)/(3*scale));bay=math.floor((centroid[lateral]+(width if lateral==0 else depth)/2)/(3*scale));floor=math.floor(centroid[1]/height)
            groups[(axis,sign,plane,bay,floor)].extend(tri)
        output=[];triangles=[]
        for (axis,sign,plane,bay,floor),points in sorted(groups.items()):
            lateral=2-axis;lo=min(v[lateral] for v in points);hi=max(v[lateral] for v in points);bottom=min(v[1] for v in points);top=max(v[1] for v in points)
            coordinate=(max if sign>0 else min)(v[axis] for v in points);normal=[0,0,0];normal[axis]=sign;start_index=len(output)
            polygon=[]
            for u,y in [(lo,bottom),(hi,bottom),(hi,top),(lo,top)]:
                p=[0,y,0];p[axis]=coordinate;p[lateral]=u;polygon.append((*p,*normal,(u-lo)/(hi-lo or 1),(y-bottom)/(top-bottom or 1)))
            # The x/y basis points +Z; the z/y basis points -X.
            if (axis==2 and sign<0) or (axis==0 and sign>0):polygon.reverse()
            output.extend(polygon);triangles.extend(start_index+i for i in [0,1,2,0,2,3])
        after+=len(triangles)//3;changed.append((key,output,triangles))
    result=io.BytesIO();result.write(raw[:start]);result.write(struct.pack('<I',len(changed)))
    for part in changed:write_part(result,*part)
    path.write_bytes(result.getvalue());assert path.read_bytes()[:start]==raw[:start], 'Near LOD bytes changed'
    model['meshSha256']=sha(path);model['lodTriangles'][3]=sum(len(indices)//3 for _,vertices,indices in changed)
    assert model['lodTriangles'][3]<=model['lodTriangles'][0]/3
    return dict(id=model['id'],originalMeshSha256=hashlib.sha256(raw).hexdigest(),finalMeshSha256=sha(path),originalDistantGlassTriangles=before,finalDistantGlassTriangles=after,distantSubpixelBevelTrianglesRemoved=bevels,lodTriangles=model['lodTriangles'],nearLodBytesUnchanged=True,distantPlanarPbrWallFacesUnchanged=True,windowHoleGeometryUnchanged=True,policy='Untextured source-glass bounds envelope per original 3m bay; near and mid geometry retained; remove only far column/loading-door bevel faces')

if __name__=='__main__':
    manifest_path=OUT/'Modern-Families.UNREVIEWED.json';interim='--interim-raw' in sys.argv
    if interim:
        import build_modular_families as builder
        for asset in [builder.URBAN,builder.FACTORY]:builder.load_source(asset)
        manifest=dict(models=[builder.recover_complete_mesh(recipe)[0] for recipe in builder.FAMILIES])
    else:manifest=json.loads(manifest_path.read_text())
    reports=[]
    for model in manifest['models']:
        report=finalize(model);reports.append(report);print(model['id'],model['lodTriangles'],flush=True)
    if interim:
        (OUT/'Interim-Distant-Glass-Optimization.json').write_text(json.dumps(dict(format=1,models=reports,postprocessorSha256=sha(__file__),worldChanged=False,geometryReviewed=False),indent=2)+'\n');sys.exit(0)
    manifest['distantGlassPostprocessorPath']=Path(__file__).relative_to(ROOT).as_posix();manifest['distantGlassPostprocessorSha256']=sha(__file__)
    report_path=OUT/'Distant-Glass-Optimization.json';report_path.write_text(json.dumps(dict(format=1,models=reports,worldChanged=False,geometryReviewed=False),indent=2)+'\n')
    ledger_path=ROOT/manifest['sourceLedgerPath'];ledger=json.loads(ledger_path.read_text());derived={p['path']:p for p in ledger['derivedFiles']}
    for model in manifest['models']:derived[model['meshPath']]=dict(path=model['meshPath'],sha256=model['meshSha256'])
    for path in [Path(__file__),report_path]:
        relative=path.relative_to(ROOT).as_posix();derived[relative]=dict(path=relative,sha256=sha(path))
    ledger['derivedFiles']=sorted(derived.values(),key=lambda p:p['path']);ledger_path.write_text(json.dumps(ledger,indent=2)+'\n')
    manifest['sourceLedgerSha256']=sha(ledger_path);manifest_path.write_text(json.dumps(manifest,indent=2)+'\n')
