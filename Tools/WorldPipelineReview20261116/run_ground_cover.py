"""Run the unchanged native grass/road/roof mask proof on the new world.

The old same-map grass proof is not evidence for a changed building/frontage
layout. This explicit post-world run binds actual current inputs and preserves
the previous report. It never launches a player or measures FPS.
"""
from pathlib import Path
from collections import Counter
import argparse, datetime, hashlib, json, re, shutil, subprocess, sys, time

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools/DeliveryCoordinator20261116'))
from input_resolution import InputResolver, verify_pins
parser=argparse.ArgumentParser(__doc__)
parser.add_argument('--world-run',required=True)
parser.add_argument('--run',required=True)
parser.add_argument('--wait-for-idle',action='store_true')
args=parser.parse_args();assert args.run.replace('-','').replace('_','').isalnum()
OUT=ROOT/'Tools/WorldPipelineReview20261116/GroundNative'/args.run
OUT.mkdir(parents=True,exist_ok=False)
WORLD=Path(args.world_run).resolve()
REPORT=ROOT/'Projektmaterial/Strassenausbau/CityCompletion20261113/Green/Actual-Native-Ground-Cover-Proof.json'
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
load=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))

def need(value,message):
    if not value:raise RuntimeError(message)

def sha(path):
    with Path(path).open('rb') as stream:
        h=hashlib.sha256()
        for block in iter(lambda:stream.read(4*1024*1024),b''):h.update(block)
    return h.hexdigest()

def save(name,data):
    (OUT/name).write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')

def processes():
    query=r'''$p=@();Get-CimInstance Win32_Process -Filter "Name='Unity.exe' OR Name='NeonDistrictOpenWorld.exe'" | ForEach-Object {$parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($_.ParentProcessId)";$p+=[pscustomobject]@{pid=$_.ProcessId;name=$_.Name;image=$_.ExecutablePath;parent=$parent.Name;qa=($_.CommandLine -match '-neon-')}};ConvertTo-Json -InputObject @($p) -Compress'''
    return json.loads(subprocess.check_output(['powershell','-NoProfile','-NonInteractive','-Command',query],text=True))

def guid_from_meta(path):
    # Unity GUIDs normally occupy the first two lines; model-importer fileID
    # tables can be large. Unusual legacy layouts get an exact full fallback.
    with path.open('rb') as stream:
        prefix=stream.read(4096)
        match=re.search(rb'^guid:\s*([0-9a-f]{32})\s*$',prefix,re.M)
        if match:return match.group(1).decode()
        remainder=stream.read()
    match=re.search(rb'^guid:\s*([0-9a-f]{32})\s*$',prefix+remainder,re.M)
    return match.group(1).decode() if match else None

def snapshot():
    resolver=InputResolver(ROOT);logical_files={}
    files=set((ROOT/'Assets').rglob('*.cs'))
    files.update(p for p in (ROOT/'Assets/Resources').rglob('*') if p.is_file())
    files.update(ROOT/'Packages'/name for name in ['manifest.json','packages-lock.json'])
    expanded=ROOT/'Projektmaterial/WorldReference20261116/ExpandedModernPalette.json'
    files.add(expanded)
    pins=load(expanded)['pins'];verify_pins(resolver,pins)
    for row in pins:
        path=resolver.resolve(row['path'])
        if row['path'].startswith('Packages/'):logical_files[row['path']]=path
        else:files.add(path)
    logical_files.update(resolver.supplemental())
    # Follow real serialized GUID references into the currently used original
    # grass/nature/architecture mesh, texture, prefab and material assets.
    guid_map={}
    for meta in (ROOT/'Assets').rglob('*.meta'):
        guid=guid_from_meta(meta)
        if guid:
            asset=Path(str(meta)[:-5])
            need(guid not in guid_map or guid_map[guid]==asset,'Duplicate actual asset GUID')
            guid_map[guid]=asset
    pending=list(files);visited=set();unresolved=set()
    while pending:
        path=pending.pop()
        if path in visited:continue
        visited.add(path)
        meta=Path(str(path)+'.meta')
        if meta.is_file() and meta not in files:files.add(meta);pending.append(meta)
        if path.suffix.lower() not in {'.asset','.prefab','.mat','.unity','.meta','.shadergraph','.shadersubgraph'}:continue
        for match in re.finditer(rb'guid:\s*([0-9a-f]{32})',path.read_bytes()):
            guid=match.group(1).decode();asset=guid_map.get(guid)
            if asset is None:unresolved.add(guid);continue
            if asset.is_file() and asset not in files:files.add(asset);pending.append(asset)
    actual_files={p.relative_to(ROOT).as_posix():p for p in files};actual_files.update(logical_files)
    rows=[dict(path=name,bytes=p.stat().st_size,sha256=sha(p)) for name,p in actual_files.items()]
    rows.sort(key=lambda r:r['path'])
    return dict(utc=stamp(),scope='All current Assets C# and Resources, measured expanded-palette pins, package lock/manifests and transitive actual Assets GUID dependencies/metas. Built-in/package GUIDs remain listed separately; no exact compiled-source identity claimed.',
        files=rows,packageResolution=resolver.evidence(),unresolvedBuiltinOrPackageGuids=sorted(unresolved),csharpCount=sum(p['path'].startswith('Assets/') and p['path'].endswith('.cs') for p in rows),
        sha256=hashlib.sha256(''.join(r['path']+'|'+str(r['bytes'])+'|'+r['sha256']+'\n' for r in rows).encode()).hexdigest())

