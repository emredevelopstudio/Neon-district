from pathlib import Path
import hashlib,json,os,shutil
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingStartFix20261116'
load=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
old=load(folder/'Package.json');build=load(folder/'Build.json')
destination=Path(old['newPlayer']).parent/old['onlyChangedPackagedFile']
assert destination.resolve().is_relative_to((root/'Builds/LoadingStartFixWindows').resolve())
assert sha(destination)==old['codeBuild']['afterSha256']
archive=Path(build['output']).parent/'BeforePrivate';archive.mkdir(exist_ok=False)
shutil.copy2(destination,archive/destination.name)
(archive/'Package.json').write_text(json.dumps(old,indent=2)+'\n')
temporary=destination.with_suffix('.test-update.tmp');assert not temporary.exists()
shutil.copy2(build['output'],temporary);assert sha(temporary)==build['afterSha256']
os.replace(temporary,destination)
old['codeBuild']=build
for row in old['files']:
    if row['path']==old['onlyChangedPackagedFile']:row['copySha256']=build['afterSha256'];row['bytes']=destination.stat().st_size
(folder/'Package.json').write_text(json.dumps(old,indent=2)+'\n')
print(json.dumps(dict(updatedPrivateOnly=True,sha256=build['afterSha256'])))
