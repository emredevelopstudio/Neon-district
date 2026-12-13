"""Bind unchanged QA04 observer to the actual expanded-city build.

Never reuses a prior build/source identity, acceptance result, or FPS row.
The existing native and external focus/workload/graphics validators are used
without edits. This script prepares reviewable inputs; it does not run a player.
"""
from pathlib import Path
import argparse, datetime, hashlib, importlib.util, json, os, shutil, uuid, sys

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools/DeliveryCoordinator20261116'))
from input_resolution import InputResolver, verify_pins
parser=argparse.ArgumentParser(__doc__);parser.add_argument('--delivery',required=True);args=parser.parse_args()
DELIVERY=Path(args.delivery).resolve();OUT=DELIVERY/'WindowsQa';OUT.mkdir(exist_ok=False)
OBSERVER=ROOT/'WorldRecovery20261115/WindowsQa04/launch_windows_qa.py'
need=lambda value,message:None if value else (_ for _ in ()).throw(RuntimeError(message))
load=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))

def sha(path):
    h=hashlib.sha256()
    with Path(path).open('rb') as stream:
        for data in iter(lambda:stream.read(4*1024*1024),b''):h.update(data)
    return h.hexdigest()

def pin(path):
    p=Path(path).resolve();return dict(path=str(p),sha256=sha(p),bytes=p.stat().st_size)

def save(path,value):
    with Path(path).open('x',encoding='utf-8') as f:json.dump(value,f,indent=2);f.write('\n')

def canonical_file_rows(rows):
    # Identity covers the entire relative path, byte count and digest, not
    # enumeration order or basename. No file or digest may be omitted.
    need(isinstance(rows,list),'Actual complete file rows required')
    result=[];seen=set()
    for row in rows:
        need(isinstance(row,dict) and set(row)=={'path','bytes','sha256'},'Actual path/bytes/hash row required')
        name=row['path'];digest=row['sha256']
        need(isinstance(name,str) and name and '\\' not in name and ':' not in name and
             all(part not in ('','.','..') for part in name.split('/')),'Canonical complete relative file path required')
        need(name not in seen,'Duplicate file path in actual build identity');seen.add(name)
        need(type(row['bytes']) is int and row['bytes']>=0,'Actual nonnegative file byte count required')
        need(isinstance(digest,str) and len(digest)==64 and all(c in '0123456789abcdef' for c in digest),'Actual lowercase SHA256 required')
        result.append(dict(path=name,bytes=row['bytes'],sha256=digest))
    return sorted(result,key=lambda row:row['path'])

need(sha(OBSERVER)=='3e2c30e3311aa2ba1ade1cc857cc5cf8e1f62a767955e85db9c4ef7104fa46d0','Reviewed QA04 observer changed')
spec=importlib.util.spec_from_file_location('unchanged_ground_qa04',OBSERVER);qa=importlib.util.module_from_spec(spec);spec.loader.exec_module(qa)
delivery=load(DELIVERY/'Delivery.json');before=load(DELIVERY/'Source-Before.json');after=load(DELIVERY/'Source-After.json')
need(delivery['actualMainBuildSucceeded'] and delivery['observedSourceFilesUnchanged'] and not delivery['exactCompiledSourceIdentityProven'],
     'Actual stable-input MAIN build delivery required; compiled-source certainty must remain false')
need(before['files']==after['files'] and before['csharpPaths']==after['csharpPaths'] and after['csharpCount']==len(after['csharpPaths']),
     'All actual current source inventory and declared inputs must match before and after actual build')
main=Path(delivery['mainExe']).resolve().parent;tree=qa.tree_identity(main);built=load(DELIVERY/'Built-Main-Tree.json')
need(canonical_file_rows(tree['files'])==canonical_file_rows(built['files']),'Actual complete MAIN player tree changed after build')
receipt=pin(DELIVERY/'Actual-Build-Ergebnis.json');result=load(receipt['path']);exe=pin(main/'NeonDistrictOpenWorld.exe')
build_guid=uuid.UUID(result['buildGuid']).hex
need(result['result']=='Succeeded' and result['errors']==0 and result['mapWorld'] and build_guid==uuid.UUID(delivery['buildGuid']).hex,
     'Actual new C# main build receipt differs')
