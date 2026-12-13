"""Run ordinary guarded world producers and build in the independent _LoadTest project.

The production project's Assets and existing player are read-only here. A
pre-existing directed-navigation finding can authorize only the same explicit
QA_PENDING startup-test candidate, never navigation/whole-world acceptance.
"""
from pathlib import Path
import datetime, hashlib, json, os, re, runpy, shutil, subprocess, sys

origin=Path(__file__).resolve().parents[2]
root=origin/'_LoadTest'
evidence=origin/'Tools/LoadingOptimization20261116/Build01'
work=root/'WorldRecovery20261115/LoadingTest01'
unity=Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Unity.exe')
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
sha=lambda p:hashlib.file_digest(Path(p).open('rb'),'sha256').hexdigest()
read=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))
def need(ok,message):
    if not ok:raise RuntimeError(message)
def save(path,data):
    path.parent.mkdir(exist_ok=True,parents=True)
    path.write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
def state(phase,**extra):
    row=dict(utc=stamp(),phase=phase,isolatedProject=str(root),**extra)
    save(evidence/'State.json',row);print(json.dumps(row),flush=True)

need((evidence/'Clone.json').is_file(),'Complete byte-verified independent copy required')
need(not work.exists(),'Fresh isolated native run required')
work.mkdir(parents=True)
frozen={p.relative_to(root).as_posix():sha(p) for p in (root/'Assets').rglob('*.cs')}
need(len(frozen)==1327,'Existing prepared native route requires its exact1327-file source inventory')
def verify_sources():
    actual={p.relative_to(root).as_posix():sha(p) for p in (root/'Assets').rglob('*.cs')}
    need(actual==frozen,'Isolated C# source inventory changed during guarded build')
save(work/'Frozen-Sources.json',frozen)

def native(name,method,*extra):
    verify_sources()
    folder=work/name;folder.mkdir()
    command=[str(unity),'-batchmode','-projectPath',str(root),'-logFile',str(folder/'Unity.log'),
             '-job-worker-count','2','-force-d3d11','-executeMethod',method,*map(str,extra)]
    row=dict(stage=name,project=str(root),projectKind='isolated loading-test project',evidenceReconstructed=False,
             command=command,startedUtc=stamp())
    state('NativeStage',name=name,method=method,log=str(folder/'Unity.log'))
    process=subprocess.Popen(command,cwd=root,creationflags=subprocess.CREATE_NO_WINDOW)
    row['pid']=process.pid;save(folder/'Process.json',row)
    code=process.wait();row.update(exitCode=code,finishedUtc=stamp());save(folder/'Process.json',row)
    verify_sources();return row

