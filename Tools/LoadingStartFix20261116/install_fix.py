"""Install the verified real-menu-start fix atomically, preserving the previous DLL."""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import datetime,hashlib,json,os,shutil,subprocess,time
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingStartFix20261116'
load=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
build=load(folder/'Build.json');package=load(folder/'Package.json')
assert package['codeBuild']==build
for name in ['Continue03','Fresh02','Fallback01']:
    row=load(folder/'Tests'/name/'Actual-Process.json')
    assert row['passed'] and row['exitCode']==0 and row['normalSaveApi']
    assert row['managedAssemblySha256']==build['afterSha256']
    assert row['stateRestoration']['playerPrefsValuesRestoredExactly'] and row['stateRestoration']['saveFilesRestoredExactly']
for path,digest in build['sourceHashes'].items():assert sha(root/path)==digest,'Source changed after compile: '+path
assert Path(build['preservationProof']).read_text().startswith('PASS\n')
assert subprocess.check_output(['powershell','-NoProfile','-NonInteractive','-Command','@(Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue).Count'],text=True).strip()=='0','Do not replace a running game'
base=Path(package['baseline']);assert base==root/'Builds/OpenWorldWindows'
def verify(row):
    p=base/row['path'];assert p.resolve().is_relative_to(base.resolve()) and sha(p)==row['baselineSha256'],'Installed build changed: '+row['path']
with ThreadPoolExecutor(max_workers=4) as pool:
    for result in as_completed([pool.submit(verify,row) for row in package['files']]):result.result()
destination=base/package['onlyChangedPackagedFile'];assert sha(destination)==build['beforeSha256']
assert sha(folder/'Before/Assembly-CSharp.dll')==build['beforeSha256']
temporary=destination.with_suffix('.loading-fix.tmp');assert not temporary.exists()
shutil.copy2(build['output'],temporary);assert sha(temporary)==build['afterSha256']
try:
    os.replace(temporary,destination);assert sha(destination)==build['afterSha256']
except BaseException:
    shutil.copy2(folder/'Before/Assembly-CSharp.dll',temporary);os.replace(temporary,destination);raise
record=dict(installed=True,utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),entryPoint=str(base/'NeonDistrictOpenWorld.exe'),beforeSha256=build['beforeSha256'],afterSha256=build['afterSha256'],originalBackup=str(folder/'Before/Assembly-CSharp.dll'),unchangedPackagedFiles=len(package['files'])-1,realNormalMenuActionsTested=['Continue03','Fresh02','Fallback01'],installedNormalMenuStartTested=False,shaderDataUnchanged=True)
(folder/'Installation.json').write_text(json.dumps(record,indent=2)+'\n')
print(json.dumps(record),flush=True)
