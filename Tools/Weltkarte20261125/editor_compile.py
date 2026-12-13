"""Editor-Kompilierprobe (Assembly-CSharp + Assembly-CSharp-Editor) mit den vorbereiteten Dateien, ohne Unity."""
import pathlib, subprocess, sys
S = pathlib.Path(sys.argv[1]); root = pathlib.Path(sys.argv[2])
stage = S / 'stage/main'
over = {('Assets/Scripts/OpenWorld/' + f.name): f for f in stage.glob('*.cs')}
extra = list((stage / 'new').glob('*.cs'))
unity = pathlib.Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
dotnet = unity / 'DotNetSdk/dotnet.exe'; csc = next((unity / 'DotNetSdk/sdk').glob('*/Roslyn/bincore/csc.dll'))
out = S / 'out-editor'; out.mkdir(exist_ok=True)
asmdefs = [d.parent.relative_to(root).as_posix() + '/' for d in (root / 'Assets').rglob('*.asmdef')]
def run(name, editor):
    src = (root / f'Library/Bee/artifacts/1900b0aE.dag/{name}.rsp').read_text(encoding='utf-8-sig').splitlines()
    lines = []; listed = set()
    for l in src:
        if l.startswith('-out:'): l = f'-out:"{out / (name + ".dll")}"'
        elif l.startswith('-refout:') or l.startswith('-generatedfilesout') or l.startswith('/analyzerconfig') or l.startswith('-analyzer'): continue
        elif editor and (l.startswith('-r:') or l.startswith('-reference:')) and pathlib.Path(l.split(':', 1)[1].strip('"')).name in ('Assembly-CSharp.ref.dll', 'Assembly-CSharp.dll'):
            l = f'-r:"{out / "Assembly-CSharp.dll"}"'
        k = l.strip('"')
        if k.endswith('.cs'):
            kk = k.replace(chr(92), '/'); listed.add(kk)
            if not (root / kk).exists(): continue
            if kk in over: l = f'"{over[kk]}"'
        lines.append(l)
    for f in (root / 'Assets').rglob('*.cs'):
        q = f.relative_to(root).as_posix()
        if ('/Editor/' in q) != editor or q.startswith('Assets/Plugins/') or q in listed or any(q.startswith(d) for d in asmdefs): continue
        lines.append(f'"{over.get(q, q)}"')
    if not editor: lines += [f'"{f}"' for f in extra]
    rsp = out / (name + '.rsp'); rsp.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    p = subprocess.run([str(dotnet), str(csc), '@' + str(rsp)], capture_output=True, text=True, cwd=str(root), encoding='utf-8', errors='replace')
    err = [x for x in p.stdout.splitlines() if ': error' in x]
    warn = [x for x in p.stdout.splitlines() if ': warning' in x and any(n in x for n in ('NeonWorldMap', 'NeonMapIcons', 'NeonMapMesh', 'Weltkarte'))]
    print(name, 'exit', p.returncode, 'errors', len(err), 'map warnings', len(warn))
    print('\n'.join((err + warn)[:12]))
run('Assembly-CSharp', False)
run('Assembly-CSharp-Editor', True)
