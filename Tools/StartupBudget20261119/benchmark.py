"""Exercise the real menu and shader gates with a private Unity player profile."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import winreg

folder = Path(__file__).resolve().parent
root = folder.parents[1]
installed = root / "Builds/OpenWorldWindows"
staged = root / "Builds/StartupBudgetProofWindows"
company, private_company, product = "DefaultCompany", "NeonBootLab26A", "NeonDistrictUnity"
local_low = Path.home() / "AppData/LocalLow"
save = local_low / company / product
private = local_low / private_company / product
data_name = "NeonDistrictOpenWorld_Data"
managed = Path(data_name) / "Managed/Assembly-CSharp.dll"
saves = ("neon-district-save-v1.json", "neon-district-save-v1.json.bak")
hashes = json.loads((folder / "Changes.json").read_text())

def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()

def prefs(profile):
    return f"Software\\{profile}\\{product}"

def stage():
    assert digest(installed / managed) == hashes["before"]
    staged.mkdir()
    for source in installed.rglob("*"):
        if not source.is_file():
            continue
        relative = source.relative_to(installed)
        target = staged / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        if relative.as_posix() in {f"{data_name}/resources.assets", f"{data_name}/resources.assets.resS"}:
            os.link(source, target)
            assert source.samefile(target)
        else:
            shutil.copy2(source, target)
    data = staged / data_name
    app_info = data / "app.info"
    assert app_info.read_text().splitlines() == [company, product]
    app_info.write_bytes(app_info.read_bytes().replace(company.encode(), private_company.encode(), 1))

    sys.path.insert(0, str(folder.parent / "StartupFast20261118/python"))
    import UnityPy
    from UnityPy.helpers.TypeTreeHelper import read_value, TypeTreeConfig
    from UnityPy.streams import EndianBinaryReader

    settings_file = data / "globalgamemanagers"
    obj, = (item for item in UnityPy.load(str(settings_file)).objects if item.type.name == "PlayerSettings")
    original = obj.get_raw_data()
    reader = EndianBinaryReader(original, endian="<")
    config = TypeTreeConfig(True, obj.assets_file, False)
    edits = {}
    for field in obj._get_typetree_node().m_Children:
        offset = reader.Position
        value = read_value(field, reader, config)
        if field.m_Name == "companyName":
            assert value == company and len(company) == len(private_company)
            edits[offset + 4] = (company.encode(), private_company.encode())
        if field.m_Name == "productName":
            assert value == product
        if field.m_Name == "runInBackground":
            assert field.m_ByteSize == 1 and original[offset] == int(value)
            edits[offset] = (bytes([value]), b"\1")
            break
    assert len(edits) == 2
    native = bytearray(settings_file.read_bytes())
    for offset, (before, after) in edits.items():
        offset += obj.byte_start
        assert native[offset:offset + len(before)] == before and len(before) == len(after)
        native[offset:offset + len(before)] = after
    settings_file.write_bytes(native)
    print("Private Windows player staged; save and preferences use " + private_company, flush=True)

def reset_private_profile(fresh):
    private.mkdir(parents=True, exist_ok=True)
    for name in saves:
        target = private / name
        if fresh:
            target.unlink(missing_ok=True)
        else:
            shutil.copy2(save / name, target)
            assert digest(save / name) == digest(target)
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, prefs(company)) as source:
        with winreg.CreateKey(winreg.HKEY_CURRENT_USER, prefs(private_company)) as target:
            for index in range(winreg.QueryInfoKey(target)[1] - 1, -1, -1):
                winreg.DeleteValue(target, winreg.EnumValue(target, index)[0])
            for index in range(winreg.QueryInfoKey(source)[1]):
                name, value, kind = winreg.EnumValue(source, index)
                winreg.SetValueEx(target, name, 0, kind, value)

def benchmark(label):
    baseline = label.startswith("Baseline")
    fresh = label.startswith("Fresh")
    case = folder / label
    case.mkdir()
    origin = folder / ("Before" if baseline else "Candidate") / managed.name
    shutil.copy2(origin, staged / managed)
    candidate = digest(staged / managed)
    assert candidate == hashes["before" if baseline else "after"]
    original_saves = {name: digest(save / name) for name in saves}
    reset_private_profile(fresh)
    exe = staged / "NeonDistrictOpenWorld.exe"
    log = case / "Player.log"
    report = case / "Real-Menu-Start.txt"
    command = [str(exe), "-screen-width", "1920", "-screen-height", "1080", "-screen-fullscreen", "0",
               "-logFile", str(log), "-loading-start-proof", str(case), "-loading-startup-chunk-profile"]
    if fresh:
        command += ["-loading-start-fresh", "-force-d3d12"]
    result = {"passed": False, "candidate": candidate, "clone": private_company}
    markers = {"processToMenuActionSeconds": "REAL MENU START CHECK: invoking ",
               "processToShaderGateSeconds": "WORLD SHADER WARMUP PASS:",
               "processToWorldGateSeconds": "WORLD LOADING READY:",
               "processToPlayableSeconds": "REAL MENU START CHECK result=PASS"}
    started = time.perf_counter()
    process = subprocess.Popen(command, cwd=exe.parent)
    print(f"{label} process {process.pid}", flush=True)
    try:
        while True:
            elapsed = time.perf_counter() - started
            content = log.read_text(encoding="utf-8-sig", errors="replace") if log.exists() else ""
            for key, marker in markers.items():
                if key not in result and marker in content:
                    result[key] = round(elapsed, 2)
                    print(f"{label} {key} {result[key]}", flush=True)
            if process.poll() is not None:
                break
            if elapsed > 220:
                raise TimeoutError("Private player did not complete startup")
            time.sleep(.15)
        values = dict(line.split("=", 1) for line in report.read_text().splitlines())
        result["report"] = values
        assert process.returncode == 0 and values["result"] == "PASS"
        assert values["normalSaveApi"] == "True" and values["missing"] == "0"
        assert values["worldShadersReady"] == values["vegetationShadersReady"] == "True"
        action = "StartGarageNewGame; validSave=False" if fresh else "LoadGarageSave; validSave=True"
        assert "REAL MENU START CHECK: invoking " + action in content
        assert content.count("WORLD LOADING READY:") == 1 and "VEGETATION WARMUP PASS" in content
        assert not any(message in content for message in ["WORLD LOADING FAILED", "MissingMethodException", "InvalidProgramException", "TypeLoadException", "Shader error"])
        warmup = re.search(r"WORLD SHADER WARMUP PASS: (.*)", content)[1]
        assert "missingNativeBanks=0" in warmup and "GPU readback complete" in warmup
        passes = int(re.search(r"passes=(\d+)", warmup)[1])
        layouts = int(re.search(r"materialLayouts=(\d+)", warmup)[1])
        batch = 12 if baseline else 32
        assert passes == ((layouts + batch - 1) // batch) * 3
        result["shaderWarmup"] = warmup
        assert all(digest(save / name) == original_saves[name] for name in saves)
        result["originalSavesMatch"] = True
        result["passed"] = True
    finally:
        if process.poll() is None:
            process.terminate()
            process.wait(timeout=15)
        (case / "Result.json").write_text(json.dumps(result, indent=2) + "\n")
        print(json.dumps(result, indent=2), flush=True)

def install(continue_case, fresh_case, baseline_case):
    reports = [json.loads((folder / case / "Result.json").read_text())
               for case in (continue_case, fresh_case, baseline_case)]
    assert all(report["passed"] and report["originalSavesMatch"] for report in reports)
    continued, new_game, baseline = reports
    assert continued["candidate"] == new_game["candidate"] == hashes["after"]
    assert baseline["candidate"] == hashes["before"]
    assert continued["report"]["fresh"] == baseline["report"]["fresh"] == "False"
    assert new_game["report"]["fresh"] == "True"
    assert continued["processToPlayableSeconds"] < baseline["processToPlayableSeconds"]
    game_processes = subprocess.check_output([
        "powershell", "-NoProfile", "-NonInteractive", "-Command",
        "Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Path",
    ], text=True)
    executable = installed / "NeonDistrictOpenWorld.exe"
    assert str(executable).casefold() not in game_processes.casefold(), "Close the standard player before updating"
    target = installed / managed
    backup = folder / "Before" / managed.name
    candidate = folder / "Candidate" / managed.name
    assert digest(target) == digest(backup) == hashes["before"]
    assert digest(candidate) == hashes["after"]
    assert (folder / "Candidate/Code-Preservation.txt").read_text().startswith("PASS.")
    previous = {p.relative_to(installed).as_posix(): (p.stat().st_size, p.stat().st_mtime_ns)
                for p in installed.rglob("*") if p.is_file() and p != target}
    temporary = target.with_suffix(".startup-budget-tmp")
    with temporary.open("xb") as stream:
        stream.write(candidate.read_bytes())
    assert digest(temporary) == hashes["after"]
    assert digest(target) == hashes["before"]
    os.replace(temporary, target)
    assert digest(target) == hashes["after"]
    current = {p.relative_to(installed).as_posix(): (p.stat().st_size, p.stat().st_mtime_ns)
               for p in installed.rglob("*") if p.is_file() and p != target}
    assert current == previous, "Other player files changed during installation"
    (folder / "Installed.json").write_text(json.dumps({"assembly": str(target), "rollback": str(backup),
       "sha256": hashes["after"], "otherFilesUnchanged": len(current), "benchmarks": reports}, indent=2) + "\n")
    print(f"Windows startup update installed. Other player files unchanged: {len(current)}.")

parser = argparse.ArgumentParser()
parser.add_argument("--stage", action="store_true")
parser.add_argument("--install", nargs=3, metavar=("CONTINUE", "FRESH", "BASELINE"))
parser.add_argument("cases", nargs="*")
args = parser.parse_args()
if args.stage:
    stage()
for label in args.cases:
    assert re.fullmatch(r"(?:Continue|Fresh|Baseline)[a-zA-Z0-9]*", label)
    benchmark(label)
if args.install:
    install(*args.install)
