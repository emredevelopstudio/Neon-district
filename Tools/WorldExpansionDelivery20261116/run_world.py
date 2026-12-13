"""Regenerate the actual modern reference world in the existing main project.

FreshUrban -> combined native details -> mature trees -> road/navigation
export. Every producer keeps its real geometry/source guards. Directed GPS
findings may yield an honest QA_PENDING candidate, never a false navigation
pass. No Windows build or player is launched by this authoring coordinator.
"""
from pathlib import Path
from collections import Counter
import argparse, datetime, hashlib, json, shutil, subprocess, sys, time

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser(__doc__)
parser.add_argument('--run',required=True)
parser.add_argument('--map-sha256',default='238e15204eba332fd8b7ee3737a124333a7457823ac073864460959762ebb34c')
parser.add_argument('--wait-for-idle',action='store_true')
args=parser.parse_args();assert args.run.replace('-','').replace('_','').isalnum()
OUT=ROOT/'Tools/WorldExpansionDelivery20261116/Runs'/args.run;OUT.mkdir(parents=True,exist_ok=False)
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
load=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))

def need(b,m):
    if not b:raise RuntimeError(m)

def sha(p):
    h=hashlib.sha256()
    with Path(p).open('rb') as f:
        for data in iter(lambda:f.read(1024*1024),b''):h.update(data)
    return h.hexdigest()

def save(name,r):
    p=OUT/name;p.parent.mkdir(parents=True,exist_ok=True);p.write_text(json.dumps(r,indent=2)+'\n',encoding='utf-8')

def state(phase,**extra):
    r=dict(utc=stamp(),phase=phase,**extra);save('State.json',r);print(json.dumps(r),flush=True)

def sources():
    paths=list((ROOT/'Assets').rglob('*.cs'))+[ROOT/'Assets/Resources/NeonMap/MasterPlan.txt',ROOT/'Assets/Resources/NeonReferenceWorld/Definition.json',ROOT/'Packages/manifest.json',ROOT/'Packages/packages-lock.json']
    return [dict(path=p.relative_to(ROOT).as_posix(),sha256=sha(p)) for p in sorted(paths)]

def processes():
    command=r'''$p=@();Get-CimInstance Win32_Process -Filter "Name='Unity.exe' OR Name='NeonDistrictOpenWorld.exe'" | ForEach-Object {$parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($_.ParentProcessId)";$p+=[pscustomobject]@{pid=$_.ProcessId;name=$_.Name;image=$_.ExecutablePath;parent=$parent.Name;qa=($_.CommandLine -match '-neon-')}};ConvertTo-Json -InputObject @($p) -Compress'''
    return json.loads(subprocess.check_output(['powershell','-NoProfile','-NonInteractive','-Command',command],text=True))

def idle_for_static():
    while True:
        found=processes();blocked=any(p['name']=='Unity.exe' or p['parent'].lower()!='explorer.exe' or p['qa'] or Path(p['image']).resolve()!=ROOT/'Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe' for p in found)
        if not blocked:return found
        need(args.wait_for_idle,'Foreign editor/automated player active; no process stopped or source changed')
        time.sleep(2)

