"""Testkopie des Hauptbuilds (grosse Dateien als Hardlink) mit ausgetauschten Managed-DLLs.
py -3.12 testkopie.py <Zielordner> <neue.dll> [<neue.dll> ...]
Jede neue DLL ersetzt die gleichnamige Datei in Managed/. Vorher wird der Link GELOEST (Datei geloescht, dann kopiert),
damit nie in die Datei des Hauptbuilds geschrieben wird."""
import os, shutil, sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
source = root / "Builds/OpenWorldWindows"
dst = Path(sys.argv[1]).resolve()
if dst.exists():
    shutil.rmtree(dst)

def copy_asset(src, target):
    if os.path.getsize(src) > 8 * 1024**2:
        os.link(src, target)
    else:
        shutil.copy2(src, target)

shutil.copytree(source, dst, copy_function=copy_asset, ignore=shutil.ignore_patterns("*BackUpThisFolder*"))
managed = dst / "NeonDistrictOpenWorld_Data/Managed"
for dll in sys.argv[2:]:
    target = managed / Path(dll).name
    if target.exists():
        target.unlink()
    shutil.copy2(dll, target)
    print("eingesetzt:", target.name, os.path.getsize(target))
print("Testkopie:", dst)
