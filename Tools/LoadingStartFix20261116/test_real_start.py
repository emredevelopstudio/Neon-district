"""Run the real save/new-game menu action with exact user-state restoration."""
from pathlib import Path
import argparse,ctypes,datetime,hashlib,json,subprocess,sys,types,winreg,base64
from ctypes import wintypes
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingStartFix20261116'
parser=argparse.ArgumentParser(__doc__);parser.add_argument('--case',required=True);parser.add_argument('--fresh',action='store_true');parser.add_argument('--installed',action='store_true');parser.add_argument('--api',choices=['default','d3d12'],default='default');parser.add_argument('--invalid-position',action='store_true');args=parser.parse_args()
assert args.case.replace('-','').isalnum()
case=folder/'Tests'/args.case;case.mkdir(parents=True,exist_ok=True)
assert not (case/'Actual-Process.json').exists()
# Reuse the already exercised DPAPI/registry/save backup implementation.
previous=(root/'Tools/LoadingOptimization20261116/test_player.py').read_text()
state=types.ModuleType('LoadingPlayerState');state.__dict__.update(globals())
exec(previous[previous.index('key_path='):previous.index('\nif args.restore_only:')],state.__dict__)
before=state.snapshot();(case/'State-Before.dpapi').write_bytes(state.crypt(json.dumps(before).encode()))
load=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
package=load(folder/'Package.json');build=load(folder/'Build.json')
exe=root/'Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe' if args.installed else Path(package['newPlayer'])
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(exe.parent/package['onlyChangedPackagedFile'])==build['afterSha256']
assert subprocess.check_output(['powershell','-NoProfile','-NonInteractive','-Command','@(Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue).Count'],text=True).strip()=='0','Do not test over another running game'
command=[str(exe),'-screen-width','1920','-screen-height','1080','-screen-fullscreen','0','-logFile',str(case/'Player.log'),'-loading-start-proof',str(case)]
if args.fresh:command.append('-loading-start-fresh')
if args.api=='d3d12':command.append('-force-d3d12')
assert not any(a.startswith('-neon-') for a in command),'Normal save API must remain enabled'
record=dict(case=args.case,exe=str(exe),managedAssemblySha256=build['afterSha256'],normalSaveApi=True,fresh=args.fresh,installed=args.installed,command=command,startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat())
process=None
try:
    if args.invalid_position:
        assert not args.fresh
        save=Path.home()/'AppData/LocalLow/DefaultCompany/NeonDistrictUnity/neon-district-save-v1.json'
        envelope=load(save);payload=json.loads(envelope['payload'])
        assert hashlib.sha256(envelope['payload'].encode()).hexdigest().lower()==envelope['sha256'].lower()
        # A valid, checksummed snapshot whose outside pose is high above ground;
        # the original SafeSurface must reject it and normal house recovery run.
        payload.update(insideVilla=False,hasVehiclePosition=True,vehicleX=-895.0,vehicleY=1000.0,vehicleZ=645.0,vehicleYaw=90.0)
        envelope['payload']=json.dumps(payload,separators=(',',':'),ensure_ascii=False)
        digest=hashlib.sha256(envelope['payload'].encode()).hexdigest()
        envelope['sha256']=digest.upper() if envelope['sha256'].isupper() else digest
        save.write_text(json.dumps(envelope,separators=(',',':'),ensure_ascii=False),encoding='utf-8')
        record['syntheticInvalidPositionWithOriginalProgress']=True
    process=subprocess.Popen(command,cwd=exe.parent,creationflags=subprocess.CREATE_NO_WINDOW);record['pid']=process.pid
    (case/'Actual-Process.json').write_text(json.dumps(record,indent=2)+'\n');print(json.dumps(dict(running=process.pid,case=args.case)),flush=True)
    record['exitCode']=process.wait(timeout=360)
    report=(case/'Real-Menu-Start.txt').read_text(encoding='utf-8-sig');record['report']=report
    assert record['exitCode']==0 and 'result=PASS' in report and 'normalSaveApi=True' in report,'Real menu action failed'
    log=(case/'Player.log').read_text(encoding='utf-8-sig',errors='replace')
    assert 'invoking '+('StartGarageNewGame' if args.fresh else 'LoadGarageSave') in log
    for bad in ['TypeLoadException','MissingMethodException','InvalidProgramException','NullReferenceException','WORLD LOADING FAILED']:assert bad not in log,bad
    if args.invalid_position:assert 'SAVED POSITION FALLBACK: keeping saved progress and starting at home' in log,'Unsafe position recovery was not exercised'
    record['passed']=True;print(report,flush=True)
except BaseException as error:record.update(passed=False,error=repr(error));raise
finally:
    if process is not None and process.poll() is None:
        process.terminate()
        try:process.wait(timeout=15)
        except subprocess.TimeoutExpired:process.kill();process.wait(timeout=15)
    record['stateRestoration']=state.restore(before)
    record['finishedUtc']=datetime.datetime.now(datetime.timezone.utc).isoformat()
    (case/'Actual-Process.json').write_text(json.dumps(record,indent=2)+'\n')
    print(json.dumps(dict(case=args.case,passed=record.get('passed',False),stateRestoration=record['stateRestoration'])),flush=True)
