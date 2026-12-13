"""Compile the startup decision and prove that only the intended game IL changes."""
from pathlib import Path
import argparse
import hashlib
import json
import shutil
import subprocess

tools = Path(__file__).resolve().parent
root = tools.parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--rebased", action="store_true")
folder = tools / "Rebased" if parser.parse_args().rebased else tools
folder.mkdir(exist_ok=True)
data = root / "Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data"
managed = data / "Managed"
unity = Path("C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data")
mono = unity / "MonoBleedingEdge/bin/mono.exe"
csc = unity / "MonoBleedingEdge/lib/mono/4.5/csc.exe"
cecil = unity / "Managed/Unity.Cecil.dll"
out = folder / "Candidate"
out.mkdir(exist_ok=True)
backup = folder / "Before"
backup.mkdir(exist_ok=True)
paths = [Path("Managed/Assembly-CSharp.dll"), Path("globalgamemanagers")]

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def run(*args):
    subprocess.run([str(arg) for arg in args], cwd=root, check=True)

for path in paths:
    original = data / path
    saved = backup / path.name
    if not saved.exists():
        shutil.copy2(original, saved)
    assert sha(saved) == sha(original), f"Installed player changed: {path}"

shutil.copy2(cecil, out / cecil.name)
publicizer = root / "Tools/LoadingStartFix20261116/PublicizeReference.cs"
run(mono, csc, "/nologo", "/out:" + str(out / "Publicize.exe"), "/reference:" + str(cecil), publicizer)
reference = out / "CompilerOnly/Assembly-CSharp.dll"
reference.parent.mkdir(exist_ok=True)
if not reference.exists():
    run(mono, out / "Publicize.exe", backup / "Assembly-CSharp.dll", reference, managed)

source = root / "Assets/Scripts/OpenWorld/NeonStartupFlow.cs"
run(mono, csc, "/nologo", "/target:library", "/out:" + str(out / "StartupCandidate.dll"),
    "/reference:" + str(reference), source)

# Reuse the proven metadata copier and graph comparison. Reverse only the
# intended edits in memory after serialization and compare every original type.
template = (root / "Tools/LoadingOptimization20261116/LoadingAssemblyBuild.cs").read_text()
prefix = template[:template.index("    static bool IsUnchanged")]
prefix = prefix.replace('RootNames={"NeonMenuPreloader"}', 'RootNames={"NeonStartupFlow"}')
main = """
    public static int Main(string[] args)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(args[4]);
        var options = new ReaderParameters { AssemblyResolver = resolver, ReadingMode = ReadingMode.Immediate };
        using (var original = AssemblyDefinition.ReadAssembly(args[0], options))
        using (var candidate = AssemblyDefinition.ReadAssembly(args[1], options))
        {
            target = original.MainModule;
            originalTypes = target.GetTypes().ToDictionary(t => t.FullName);
            Need(!originalTypes.ContainsKey(RootNames[0]), "Startup flow already installed");
            var before = originalTypes.Values.ToDictionary(t => t.FullName, TypeDigest);
            var source = candidate.MainModule.GetType(RootNames[0]);
            target.Types.Add(Shell(source));
            Members(source);
            Bodies(source);
            ApplyMenuChanges(target, false);
            Need(!target.AssemblyReferences.Any(r => r.Name == candidate.Name.Name), "Compiler-only assembly dependency");
            target.Write(args[2]);
            using (var verified = AssemblyDefinition.ReadAssembly(args[2], options))
            {
                var module = verified.MainModule;
                ApplyMenuChanges(module, true);
                module.Types.Remove(module.GetType(RootNames[0]));
                var after = module.GetTypes().ToDictionary(t => t.FullName, TypeDigest);
                var differences = before.Where(p => !after.TryGetValue(p.Key, out var hash) || hash != p.Value).Select(p => p.Key).ToArray();
                Need(before.Count == after.Count && differences.Length == 0, "Unexpected changes: " + string.Join(", ", differences));
                File.WriteAllText(args[3], "PASS. All " + before.Count + " original type graphs match after reversing only the intended menu changes.");
                Console.WriteLine(File.ReadAllText(args[3]));
            }
        }
        return 0;
    }
}
"""
helper = out / "PatchFlow.cs"
helper.write_text(prefix + (tools / "PatchFlow.inc").read_text() + main)
run(mono, csc, "/nologo", "/out:" + str(out / "PatchFlow.exe"), "/reference:" + str(cecil), helper)
run(mono, out / "PatchFlow.exe", backup / "Assembly-CSharp.dll", out / "StartupCandidate.dll",
    out / "Assembly-CSharp.dll", out / "Code-Preservation.txt", managed)
run("py", "-3.12", tools / "patch_splash.py", backup / "globalgamemanagers", out / "globalgamemanagers")

record = {
    path.as_posix(): {"before": sha(backup / path.name), "after": sha(out / path.name)}
    for path in paths
}
(folder / "Changes.json").write_text(json.dumps(record, indent=2) + "\n")
