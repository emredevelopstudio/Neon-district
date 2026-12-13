"""Independent binary/provenance checks. This is not Unity/world acceptance."""
from pathlib import Path
import sys,json,hashlib,struct,math
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[1];OUT=HERE/'Generated'
sys.path.insert(0,str(HERE/'_deps312'))
import numpy as np
sha=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest()

if __name__=='__main__':
    manifest_path=Path(sys.argv[1]) if len(sys.argv)>1 else OUT/'Modern-Families.UNREVIEWED.json';manifest=json.loads(manifest_path.read_text());ledger=json.loads((ROOT/manifest['sourceLedgerPath']).read_text())
    assert manifest['sourceLedgerSha256']==sha(ROOT/manifest['sourceLedgerPath'])
    for source in ledger['sourceFiles']:
        assert source['license']=='CC0-1.0' and source['licenseUrl']=='https://polyhaven.com/license' and source['sourceUrl'].startswith('https://polyhaven.com/a/')
        assert sha(ROOT/source['path'])==source['sha256'],source['path']
    for derivative in ledger['derivedFiles']:assert sha(ROOT/derivative['path'])==derivative['sha256'],derivative['path']
    rows=[];compact=[];declared={m['key'] for m in manifest['materials']};assert len(declared)==len(manifest['materials'])
    for model in manifest['models']:
        path=ROOT/model['meshPath'];assert sha(path)==model['meshSha256'];assert any(p['sha256']==model['originalSha256'] and p['sourceUrl']==model['sourceUrl'] and p['path'].endswith('.fbx') for p in ledger['sourceFiles'])
        lo=np.asarray([math.inf]*3);hi=-lo;counts=[];lod_hashes=[];materials=set();winding=[]
        with path.open('rb') as stream:
            assert stream.read(6)==b'NDMC01' and struct.unpack('<I',stream.read(4))[0]==4
            for lod in range(4):
                start=stream.tell();triangles=0;opposing=0
                for _ in range(struct.unpack('<I',stream.read(4))[0]):
                    key=stream.read(struct.unpack('<I',stream.read(4))[0]).decode();assert key in declared, 'Actual raw material not declared: '+key;materials.add(key);vertices,index_count=struct.unpack('<II',stream.read(8));assert vertices>0 and index_count>0 and index_count%3==0
                    data=np.frombuffer(stream.read(vertices*32),dtype='<f4').reshape(-1,8);indices=np.frombuffer(stream.read(index_count*4),dtype='<u4');assert np.isfinite(data).all() and int(indices.max())<vertices
                    assert np.max(np.abs(np.linalg.norm(data[:,3:6],axis=1)-1))<.001
                    lo=np.minimum(lo,data[:,:3].min(axis=0));hi=np.maximum(hi,data[:,:3].max(axis=0));triangles+=index_count//3
                    p=data[indices.reshape(-1,3),:3];n=data[indices.reshape(-1,3),3:6].mean(axis=1);cross=np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0]);opposing+=int(np.sum(np.einsum('ij,ij->i',cross,n)<-.000001))
                end=stream.tell();stream.seek(start);lod_hashes.append(hashlib.sha256(stream.read(end-start)).hexdigest());counts.append(triangles);winding.append(opposing)
            assert stream.read()==b''
        assert counts==model['lodTriangles'] and all(a>=b>0 for a,b in zip(counts,counts[1:])) and len(set(lod_hashes))==4
        assert counts[3]<=counts[0]/3 and counts[3]<=2500,model['id']
        assert abs(lo[1])<.0001 and max(abs((lo+hi)[0]),abs((lo+hi)[2]))<.0001
        size=hi-lo
        if size[0]<=9.01 and size[2]<=12.01:compact.append(model['id'])
        rows.append(dict(id=model['id'],lodTriangles=counts,rawLodHashes=lod_hashes,size=size.tolist(),materials=len(materials),grounded=True,centered=True,opposingSourceTriangleWinding=winding))
    assert len(rows)==10 and len(compact)>=2
    report=dict(format=1,passed=True,allActualRawMaterialKeysDeclared=True,declaredMaterials=sorted(declared),scope='Offline exact binary geometry/provenance only; Unity prefab/material/visual/world/Windows/FPS checks remain required',sourceFiles=len(ledger['sourceFiles']),derivedFiles=len(ledger['derivedFiles']),compactForms=compact,models=rows,worldPlaced=False,visualReviewPassed=False,WindowsTested=False,FPSMeasured=False)
    (manifest_path.parent/'Independent-Raw-Validation.json').write_text(json.dumps(report,indent=2)+'\n')
    print(json.dumps(dict(passed=True,models=len(rows),compactForms=compact,farTriangles={m['id']:m['lodTriangles'][3] for m in rows},opposingSourceTriangleWinding={m['id']:m['opposingSourceTriangleWinding'] for m in rows})))
