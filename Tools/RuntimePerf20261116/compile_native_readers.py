from pathlib import Path
import subprocess,json,datetime
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
lines=(HERE/'FixtureCompile.rsp').read_text().splitlines()
lines=[x for x in lines if not x.endswith('.pending.txt"') and not x.startswith('-out:')]
lines+=['-out:"'+str(HERE/'RuntimePerf.AllFixturesCompile.dll')+'"']
lines+=['"'+str(p)+'"' for p in sorted((ROOT/'Assets/Editor/RuntimePerf20261116').glob('*.cs'))]
rsp=HERE/'NativeReaderFixtureCompile.rsp'
rsp.write_text('\n'.join(lines)+'\n')
command=['C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk/dotnet.exe',
    'C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll','@'+str(rsp)]
with (HERE/'NativeReaderFixtureCompile.log').open('w') as log:
    p=subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
doc=dict(utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),exitCode=p.returncode,passed=p.returncode==0,
    scope='All3actualnativecache/canonicalreaderC#fixturescompiledagainstactualUnityreferencesandnewruntimecacheprototype;noUnity/playerexecution')
(HERE/'NativeReader-Offline-Compile.json').write_text(json.dumps(doc,indent=2)+'\n')
print(json.dumps(doc));raise SystemExit(p.returncode)
