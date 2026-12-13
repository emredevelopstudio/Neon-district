"""Swap the verified candidate into Builds/OpenWorldWindows; the previous player moves
to the backup folder. installieren.py <candidate> <comparison work folder> <backup folder>"""
import json
import os
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
candidate, lab, backup = (Path(a).resolve() for a in sys.argv[1:4])
live = root / "Builds/OpenWorldWindows"
tasks = subprocess.run(["tasklist"], capture_output=True, text=True).stdout
if any(name in tasks for name in ("NeonDistrictOpenWorld.exe", "Unity.exe")):
    raise SystemExit("Spiel oder Unity laeuft noch.")
if "ausliefern" in subprocess.run(["wmic", "process", "get", "CommandLine"], capture_output=True, text=True, errors="replace").stdout:
    raise SystemExit("Eine Auslieferung einer anderen Sitzung laeuft.")
baseline = json.loads((lab / "Installationsbasis.json").read_text(encoding="utf8"))
now = {p.relative_to(live).as_posix(): [p.stat().st_mtime_ns, p.stat().st_size] for p in live.rglob("*")
       if p.is_file() and not any("BackUpThisFolder" in k for k in p.parts)}
if now != baseline:
    changed = sorted(set(now.items() if False else [k for k in set(now) | set(baseline) if now.get(k) != baseline.get(k)]))[:10]
    raise SystemExit("Hauptbuild wurde seit dem Abgleich geaendert: " + str(changed))
if backup.exists():
    raise SystemExit("Sicherungsordner existiert bereits.")
for folder in (candidate / "NeonDistrictOpenWorld_Data/Managed",):
    if any((folder / name).exists() for name in ("DayProbe.dll", "LandscapeCapture.dll")):
        raise SystemExit("Kandidat enthaelt einen Beobachter.")
os.rename(live, backup)
os.rename(candidate, live)
print("Eingesetzt. Vorheriger Player:", backup)
