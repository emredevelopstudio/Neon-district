"""Player Assembly-CSharp.dll aus der Editor-rsp eines Projekts (ohne Unity).
python player_compile.py <out-dir> <project root> <build Managed dir> [rel=override ...] [+extra.cs ...]
Editor-Defines/-Referenzen raus, Engine-Referenzen aus dem Managed-Ordner des Builds.
Skripte in Ordnern mit eigener .asmdef gehoeren in eigene Assemblies und werden uebersprungen.
Wie NeonGrafikBuild.Run enthaelt die DLL den lokalen Entwicklermodus (NEON_LOCAL_DEVELOPER, seit 28.11.2026).
Die Umgebungsvariable NEON_PLAYER_DEFINES ersetzt diese Liste (Semikolon-getrennt, leer = ohne)."""
import subprocess, sys, pathlib, re, os
MAIN_BUILD_DEFINES = [d for d in os.environ.get('NEON_PLAYER_DEFINES', 'NEON_LOCAL_DEVELOPER').split(';') if d]
S = pathlib.Path(sys.argv[1]); root = pathlib.Path(sys.argv[2]); managed = pathlib.Path(sys.argv[3])
overrides = {}; extra = []
for arg in sys.argv[4:]:
    if arg.startswith('+'): extra.append(arg[1:]); continue
    a, b = arg.split('=', 1); overrides[a.replace(chr(92), '/')] = pathlib.Path(b)
src = (root / 'Library/Bee/artifacts/1900b0aE.dag/Assembly-CSharp.rsp').read_text(encoding='utf-8-sig').splitlines()
have = {p.name.lower(): p for p in managed.glob('*.dll')}
out = []; listed = set()
for l in src:
    if l.startswith('-out:'):
        l = '-out:"' + str(S / 'Assembly-CSharp.dll') + '"'
    elif l.startswith('-refout:') or l.startswith('-generatedfilesout'):
        continue
    elif l.startswith('-r:') or l.startswith('-reference:'):
        path = l.split(':', 1)[1].strip('"'); name = pathlib.Path(path).name.lower()
        if name in have: l = '-r:"' + str(have[name]) + '"'
        elif 'unityeditor' in name or '.editor' in name: continue
        elif 'Unity/Hub/Editor' in path.replace(chr(92), '/') and 'NetStandard' not in path and 'MonoBleedingEdge' not in path: continue
    elif l.startswith('-define:'):
        defs = [d for d in l[len('-define:'):].split(';') if d and not d.startswith('UNITY_EDITOR') and d != 'ENABLE_UNITY_COLLECTIONS_CHECKS']
        defs += [d for d in MAIN_BUILD_DEFINES if d not in defs]
        if not defs: continue
        l = '-define:' + ';'.join(defs)
    k = l.strip('"')
    if k.endswith('.cs'):
        kk = k.replace(chr(92), '/'); listed.add(kk)
        if kk in overrides: l = '"' + str(overrides[kk]) + '"'
    out.append(l)
asm_dirs = [d.parent.relative_to(root).as_posix() + '/' for d in (root / 'Assets').rglob('*.asmdef')]
for f in (root / 'Assets').rglob('*.cs'):
    q = f.relative_to(root).as_posix()
    if '/Editor/' in q or q.startswith('Assets/Plugins/') or q in listed or any(q.startswith(d) for d in asm_dirs): continue
    out.append('"' + str(overrides.get(q, q)) + '"')
for q in overrides:
    if not (root / q).exists(): out.append('"' + str(overrides[q]) + '"')   # neue Dateien aus anderen Projekten
for e in extra: out.append('"' + e + '"')
S.mkdir(parents=True, exist_ok=True)
(S / 'player.rsp').write_text('\n'.join(out) + '\n', encoding='utf-8')
unity = pathlib.Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
dotnet = unity / 'DotNetSdk/dotnet.exe'; csc = next((unity / 'DotNetSdk/sdk').glob('*/Roslyn/bincore/csc.dll'))
p = subprocess.run([str(dotnet), str(csc), '@' + str(S / 'player.rsp')], capture_output=True, text=True, cwd=str(root))
print('\n'.join(x for x in p.stdout.splitlines() if ': error' in x)[:3000]); print('exit', p.returncode)
sys.exit(p.returncode)
