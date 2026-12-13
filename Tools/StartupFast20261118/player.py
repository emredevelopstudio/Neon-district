"""Stage the Windows candidate and atomically activate its two verified changes."""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import argparse
import hashlib
import json
import os
import shutil
import subprocess

base = Path(__file__).resolve().parent
root = base.parents[1]
published = root / "Builds/OpenWorldWindows"
staged = root / "Builds/StartupFastTestWindows"
data = "NeonDistrictOpenWorld_Data/"
parser = argparse.ArgumentParser()
parser.add_argument("action", choices=["stage", "restage", "update-staged-chunks", "install", "rollback", "finalize"])
parser.add_argument("--rebased", action="store_true")
parser.add_argument("--chunk-startup", action="store_true")
args = parser.parse_args()
action = args.action
tools = base / "Rebased" if args.rebased else base
if args.chunk_startup:
    tools = base.with_name("StartupChunks20261119")
    staged = root / "Builds/StartupChunksTestWindows"
changes = {data + path: row for path, row in json.loads((tools / "Changes.json").read_text()).items()}

def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()

def check_version(phase):
    for relative, hashes in changes.items():
        assert digest(published / relative) == hashes[phase], f"Player changed concurrently: {relative}"
        assert digest(tools / "Before" / Path(relative).name) == hashes["before"]
        assert digest(tools / "Candidate" / Path(relative).name) == hashes["after"]

def verify_install_payload(phase):
    ledger = json.loads((tools / "Package.json").read_text())
    current = inventory(published)
    copied = inventory(staged)
    assert set(current) == set(ledger) == set(copied)
    # Stage checked both copies byte for byte. Rehash anything that may
    # have changed since then, including both files we are about to replace.
    possibly_changed = [item for item in ledger.items()
                        if item[0] in changes or current[item[0]] != copied[item[0]]]
    def verify(item):
        relative, original = item
        expected = changes[relative][phase] if relative in changes else original
        assert digest(published / relative) == expected, relative
    with ThreadPoolExecutor(max_workers=4) as pool:
        list(pool.map(verify, possibly_changed))
    return len(ledger)

def inventory(directory):
    return {
        path.relative_to(directory).as_posix(): [path.stat().st_size, path.stat().st_mtime_ns]
        for path in directory.rglob("*") if path.is_file()
    }

def confirm_game_closed():
    result = subprocess.check_output([
        "powershell", "-NoProfile", "-NonInteractive", "-Command",
        "(Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue | "
        "Where-Object { $_.Path -like '*\\Builds\\OpenWorldWindows\\*' } | Measure-Object).Count",
    ], text=True)
    assert result.strip() == "0", "The installed game must finish before its files can be replaced."

def activate(source):
    replaced = []
    try:
        for relative, hashes in changes.items():
            target = published / relative
            intermediate = target.with_suffix(target.suffix + ".startup-tmp")
            with intermediate.open("xb") as stream:
                stream.write((tools / source / target.name).read_bytes())
            expected = "after" if source == "Candidate" else "before"
            assert digest(intermediate) == hashes[expected]
            os.replace(intermediate, target)
            replaced.append(relative)
    except BaseException:
        for relative in replaced:
            target = published / relative
            other = "Before" if source == "Candidate" else "Candidate"
            restore = target.with_suffix(target.suffix + ".startup-restore")
            shutil.copy2(tools / other / target.name, restore)
            os.replace(restore, target)
        raise

if action == "stage":
    check_version("before")
    staged.mkdir()
    paths = [p for p in published.rglob("*") if p.is_file()]
    def copy(source):
        relative = source.relative_to(published).as_posix()
        destination = staged / relative
        destination.parent.mkdir(parents=True, exist_ok=True)
        before = digest(source)
        if args.chunk_startup and relative in {data + "resources.assets", data + "resources.assets.resS"}:
            # The player reads these large asset blobs. Both paths deliberately
            # refer to the same file; only the independent managed DLL is edited.
            os.link(source, destination)
            assert source.samefile(destination), relative
        else:
            shutil.copy2(source, destination)
            assert digest(destination) == before and digest(source) == before, relative
        if relative in changes:
            shutil.copy2(tools / "Candidate" / source.name, destination)
            assert digest(destination) == changes[relative]["after"]
        return relative, before
    with ThreadPoolExecutor(max_workers=4) as pool:
        ledger = dict(pool.map(copy, paths))
    (tools / "Package.json").write_text(json.dumps(ledger, indent=2) + "\n")
    print(f"Staged {len(ledger)} files. Patched {len(changes)} startup file(s).")
