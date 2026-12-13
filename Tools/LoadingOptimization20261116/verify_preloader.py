"""Compile real changed code against local Unity APIs, then test its coroutine lifecycle with doubles."""
from pathlib import Path
import datetime, difflib, hashlib, json, subprocess

folder=Path(__file__).resolve().parent
root=folder.parents[1]
unity=Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
mono=unity/'MonoBleedingEdge/bin/mono.exe'
csc=unity/'MonoBleedingEdge/lib/mono/4.5/csc.exe'
framework=unity/'MonoBleedingEdge/lib/mono/unityjit-win32'
source=root/'Assets/Scripts/OpenWorld/NeonMenuPreloader.cs'
cache=root/'Assets/Scripts/OpenWorld/NeonMenuPreloadCache.cs'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
results=[]

def compile_and_run(name,sources,refs,execute=False):
    output=folder/(name+('.exe' if execute else '.dll'))
    args=['/nologo','/target:'+('exe' if execute else 'library'),'/langversion:preview','/nostdlib+',
          '/nowarn:0436','/out:"'+str(output)+'"']
    args += ['/reference:"'+str(p)+'"' for p in sorted(set(refs),key=str)]
    args += ['"'+str(p)+'"' for p in sources]
    rsp=folder/(name+'.rsp');rsp.write_text('\n'.join(args)+'\n',encoding='utf-8')
    proc=subprocess.run([str(mono),str(csc),'/noconfig','@'+str(rsp)],cwd=root,capture_output=True,text=True)
    row={'name':name,'compileExitCode':proc.returncode,'compilerOutput':proc.stdout+proc.stderr,
         'sources':[{'path':str(p.relative_to(root)),'sha256':sha(p)} for p in sources]}
    if execute and proc.returncode==0:
        run=subprocess.run([str(mono),str(output)],cwd=root,capture_output=True,text=True)
        row.update(runExitCode=run.returncode,output=run.stdout+run.stderr)
        if run.returncode==0:
            control=subprocess.run([str(mono),str(output),'-neon-menu-preload-check','-neon-preload-serial-control'],cwd=root,capture_output=True,text=True)
            row.update(controlExitCode=control.returncode,controlOutput=control.stdout+control.stderr)
            unarmed=subprocess.run([str(mono),str(output),'-neon-preload-serial-control'],cwd=root,capture_output=True,text=True)
            row.update(unarmedControlExitCode=unarmed.returncode,unarmedControlOutput=unarmed.stdout+unarmed.stderr)
    results.append(row);print(json.dumps(row,indent=2))
    return proc.returncode==0 and (not execute or row.get('runExitCode')==row.get('controlExitCode')==row.get('unarmedControlExitCode')==0)

base=[framework/'mscorlib.dll',framework/'System.dll',framework/'System.Core.dll',framework/'Facades/netstandard.dll']
project_refs=list((root/'Library/ScriptAssemblies').glob('*.dll'))
if not project_refs:
    # The Unity Library cache may be cleaned independently. Player managed
    # assemblies retain the same public production types needed by this check.
    managed=root/'Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/Managed'
    project_refs=[p for p in managed.glob('*.dll') if p.name=='Assembly-CSharp.dll' or p.name.startswith(('Unity.Render','Unity.ShaderGraph','Unity.Mathematics','Unity.Collections'))]
api=compile_and_run('ActualUnityApiCheck',[source,cache],base+list((unity/'Managed/UnityEngine').glob('*.dll'))+project_refs)
contract=compile_and_run('PreloaderContract',[source,folder/'PreloaderContract.cs'],base,True)
before=folder/'Before/NeonMenuPreloader.cs'
delta=''.join(difflib.unified_diff(before.read_text(encoding='utf-8-sig').splitlines(True),source.read_text(encoding='utf-8-sig').splitlines(True),fromfile='before/NeonMenuPreloader.cs',tofile='after/NeonMenuPreloader.cs'))
(folder/'NeonMenuPreloader.cs.diff').write_text(delta,encoding='utf-8')
proof={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'passed':api and contract,
       'scope':'Offline typecheck against installed Unity plus production coroutine scheduling/error/cleanup contract with synthetic IO/world/GPU. No real GPU, player startup, elapsed-time speedup or whole-world approval.',
       'sourceBeforeSha256':sha(before),'sourceAfterSha256':sha(source),'results':results}
(folder/'Verification.json').write_text(json.dumps(proof,indent=2)+'\n',encoding='utf-8')
raise SystemExit(0 if proof['passed'] else 1)