need(Path(result['output']).resolve()==Path(delivery['mainExe']).resolve() and exe['sha256']==result['exeSha256'],
     'Actual build receipt must bind this exact staged or main EXE')
expanded_path=ROOT/'Projektmaterial/WorldReference20261116/ExpandedModernPalette.json'
expanded=load(expanded_path)
need(expanded['published'] and expanded['measured'] and len(expanded['models'])>=17,
     'Current actually published expanded architecture source bank required')
all_build_inputs={r['path']:r for r in after['files']}
resolver=InputResolver(ROOT);verify_pins(resolver,expanded['pins'])
expanded_dependencies={r['path'] for r in expanded['pins']}
expanded_dependencies.add('Assets/Resources/NeonReferenceWorld/ModernBuildings.asset')
for row in expanded['pins']:
    need(row['path'] in all_build_inputs and all_build_inputs[row['path']]['sha256']==row['sha256'],
         'Expanded model/source dependency missing from actual build snapshot: '+row['path'])
files=[];seen_physical=set()
for row in after['files']:
    rel=row['path'];p=resolver.resolve(rel)
    # Preserve all build-input hashes in the delivery. Raw observer snapshots
    # additionally cover all C#, shaders, material/bank documents and settings;
    # source photographs/mesh payloads remain bound by their build-tree bytes.
    if not (p.suffix in ['.cs','.shader','.hlsl','.compute','.json','.mat','.unity','.asmdef','.asmref','.rsp']
            or rel.startswith(('ProjectSettings/','Packages/')) or p.name.lower().endswith('bank.asset') or rel in expanded_dependencies):continue
    need(sha(p)==row['sha256'] and p.stat().st_size==row['bytes'],'Current source differs from actual build snapshots: '+rel)
    physical_rel=p.relative_to(ROOT).as_posix()
    need(physical_rel not in seen_physical,'Duplicate actual raw source path: '+physical_rel);seen_physical.add(physical_rel)
    target=OUT/'Raw'/physical_rel;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,target)
    need(sha(target)==row['sha256'],'Raw observer snapshot copy differs')
    files.append({**row,'path':physical_rel,'snapshotPath':str(target),**({'logicalPackagePath':rel} if physical_rel!=rel else {})})
need({r['path'] for r in files if r['path'].startswith('Assets/') and r['path'].endswith('.cs')}==set(after['csharpPaths']),'Every actual current Assets C# byte must be in raw snapshots')
resolved=resolver.evidence()
for row in resolved['metadata']:
    need(row['path'] in all_build_inputs and all_build_inputs[row['path']]==row,
         'Actual package metadata missing/different in build snapshot: '+row['path'])
need({r['path'] for r in expanded['pins'] if r['path'].startswith('Packages/')} <=
     {r['logicalPath'] for r in resolved['logicalPackageBindings']},'Original expanded package pins omitted from actual raw source bindings')
original=dict(path=OBSERVER.relative_to(ROOT).as_posix(),sha256=sha(OBSERVER),treeFunctionSha256=qa.tree_function_sha(OBSERVER),
    algorithm='Unchanged QA04 tree_identity; ordinal path sorting; UTF8 path NUL decimal-bytes NUL sha256 LF rows')