try:
    need(WORLD.is_relative_to(ROOT/'Tools/WorldExpansionDelivery20261116/Runs'),'Explicit owned world run required')
    world=load(WORLD/'Roads-Navigation.json');urban=load(WORLD/'Fresh-Urban.json');details=load(WORLD/'Fresh-City-Details.json')
    need(urban['completed'] and urban['passed'] and urban['freshUrbanPlanner'] and details['completed'] and details['passed'],'Actual fresh urban/details stages must complete first')
    need(world['completed'] and world['candidateExported'] and world['freshNetwork'] and
         all(s['passed'] or s['name']=='CurrentDirectedNavigation' for s in world['stages']),'Actual physical world/current candidate export required')
    usage=load(WORLD/'Actual-New-Model-World-Usage.json')
    need(usage['allNewModelsActuallyPlaced'],'Expanded families have not actually been placed')
    doc=load(ROOT/'Assets/Resources/NeonMap/UrbanLayout.json');payload=json.loads(doc['payloadJson'])
    need(sha(ROOT/'Assets/Resources/NeonMap/MasterPlan.txt')==urban['mapSha256']==payload['mapSha256'],'Current authored map differs')
    need(hashlib.sha256(doc['payloadJson'].encode()).hexdigest()==doc['payloadSha256'] and doc['sourceAndParcelReviewed'] and doc['actualMeshColliderReviewed'],'Actual published reviewed urban payload required')
    actual=Counter(b['sourceAssetId'] for b in payload['buildings'] if b['placed'])
    need(sum(actual.values())==urban['placedBuildings']==doc['reviewedBodyColliders']==usage['placedBuildings'] and
         dict(actual)==usage['actualPlacedCounts'],'Actual current expanded placement differs from native usage')
    while True:
        found=processes()
        blocked=any(p['name']=='Unity.exe' or p['parent'].lower()!='explorer.exe' or p['qa'] or Path(p['image']).resolve()!=ROOT/'Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe' for p in found)
        if not blocked:break
        need(args.wait_for_idle,'Foreign editor/automated player active; no process stopped')
        time.sleep(2)
    before=snapshot();save('Source-Before.json',before)
    binding=dict(utc=stamp(),actualWorldRun=str(WORLD),mapSha256=payload['mapSha256'],buildingSha256=payload['buildingSha256'],
        parcelGeometrySha256=payload['geometrySha256'],urbanPayloadSha256=doc['payloadSha256'],placedBuildings=sum(actual.values()),
        modelFamilies=len(actual),actualModelCounts=dict(actual),worldReportSha256=sha(WORLD/'Roads-Navigation.json'),
        freshUrbanSha256=sha(WORLD/'Fresh-Urban.json'),freshDetailsSha256=sha(WORLD/'Fresh-City-Details.json'))
    save('Actual-New-World-Binding.json',binding)
    if REPORT.exists():shutil.copy2(REPORT,OUT/'Previous-Ground-Cover-Proof.json')
    command=['C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Unity.exe','-batchmode','-quit','-projectPath',str(ROOT),
        '-logFile',str(OUT/'Unity.log'),'-job-worker-count','2','-force-d3d11','-executeMethod','NeonMapGroundCoverValidation.Run']
    start=time.time();process=subprocess.Popen(command,cwd=ROOT,creationflags=subprocess.CREATE_NO_WINDOW)
    receipt=dict(startedUtc=stamp(),pid=process.pid,command=command,existingManualPlayersUntouched=found,projectKind='existing MAIN',evidenceReconstructed=False)
    save('Process.json',receipt);print(json.dumps(dict(stage='ActualNewWorldGroundCover',pid=process.pid)),flush=True)
    code=process.wait();receipt.update(exitCode=code,finishedUtc=stamp());save('Process.json',receipt)
    after=snapshot();save('Source-After.json',after)
    need(before['files']==after['files'] and before['unresolvedBuiltinOrPackageGuids']==after['unresolvedBuiltinOrPackageGuids'],'Actual current source/dependency bytes changed during native grass proof')
    need(REPORT.exists() and REPORT.stat().st_mtime>=start-1,'No fresh actual ground-cover proof written')
    actual_report=load(REPORT);save('Actual-Ground-Cover-Proof.json',actual_report)
    need(code==0 and actual_report['passed'] and actual_report['actualNativePhysics'] and actual_report['mapSha256']==payload['mapSha256'] and
         actual_report['actualRootPoses']>0 and actual_report['rootMaskFailures']==0,'Actual new-world ground-cover physics failed')
    save('Result.json',dict(utc=stamp(),passed=True,actualNativeExit=code,actualGroundProofSha256=sha(REPORT),
        newWorldBindingSha256=sha(OUT/'Actual-New-World-Binding.json'),observedSourceDependenciesUnchanged=True,
        scope='Actual current new-layout source-bound native grass/asphalt/paving/roof/water mask and populated-root proof; not whole-world completion, Windows visuals, driving or FPS.',
        windowsTested=False,fpsMeasured=False))
    print(json.dumps(dict(passed=True,output=str(OUT),windowsTested=False,fpsMeasured=False)),flush=True)
except Exception as error:
    save('Stopped-At-Actual-Failure.json',dict(utc=stamp(),passed=False,error=repr(error),windowsTested=False,fpsMeasured=False))
    raise
