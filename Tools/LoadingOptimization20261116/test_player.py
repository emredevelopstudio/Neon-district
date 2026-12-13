"""One real startup GPU case, with encrypted backup and exact player-state restoration."""
from pathlib import Path
import argparse,base64,ctypes,datetime,hashlib,json,subprocess,sys,winreg
from ctypes import wintypes

root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingOptimization20261116'
parser=argparse.ArgumentParser(__doc__);parser.add_argument('--case',required=True)
parser.add_argument('--control',action='store_true');parser.add_argument('--transition',action='store_true')
parser.add_argument('--api',choices=['default','d3d11','d3d12'],default='default')
parser.add_argument('--installed',action='store_true')
parser.add_argument('--cache-seed',default='optimized02')
parser.add_argument('--restore-only',action='store_true');args=parser.parse_args()
assert args.case.replace('-','').isalnum()
case=folder/'WindowsTests'/args.case
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
key_path=r'Software\DefaultCompany\NeonDistrictUnity'
save_root=Path.home()/'AppData/LocalLow/DefaultCompany/NeonDistrictUnity'

class Blob(ctypes.Structure):
    _fields_=[('cbData',wintypes.DWORD),('pbData',ctypes.POINTER(ctypes.c_ubyte))]
protect=ctypes.windll.crypt32.CryptProtectData
protect.argtypes=[ctypes.POINTER(Blob),wintypes.LPCWSTR,ctypes.POINTER(Blob),ctypes.c_void_p,ctypes.c_void_p,wintypes.DWORD,ctypes.POINTER(Blob)]
unprotect=ctypes.windll.crypt32.CryptUnprotectData
unprotect.argtypes=[ctypes.POINTER(Blob),ctypes.c_void_p,ctypes.POINTER(Blob),ctypes.c_void_p,ctypes.c_void_p,wintypes.DWORD,ctypes.POINTER(Blob)]
ctypes.windll.kernel32.LocalFree.argtypes=[ctypes.c_void_p]
def crypt(data,decrypt=False):
    buffer=ctypes.create_string_buffer(data);source=Blob(len(data),ctypes.cast(buffer,ctypes.POINTER(ctypes.c_ubyte)));dest=Blob()
    ok=unprotect(ctypes.byref(source),None,None,None,None,1,ctypes.byref(dest)) if decrypt else protect(ctypes.byref(source),'Neon loading test state',None,None,None,1,ctypes.byref(dest))
    if not ok:raise ctypes.WinError()
    try:return ctypes.string_at(dest.pbData,dest.cbData)
    finally:ctypes.windll.kernel32.LocalFree(dest.pbData)
def prefs():
    values={}
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER,key_path,0,winreg.KEY_READ) as key:
            for index in range(winreg.QueryInfoKey(key)[1]):
                name,value,kind=winreg.EnumValue(key,index)
                values[name]=dict(kind=kind,value=base64.b64encode(value).decode() if isinstance(value,bytes) else value,binary=isinstance(value,bytes))
    except FileNotFoundError:return dict(existed=False,values={})
    return dict(existed=True,values=values)
def snapshot():
    saves={}
    for name in ['neon-district-save-v1.json','neon-district-save-v1.json.bak']:
        p=save_root/name;saves[name]=dict(existed=p.exists(),data=base64.b64encode(p.read_bytes()).decode() if p.exists() else None)
    return dict(prefs=prefs(),saves=saves)
def restore(before):
    current=prefs();changed=0
    # Restore only test-changed values; the entire key is never deleted.
    if current!=before['prefs']:
        with winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER,key_path,0,winreg.KEY_SET_VALUE) as key:
            for name,row in before['prefs']['values'].items():
                if current['values'].get(name)!=row:
                    value=base64.b64decode(row['value']) if row['binary'] else row['value']
                    winreg.SetValueEx(key,name,0,row['kind'],value);changed+=1
            for name in current['values'].keys()-before['prefs']['values'].keys():winreg.DeleteValue(key,name);changed+=1
    for name,row in before['saves'].items():
        p=save_root/name
        if row['existed']:
            data=base64.b64decode(row['data'])
            if not p.exists() or p.read_bytes()!=data:p.write_bytes(data)
        elif p.exists():
            # Preserve unexpected new diagnostic save instead of discarding it.
            p.replace(case/('Unexpected-'+name))
    after=snapshot()
    assert after['prefs']['values']==before['prefs']['values'] and after['saves']==before['saves'],'Player state was not restored exactly'
    return dict(playerPrefsValuesRestoredExactly=True,saveFilesRestoredExactly=True,changedPreferenceValuesRestored=changed,wholeRegistryKeyDeleted=False)

