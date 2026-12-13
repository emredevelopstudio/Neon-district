"""Explicit backed-up install, refusing active Unity processes."""
from pathlib import Path
import datetime,hashlib,json,shutil,subprocess

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
plan=json.loads((HERE/'Cache-Stage.json').read_text())
active=subprocess.check_output(['powershell','-NoProfile','-NonInteractive','-Command',
    '@(Get-Process Unity -ErrorAction SilentlyContinue).Count'],text=True).strip()
assert active=='0','Do not change Assets during another Unity operation'
source=ROOT/plan['source'];staged=ROOT/plan['staged']
assert sha(source)==plan['sourceSha256'] and sha(staged)==plan['stagedSha256'],'Unreviewed source/staged drift'
backup=HERE/'Backup'
backup.mkdir(exist_ok=False)
shutil.copy2(source,backup/source.name)
assert sha(backup/source.name)==sha(source),'Backup differs'
fixture=HERE/'NeonProducerHeaderCacheValidation.cs.pending.txt'
target=ROOT/'Assets/Editor/RuntimePerf20261116/NeonProducerHeaderCacheValidation.cs'
assert fixture.is_file() and not target.exists(),'Fresh fixture target required'
target.parent.mkdir(parents=True,exist_ok=True)
shutil.copyfile(staged,source);shutil.copyfile(fixture,target)
assert sha(source)==sha(staged) and sha(target)==sha(fixture)
receipt=dict(utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),source=plan['source'],
    previousSha256=plan['sourceSha256'],currentSha256=sha(source),backup=str(backup/source.name),
    fixture=target.relative_to(ROOT).as_posix(),fixtureSha256=sha(target),nativeTestPassed=False,
    windowsTested=False,FPSMeasured=False,scope=plan['scope'])
(HERE/'Install-Receipt.json').write_text(json.dumps(receipt,indent=2)+'\n')
print(json.dumps(receipt))
