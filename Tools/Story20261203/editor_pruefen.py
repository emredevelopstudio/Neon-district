# editor_pruefen.py <Ausgabeordner>
# Story 2026-12-03: kompiliert Assembly-CSharp und Assembly-CSharp-Editor so, wie der Unity-Editor es tut
# (Library/Bee-rsp-Dateien), ohne Unity zu starten. Dateien, die Unity seit dem letzten Kompilieren noch nicht kennt
# (neue .cs anderer Sitzungen), werden ergaenzt; der Editor bekommt das frisch kompilierte Assembly-CSharp.dll statt
# der alten Referenz-DLL. Aus dem Projektordner starten.
import sys, pathlib, subprocess

out = pathlib.Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
root = pathlib.Path('.')
dag = root / 'Library/Bee/artifacts/1900b0aE.dag'
unity = pathlib.Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
dotnet = unity / 'DotNetSdk/dotnet.exe'
csc = next((unity / 'DotNetSdk/sdk').glob('*/Roslyn/bincore/csc.dll'))
asm_dirs = [d.parent.relative_to(root).as_posix() + '/' for d in (root / 'Assets').rglob('*.asmdef')]


def compile(name, outdll, editor, swap=None):
    lines, listed, swapped = [], set(), 0
    for l in (dag / name).read_text(encoding='utf-8-sig').splitlines():
        if l.startswith('-out:'):
            l = '-out:"' + str(out / outdll) + '"'
        elif l.startswith(('-refout:', '-generatedfilesout', '-errorlog')):
            continue
        elif swap and l.startswith('-r:') and l.strip('"').endswith(('Assembly-CSharp.ref.dll', '/Assembly-CSharp.dll')):
            l = '-r:"' + str(swap) + '"'; swapped += 1
        k = l.strip('"').replace('\\', '/')
        if k.endswith('.cs'):
            if not (root / k).exists():
                continue
            listed.add(k)
        lines.append(l)
    added = 0
    for f in (root / 'Assets').rglob('*.cs'):
        q = f.relative_to(root).as_posix()
        if q in listed or q.startswith('Assets/Plugins/') or any(q.startswith(d) for d in asm_dirs):
            continue
        if ('/Editor/' in q) != editor:
            continue
        lines.append('"' + q + '"'); added += 1
    p = out / (outdll + '.rsp'); p.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    r = subprocess.run([str(dotnet), str(csc), '@' + str(p)], capture_output=True, text=True, cwd=str(root))
    errs = [x for x in r.stdout.splitlines() if ': error' in x]
    print(outdll, 'swap', swapped, '+files', added, 'exit', r.returncode, 'errors', len(errs))
    print('\n'.join(errs[:15]))
    return r.returncode


if compile('Assembly-CSharp.rsp', 'Assembly-CSharp.dll', False) == 0:
    sys.exit(compile('Assembly-CSharp-Editor.rsp', 'Assembly-CSharp-Editor.dll', True, swap=out / 'Assembly-CSharp.dll'))
sys.exit(1)
