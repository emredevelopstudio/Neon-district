"""Play a city sprint in the real game session (EventProbe.cs) in an isolated hard-link copy of the main build.

event_probe.py <Assembly-CSharp.dll> <output folder> [route id]

Same method as Tools/Polizei20261130/polizei_probe.sh: the copy gets its own product name (own save folder and
registry key), the owner's career save is only read (a copy with the car on the staging point of the route), and the
copy, the test profile and the registry key are removed afterwards.
"""
import hashlib
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time

root = Path(__file__).resolve().parents[2]
dll, out = Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve()
route_id = sys.argv[3] if len(sys.argv) > 3 else "ostachsenlauf"
main = root / "Builds/OpenWorldWindows"
copy = root.parent / "Buildkopien/Event-Probe-20261130/lauf"
iso = "NeonEventLoopQa01"
assert len(iso) == len("NeonDistrictUnity")
low = Path(os.environ["USERPROFILE"]) / "AppData/LocalLow/DefaultCompany"
profile, source = low / iso, low / "NeonDistrictUnity"
sdk = Path(r"C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Data\DotNetSdk")
csc = sorted(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))[0]


def cleanup():
    for folder in (copy, profile):
        if folder.is_dir() and folder.name in ("lauf", iso):
            shutil.rmtree(folder, ignore_errors=True)
    subprocess.run(["reg", "delete", rf"HKCU\Software\DefaultCompany\{iso}", "/f"], capture_output=True)


cleanup()
out.mkdir(parents=True, exist_ok=True)
copy.parent.mkdir(parents=True, exist_ok=True)
try:
    for folder, _, files in os.walk(main):
        target = copy / Path(folder).relative_to(main)
        target.mkdir(parents=True, exist_ok=True)
        for name in files:
            os.link(Path(folder) / name, target / name)
    (copy / "NeonDistrictOpenWorld.exe").rename(copy / "NeonEventQa.exe")
    (copy / "NeonDistrictOpenWorld_Data").rename(copy / "NeonEventQa_Data")
    data = copy / "NeonEventQa_Data"
    for name in ("Managed/Assembly-CSharp.dll", "RuntimeInitializeOnLoads.json", "ScriptingAssemblies.json", "globalgamemanagers", "app.info"):
        (data / name).unlink()
        shutil.copy2(main / "NeonDistrictOpenWorld_Data" / name, data / name)
    shutil.copy2(dll, data / "Managed/Assembly-CSharp.dll")
    refs = [f"-r:{data / 'Managed' / (n + '.dll')}" for n in ("mscorlib", "netstandard", "System", "System.Core", "UnityEngine", "UnityEngine.CoreModule",
                                                               "UnityEngine.PhysicsModule", "UnityEngine.ScreenCaptureModule")]
    subprocess.run([sdk / "dotnet.exe", csc, "-nologo", "-nostdlib", "-target:library", "-optimize+", "-nowarn:CS0618",
                    f"-out:{data / 'Managed/EventProbe.dll'}", *refs, Path(__file__).with_name("EventProbe.cs")], check=True)
    path = data / "RuntimeInitializeOnLoads.json"
    value = json.loads(path.read_text(encoding="utf-8-sig"))
    value["root"].append({"assemblyName": "EventProbe", "nameSpace": "", "className": "EventProbe", "methodName": "Install", "loadTypes": 0, "isUnityClass": False})
    path.write_text(json.dumps(value, separators=(",", ":")), encoding="utf-8")
    path = data / "ScriptingAssemblies.json"
    value = json.loads(path.read_text(encoding="utf-8-sig"))
    value["names"].append("EventProbe.dll"); value["types"].append(16)
    path.write_text(json.dumps(value, separators=(",", ":")), encoding="utf-8")
    for name in ("globalgamemanagers", "app.info"):
        raw = (data / name).read_bytes()
        (data / name).write_bytes(raw.replace(b"NeonDistrictUnity", iso.encode()))

    # Test profile: a copy of the career save with the car on the staging point of the route, no heat.
    book = json.loads((root / "Assets/Resources/StoryData/city_sprints.json").read_text(encoding="utf-8-sig"))
    route = next(r for r in book["routes"] if r["id"] == route_id)
    a, b = route["path"][0], route["path"][1]
    fx, fz = b["x"] - a["x"], b["z"] - a["z"]
    n = math.hypot(fx, fz); fx, fz = fx / n, fz / n
    profile.mkdir(parents=True, exist_ok=True)
    cache = source / "neon-menu-preparation-cache-v1.json"
    if cache.is_file():
        shutil.copy2(cache, profile / cache.name)
    env = json.loads((source / "neon-district-save-v1.json").read_text(encoding="utf-8-sig"))
    save = json.loads(env["payload"])
    save.update(insideVilla=False, hasVehiclePosition=True, vehicleX=a["x"] - fx * 14, vehicleY=0.83, vehicleZ=a["z"] - fz * 14,
                vehicleYaw=math.degrees(math.atan2(fx, fz)), hasWaypoint=False)
    owned = json.loads(save["ownedVehiclesJson"]); owned["nightHeat"] = {}
    save["ownedVehiclesJson"] = json.dumps(owned, separators=(",", ":"))
    payload = json.dumps(save, separators=(",", ":"))
    env.update(payload=payload, sha256=hashlib.sha256(payload.encode("utf-8")).hexdigest().upper())
    for target in (profile / "neon-district-save-v1.json", profile / "neon-district-save-v1.json.bak"):
        target.write_text(json.dumps(env, separators=(",", ":")), encoding="utf-8")
    subprocess.run(["reg", "copy", r"HKCU\Software\DefaultCompany\NeonDistrictUnity", rf"HKCU\Software\DefaultCompany\{iso}", "/s", "/f"], capture_output=True)

    log = out / "Player.log"
    started = time.time()
    try:
        subprocess.run([copy / "NeonEventQa.exe", "-muteaudio", "-force-d3d11", "-popupwindow", "-monitor", os.environ.get("NEON_PROBE_MONITOR", "2"), "-screen-fullscreen", "0",
                        "-screen-width", "1920", "-screen-height", "1080", "-logFile", log],
                       env={**os.environ, "NEON_EVENT_PROBE": str(out), "NEON_EVENT_ROUTE": route_id}, timeout=600)
    except subprocess.TimeoutExpired:
        print("TIMEOUT")
    print(f"Lauf {time.time() - started:.0f} s")
    text = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
    for line in text.splitlines():
        if "EVENTPROBE" in line or "Exception" in line:
            print(line[:420])
finally:
    cleanup()
