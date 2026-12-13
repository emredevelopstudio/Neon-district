"""Compile staged cache and fixture outside Assets; never publishes assemblies."""
from pathlib import Path
import subprocess,datetime,json,hashlib
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
unity=Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
dotnet=unity/'DotNetSdk/dotnet.exe';csc=unity/'DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll'
baseline=ROOT/'WorldRecovery20261116/NavigationRepair/NavigationOfflineCompile.rsp'
args=baseline.read_text(encoding='utf-8-sig').splitlines();output=HERE/'Assembly-CSharp.RuntimePerfCompile.dll'
stage=HERE/'NeonMapParcelFrontageBank.cs.pending.txt';original='Assets/Scripts/OpenWorld/NeonMapParcelFrontageBank.cs'
count=0
for i,line in enumerate(args):
    if line.lower().startswith('/out:'):args[i]='/out:"'+str(output)+'"'
    elif line.strip('"').replace('\\','/')==original:args[i]='"'+str(stage)+'"';count+=1
assert count==1
rsp=HERE/'RuntimeCompile.rsp';rsp.write_text('\n'.join(args)+'\n')
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
receipt=dict(startedUtc=stamp(),assetsChanged=False,nativeTestPassed=False,FPSMeasured=False)
def run(name,rsp):
    with (HERE/(name+'.log')).open('w') as f:
        p=subprocess.run([str(dotnet),str(csc),'@'+str(rsp)],cwd=ROOT,stdout=f,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW)
    receipt[name+'ExitCode']=p.returncode
    return p.returncode==0
ok=run('RuntimeCompile',rsp)
if ok:
    editor=ROOT/'Library/Bee/artifacts/1900b0aE.dag/Assembly-CSharp-Editor.rsp'
    refs=[]
    for line in editor.read_text(encoding='utf-8-sig').splitlines():
        if line.startswith(('-r:','-reference:')):
            if 'Assembly-CSharp.ref.dll' in line or line.endswith('Assembly-CSharp.dll"'):line='-r:"'+str(output)+'"'
            refs.append(line)
        elif line.startswith(('-define:','-langversion:','-nostdlib')):refs.append(line)
    refs+=['-target:library','-nologo','-warn:0','-out:"'+str(HERE/'RuntimePerfFixtureCompile.dll')+'"','-r:"'+str(ROOT/'Library/ScriptAssemblies/Assembly-CSharp-Editor.dll')+'"','"'+str(HERE/'NeonProducerHeaderCacheValidation.cs.pending.txt')+'"']
    er=HERE/'FixtureCompile.rsp';er.write_text('\n'.join(refs)+'\n');ok=run('FixtureCompile',er)
receipt.update(finishedUtc=stamp(),passed=ok,scope='Offline actual Unity-reference Roslyn compilation of staged runtime cache and native fixture only; no published assembly or Unity/player execution')
(HERE/'Offline-Compile.json').write_text(json.dumps(receipt,indent=2)+'\n')
print(json.dumps(receipt));raise SystemExit(0 if ok else 1)
