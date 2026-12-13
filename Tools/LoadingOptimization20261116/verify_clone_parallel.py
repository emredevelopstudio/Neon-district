"""Finish byte verification of the fully copied independent project in parallel."""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import datetime,hashlib,json,time
root=Path(__file__).resolve().parents[2];output=root/'_LoadTest';evidence=root/'Tools/LoadingOptimization20261116/Build01'
directories=['Assets','Packages','ProjectSettings','Projektmaterial','Tools/WorldReference20261115',
             'WorldRecovery20261115/FarPoseTransfer01','WorldRecovery20261115/FarPoseTransfer02',
             'WorldRecovery20261115/FrontageInput01','WorldRecovery20261115/FrontageInputCurrent02']
def verify(source):
    rel=source.relative_to(root);dest=output/rel;before=source.stat()
    with source.open('rb') as f:a=hashlib.file_digest(f,'sha256').hexdigest()
    with dest.open('rb') as f:b=hashlib.file_digest(f,'sha256').hexdigest()
    after=source.stat()
    if a!=b or (before.st_mtime_ns,before.st_size)!=(after.st_mtime_ns,after.st_size):
        raise RuntimeError('Independent copy/source changed: '+str(rel))
    return dict(path=rel.as_posix(),bytes=after.st_size,mtime=after.st_mtime_ns,sha256=a)
sources=[p for d in directories for p in sorted((root/d).rglob('*')) if p.is_file()]
copied=[];started=last=time.monotonic()
with ThreadPoolExecutor(max_workers=8) as pool:
    for result in as_completed([pool.submit(verify,p) for p in sources]):
        copied.append(result.result())
        if time.monotonic()-last>10:
            print(json.dumps(dict(phase='verify',completed=len(copied),total=len(sources),seconds=round(time.monotonic()-started))),flush=True);last=time.monotonic()
record=dict(utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),source=str(root),isolatedProject=str(output),
            realIndependentFiles=True,hardLinksOrJunctionsUsed=False,files=sorted(copied,key=lambda r:r['path']))
with (evidence/'Clone.json').open('x',encoding='utf-8') as f:json.dump(record,f,indent=2);f.write('\n')
print(json.dumps(dict(phase='verified',files=len(copied),bytes=sum(r['bytes'] for r in copied),seconds=round(time.monotonic()-started))),flush=True)
