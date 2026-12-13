from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import hashlib,json,shutil,time
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingStartFix20261116'
load=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
build=load(folder/'Build.json');old=load(root/'Tools/LoadingOptimization20261116/Player-Package.json')
source=root/'Builds/OpenWorldWindows';target=root/'Builds/LoadingStartFixWindows'
assert not target.exists(),'Never overwrite an existing game copy'
assert Path(build['preservationProof']).read_text().startswith('PASS\n')
changed=old['onlyChangedPackagedFile'];assert sha(source/changed)==build['beforeSha256']
target.mkdir();last=time.monotonic();rows=[]
def copy(row):
    relative=row['path'];p=source/relative;q=target/relative
    assert p.resolve().is_relative_to(source.resolve()) and q.resolve().is_relative_to(target.resolve())
    expected=build['beforeSha256'] if relative==changed else row['baselineSha256']
    q.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,q)
    assert sha(p)==expected and sha(q)==expected,'Existing game differs: '+relative
    return dict(path=relative,baselineSha256=expected,copySha256=expected,bytes=q.stat().st_size)
with ThreadPoolExecutor(max_workers=4) as pool:
    for index,future in enumerate(as_completed([pool.submit(copy,r) for r in old['files']]),1):
        rows.append(future.result())
        if time.monotonic()-last>10:print(json.dumps(dict(copied=index,total=len(old['files']))),flush=True);last=time.monotonic()
shutil.copy2(build['output'],target/changed);assert sha(target/changed)==build['afterSha256']
for row in rows:
    if row['path']==changed:row['copySha256']=build['afterSha256'];row['bytes']=(target/changed).stat().st_size
record=dict(baseline=str(source),newPlayer=str(target/'NeonDistrictOpenWorld.exe'),codeBuild=build,onlyChangedPackagedFile=changed,files=sorted(rows,key=lambda r:r['path']),allOtherFilesByteIdentical=True)
(folder/'Package.json').write_text(json.dumps(record,indent=2)+'\n')
print(json.dumps(dict(privatePlayer=record['newPlayer'],files=len(rows))),flush=True)