source=dict(format='neon-windows-qa-source-snapshot-v1',createdUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
    scope='All actual current Assets C# including every vehicle/lighting source, shader source, material/JSON/bank documents, world scenes, project/package settings and every measured expanded-architecture source/dependency copied raw from the observed stable-input new main-scene build. Complete built binary tree is separately bound. No exact compiled-source identity, historical pass or Windows/FPS acceptance is asserted.',
    buildGuid=build_guid,buildTreeSha256=tree['sha256'],sourceInputsBeforeAfterUnchanged=True,sourceCompilationIdentityProven=False,
    noOfflineRoleOmissions=True,csharpFiles=after['csharpCount'],launcher=original,files=files,
    logicalPackageBindings=resolved,additionalPackageCSharpFiles=sum(r['path'].startswith('Library/PackageCache/') and r['path'].endswith('.cs') for r in files),
    expandedArchitecture=dict(measuredReport=pin(expanded_path),modelIds=[m['id'] for m in expanded['models']],
                              modelFamilies=len(expanded['models']),rawSourceDependencyCount=len(expanded_dependencies),runtimePlacementAccepted=False))
source_path=OUT/'SourceSnapshot.json';save(source_path,source);save(OUT/'Observer-Build-Tree.json',tree)
old=load(ROOT/'WorldRecovery20261115/BuildDelivery04/Main01/Observer-Review-Candidate.UNAPPROVED.json')
resolution=load(ROOT/'Library/PackageManager/projectResolution.json');lock=load(ROOT/'Packages/packages-lock.json')['dependencies']
packages=[]
for approved in old['packageResolution']['packages']:
    name=approved['packageInfo']['name'];version=lock[name]['version'];info=resolution['outputs'][name+'@'+version]
    packages.append(dict(packageInfo=info,packageJson=pin(Path(info['resolvedPath'])/'package.json')))
package_resolution=dict(metadata={k:pin(ROOT/p) for k,p in {'resolution':'Library/PackageManager/projectResolution.json',
    'lock':'Packages/packages-lock.json','version':'ProjectSettings/ProjectVersion.txt'}.items()},packages=packages)
qa.package_resolution_identity(ROOT,package_resolution)
by_path={r['path']:r for r in files}
protocols=[{k:by_path[p][k] for k in ['path','bytes','sha256']} for p in qa.PROTOCOL_FILES]
manifest=dict(format='neon-windows-qa-observer-review-v1',createdUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
    status='PREPARED_FOR_ROOT_REVIEW_NOT_ACCEPTANCE',originalObserver=original,newObserver=pin(OBSERVER),baseObserver=pin(ROOT/'WorldRecovery20261115/WindowsQa02/launch_windows_qa.py'),
    sourceSnapshot=pin(source_path),buildGuid=build_guid,buildTreeSha256=tree['sha256'],receipt=receipt,exe=exe,nativeProtocols=protocols,
    observationPolicy='record-host-costs-retain-all-native-frame-intervals-v1',packageResolution=package_resolution)
manifest_path=OUT/'Observer-Manifest.json';save(manifest_path,manifest)
common=['--exe',exe['path'],'--exe-sha256',exe['sha256'],'--build-root',str(main),'--build-tree-sha256',tree['sha256'],
    '--build-guid',build_guid,'--receipt',receipt['path'],'--receipt-sha256',receipt['sha256'],'--source-root',str(ROOT),
    '--source-snapshot',str(source_path),'--source-snapshot-sha256',sha(source_path),'--observer-manifest',str(manifest_path),
    '--observer-manifest-sha256',sha(manifest_path)]
runtime_output=Path(os.environ['TEMP'])/'NeonDistrictWindowsQA/WorldExpansion'/DELIVERY.name
need(not runtime_output.resolve().is_relative_to(ROOT),'Runtime QA evidence must be outside the project/build tree')
commands={mode:[str(OBSERVER),'run','--mode',mode,*common,'--output-root',str(runtime_output/mode),'--execute-player'] for mode in ['green','full14','all8']}
save(OUT/'Commands.json',dict(buildGuid=build_guid,commands=commands,requiresRootManifestReview=True,windowsTested=False,fpsMeasured=False))
print(json.dumps(dict(output=str(OUT),buildGuid=build_guid,sourceFiles=len(files),csharpFiles=after['csharpCount'],observerUnchanged=True,playerLaunched=False)))
