"""Apply the startup-support guard to the current Mono player and verify its scope."""
from pathlib import Path
import hashlib
import argparse
import json
import shutil
import subprocess

folder = Path(__file__).resolve().parent
root = folder.parents[1]
managed = root / "Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/Managed"
unity = Path("C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data")
mono = unity / "MonoBleedingEdge/bin/mono.exe"
csc = unity / "MonoBleedingEdge/lib/mono/4.5/csc.exe"
cecil = unity / "Managed/Unity.Cecil.dll"
parser = argparse.ArgumentParser()
parser.add_argument("--next", action="store_true")
parser.add_argument("--checkpoint", action="store_true")
args = parser.parse_args()
out = folder / ("CandidateCheckpoint" if args.checkpoint else "CandidateBoost" if args.next else "Candidate")
out.mkdir(exist_ok=True)
backup = folder / "Before"
backup.mkdir(exist_ok=True)
original = backup / "Assembly-CSharp.dll"
installed = managed / original.name

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def run(*args):
    subprocess.run([str(arg) for arg in args], cwd=root, check=True)

if not original.exists():
    shutil.copy2(installed, original)
assert sha(original) == sha(installed), "The installed baseline changed."
shutil.copy2(cecil, out / cecil.name)
publicizer = root / "Tools/LoadingStartFix20261116/PublicizeReference.cs"
run(mono, csc, "/nologo", "/out:" + str(out / "Publicize.exe"), "/reference:" + str(cecil), publicizer)
reference = out / "CompilerOnly/Assembly-CSharp.dll"
reference.parent.mkdir(exist_ok=True)
if not reference.exists():
    run(mono, out / "Publicize.exe", original, reference, managed)
source = root / "Assets/Scripts/OpenWorld/NeonStartupChunks.cs"
run(mono, csc, "/nologo", "/target:library", "/out:" + str(out / "StartupCandidate.dll"),
    "/reference:" + str(reference), "/reference:" + str(managed / "UnityEngine.CoreModule.dll"),
    "/reference:" + str(managed / "netstandard.dll"), source)

template = (root / "Tools/LoadingOptimization20261116/LoadingAssemblyBuild.cs").read_text()
prefix = template[:template.index("    static bool IsUnchanged")]
prefix = prefix.replace('RootNames={"NeonMenuPreloader"}', 'RootNames={"NeonStartupChunks"}')
prior = (root / "Tools/StartupFast20261118/build.py").read_text()
main = prior.split('main = """', 1)[1].split('"""', 1)[0]
main = main.replace("ApplyMenuChanges", "PatchAwake").replace("intended menu changes", "startup support guard, profiling switch, covered streaming budget and indoor checkpoint reach")
helper = out / "PatchStartupChunks.cs"
helper.write_text(prefix + (folder / "PatchAwake.inc").read_text() + main)
run(mono, csc, "/nologo", "/out:" + str(out / "PatchStartupChunks.exe"), "/reference:" + str(cecil), helper)
run(mono, out / "PatchStartupChunks.exe", original, out / "StartupCandidate.dll",
    out / "Assembly-CSharp.dll", out / "Code-Preservation.txt", managed)
changes = {"Managed/Assembly-CSharp.dll": {"before": sha(original), "after": sha(out / "Assembly-CSharp.dll")}}
manifest = "ChangesCheckpoint.json" if args.checkpoint else "ChangesBoost.json" if args.next else "Changes.json"
(folder / manifest).write_text(json.dumps(changes, indent=2) + "\n")
