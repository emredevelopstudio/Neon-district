"""Compile the read-only observer against the chosen player and run an isolated copy."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import time
import tempfile

root = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("player", type=Path)
parser.add_argument("label", choices=["Vorher", "Nachher", "Hauptbuild", "Vorher-Details", "Nachher-Details", "Material-Details", "Hauptbuild-Nacht"])
parser.add_argument("--observer", type=Path, default=Path(__file__).with_name("FacadeCapture.cs"))
parser.add_argument("--work-root", type=Path, default=root.parent / "Buildkopien/Kerngrafik-20261129")
parser.add_argument("--output-root", type=Path, default=root / "Projektmaterial/Kerngrafik")
args = parser.parse_args()
source = args.player.resolve()
work = args.work_root.resolve() / args.label
output = args.output_root.resolve() / args.label
work.mkdir(parents=True, exist_ok=True)
output.mkdir(parents=True, exist_ok=True)
player = Path(tempfile.mkdtemp(prefix="run-",dir=work)) / "Player"


def copy_asset(src, dst):
    if os.path.getsize(src) > 8 * 1024**2:
        os.link(src, dst)
    else:
        shutil.copy2(src, dst)


if player.exists():
    raise SystemExit("Use a fresh observer directory to avoid measuring an earlier build.")
shutil.copytree(source, player, copy_function=copy_asset,
                ignore=shutil.ignore_patterns("*BackUpThisFolder*"))
data = player / "NeonDistrictOpenWorld_Data"
managed = data / "Managed"
name = args.observer.stem
sdk = Path("C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk")
compiler = next(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))
refs = [p for p in managed.glob("*.dll") if p.name.startswith(("Unity", "System", "Assembly-CSharp", "mscorlib", "netstandard"))]
rsp = work / "capture.rsp"
rsp.write_text("\n".join(["-nologo", "-nostdlib", "-target:library", "-optimize+",
                          f'-out:"{managed / (name+".dll")}"',
                          *(f'-r:"{ref}"' for ref in refs),
                          f'"{args.observer.resolve()}"']), encoding="utf-8")
subprocess.run([sdk/"dotnet.exe", compiler, "@"+str(rsp)], check=True)
for file in ["ScriptingAssemblies.json", "RuntimeInitializeOnLoads.json"]:
    path = data / file
    value = json.loads(path.read_text(encoding="utf-8-sig"))
    if file.startswith("Scripting"):
        if name+".dll" not in value["names"]:
            value["names"].append(name+".dll")
            value["types"].append(16)
    else:
        value["root"] = [r for r in value["root"] if r.get("assemblyName") != name]
        value["root"].append(dict(assemblyName=name, nameSpace="", className=name,
                                  methodName="Install", loadTypes=0, isUnityClass=False))
    path.write_text(json.dumps(value), encoding="utf-8")
log = output / "Player.log"
if log.is_file():
    shutil.copy2(log, player.parent/"Previous.log")
    log.unlink()
startup = subprocess.STARTUPINFO()
startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
# Present the game window without taking keyboard focus. A hidden D3D11 swapchain
# may stop rendering, which correctly fails the production loading gate.
startup.wShowWindow = 4
launcher=[]
if os.environ.get("NEON_FRAME_ARCHIVE"):
    archive=Path(os.environ["NEON_FRAME_ARCHIVE"]).resolve()
    archive.mkdir(parents=True,exist_ok=True)
    launcher=[os.environ["NEON_RENDERDOC_CMD"],"capture","--wait-for-exit","--working-dir",str(player)]
with subprocess.Popen([*launcher,player/"NeonDistrictOpenWorld.exe", "-neon-passanten", "-neon-mute-audio",
                       "-neon-skip-menu", "-force-d3d11", "-screen-fullscreen", "0", "-screen-width",
                       "1920", "-screen-height", "1080", "-logShaderCompilation", "-logFile", log],
                      cwd=player, env={**os.environ, "NEON_FACADE_OUTPUT": str(output), "NEON_CAPTURE_OUTPUT": str(output)},
                      startupinfo=startup) as proc:
    deadline = time.monotonic() + 2400
    while proc.poll() is None:
        time.sleep(3)
        lines = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        if "Exception:" in lines or time.monotonic() > deadline:
            proc.terminate()
            raise SystemExit("Player capture failed. See "+str(log))
    if proc.returncode or ("FACADE CAPTURE COMPLETE" if name=="FacadeCapture" else name+" COMPLETE") not in log.read_text(encoding="utf-8", errors="replace"):
        raise SystemExit("Incomplete capture. See "+str(log))