if args.restore_only:
    before=json.loads(crypt((case/'State-Before.dpapi').read_bytes(),True))
    result=restore(before);(case/'State-Restoration.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8');print(json.dumps(result));sys.exit(0)

package=json.loads((folder/'Player-Package.json').read_text(encoding='utf-8-sig'))
exe=root/'Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe' if args.installed else Path(package['newPlayer'])
dll=exe.parent/package['onlyChangedPackagedFile']
assert sha(dll)==package['codeBuild']['newAssemblySha256']
case.mkdir(parents=True,exist_ok=True)
assert not (case/'Actual-Process.json').exists(),'Use a fresh case name'
before=snapshot();(case/'State-Before.dpapi').write_bytes(crypt(json.dumps(before).encode()))
cache=case/'PreloadCache.json'
if args.case.lower().startswith('warm'):
    assert args.cache_seed.replace('-','').isalnum()
    seed=folder/'WindowsTests'/args.cache_seed/'PreloadCache.json';assert seed.is_file()
    cache.write_bytes(seed.read_bytes())
else:assert not cache.exists(),'Cold case requires an absent app preload cache'
command=[str(exe),'-screen-width','1920','-screen-height','1080','-screen-fullscreen','0','-logFile',str(case/'Player.log'),
         '-neon-mute-audio','-neon-menu-preload-check','-neon-menu-proof',str(case)]
if args.api!='default':command.append('-force-'+args.api)
if args.control:command.append('-neon-preload-serial-control')
if args.transition:command.append('-neon-loading-transition-check')
record=dict(startedUtc=stamp(),command=command,exe=str(exe),managedAssemblySha256=sha(dll),case=args.case,serialControl=args.control,
            transition=args.transition,api=args.api,stateBackupEncryptedWithWindowsDpapi=True)
record['installedMainPlayer']=args.installed
process=None
try:
    process=subprocess.Popen(command,cwd=exe.parent,creationflags=subprocess.CREATE_NO_WINDOW)
    record['pid']=process.pid;(case/'Actual-Process.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(dict(phase='real-player-running',pid=process.pid,case=args.case,log=str(case/'Player.log'))),flush=True)
    code=process.wait(timeout=390);record.update(exitCode=code,finishedUtc=stamp())
    reports=list(case.glob('Windows-GPU-Vorladen*.txt'));assert len(reports)==1,'Missing unique actual GPU startup report'
    report=reports[0].read_text(encoding='utf-8-sig');assert 'result=PASS' in report and code==0,'Actual startup GPU gate failed'
    if args.transition:assert 'result=PASS' in (case/'Windows-Startuebergang.txt').read_text(encoding='utf-8-sig'),'Actual scene transition failed'
    log=(case/'Player.log').read_text(encoding='utf-8-sig',errors='replace')
    for bad in ['InvalidProgramException','TypeLoadException','MissingMethodException','WORLD LOADING FAILED','NullReferenceException']:
        assert bad not in log,'Runtime error: '+bad
    record.update(startupGpuPassed=True,report=report)
    print(report,flush=True)
except BaseException as error:
    record.update(failed=True,error=repr(error));raise
finally:
    if process is not None and process.poll() is None:
        process.terminate()
        try:process.wait(timeout=15)
        except subprocess.TimeoutExpired:process.kill();process.wait(timeout=15)
    restoration=restore(before);record['stateRestoration']=restoration
    (case/'State-Restoration.json').write_text(json.dumps(restoration,indent=2)+'\n',encoding='utf-8')
    (case/'Actual-Process.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(dict(phase='finished',case=args.case,passed=record.get('startupGpuPassed',False),stateRestoration=restoration)),flush=True)
