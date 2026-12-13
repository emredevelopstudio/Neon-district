"""Time the actual menu action and restore the user's state after each run."""
from pathlib import Path
import argparse
import base64
import ctypes
from ctypes import wintypes
import hashlib
import json
import re
import subprocess
import time
import types
import winreg

folder = Path(__file__).resolve().parent
root = folder.parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("case", choices=["Baseline", "Continue", "Fresh", "Installed"])
parser.add_argument("--rebased", action="store_true")
parser.add_argument("--chunk-startup", action="store_true")
args = parser.parse_args()
if args.rebased:
    folder = folder / "Rebased"
if args.chunk_startup:
    folder = folder.with_name("StartupChunks20261119")
    if args.case != "Baseline":
        proof = (folder / "Candidate/Code-Preservation.txt").read_text()
        assert "indoor checkpoint reach" in proof, "The next test requires the indoor checkpoint change."
case = folder / args.case
installed = args.case == "Installed"
fresh = args.case == "Fresh"
baseline = args.case == "Baseline"
test_player = "StartupChunksTestWindows" if args.chunk_startup else "StartupFastTestWindows"
exe = root / "Builds" / ("OpenWorldWindows" if installed else test_player) / "NeonDistrictOpenWorld.exe"
data = exe.with_name("NeonDistrictOpenWorld_Data")
files = json.loads((folder / "Changes.json").read_text())
for relative, hashes in files.items():
    assert hashlib.sha256((data / relative).read_bytes()).hexdigest() == hashes["after"]

result = subprocess.check_output([
    "powershell", "-NoProfile", "-NonInteractive", "-Command",
    "(Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue | Measure-Object).Count",
], text=True)
assert result.strip() == "0", "A game process is already running. Do not share save/preferences across processes."
case.mkdir(exist_ok=True)
assert not any(case.iterdir()), "Use an empty test output directory."

previous = (root / "Tools/LoadingOptimization20261116/test_player.py").read_text()
state = types.ModuleType("StartupPlayerState")
state.__dict__.update(globals())
start = previous.index("key_path=")
end = previous.index("\nif args.restore_only:")
exec(previous[start:end], state.__dict__)
before = state.snapshot()
cache = state.save_root / "neon-menu-preparation-cache-v1.json"
cache_before = cache.read_bytes() if cache.exists() else None
(case / "State-Before.dpapi").write_bytes(state.crypt(json.dumps(before).encode()))

command = [
    str(exe), "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "0",
    "-logFile", str(case / "Player.log"), "-loading-start-proof", str(case),
]
if fresh:
    command.extend(["-loading-start-fresh", "-force-d3d12"])
if args.chunk_startup:
    command.append("-loading-startup-chunk-profile")
    if baseline:
        command.append("-loading-full-startup-ring")
elif baseline:
    command.append("-loading-full-menu-preparation")
record = {"passed": False, "case": args.case, "candidate": files["Managed/Assembly-CSharp.dll"]["after"],
          "splash": hashlib.sha256((data / "globalgamemanagers").read_bytes()).hexdigest(), "startedGame": str(exe)}
process = None
try:
    launched = time.perf_counter()
    process = subprocess.Popen(command, cwd=exe.parent, creationflags=subprocess.CREATE_NO_WINDOW)
    print(f"{args.case} player pid {process.pid}", flush=True)
    log = case / "Player.log"
    report = case / "Real-Menu-Start.txt"
    while process.poll() is None:
        if time.perf_counter() - launched > 345:
            raise TimeoutError("Player did not complete the world readiness check")
        if "processToMenuActionSeconds" not in record and log.exists():
            content = log.read_text(encoding="utf-8-sig", errors="replace")
            if "REAL MENU START CHECK: invoking" in content:
                record["processToMenuActionSeconds"] = round(time.perf_counter() - launched, 2)
        if "processToPlayableSeconds" not in record and report.exists() and "result=PASS" in report.read_text():
            record["processToPlayableSeconds"] = round(time.perf_counter() - launched, 2)
        time.sleep(.15)
    record["exitCode"] = process.returncode
    report_values = dict(line.split("=", 1) for line in report.read_text(encoding="utf-8-sig").splitlines())
    content = log.read_text(encoding="utf-8-sig", errors="replace")
    record["report"] = report_values
    assert process.returncode == 0 and report_values["result"] == "PASS"
    assert report_values["normalSaveApi"] == "True" and report_values["missing"] == "0"
    assert report_values["worldShadersReady"] == report_values["vegetationShadersReady"] == "True"
    assert "REAL MENU START CHECK: invoking " + ("StartGarageNewGame" if fresh else "LoadGarageSave; validSave=True") in content
    full_menu = baseline and not args.chunk_startup
    assert ("MENU PRELOAD READY" in content) == full_menu
    assert content.count("WORLD LOADING READY") == (2 if full_menu else 1)
    assert "WORLD SHADER WARMUP PASS" in content and "VEGETATION WARMUP PASS" in content
    for bad in ("WORLD LOADING FAILED", "MissingMethodException", "InvalidProgramException", "TypeLoadException"):
        assert bad not in content, bad
    if args.chunk_startup:
        sections = content.split("REAL MENU START CHECK: invoking ", 1)
        for label, section in zip(("initial", "reload"), sections):
            samples = re.findall(r"STREAM PROFILE BUILD: chunk=(\d+),(\d+); startup=True; buildMs=([\d.,]+)", section)
            assert samples and (len(samples) == 9 if baseline else len(samples) <= 4), samples
            record[label + "ChunkCount"] = len(samples)
            record[label + "ChunkSeconds"] = round(sum(float(ms.replace(",", ".")) for _, _, ms in samples) / 1000, 3)
    record["passed"] = True
finally:
    if process is not None and process.poll() is None:
        process.terminate()
        process.wait(timeout=15)
    record["stateRestoration"] = state.restore(before)
    if cache_before is not None and (not cache.exists() or cache.read_bytes() != cache_before):
        cache.write_bytes(cache_before)
    elif cache_before is None and cache.exists():
        cache.replace(case / "GeneratedPreloadCache.json")
    (case / "Result.json").write_text(json.dumps(record, indent=2) + "\n")
    print(json.dumps(record), flush=True)
