"""Install the tested loading class atomically; back up the exact original first."""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import datetime,hashlib,json,os,re,shutil,subprocess,time
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingOptimization20261116'
load=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))
def sha(p):
    with Path(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
package=load(folder/'Player-Package.json');build=load(folder/'ManagedBuild.json')
assert package['codeBuild']==build
for case in ['coldV2','warmV2','dx12V2']:
    report=load(folder/'WindowsTests'/case/'Actual-Process.json')
    assert report['startupGpuPassed'] and report['exitCode']==0 and not report.get('failed')
    assert report['managedAssemblySha256']==build['newAssemblySha256']
    assert report['stateRestoration']['playerPrefsValuesRestoredExactly'] and report['stateRestoration']['saveFilesRestoredExactly']
    if report['transition']:
        assert 'result=PASS' in (folder/'WindowsTests'/case/'Windows-Startuebergang.txt').read_text()
assert sha(root/'Assets/Scripts/OpenWorld/NeonMenuPreloader.cs')==build['sourceSha256']
for path,digest in build['sourceHashes'].items():assert sha(root/path)==digest,'Loading source changed after compile: '+path
proof=Path(build['preservationProof']).read_text()
assert proof.startswith('PASS\n') and 'all original fields, methods and readiness IL verified unchanged' in proof
unchanged_types=int(re.search(r'Unchanged other game types=(\d+)',proof).group(1))
prior=load(folder/'Installed/Installation.json')
assert prior['installed'] and prior['afterSha256']=='849cd927822722a376ec2cb8c6da263d1361a947553eb794da879d2b47c787b5'
# Read-only process ownership check. Never closes any user's game.
running=subprocess.check_output(['powershell','-NoProfile','-NonInteractive','-Command',
    '@(Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue).Count'],text=True).strip()
assert running=='0','Close the running game before installation; no process was stopped'
baseline=Path(package['baseline']);destination=baseline/package['onlyChangedPackagedFile']
assert baseline==root/'Builds/OpenWorldWindows' and destination.resolve().is_relative_to(baseline.resolve())
assert sha(destination)==prior['afterSha256']
assert sha(folder/'Installed/Before/Assembly-CSharp.dll')==build['originalAssemblySha256']
def verify(row):
    p=baseline/row['path']
    expected=prior['afterSha256'] if row['path']==package['onlyChangedPackagedFile'] else row['baselineSha256']
    assert p.resolve().is_relative_to(baseline.resolve()) and sha(p)==expected,'Current installed build changed since test-copy capture: '+row['path']
    return row['path']
last=time.monotonic();count=0
with ThreadPoolExecutor(max_workers=4) as pool:
    for result in as_completed([pool.submit(verify,row) for row in package['files']]):
        result.result();count+=1
        if time.monotonic()-last>10:
            print(json.dumps(dict(phase='check-current-build',files=count,total=len(package['files']))),flush=True);last=time.monotonic()
backup=folder/'Installed/BeforeUpdate02/Assembly-CSharp.dll';backup.parent.mkdir(parents=True,exist_ok=False)
shutil.copy2(destination,backup);assert sha(backup)==prior['afterSha256']
(backup.parent/'Installation.json').write_text(json.dumps(prior,indent=2)+'\n',encoding='utf-8')
temporary=destination.with_name('Assembly-CSharp.loading-update.tmp')
assert not temporary.exists()
shutil.copy2(Path(build['output']),temporary);assert sha(temporary)==build['newAssemblySha256']
try:
    os.replace(temporary,destination)
    assert sha(destination)==build['newAssemblySha256']
except BaseException:
    shutil.copy2(backup,temporary);os.replace(temporary,destination);raise
record={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'installed':True,'entryPoint':str(baseline/'NeonDistrictOpenWorld.exe'),
        'changedFile':str(destination),'beforeSha256':prior['afterSha256'],'afterSha256':build['newAssemblySha256'],
        'oldLoadingFileBackup':str(folder/'Installed/Before/Assembly-CSharp.dll'),'previousUpdateBackup':str(backup),'otherInstalledFilesVerifiedUnchanged':len(package['files'])-1,
        'changedGameTypes':build['changedTypes'],'worldLoadingChange':'Original compiled world loading retained; temporary runInBackground ownership addition only, all original readiness instructions preserved.',
        'otherGameTypesVerifiedUnchanged':unchanged_types,'shaderAndEngineAndWorldDataUnchanged':True,
        'realGpuColdCacheAndTransitionsPassed':True,'direct3d11And12Passed':True,'installedMainStartupTested':False,
        'privateTestCases':['coldV2','warmV2','dx12V2'],'scope':'Managed loading-code integration into the retained Unity Mono Windows player. Not a fresh world export, global-world approval or FPS acceptance.'}
(folder/'Installed/Installation.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
print(json.dumps(record,indent=2),flush=True)
