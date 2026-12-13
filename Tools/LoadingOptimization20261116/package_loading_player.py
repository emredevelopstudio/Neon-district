"""Create an independent Mono player test copy with one verified code update."""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import datetime,hashlib,json,shutil,time

root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingOptimization20261116'
build=json.loads((folder/'ManagedBuild.json').read_text(encoding='utf-8-sig'))
source=root/'Builds/OpenWorldWindows';destination=root/'Builds/LoadingOptimizedWindows'
assert not destination.exists(),'Never overwrite any existing game version'
assert Path(build['preservationProof']).read_text(encoding='utf-8-sig').startswith('PASS\n')
replacement=Path(build['output']);changed='NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll'
def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
assert sha(source/changed)==build['originalAssemblySha256']
assert sha(replacement)==build['newAssemblySha256']
files=[p for p in source.rglob('*') if p.is_file()]
destination.mkdir()
def copy(p):
    relative=p.relative_to(source);target=destination/relative;target.parent.mkdir(exist_ok=True,parents=True)
    before=p.stat();shutil.copy2(p,target);parent_hash=sha(p);copied_hash=sha(target);after=p.stat()
    assert (before.st_mtime_ns,before.st_size)==(after.st_mtime_ns,after.st_size),'Baseline file changed during copy'
    assert parent_hash==copied_hash,'Independent player copy differs'
    return dict(path=relative.as_posix(),bytes=after.st_size,baselineSha256=parent_hash,copySha256=copied_hash)
rows=[];started=last=time.monotonic()
with ThreadPoolExecutor(max_workers=4) as pool:
    for future in as_completed([pool.submit(copy,p) for p in files]):
        rows.append(future.result())
        if time.monotonic()-last>10:
            print(json.dumps(dict(phase='copy-and-hash',completed=len(rows),total=len(files),seconds=round(time.monotonic()-started))),flush=True);last=time.monotonic()
shutil.copy2(replacement,destination/changed)
assert sha(destination/changed)==build['newAssemblySha256'] and sha(source/changed)==build['originalAssemblySha256']
for row in rows:
    if row['path']==changed:row['copySha256']=build['newAssemblySha256'];row['bytes']=(destination/changed).stat().st_size
differences=[r['path'] for r in rows if r['baselineSha256']!=r['copySha256']]
assert differences==[changed]
record={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'baseline':str(source),'newPlayer':str(destination/'NeonDistrictOpenWorld.exe'),
        'scope':'Independent retained Unity Mono player with one recompiled loading type. Not a fresh Unity asset/world export. Engine, shaders, map, scene and every other packaged file copied byte-identically. All other managed game type IL/metadata structurally verified unchanged.',
        'onlyChangedPackagedFile':changed,'codeBuild':build,'baselinePlayerUnmodified':True,'startupGpuTestPassed':False,'files':sorted(rows,key=lambda r:r['path'])}
(folder/'Player-Package.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
print(json.dumps(dict(phase='test-player-ready',exe=record['newPlayer'],files=len(rows),changedFiles=differences,seconds=round(time.monotonic()-started))),flush=True)
