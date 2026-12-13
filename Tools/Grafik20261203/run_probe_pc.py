"""Grafik 2026-12-03: copy of Tools/Tagesbild20261130/run_probe.py with --file rel=src (replace files in the
private copy, e.g. a new StreamingAssets/NeonStreet/neonshaders) and monitor 1 as default.

Compile an observer against a player, run it in an isolated hard-link copy.

Same loader as Tools/Kerngrafik/capture.py, with two differences needed since a
2560x1080 monitor became the primary display: the window is borderless (a framed
1920x1080 client no longer fits) and it opens on the laptop panel (-monitor 2).
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

root = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("player", type=Path)
parser.add_argument("label")
parser.add_argument("--observer", type=Path, default=Path(__file__).parents[1] / "Tagesbild20261130" / "DayProbe.cs")
parser.add_argument("--work-root", type=Path, default=root.parent / "Buildkopien/Tagesbild-20261130")
parser.add_argument("--output-root", type=Path, default=root / "Projektmaterial/Tagesbild")
parser.add_argument("--monitor", default=os.environ.get("NEON_PROBE_MONITOR", "1"))
parser.add_argument("--timeout", type=int, default=2700)
parser.add_argument("--assembly", type=Path, help="Assembly-CSharp.dll to run in the private copy instead of the installed one")
parser.add_argument("--file", action="append", default=[], help="rel=src: replace a file of the private copy (rel to the player folder)")
parser.add_argument("extra", nargs="*", help="additional player arguments")
args = parser.parse_args()
source = args.player.resolve()
work = args.work_root.resolve() / args.label
output = args.output_root.resolve() / args.label
work.mkdir(parents=True, exist_ok=True)
output.mkdir(parents=True, exist_ok=True)
player = Path(tempfile.mkdtemp(prefix="run-", dir=work)) / "Player"


def copy_asset(src, dst):
    if os.path.getsize(src) > 8 * 1024**2:
        os.link(src, dst)
    else:
        shutil.copy2(src, dst)


shutil.copytree(source, player, copy_function=copy_asset,
                ignore=shutil.ignore_patterns("*BackUpThisFolder*"))
data = player / "NeonDistrictOpenWorld_Data"
managed = data / "Managed"
if args.assembly:
    (managed / "Assembly-CSharp.dll").unlink()
    shutil.copy2(args.assembly.resolve(), managed / "Assembly-CSharp.dll")
for spec in args.file:
    rel, src_file = spec.split("=", 1)
    target = player / rel
    if target.exists():
        target.unlink()   # break the hard link first, never write into the main build
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(Path(src_file).resolve(), target)
name = args.observer.stem
sdk = Path("C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk")
compiler = next(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))
refs = [p for p in managed.glob("*.dll") if p.name.startswith(("Unity", "System", "Assembly-CSharp", "mscorlib", "netstandard"))]
rsp = work / "probe.rsp"
rsp.write_text("\n".join(["-nologo", "-nostdlib", "-target:library", "-optimize+", "-nowarn:CS0618,CS8321",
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
    log.unlink()
startup = subprocess.STARTUPINFO()
startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
startup.wShowWindow = 4   # visible, without taking keyboard focus
launcher = []
if os.environ.get("NEON_FRAME_ARCHIVE"):
    Path(os.environ["NEON_FRAME_ARCHIVE"]).resolve().mkdir(parents=True, exist_ok=True)
    launcher = [os.environ["NEON_RENDERDOC_CMD"], "capture", "--wait-for-exit", "--working-dir", str(player)]
command = [*launcher, player/"NeonDistrictOpenWorld.exe", "-neon-passanten", "-neon-mute-audio", "-neon-skip-menu",
           "-force-d3d11", "-popupwindow", "-monitor", args.monitor, "-screen-fullscreen", "0",
           "-screen-width", "1920", "-screen-height", "1080", "-logShaderCompilation", "-logFile", log, *args.extra]
started = time.monotonic()
with subprocess.Popen(command, cwd=player,
                      env={**os.environ, "NEON_FACADE_OUTPUT": str(output), "NEON_CAPTURE_OUTPUT": str(output)},
                      startupinfo=startup) as proc:
    deadline = time.monotonic() + args.timeout
    while proc.poll() is None:
        time.sleep(3)
        lines = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        if "Exception:" in lines or time.monotonic() > deadline:
            proc.terminate()
            raise SystemExit("Player probe failed. See "+str(log))
    if proc.returncode or name+" COMPLETE" not in log.read_text(encoding="utf-8", errors="replace"):
        raise SystemExit("Incomplete probe. See "+str(log))
print(f"Probe {args.label} complete in {time.monotonic()-started:.0f} s: {output}")
# The private copy only holds hard links and the observer; remove it again.
shutil.rmtree(player.parent, ignore_errors=True)
