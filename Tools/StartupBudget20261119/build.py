"""Build the focused Mono player update and verify all original type graphs."""
from pathlib import Path
import hashlib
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
backup = folder / "Before"
out = folder / "Candidate"
backup.mkdir(exist_ok=True)
out.mkdir(exist_ok=True)
original = backup / "Assembly-CSharp.dll"
installed = managed / original.name

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def run(*command):
    subprocess.run([str(part) for part in command], cwd=root, check=True)

if not original.exists():
    shutil.copy2(installed, original)
assert sha(original) == sha(installed), "Installed baseline changed."
shutil.copy2(cecil, out / cecil.name)
run(mono, csc, "/nologo", "/target:library", "/out:" + str(out / "LoadingBudget.dll"),
    "/reference:" + str(managed / "UnityEngine.CoreModule.dll"),
    "/reference:" + str(managed / "netstandard.dll"),
    root / "Assets/Scripts/OpenWorld/NeonLoadingBudget.cs")

template = (root / "Tools/LoadingOptimization20261116/LoadingAssemblyBuild.cs").read_text()
prefix = template[:template.index("    static bool IsUnchanged")]
prefix = prefix.replace('RootNames={"NeonMenuPreloader"}', 'RootNames={"NeonLoadingBudget"}')
prior = (root / "Tools/StartupFast20261118/build.py").read_text()
main = prior.split('main = """', 1)[1].split('"""', 1)[0]
main = main.replace("ApplyMenuChanges", "PatchLoading").replace("intended menu changes", "covered loading budget and shader batch changes")
helper = out / "PatchLoading.cs"
helper.write_text(prefix + (folder / "PatchLoading.inc").read_text() + main)
run(mono, csc, "/nologo", "/out:" + str(out / "PatchLoading.exe"), "/reference:" + str(cecil), helper)
run(mono, out / "PatchLoading.exe", original, out / "LoadingBudget.dll", out / original.name,
    out / "Code-Preservation.txt", managed)
hashes = {"before": sha(original), "after": sha(out / original.name)}
(folder / "Changes.json").write_text(json.dumps(hashes, indent=2) + "\n")