elif action == "restage":
    assert args.rebased
    check_version("before")
    first = json.loads((base / "Changes.json").read_text())
    ledger = json.loads((base / "Package.json").read_text())
    for relative, hashes in changes.items():
        target = staged / relative
        assert digest(target) == first[relative.removeprefix(data)]["after"]
        shutil.copy2(tools / "Candidate" / target.name, target)
        assert digest(target) == hashes["after"]
        ledger[relative] = hashes["before"]
    (tools / "Package.json").write_text(json.dumps(ledger, indent=2) + "\n")
    verify_install_payload("before")
    print("Staged startup changes on the newer installed player.")
elif action == "update-staged-chunks":
    assert args.chunk_startup
    check_version("before")
    dll_path = data + "Managed/Assembly-CSharp.dll"
    dest = staged / dll_path
    assert digest(dest) == changes[dll_path]["after"]
    new_manifest = json.loads((tools / "ChangesCheckpoint.json").read_text())
    updated = new_manifest["Managed/Assembly-CSharp.dll"]
    assert updated["before"] == changes[dll_path]["before"]
    source = tools / "CandidateCheckpoint/Assembly-CSharp.dll"
    assert digest(source) == updated["after"]
    shutil.copy2(tools / "Changes.json", tools / "ChangesBoostOnly.json")
    shutil.copy2(tools / "Candidate/Assembly-CSharp.dll", tools / "BoostOnly.dll")
    shutil.copy2(source, tools / "Candidate/Assembly-CSharp.dll")
    shutil.copy2(tools / "CandidateCheckpoint/Code-Preservation.txt", tools / "Candidate/Code-Preservation.txt")
    shutil.copy2(source, dest)
    assert digest(dest) == updated["after"]
    shutil.copy2(tools / "ChangesCheckpoint.json", tools / "Changes.json")
    print("Staged the indoor checkpoint update.")
elif action == "install":
    check_version("before")
    if args.chunk_startup:
        proof_text = (tools / "Candidate/Code-Preservation.txt").read_text()
        assert "indoor checkpoint reach" in proof_text, "The final checkpoint candidate must be active."
    for case in ["Continue", "Fresh"]:
        proof = json.loads((tools / case / "Result.json").read_text())
        expected = changes[data + "Managed/Assembly-CSharp.dll"]["after"]
        if args.chunk_startup and case == "Fresh":
            # The final edit is confined to the continuation branch, which
            # fresh sessions exit before reaching.
            expected = json.loads((tools / "ChangesBoostOnly.json").read_text())["Managed/Assembly-CSharp.dll"]["after"]
        assert proof["passed"] and proof["candidate"] == expected
    if args.chunk_startup:
        baseline = json.loads((tools / "Baseline" / "Result.json").read_text())
        normal = json.loads((tools / "Continue" / "Result.json").read_text())
        first = json.loads((tools / "ChangesSupportOnly.json").read_text())
        assert baseline["passed"] and baseline["candidate"] == first["Managed/Assembly-CSharp.dll"]["after"]
        assert normal["initialChunkCount"] < baseline["initialChunkCount"]
        assert normal["processToPlayableSeconds"] < baseline["processToPlayableSeconds"], "Measured game startup did not improve."
    count = verify_install_payload("before")
    confirm_game_closed()
    activate("Candidate")
    check_version("after")
    (tools / "InstalledInventory.json").write_text(json.dumps(inventory(published), indent=2) + "\n")
    print(f"Installed startup update. All other {count - len(changes)} packaged files match.")
elif action == "rollback":
    confirm_game_closed()
    check_version("after")
    activate("Before")
    check_version("before")
    print("Restored the original startup files.")
else:
    check_version("after")
    proof = json.loads((tools / "Installed" / "Result.json").read_text())
    assert proof["passed"] and proof["candidate"] == changes[data + "Managed/Assembly-CSharp.dll"]["after"]
    installed_inventory = json.loads((tools / "InstalledInventory.json").read_text())
    assert inventory(published) == installed_inventory, "Installed files changed during the start test."
    count = len(installed_inventory)
    summary = {"passed": True, "entryPoint": str(published / "NeonDistrictOpenWorld.exe"),
               "startupFiles": changes, "unchangedPackagedFiles": count - len(changes),
               "realMenuTest": proof, "originalBackup": str(tools / "Before")}
    if args.chunk_startup:
        for case in ["Baseline", "Continue", "Fresh"]:
            report = json.loads((tools / case / "Result.json").read_text())
            summary[case.lower()] = {
                key: report[key] for key in ("candidate", "initialChunkCount", "initialChunkSeconds",
                                              "processToPlayableSeconds", "report")
            }
    (tools / "Installation.json").write_text(json.dumps(summary, indent=2) + "\n")
    print(f"Installed start confirmed. Verified {count - len(changes)} unchanged packaged files.")
