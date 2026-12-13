"""Create a real isolated Unity project; no links or writes into the source project."""
from pathlib import Path
import datetime, hashlib, json, shutil, time

root=Path(__file__).resolve().parents[2]
output=root/'_LoadTest'
evidence=root/'Tools/LoadingOptimization20261116/Build01'
evidence.mkdir(exist_ok=True)
need=lambda ok,msg: None if ok else (_ for _ in ()).throw(RuntimeError(msg))
need(not output.exists(),'Use a fresh isolated project; an existing copy is never overwritten')
output.mkdir()
sha=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest()
sources=['Assets','Packages','ProjectSettings','Projektmaterial','Tools/WorldReference20261115',
         'WorldRecovery20261115/FarPoseTransfer01','WorldRecovery20261115/FarPoseTransfer02',
         'WorldRecovery20261115/FrontageInput01','WorldRecovery20261115/FrontageInputCurrent02']
copied=[];last=time.monotonic()
for directory in sources:
    for source in sorted((root/directory).rglob('*')):
        if not source.is_file():continue
        relative=source.relative_to(root);dest=output/relative
        dest.parent.mkdir(exist_ok=True,parents=True)
        before=source.stat();shutil.copy2(source,dest);after=source.stat()
        need((before.st_size,before.st_mtime_ns)==(after.st_size,after.st_mtime_ns),'Source changed during copy: '+str(relative))
        copied.append(dict(path=relative.as_posix(),bytes=after.st_size,mtime=after.st_mtime_ns))
        if time.monotonic()-last>15:
            print(json.dumps({'phase':'copy','files':len(copied),'last':relative.as_posix()}),flush=True);last=time.monotonic()
print('Verifying independent copied bytes...',flush=True)
for row in copied:
    source=root/row['path'];dest=output/row['path']
    need(source.stat().st_mtime_ns==row['mtime'] and source.stat().st_size==row['bytes'],'Source changed after copy: '+row['path'])
    row['sha256']=sha(source)
    need(sha(dest)==row['sha256'],'Isolated copy differs: '+row['path'])
record={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'source':str(root),'isolatedProject':str(output),
        'realIndependentFiles':True,'hardLinksOrJunctionsUsed':False,'files':copied}
(evidence/'Clone.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
print(json.dumps({'phase':'verified','files':len(copied),'bytes':sum(r['bytes'] for r in copied),'isolatedProject':str(output)}),flush=True)
