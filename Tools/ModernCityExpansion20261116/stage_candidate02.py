"""Stage modern Candidate02 source/material dependencies after native freeze ends."""
from pathlib import Path
import sys,json,hashlib,shutil,datetime
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[1];OUT=HERE/'Candidate02';ART=ROOT/'Assets/Art/NeonModernCity20261116/Candidate02';sha=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest()
sys.path.insert(0,str(HERE/'_deps312'))
import numpy as np
from PIL import Image
import build_candidate02 as builder
import build_modular_families as base

def prepare(stage=False):
    document=json.loads((OUT/'Geometry-Only.UNREVIEWED.json').read_text());texture_draft=OUT/'Textures';texture_draft.mkdir(exist_ok=True);pins=[];sources={};derived={};materials=[]
    def relative(path):return Path(path).resolve().relative_to(ROOT).as_posix()
    def original(path,url):
        path=Path(path);p=relative(path);sources[p]=dict(path=p,sha256=sha(path),sourceUrl=url,license='CC0-1.0',licenseUrl='https://polyhaven.com/license')
    def derivative(path):
        p=relative(path);derived[p]=dict(path=p,sha256=sha(path))
    def texture(path,url,mask=False):
        path=Path(path);original(path,url);draft=texture_draft/(path.stem+'_UnityMask.png' if mask else path.name)
        if mask:
            pixels=np.asarray(Image.open(path).convert('RGBA'));result=np.empty_like(pixels);result[:,:,0]=pixels[:,:,2];result[:,:,1]=pixels[:,:,0];result[:,:,2]=0;result[:,:,3]=255-pixels[:,:,1];Image.fromarray(result,'RGBA').save(draft)
        else:shutil.copy2(path,draft)
        target=ART/'Textures'/draft.name
        if stage:
            if target.exists():assert sha(target)==sha(draft),'Existing Candidate02 staging texture differs; explicit new stage required'
            else:target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(draft,target)
            derivative(target)
        pins.append(dict(original=relative(path),originalSha256=sha(path),staged=relative(target),stagedSha256=sha(draft)))
        derivative(draft);return relative(target)
    downloaded=json.loads((HERE/'Candidate02Sources/Downloaded-PBR.json').read_text())
    for ident,key,normal_scale,smoothness in [('white_stucco_02',builder.WHITE,.16,.8),('painted_concrete_02',builder.DARK,.2,.65),('bitumen',builder.ROOF,.12,.8)]:
        model=next(m for m in downloaded['models'] if m['id']==ident);maps={p['role']:p for p in model['maps']}
        for item in maps.values():assert sha(ROOT/item['path'])==item['sha256'] and hashlib.md5((ROOT/item['path']).read_bytes()).hexdigest()==item['officialMd5']
        materials.append(dict(key=key,albedo=texture(ROOT/maps['Diffuse']['path'],model['sourceUrl']),normal=texture(ROOT/maps['nor_gl']['path'],model['sourceUrl']),mask=texture(ROOT/maps['arm']['path'],model['sourceUrl'],True),glass=False,color=[1,1,1,1],metallic=0,smoothness=smoothness,normalScale=normal_scale,transparent=False))
    old_library=json.loads((ROOT/'Tools/CityCompletion20261113/FacadeSources/Source-Library.json').read_text())
    for ident,key,has_albedo in [('metal_plate',builder.METAL,False),('corrugated_iron_02',builder.STEEL,True)]:
        model=next(m for m in old_library['models'] if m['id']==ident);maps={p['role']:p for p in model['maps']}
        materials.append(dict(key=key,albedo=texture(ROOT/maps['Diffuse']['path'],model['source']) if has_albedo else '',normal=texture(ROOT/maps['nor_gl']['path'],model['source']),mask=texture(ROOT/maps['arm']['path'],model['source'],True),glass=False,color=[.7,.76,.81,1] if has_albedo else [.67,.72,.78,1],metallic=.82,smoothness=.65,normalScale=.12,transparent=False))
    # The genuine factory loading-door mesh has a small separate window atlas.
    # Bind its own photographs and alpha, rather than silently substituting an
    # unrelated modern material or leaving this original UV atlas unresolved.
    factory=ROOT/'Assets/NeonNatureSources'/base.FACTORY;url='https://polyhaven.com/a/'+base.FACTORY
    provenance=json.loads((factory/'SOURCE.json').read_text());catalog={p['file']:p for p in provenance['textures']}
    originals={role:factory/(base.FACTORY+'_windows_'+role+'_2k.png') for role in ['diff','alpha','nor_gl','rough','ao']}
    for path in originals.values():
        assert hashlib.md5(path.read_bytes()).hexdigest()==catalog[path.name]['md5'],'Original factory window photograph differs from official download'
        original(path,url)
    def composite(name,image,roles,conversion):
        draft=texture_draft/name;image.save(draft);target=ART/'Textures'/name
        if stage:
            if target.exists():assert sha(target)==sha(draft),'Existing factory-window composite changed'
            else:target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(draft,target)
            derivative(target)
        derivative(draft)
        for role in roles:pins.append(dict(original=relative(originals[role]),originalSha256=sha(originals[role]),staged=relative(target),stagedSha256=sha(draft),conversion=conversion))
        return relative(target)
    diffuse=Image.open(originals['diff']).convert('RGBA');alpha=Image.open(originals['alpha']).convert('L');assert diffuse.size==alpha.size;diffuse.putalpha(alpha)
    albedo=composite(base.FACTORY+'_windows_UnityRGBA.png',diffuse,['diff','alpha'],'Original diffuse RGB plus original alpha photograph, unchanged UV atlas')
    ao=np.asarray(Image.open(originals['ao']).convert('L'));rough=np.asarray(Image.open(originals['rough']).convert('L'));assert ao.shape==rough.shape
    mask=np.zeros((*ao.shape,4),dtype=np.uint8);mask[:,:,1]=ao;mask[:,:,3]=255-rough
    mask_path=composite(base.FACTORY+'_windows_UnityMask.png',Image.fromarray(mask,'RGBA'),['ao','rough'],'URP mask: metallic0 (no original metal map), G original AO, A 1-original roughness')
    materials.append(dict(key=base.FACTORY+'_windows',albedo=albedo,normal=texture(originals['nor_gl'],url),mask=mask_path,glass=False,color=[1,1,1,1],metallic=0,smoothness=.8,normalScale=.3,transparent=False,alphaClip=True,cutoff=.32))
    for key,color,metallic,smoothness,transparent in [(builder.BLUE,[.19,.40,.55,1],.4,.94,False),(builder.SILVER,[.36,.51,.61,1],.55,.96,False),(builder.CLEAR,[.38,.63,.73,.23],.18,.95,True),(builder.SOLAR,[.025,.095,.2,1],.4,.91,False)]:
        materials.append(dict(key=key,albedo='',normal='',mask='',glass=True,color=color,metallic=metallic,smoothness=smoothness,normalScale=0,transparent=transparent))
    declared={m['key'] for m in materials};assert len(declared)==len(materials)
    assert set(document['usedMaterials'])<=declared, 'Actual raw material keys missing: '+str(set(document['usedMaterials'])-declared)
    source_models=[]
    for ident in [base.URBAN,base.FACTORY]:
        path=ROOT/'Assets/NeonNatureSources'/ident/(ident+'_1k.fbx');url='https://polyhaven.com/a/'+ident;original(path,url);source_models.append(dict(path=relative(path),sha256=sha(path),sourceUrl=url,license='CC0-1.0'))
    for model in document['models']:assert any(k.startswith((base.FACTORY if model['recipe'].get('industrial') else base.URBAN)+'/') and n>0 for k,n in model['sourceModuleUsageLOD0'].items());derivative(ROOT/model['meshPath'])
    recipes=OUT/'Candidate02-Recipes.json';recipes.write_text(json.dumps(dict(format=2,models=[dict(id=m['id'],recipe=m['recipe'],sourceModuleUsageLOD0=m['sourceModuleUsageLOD0'],customGeometry=m['customGeometry']) for m in document['models']],materials=materials),indent=2)+'\n');derivative(recipes)
    for path in [Path(__file__),HERE/'build_candidate02.py',HERE/'build_modular_families.py',HERE/'inspect_fbx.py',HERE/'fetch_candidate02_pbr.py',HERE/'requirements-tools.txt',HERE/'Candidate02Sources/Downloaded-PBR.json']:
        derivative(path)
    if stage:derivative(ROOT/'Assets/Editor/ModernCityExpansion20261116/NeonModernCityAssetPrepare.cs')
    for p in (HERE/'Candidate02Sources').glob('*.api.json'):derivative(p)
    ledger_path=OUT/'Asset-Source-Ledger.UNAPPROVED.json';ledger_path.write_text(json.dumps(dict(format=1,sourceFiles=sorted(sources.values(),key=lambda p:p['path']),derivedFiles=sorted(derived.values(),key=lambda p:p['path']),sourceFilesChanged=False,currentWorldChanged=False,productionApproval=False),indent=2)+'\n')
    manifest=dict(format=1,utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),sourceKind='Modern Candidate02: engineered parametric architectural massing/glass/balconies/roofs using genuine original FBX aperture/door geometry only where sourceModuleUsageLOD0 explicitly records it, with legally downloaded photographic PBR; not ten downloaded complete buildings',license='CC0-1.0',licenseURL='https://polyhaven.com/license',generatorPath=relative(HERE/'build_candidate02.py'),generatorSha256=sha(HERE/'build_candidate02.py'),models=document['models'],materials=materials,texturePins=pins,sourceModels=source_models,sourceLedgerPath=relative(ledger_path),sourceLedgerSha256=sha(ledger_path),sourceFilesChanged=False,currentWorldChanged=False,geometryReviewed=False,productionApproval=False,designRevision='ModernCandidate02',assetTexturesStaged=stage)
    path=OUT/'Modern-Families.UNREVIEWED.json';path.write_text(json.dumps(manifest,indent=2)+'\n');print(json.dumps(dict(models=len(document['models']),materials=len(materials),sourceFiles=len(sources),staged=stage,manifest=relative(path))))
if __name__=='__main__':prepare('--stage' in sys.argv)
