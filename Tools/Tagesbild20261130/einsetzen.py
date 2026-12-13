"""Merge an export into the installed managed feature set (same procedure as
Tools/Umgebung/preserve_player.py, with the types of the 2026-11-30 light pass).

einsetzen.py <export> <work> <graft.exe> <unity export log> [--source-dll compiled.dll] [--dry]

The installed Assembly-CSharp.dll stays the base; only the listed types are taken
from the source assembly. Every changed method is printed for review. --dry stops
after the comparison and leaves the export untouched.
"""
from pathlib import Path
import argparse, hashlib, json, os, shutil, subprocess, tempfile

root = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("export", type=Path)
parser.add_argument("work", type=Path)
parser.add_argument("graft", type=Path)
parser.add_argument("log", type=Path)
parser.add_argument("--source-dll", type=Path)
parser.add_argument("--dry", action="store_true")
parser.add_argument("--types", default="NeonCityLighting,NeonGraphicsPresentation,NeonExposureMeter,NeonGameSettings,"
                    "NeonMapStreetLighting,NeonDayLandscape")
parser.add_argument("--note", default="Lichtdurchgang 30.11.2026: Tagesboden ohne Schwarzflaechen, Himmel und Tagesbelichtung abgesenkt, Spiegelung 0,85, Abendzustand (F10: Tag, Abend, Nacht).")
args = parser.parse_args()
export = args.export.resolve()
live = root / "Builds/OpenWorldWindows"
lab = args.work.resolve()
lab.mkdir(parents=True, exist_ok=True)
if export == live.resolve():
    raise ValueError("Separate export required")
data = Path("NeonDistrictOpenWorld_Data")
managed = data / "Managed"
assembly = managed / "Assembly-CSharp.dll"
info = Path("Build-Info.txt")
tool = args.graft.resolve()
types = [t for t in args.types.split(",") if t]


def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def put(source, dest):
    if dest.is_file() and os.path.samefile(source, dest):
        return
    dest.parent.mkdir(parents=True, exist_ok=True)
    f = tempfile.NamedTemporaryFile(dir=dest.parent, delete=False)
    f.close()
    shutil.copy2(source, f.name)
    os.replace(f.name, dest)


def graft(target, source, out, suffix, name):
    log = subprocess.run([tool, target, source, out, suffix, *types], env={**os.environ, "GRAFT_REFS": str(live / managed)},
                         capture_output=True, text=True, errors="replace")
    (lab / name).write_text(log.stdout + "\n" + log.stderr, encoding="utf8")
    log.check_returncode()
    return log.stdout.splitlines()


def stamp(folder):
    return {p.relative_to(folder).as_posix(): [p.stat().st_mtime_ns, p.stat().st_size] for p in folder.rglob("*")
            if p.is_file() and not any("BackUpThisFolder" in k for k in p.parts)}


assert "GRAFIK WINDOWS BUILD PASS:" in args.log.read_text(errors="replace")
baseline = stamp(live)
original = lab / "Export-original.dll"
if not original.exists():
    put(export / assembly, original)
source = args.source_dll.resolve() if args.source_dll else original
changes = graft(live / assembly, source, lab / "MitBestand.dll", "$lf1", "Export-Differenzen.txt")
for line in changes:
    if line.startswith(("~ body ", "+ method ", "+ type ", "- method ", "~ ")):
        print(line)
control = graft(lab / "MitBestand.dll", source, lab / "Kontrolle.dll", "$ck1", "Export-Kontrolle.txt")
if any(l.startswith(("~ body ", "+ method ", "+ type ")) for l in control):
    raise RuntimeError("Rueckvergleich: " + str(control))
print("Rueckvergleich ohne Abweichung. Quelle", sha(source), "Bestand", sha(live / assembly), "Ergebnis", sha(lab / "MitBestand.dll"))
if args.dry:
    raise SystemExit(0)
put(lab / "MitBestand.dll", export / assembly)
# Every external addition and all existing streaming overrides travel with the release.
for p in (live / data / "StreamingAssets").rglob("*"):
    if p.is_file():
        put(p, export / p.relative_to(live))
for p in (live / managed).glob("*"):
    if p.is_file() and p.name != "Assembly-CSharp.dll" and (p.name == "NeonCabinDonors.dll" or not (export / p.relative_to(live)).exists()):
        put(p, export / p.relative_to(live))
for f in (live / data).glob("*.json"):
    if f.name in ("ScriptingAssemblies.json", "RuntimeInitializeOnLoads.json"):
        put(f, export / data / f.name)
for rel in baseline:
    if rel == "Build-Info.txt" or (export / rel).is_file():
        continue
    put(live / rel, export / rel)
put(live / info, export / info)
with (export / info).open("a", encoding="utf-8") as f:
    f.write("\n" + args.note + "\n")
assert stamp(live) == baseline, "Hauptbuild wurde waehrend des Abgleichs geaendert"
(lab / "Installationsbasis.json").write_text(json.dumps(baseline), encoding="utf8")
print("Abgleich abgeschlossen. Eingesetzte Assembly", sha(live / assembly), "Kandidat", sha(export / assembly), flush=True)