def native(name,method,flags,report_path,allow_directed=False):
    existing=idle_for_static();before=sources();folder=OUT/'Native'/name;folder.mkdir(parents=True,exist_ok=False)
    if report_path.exists():shutil.copy2(report_path,folder/'Previous-Report.json')
    command=['C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Unity.exe','-batchmode','-quit','-projectPath',str(ROOT),'-logFile',str(folder/'Unity.log'),'-job-worker-count','2','-force-d3d11','-executeMethod',method,*flags]
    started=time.time();process=subprocess.Popen(command,cwd=ROOT,creationflags=subprocess.CREATE_NO_WINDOW)
    record=dict(startedUtc=stamp(),pid=process.pid,command=command,projectKind='existing MAIN',existingManualPlayersUntouched=existing,evidenceReconstructed=False)
    save(str(Path('Native')/name/'Source-Before.json'),dict(files=before,csharpCount=sum(r['path'].endswith('.cs') for r in before)))
    save(str(Path('Native')/name/'Process.json'),record);state('RunningActualNativeStage',stage=name,pid=process.pid)
    code=process.wait();record.update(exitCode=code,finishedUtc=stamp());save(str(Path('Native')/name/'Process.json'),record)
    after=sources();save(str(Path('Native')/name/'Source-After.json'),dict(files=after,csharpCount=sum(r['path'].endswith('.cs') for r in after)))
    need(before==after,'Actual current source inventory changed during '+name)
    need(report_path.exists() and report_path.stat().st_mtime>=started-1,'No newly written actual native report for '+name)
    report=load(report_path);save(str(Path('Native')/name/'Actual-Report.json'),report)
    save(str(Path('Native')/name/'Report-Pin.json'),dict(path=str(report_path),sha256=sha(report_path)))
    if allow_directed:
        need(report.get('completed') and report.get('candidateExported') and report.get('freshNetwork'),'Fresh current candidate network not actually exported')
        failures=[s for s in report['stages'] if not s['passed']]
        need(all(s['name']=='CurrentDirectedNavigation' for s in failures),'Native road/world/source stage failed: '+str(failures))
        need(code==0 if not failures else code!=0,'Actual native exit/report contradiction')
    else:need(code==0 and report.get('passed'),'Actual native stage failed: '+name)
    return report

def usage():
    p=ROOT/'Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Bauflaechen-Pruefung.json';r=load(p)
    need(r['sourceAndParcelPass'],'Current parcel audit did not pass')
    palette=load(ROOT/'Projektmaterial/WorldReference20261116/ExpandedModernPalette.json')
    actual=Counter(b['sourceAssetId'] for b in r['buildings'] if b['placed'])
    new=[m['id'] for m in palette['models'] if not m['originalRetained']]
    missing=[model for model in new if actual[model]==0]
    save('Actual-New-Model-World-Usage.json',dict(mapSha256=r['mapShaAfter'],placedBuildings=sum(actual.values()),actualPlacedCounts=dict(actual),newModelFamilies=new,newModelsNotPlaced=missing,allNewModelsActuallyPlaced=not missing,windowsTested=False,fpsMeasured=False))
    need(not missing,'Expanded models imported but not actually placed: '+', '.join(missing))

try:
    need(sha(ROOT/'Assets/Resources/NeonMap/MasterPlan.txt')==args.map_sha256,'Explicit current reference map differs')
    need((ROOT/'Assets/Editor/WorldExpansionDelivery20261116/NeonReferenceFreshCityDetails.cs').exists(),'Native details helpers not installed')
    state('WaitingForIdleNativeEditor')
    fresh=OUT/'Fresh-Urban.json'
    native('FreshUrban','NeonReferenceWorldBake.RunFreshUrban',['-neon-reference-map-sha256',args.map_sha256,'-neon-reference-proof-output',str(fresh)],fresh)
    usage()
    details=OUT/'Fresh-City-Details.json'
    native('FreshDetails','NeonReferenceFreshCityDetails.Run',['-neon-city-relayout-proof',str(fresh),'-neon-city-relayout-proof-sha256',sha(fresh),'-neon-city-details-proof',str(details)],details)
    mature=ROOT/'Tools/CityCompletion20261113/Green/MatureNativeFixture/Cases.json'
    trees=native('MatureTrees','NeonMatureTreeNativeFixture.RunBakeValidateApprove',[],mature)
    need(trees.get('runtimeAttachment',{}).get('passed') and not trees.get('runtimeAttachment',{}).get('diagnosticOnly',True),'Actual mature-tree runtime attachment was not certified')
    roads=OUT/'Roads-Navigation.json'
    result=native('RoadsNavigation','NeonReferenceWorldBake.RunRoadsNavigation',['-neon-reference-map-sha256',args.map_sha256,'-neon-reference-proof-output',str(roads)],roads,allow_directed=True)
    directed=all(s['passed'] for s in result['stages'])
    state('CurrentNativeWorldAndNavigationPassed' if directed else 'CurrentNativeWorldExportedWithActualDirectedFailure',
          nativeWorldProof=str(roads),nativeWorldProofSha256=sha(roads),navigationPassed=directed,
          windowsTested=False,fpsMeasured=False,wholeWorldComplete=False)
except Exception as error:
    state('StoppedAtActualFailureNoGuardWaived',error=repr(error));raise
