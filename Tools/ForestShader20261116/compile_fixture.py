from pathlib import Path
import subprocess,json,datetime,hashlib
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
source=ROOT/'Assets/Editor/ForestShader20261116/NeonForestShaderCompatibilityValidation.cs'
lines=(ROOT/'Tools/RuntimePerf20261116/FixtureCompile.rsp').read_text().splitlines()
lines=[x for x in lines if not x.endswith('.pending.txt"') and not x.startswith('-out:')]
lines+=['-out:"'+str(HERE/'ForestShaderFixtureCompile.dll')+'"','"'+str(source)+'"']
rsp=HERE/'Compile.rsp';rsp.write_text('\n'.join(lines)+'\n')
command=['C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk/dotnet.exe','C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll','@'+str(rsp)]
with (HERE/'Compile.log').open('w') as log:p=subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
doc=dict(utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),exitCode=p.returncode,passed=p.returncode==0,sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(),scope='Actual new Editor fixture against real current Unity runtime/Editor references; no Unity/GPU/player/native proof executed')
(HERE/'Offline-Compile.json').write_text(json.dumps(doc,indent=2)+'\n');print(json.dumps(doc));raise SystemExit(p.returncode)
