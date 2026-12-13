"""Update only our private test DLL, retaining the prior version and hash ledger."""
from pathlib import Path
import hashlib,json,os,shutil
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingOptimization20261116'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
load=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
package=load(folder/'Player-Package.json');build=load(folder/'ManagedBuild.json')
destination=Path(package['newPlayer']).parent/package['onlyChangedPackagedFile']
assert destination.resolve().is_relative_to((root/'Builds/LoadingOptimizedWindows').resolve())
assert sha(destination)==package['codeBuild']['newAssemblySha256']
assert Path(build['preservationProof']).read_text().startswith('PASS\n')
archive=folder/'ManagedBuilds/Attempt04/PrivatePackageBefore';archive.mkdir(exist_ok=False)
shutil.copy2(destination,archive/destination.name)
(archive/'Player-Package.json').write_text(json.dumps(package,indent=2)+'\n')
temporary=destination.with_suffix('.loading-test.tmp');assert not temporary.exists()
shutil.copy2(build['output'],temporary);assert sha(temporary)==build['newAssemblySha256']
os.replace(temporary,destination)
package['codeBuild']=build;package['baselinePlayerUnmodified']=False
package['scope']='Independent retained Mono player with verified loading-code update; original world/shader/engine files retained. Not a fresh Unity world export.'
package['startupGpuTestPassed']=False
for row in package['files']:
    if row['path']==package['onlyChangedPackagedFile']:
        row['copySha256']=sha(destination);row['bytes']=destination.stat().st_size
(folder/'Player-Package.json').write_text(json.dumps(package,indent=2)+'\n')
# Preserve the exact pre-change WorldLoading source for rollback/review.
source=root/'Assets/Scripts/OpenWorld/NeonWorldLoading.cs'
before=source.read_bytes().replace(b', previousRunInBackground;',b';').replace(b'        previousRunInBackground = Application.runInBackground;\r\n',b'').replace(b'        Application.runInBackground = true;\r\n',b'').replace(b'        Application.runInBackground = previousRunInBackground;\r\n',b'')
if hashlib.sha256(before).hexdigest()!='da5698e6faff0c34187150bcc7faa36d12a0859229de832e9d7e83874b4af09b':
    before=source.read_bytes().replace(b', previousRunInBackground;',b';').replace(b'        previousRunInBackground = Application.runInBackground;\n',b'').replace(b'        Application.runInBackground = true;\n',b'').replace(b'        Application.runInBackground = previousRunInBackground;\n',b'')
assert hashlib.sha256(before).hexdigest()=='da5698e6faff0c34187150bcc7faa36d12a0859229de832e9d7e83874b4af09b'
backup=folder/'Before/NeonWorldLoading.cs'
assert not backup.exists() or backup.read_bytes()==before
backup.write_bytes(before)
print(json.dumps(dict(updatedPrivateCopyOnly=True,newAssemblySha256=sha(destination),worldSourceBackupVerified=True)))
