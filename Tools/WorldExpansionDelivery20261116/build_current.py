"""Build the actual current main world, preserving evidence and old main bytes.

No inherited source count, prior placement snapshot, patched DLL or old FPS
result is accepted. --staged leaves a currently running MAIN untouched; its
successful result is explicitly not a promotion into MAIN.
"""
from pathlib import Path
import argparse, datetime, hashlib, json, subprocess, sys, shutil

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools/DeliveryCoordinator20261116'))
from input_resolution import InputResolver, verify_pins
parser=argparse.ArgumentParser(__doc__)
parser.add_argument('--run',required=True)
parser.add_argument('--world-proof',required=True)
parser.add_argument('--world-proof-sha256',required=True)
parser.add_argument('--staged',action='store_true')
args=parser.parse_args()
assert args.run.replace('-','').replace('_','').isalnum()
OUT=ROOT/'Tools/WorldExpansionDelivery20261116/Builds'/args.run
OUT.mkdir(parents=True,exist_ok=False)
MAIN=ROOT/'Builds/OpenWorldWindows'
TARGET=ROOT/'Builds'/('OpenWorldWindows-Expansion-'+args.run) if args.staged else MAIN
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
load=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))

def need(b,m):
    if not b: raise RuntimeError(m)

def sha(p):
    h=hashlib.sha256()
    with Path(p).open('rb') as f:
        for data in iter(lambda:f.read(4*1024*1024),b''):h.update(data)
    return h.hexdigest()

def save(name,r):
    (OUT/name).write_text(json.dumps(r,indent=2)+'\n',encoding='utf-8')

def state(phase,**extra):
    r=dict(utc=stamp(),phase=phase,**extra);save('State.json',r);print(json.dumps(r),flush=True)

def tree(folder):
    rows=[]
    for p in sorted(folder.rglob('*')):
        need(not p.is_symlink() and not getattr(p.lstat(),'st_file_attributes',0)&0x400,'Build reparse point not allowed')
        if p.is_file():rows.append(dict(path=p.relative_to(folder).as_posix(),bytes=p.stat().st_size,sha256=sha(p)))
    # WindowsPath ordering folds case; the independent observer uses exact
    # ordinal relative-path strings. Keep every complete path and its bytes.
    rows.sort(key=lambda row:row['path'])
    return dict(root=str(folder),utc=stamp(),fileCount=len(rows),bytes=sum(r['bytes'] for r in rows),files=rows,
                treeSha256=hashlib.sha256(''.join(r['path']+'|'+str(r['bytes'])+'|'+r['sha256']+'\n' for r in rows).encode()).hexdigest())

def snapshot():
    resolver=InputResolver(ROOT);logical_files={}
    # Discover every actual C# source, rather than inheriting the old1329
    # inventory. The runtime Resources and published palette's full actual
    # dependency/source ledger close over the new world assets as well.
    files=set((ROOT/'Assets').rglob('*.cs'))
    csharp=sorted(p.relative_to(ROOT).as_posix() for p in files)
    need(len(csharp)>0,'No actual current C# sources')
    for folder in ['Assets/Resources','ProjectSettings','Packages']:
        for p in (ROOT/folder).rglob('*'):
            if p.is_file() and (folder!='Packages' or p.name in ['manifest.json','packages-lock.json']):files.add(p)
    for p in (ROOT/'Assets/OpenWorld').glob('*.unity'):files.add(p)
    palette=ROOT/'Projektmaterial/WorldReference20261116/ExpandedModernPalette.json'
    need(palette.is_file(),'Actual measured/published expanded palette report required')
    expanded=load(palette);need(expanded['published'] and expanded['measured'] and len(expanded['models'])>=17,'Expanded palette is not actually published')
    files.add(palette)
    verify_pins(resolver,expanded['pins'])
    for row in expanded['pins']:
        p=resolver.resolve(row['path'])
        if row['path'].startswith('Packages/'):
            logical_files[row['path']]=p
            if Path(str(p)+'.meta').is_file():logical_files[row['path']+'.meta']=Path(str(p)+'.meta')
        else:
            files.add(p)
            if Path(str(p)+'.meta').is_file():files.add(Path(str(p)+'.meta'))
    logical_files.update(resolver.supplemental())
    actual_files={p.relative_to(ROOT).as_posix():p for p in files};actual_files.update(logical_files)
    rows=[dict(path=name,bytes=p.stat().st_size,sha256=sha(p)) for name,p in sorted(actual_files.items())]
    return dict(utc=stamp(),files=rows,csharpPaths=csharp,csharpCount=len(csharp),packageResolution=resolver.evidence(),
        sha256=hashlib.sha256(''.join(r['path']+'|'+str(r['bytes'])+'|'+r['sha256']+'\n' for r in rows).encode()).hexdigest(),
        scope='All actual Assets C# without omissions, all Resources, world scenes, ProjectSettings, package manifest/lock and every published expanded-palette source/dependency pin plus available metas. Full build-tree bytes are separately measured.',
        exactCompiledSourceIdentityProven=False)


