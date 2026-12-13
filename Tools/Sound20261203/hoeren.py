"""Listen to a real game start: private hard-link copy of a player + StartListenProbe, WITH sound, plus a WASAPI loopback
recording of the default output. Backs up and restores the PC save (LocalLow folder + HKCU registry key).
py -3.12 hoeren.py <player dir> <label> [seconds] [observer.cs] [player args...]
With an observer that needs -neon-passanten (diagnostic run, no saving) pass it as player arg."""
import json, os, shutil, subprocess, sys, tempfile, time
from pathlib import Path

root = Path(__file__).resolve().parents[2]
source = Path(sys.argv[1]).resolve(); label = sys.argv[2]; seconds = int(sys.argv[3]) if len(sys.argv) > 3 else 300
observer = Path(sys.argv[4]).resolve() if len(sys.argv) > 4 else Path(__file__).with_name("StartListenProbe.cs")
extra = sys.argv[5:]
work = root.parent / "Buildkopien/Sound-20261203/hoeren" / label
out = root / "Projektmaterial/Sound20261203" / label
work.mkdir(parents=True, exist_ok=True); out.mkdir(parents=True, exist_ok=True)
rec = root.parent / "Buildkopien/Sound-20261203/looprec/looprec.exe"

# 1. back up the PC save
save = Path(os.environ["USERPROFILE"]) / "AppData/LocalLow/DefaultCompany/NeonDistrictUnity"
backup = work / "save-backup"
if backup.exists(): shutil.rmtree(backup)
shutil.copytree(save, backup / "LocalLow", ignore=shutil.ignore_patterns("Player*.log"))
reg = backup / "registry.reg"
subprocess.run(["reg", "export", r"HKCU\Software\DefaultCompany\NeonDistrictUnity", str(reg), "/y"], check=True, capture_output=True)

def copy_asset(src, dst):
    if os.path.getsize(src) > 8 * 1024**2: os.link(src, dst)
    else: shutil.copy2(src, dst)

player = Path(tempfile.mkdtemp(prefix="run-", dir=work)) / "Player"
shutil.copytree(source, player, copy_function=copy_asset, ignore=shutil.ignore_patterns("*BackUpThisFolder*"))
data = player / "NeonDistrictOpenWorld_Data"; managed = data / "Managed"
# Optional test overrides (never written through hard links into the source player):
#  HOEREN_ASSEMBLY = a grafted Assembly-CSharp.dll, HOEREN_EFFEKTE = folder of loose effect WAVs.
if os.environ.get("HOEREN_ASSEMBLY"):
    target = managed / "Assembly-CSharp.dll"; target.unlink(); shutil.copy2(os.environ["HOEREN_ASSEMBLY"], target)
if os.environ.get("HOEREN_EFFEKTE"):
    fx = data / "StreamingAssets/VehicleAudio/Effekte"; fx.mkdir(parents=True, exist_ok=True)
    for wav in Path(os.environ["HOEREN_EFFEKTE"]).glob("*.*"):
        dst = fx / wav.name
        if dst.exists(): dst.unlink()
        shutil.copy2(wav, dst)
obs = observer; name = obs.stem
sdk = Path("C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk")
compiler = next(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))
refs = [p for p in managed.glob("*.dll") if p.name.startswith(("Unity", "System", "Assembly-CSharp", "mscorlib", "netstandard"))]
rsp = work / "probe.rsp"
rsp.write_text("\n".join(["-nologo", "-nostdlib", "-target:library", "-optimize+", "-nowarn:CS0618,CS8321",
                          f'-out:"{managed / (name + ".dll")}"', *(f'-r:"{r}"' for r in refs), f'"{obs}"']), encoding="utf-8")
subprocess.run([sdk / "dotnet.exe", compiler, "@" + str(rsp)], check=True)
for file in ["ScriptingAssemblies.json", "RuntimeInitializeOnLoads.json"]:
    path = data / file; value = json.loads(path.read_text(encoding="utf-8-sig"))
    if file.startswith("Scripting"):
        if name + ".dll" not in value["names"]: value["names"].append(name + ".dll"); value["types"].append(16)
    else:
        value["root"] = [r for r in value["root"] if r.get("assemblyName") != name]
        value["root"].append(dict(assemblyName=name, nameSpace="", className=name, methodName="Install", loadTypes=0, isUnityClass=False))
    path.write_text(json.dumps(value), encoding="utf-8")

log = out / "Player.log"
if log.exists(): log.unlink()
recorder = subprocess.Popen([str(rec), str(out / "aufnahme.wav"), str(seconds)])
time.sleep(1.0)
try:
    game = subprocess.run([player / "NeonDistrictOpenWorld.exe", "-popupwindow", "-monitor", "1", "-screen-fullscreen", "0",
                           "-screen-width", "1920", "-screen-height", "1080", "-logFile", log, *extra],
                          cwd=player, env={**os.environ, "NEON_LISTEN": "1", "NEON_CAPTURE_OUTPUT": str(out)}, timeout=seconds + 30)
    print("game exit", game.returncode)
finally:
    recorder.wait(timeout=seconds + 60)
    # 3. restore the PC save exactly
    for entry in save.iterdir():
        if entry.name.startswith("Player") and entry.suffix == ".log": continue
        shutil.rmtree(entry) if entry.is_dir() else entry.unlink()
    shutil.copytree(backup / "LocalLow", save, dirs_exist_ok=True)
    subprocess.run(["reg", "delete", r"HKCU\Software\DefaultCompany\NeonDistrictUnity", "/f"], capture_output=True)
    subprocess.run(["reg", "import", str(reg)], check=True, capture_output=True)
    shutil.rmtree(player.parent, ignore_errors=True)
    print("save restored; recording:", out / "aufnahme.wav")