try:
    # Reuse only the explicitly UNREVIEWED coordinate input of the established
    # fresh native route. All eight geometric/physical stages are rerun below.
    old=read(origin/'WorldRecovery20261115/Native/RecoveryFarPreparedUrban02/Process.json')['command']
    def arg(key):return old[old.index(key)+1]
    transfer=read(arg('-neon-world-prepared-transfer-evidence'))
    original=Path(transfer['originalUrbanArchivePath'])
    need(sha(original)==transfer['originalUrbanSha256'],'Exact preserved coordinate archive required')
    urban=root/'Assets/Resources/NeonMap/UrbanLayout.json'
    shutil.copy2(urban,work/'Before-UrbanLayout.json')
    shutil.copy2(original,urban)
    save(work/'Explicit-Unreviewed-Input.json',dict(originalArchive=str(original),sha256=sha(original),
         reason='Exact input prerequisite for the existing eight-stage native recovery; only the isolated copy changes. No spatial planner or inherited geometry approval.'))
    proof=work/'Urban/Actual-Recovery.json'
    extra=[]
    for flag in ['-neon-world-prepared-input','-neon-world-prepared-input-sha','-neon-world-prepared-payload-sha',
                 '-neon-world-prepared-transfer-evidence','-neon-world-prepared-transfer-evidence-sha']:
        extra.extend([flag,arg(flag)])
    extra.extend(['-neon-world-recovery-proof-output',str(proof)])
    process=native('Urban','NeonReferenceWorldPreparedRecovery.RunUrbanPrepared',*extra)
    need(process['exitCode']==0,'Fresh eight-stage Urban recovery failed')
    report=read(proof)
    need(all(report[k] for k in ['completed','passed','sourceInputsUnchanged','exactCoordinatePayloadPreserved']) and
         len(report['stages'])==8 and all(s['passed'] for s in report['stages']),'Complete fresh native Urban proof required')
    need(report['sourcePinsBefore']==report['sourcePinsAfter'],'Native source closure changed')
    for pin in report['sourcePinsAfter']:
        p=Path(pin['path']);p=p if p.is_absolute() else root/p
        need(sha(p)==pin['sha256'],'Fresh native source/input pin differs: '+str(p))
    need(native('GeometryCache','NeonMapUrbanGeometryCacheBake.Run')['exitCode']==0,'Fresh geometry cache failed')

    # Generate only the nine binding fields of the preserved unapproved plan.
    # All feature coordinates/text and all native geometry validators remain.
    adapter=runpy.run_path(str(root/'WorldRecovery20261115/FrontageInputCurrent02/prepare_frontage_input.py'))
    source=adapter['SOURCE'];need(sha(source)==adapter['SOURCE_SHA'],'Preserved feature input changed')
    doc=read(urban);payload=json.loads(doc['payloadJson'])
    parcel=read(adapter['PARCEL']);mesh=read(adapter['MESH']);cache=read(adapter['CACHE'])
    need(doc['parcelAuditSha256']==sha(adapter['PARCEL']) and doc['actualMeshAuditSha256']==sha(adapter['MESH']),'Native evidence binding differs')
    need(parcel['sourceAndParcelPass'] and not parcel['failures'] and mesh['actualMeshColliderPass'] and
         not mesh['failures'] and mesh['bodyColliders']==3085 and mesh['unsupportedColliders']==mesh['obstructionPairs']==0,'Fresh native parcel/mesh review required')
    need(cache['passed'] and cache['publicationCompleted'] and cache['allDraftCellsValidated'] and
         cache['sourcePrefabGeometryBitIdentical'] and cache['originalPlacementUnchanged'] and
         cache['urbanPayloadSha256']==doc['payloadSha256'] and cache['producerSha256']==doc['producerPinsSha256'],'Fresh geometry cache proof required')
    model=re.search(r'^  BakeHash: ([0-9a-f]{64})$',adapter['PALETTE'].read_text(),re.M)
    need(model and model.group(1)==payload['externalBankSha256'],'Actual source palette binding differs')
    values=dict(urbanFileSha256=sha(urban),urbanPayloadSha256=doc['payloadSha256'],parcelAuditSha256=sha(adapter['PARCEL']),
         mapSha256=payload['mapSha256'],parcelGeometrySha256=payload['geometrySha256'],buildingSha256=payload['buildingSha256'],
         externalBankSha256=payload['externalBankSha256'],roadBindingsSha256=sha(adapter['BINDINGS']),visualReplacementGeometrySha256=model.group(1))
    text=source.read_text(encoding='utf-8-sig');plan=work/'Frontage/Plan-Candidate.UNAPPROVED.json';plan.parent.mkdir()
    plan.write_text(adapter['replace_pins'](text,values),encoding='utf-8')
    need({k:v for k,v in read(plan).items() if k!='pins'}=={k:v for k,v in json.loads(text).items() if k!='pins'},'Any feature edit is forbidden')
    save(plan.with_suffix('.Receipt.json'),dict(source=str(source),sourceSha256=sha(source),outputSha256=sha(plan),
         coordinatesAndAllNonPinFieldsUnchanged=True,freshUrbanProof=str(proof),freshUrbanProofSha256=sha(proof)))
    need(native('Frontage','NeonMapParcelFrontageBuilder.Run','-neon-parcel-decor-plan',plan)['exitCode']==0,'Fresh frontage owner/surface review failed')
    need(native('FrontagePublish','NeonMapParcelFrontageBuilder.PublishGeometryReviewedBank','-quit')['exitCode']==0,'Normal frontage publication failed')
    for name,method in [('Props','NeonMapParcelPropsBake.Run'),('Nature','NeonMapNaturalAssetBake.Run'),
                        ('MatureCold','NeonMatureTreeNativeFixture.RunBakeValidateApprove'),('Ground','NeonMapGroundCoverValidation.Run')]:
        need(native(name,method)['exitCode']==0,'Fresh guarded stage failed: '+name)

    nav_proof=work/'Navigation/Actual-Navigation.json'
    old_navigation=read(root/'Projektmaterial/Strassenausbau/ExakteKarte/Navigation/GPS-KI-Echte-Strassen-Pruefung.json')
    nav=native('Navigation','NeonReferenceWorldBake.RunRoadsNavigation','-neon-reference-map-sha256',
          sha(root/'Assets/Resources/NeonMap/MasterPlan.txt'),'-neon-reference-proof-output',nav_proof)
    current=read(nav_proof)
    if nav['exitCode']!=0:
        need(current['completed'] and current['candidateExported'] and current['qaPending'] and not current['passed'] and
             all(s['passed'] or s['name']=='CurrentDirectedNavigation' for s in current['stages']),
             'Only the pre-existing explicit directed-navigation finding can retain a test candidate')
        new=read(root/'Projektmaterial/Strassenausbau/ExakteKarte/Navigation/GPS-KI-Echte-Strassen-Pruefung.json')
        for key in ['failedSamples','unreachableMapLaneIds','unreturnableMapLaneIds','failures']:
            need(new[key]==old_navigation[key],'New/different navigation finding: '+key)
        need(new['failedSamples']==0,'Actual asphalt support failed')
        save(work/'Navigation/Unchanged-Known-Findings.json',dict(scope='Startup diagnostic candidate only; navigation remains FAILED and QA_PENDING.',
             directedNavigationAccepted=False,previousAndCurrentFindingsIdentical=True,actualNativeExitCode=nav['exitCode']))

    executable=root/'Builds/LoadingTest/NeonDistrictOpenWorld.exe'
    provenance=origin/'WorldRecovery20261115/BuildProvenance01/build_provenance.py'
    launcher=origin/'WorldRecovery20261115/WindowsQa01/launch_windows_qa.py'
    # The regular player build performs all original build preflights again.
    build=native('WindowsBuild','NeonMapWorldWindowsBuild.Run','-neon-map-build-output',executable)
    need(build['exitCode']==0 and executable.is_file(),'Real Unity Windows build failed')
    receipt=read(root/'Projektmaterial/Strassenausbau/ExakteKarte/Windows-Neubau/Build-Ergebnis.json')
    need(receipt['result']=='Succeeded' and receipt['errors']==0 and Path(receipt['output'])==executable,'Successful matching native build receipt required')
    verify_sources()
    save(evidence/'Build.json',dict(utc=stamp(),isolatedProject=str(root),exe=str(executable),build=receipt,
         sourceHashes=frozen,originalProjectWorldAssetsUnmodifiedByThisRunner=True,performanceTested=False))
    state('WindowsBuildSucceededStartupTestsPending',exe=str(executable),buildGuid=receipt['buildGuid'])
except BaseException as error:
    state('StoppedAtActualFailure',error=repr(error));raise
