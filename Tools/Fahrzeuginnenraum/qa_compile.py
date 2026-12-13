"""qa_compile.py <out.dll> <Assembly-CSharp.dll> <Managed-Ordner> <quelle.cs>...
Kompiliert Testcode als eigene Assembly gegen eine fertige (eingesetzte/transplantierte) Assembly-CSharp."""
import sys, pathlib, subprocess
out, asm, managed = sys.argv[1], pathlib.Path(sys.argv[2]), pathlib.Path(sys.argv[3]); srcs = sys.argv[4:]
refs = [p for p in managed.glob('*.dll') if p.name != 'Assembly-CSharp.dll' and p.name != pathlib.Path(out).name] + [asm]
rsp = ['-target:library', '-nostdlib', '-noconfig', '-nologo', '-langversion:9', '-optimize+', '-out:"' + out + '"'] + ['-r:"' + str(r) + '"' for r in refs] + ['"' + s + '"' for s in srcs]
r = pathlib.Path(out).with_suffix('.rsp'); r.write_text('\n'.join(rsp) + '\n', encoding='utf-8')
unity = pathlib.Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
dotnet = unity / 'DotNetSdk/dotnet.exe'; csc = next((unity / 'DotNetSdk/sdk').glob('*/Roslyn/bincore/csc.dll'))
p = subprocess.run([str(dotnet), str(csc), '@' + str(r)], capture_output=True, text=True, encoding='cp850', errors='replace')
print('\n'.join(x for x in p.stdout.splitlines() if ': error' in x)[:4000]); print('exit', p.returncode); sys.exit(p.returncode)
