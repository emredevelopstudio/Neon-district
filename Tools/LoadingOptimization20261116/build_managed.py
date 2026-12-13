"""Compile the loading source and construct a private managed player update.

Never changes the installed player. The type replacement must pass complete
non-loading IL/metadata preservation before it can be packaged or executed.
"""
from pathlib import Path
import hashlib,json,shutil,subprocess
root=Path(__file__).resolve().parents[2];f=root/'Tools/LoadingOptimization20261116'
u=Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
mono=u/'MonoBleedingEdge/bin/mono.exe';csc=u/'MonoBleedingEdge/lib/mono/4.5/csc.exe';cecil=u/'Managed/Unity.Cecil.dll'
parent=f/'ManagedBuilds';parent.mkdir(exist_ok=True)
index=1
while (parent/f'Attempt{index:02}').exists():index+=1
out=parent/f'Attempt{index:02}';out.mkdir()
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
source=root/'Assets/Scripts/OpenWorld/NeonMenuPreloader.cs'
proof=json.loads((f/'Verification.json').read_text(encoding='utf-8-sig'))
assert proof['passed'] and sha(source)==proof['sourceAfterSha256']
framework=u/'MonoBleedingEdge/lib/mono/unityjit-win32'
base=root/'Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/Managed'
refs=[framework/'mscorlib.dll',framework/'System.dll',framework/'System.Core.dll',framework/'Facades/netstandard.dll']
refs+=list((u/'Managed/UnityEngine').glob('*.dll'))
refs+=[p for p in base.glob('*.dll') if p.name=='Assembly-CSharp.dll' or p.name.startswith(('Unity.Render','Unity.ShaderGraph','Unity.Mathematics','Unity.Collections'))]
args=['/nologo','/target:library','/langversion:preview','/nostdlib+','/nowarn:0436','/out:"'+str(out/'LoadingCandidate.dll')+'"']
args+=['/reference:"'+str(p)+'"' for p in sorted(set(refs),key=str)]
sources=[source,root/'Assets/Scripts/OpenWorld/NeonMenuPreloadCache.cs']
args+=['"'+str(p)+'"' for p in sources]
rsp=out/'LoadingCandidate.rsp';rsp.write_text('\n'.join(args)+'\n',encoding='utf-8')
def run(command):
    result=subprocess.run(list(map(str,command)),cwd=root,capture_output=True,text=True)
    print(result.stdout+result.stderr,flush=True)
    if result.returncode:raise SystemExit(result.returncode)
run([mono,csc,'/noconfig','@'+str(rsp)])
run([mono,csc,'/nologo','/langversion:preview','/target:exe','/out:'+str(out/'LoadingAssemblyBuild.exe'),'/reference:'+str(cecil),f/'LoadingAssemblyBuild.cs'])
shutil.copy2(cecil,out/cecil.name)
base_dll=f/'Installed/Before/Assembly-CSharp.dll'
assert sha(base_dll)=='b71fb763894c0d1cd9abf4bed8a6f9cbc8b2c29e3208e391388075a4e68ce5df'
run([mono,out/'LoadingAssemblyBuild.exe',base_dll,out/'LoadingCandidate.dll',out/'Assembly-CSharp.dll',out/'Code-Preservation.txt',base])
record={'scope':'Compiled preloader and temporary loading-state ownership replacement in private copy of original Mono assembly; all other game IL/metadata required unchanged. Not a full Unity asset/world export.',
        'output':str(out/'Assembly-CSharp.dll'),'originalAssemblySha256':sha(base_dll),'newAssemblySha256':sha(out/'Assembly-CSharp.dll'),
        'sourceSha256':sha(source),'sourceHashes':{str(p.relative_to(root)):sha(p) for p in sources+[root/'Assets/Scripts/OpenWorld/NeonWorldLoading.cs']},'changedTypes':['NeonMenuPreloader','NeonWorldLoading'],'worldLoadingMethod':'Retain original compiled WorldLoading and add only runInBackground capture/hold/restore; no recompile of newer world dependencies. Exact normalized original IL/metadata preservation required.','preservationProof':str(out/'Code-Preservation.txt'),'installedPlayerChanged':False}
(out/'Build.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
(f/'ManagedBuild.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
print(json.dumps(record),flush=True)