def processes():
    cmd=r'''$p=@();Get-CimInstance Win32_Process -Filter "Name='Unity.exe' OR Name='NeonDistrictOpenWorld.exe'" | ForEach-Object {$parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($_.ParentProcessId)";$p+=[pscustomobject]@{pid=$_.ProcessId;name=$_.Name;image=$_.ExecutablePath;parent=$parent.Name;qa=($_.CommandLine -match '-neon-')}};ConvertTo-Json -InputObject @($p) -Compress'''
    return json.loads(subprocess.check_output(['powershell','-NoProfile','-NonInteractive','-Command',cmd],text=True))

try:
    proof_path=Path(args.world_proof).resolve();need(sha(proof_path)==args.world_proof_sha256,'Explicit current native world proof differs')
    proof=load(proof_path)
    need(proof['completed'] and proof['candidateExported'] and proof['freshNetwork'],'Current native world export incomplete')
    need(all(s['passed'] for s in proof['stages'] if s['name']!='CurrentDirectedNavigation'),'Physical source/world export stage failed')
    save('Native-World-Proof.json',proof)
    existing=processes();need(not any(p['name']=='Unity.exe' for p in existing),'Another Unity editor is active')
    if args.staged:
        for p in existing:
            need(p['parent'].lower()=='explorer.exe' and not p['qa'] and Path(p['image']).resolve()==MAIN/'NeonDistrictOpenWorld.exe','Only verified manual MAIN may coexist with staged build')
        need(not TARGET.exists(),'Fresh contained staged build output required')
    else:need(not existing,'MAIN/player must be idle before replacing its build')
    need(TARGET.resolve().parent==ROOT/'Builds','Build path escaped intended workspace')
    previous=tree(MAIN);save('Previous-Main-Tree.json',previous)
    backup=None
    if not args.staged:
        backup=ROOT/'Builds'/('OpenWorldWindows-Preserved-BeforeExpansion-'+args.run)
        need(not backup.exists() and backup.resolve().parent==ROOT/'Builds','Fresh backup inside workspace required')
        state('PreservingCurrentMain',destination=str(backup))
        shutil.copytree(MAIN,backup)
        protected=tree(backup);save('Preserved-Main-Tree.json',protected)
        need(protected['files']==previous['files'] and tree(MAIN)['files']==previous['files'],'Previous MAIN preservation differs')
    before=snapshot();save('Source-Before.json',before)
    log=OUT/'Unity.log';exe=TARGET/'NeonDistrictOpenWorld.exe'
    command=['C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Unity.exe','-batchmode','-projectPath',str(ROOT),'-logFile',str(log),'-job-worker-count','2','-force-d3d11','-executeMethod','NeonMapWorldWindowsBuild.Run','-neon-map-build-output',str(exe)]
    process=subprocess.Popen(command,cwd=ROOT,creationflags=subprocess.CREATE_NO_WINDOW)
    receipt=dict(startedUtc=stamp(),pid=process.pid,command=command,existingManualPlayersUntouched=existing,projectKind='existing MAIN',evidenceReconstructed=False)
    save('Actual-Native-Process.json',receipt);state('BuildingCurrentMainScene',pid=process.pid,output=str(exe))
    code=process.wait();receipt.update(finishedUtc=stamp(),exitCode=code);save('Actual-Native-Process.json',receipt)
    need(code==0,'Actual Unity build process failed')
    result=load(ROOT/'Projektmaterial/Strassenausbau/ExakteKarte/Windows-Neubau/Build-Ergebnis.json');save('Actual-Build-Ergebnis.json',result)
    need(result['result']=='Succeeded' and result['errors']==0 and Path(result['output']).resolve()==exe and result['exeSha256']==sha(exe),'Actual native build receipt/output differs')
    after=snapshot();save('Source-After.json',after);need(before['files']==after['files'] and before['csharpPaths']==after['csharpPaths'],'Actual declared source inputs changed during build')
    built=tree(TARGET);save('Built-Main-Tree.json',built)
    if args.staged:need(tree(MAIN)['files']==previous['files'],'Manual MAIN changed during staged delivery')
    if backup:need(tree(backup)['files']==previous['files'],'Preserved previous MAIN changed')
    delivery=dict(utc=stamp(),actualMainBuildSucceeded=True,mainExe=str(exe),mainProjectSceneBuilt=True,mainDirectoryPromoted=not args.staged,
        buildGuid=result['buildGuid'],observedSourceFilesUnchanged=True,csharpCount=after['csharpCount'],allCurrentCSharpIncluded=True,
        exactCompiledSourceIdentityProven=False,sourceSnapshotSha256=after['sha256'],buildTreeSha256=built['treeSha256'],
        previousMainPreserved=str(backup) if backup else str(MAIN),windowsRuntimeTested=False,fpsMeasured=False,wholeWorldComplete=False,
        nativeDirectedNavigationPassed=all(s['passed'] for s in proof['stages']))
    save('Delivery.json',delivery);state('ActualCurrentWindowsBuildCreatedRuntimeTestsPending',buildGuid=result['buildGuid'],output=str(exe),mainDirectoryPromoted=not args.staged)
except Exception as error:
    state('StoppedAtActualFailure',error=repr(error));raise
