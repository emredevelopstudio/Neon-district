"""Erzeugt eine lokale Prüfkopie eines gebauten Windows-Spiels mit eigener Testregistrierung."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build", type=Path, required=True, help="Originale Windows-EXE")
    parser.add_argument("--output", type=Path, required=True, help="Neues oder leeres Belegverzeichnis")
    parser.add_argument("--main", required=True, help="Name der öffentlichen Prüfklasse mit Install()")
    parser.add_argument("--source", type=Path, nargs="+", required=True)
    parser.add_argument("--spielstand", type=Path, help="Ein isoliertes Handspiel kann diesen Startstand laden")
    args = parser.parse_args()

    exe = args.build.resolve(strict=True)
    source = exe.parent
    receipt = read_json(source / "Build-Ergebnis.json")
    if receipt["errors"] or receipt["exeSha256"].lower() != sha256(exe):
        raise ValueError("EXE und erfolgreicher Baubericht müssen übereinstimmen.")
    if not re.fullmatch(r"[A-Za-z_][A-Za-z_0-9]*", args.main):
        raise ValueError("Ein eindeutiger C#-Klassenname ohne Namensraum ist erforderlich.")
    evidence = args.output.resolve()
    if evidence.is_relative_to(source) or evidence.exists() and any(evidence.iterdir()):
        raise ValueError("Der Belegordner muss leer und vom Original-Build getrennt sein.")
    evidence.mkdir(parents=True, exist_ok=True)
    lab = Path(tempfile.mkdtemp(prefix="Neon-Pruefansicht-"))
    view = lab / "Player"
    data = Path(exe.stem + "_Data")
    loads = data / "RuntimeInitializeOnLoads.json"
    names = data / "ScriptingAssemblies.json"
    managed = view / data / "Managed"
    driver = args.main + ".dll"
    if (source / data / "Managed" / driver).exists():
        raise ValueError("Der Name des Prüftreibers ist im Original belegt.")

    count = 0
    for file in source.rglob("*"):
        rel = file.relative_to(source)
        if not file.is_file() or rel in (loads, names) or rel.name == "Build-Ergebnis.json":
            continue
        if any(part.endswith("DontShipItWithYourGame") for part in rel.parts):
            continue
        dest = view / rel
        dest.parent.mkdir(parents=True, exist_ok=True)
        os.link(file, dest)
        if not file.samefile(dest):
            raise RuntimeError(f"Fehlende Dateiidentität: {rel}")
        count += 1

    callbacks = read_json(source / loads)
    candidates = [row for row in callbacks["root"] if row["assemblyName"] == "Assembly-CSharp"
                  and row["className"] == "NeonCareerWindowsQa" and row["methodName"] == "Install"]
    if len(candidates) != 1:
        raise ValueError("Der originale Karriere-Testeinstieg ist nicht eindeutig.")
    previous = dict(candidates[0])
    candidates[0].update(assemblyName=args.main, className=args.main)
    libraries = read_json(source / names)
    libraries["types"].append(libraries["types"][libraries["names"].index("Assembly-CSharp.dll")])
    libraries["names"].append(driver)
    write_json(view / loads, callbacks)
    write_json(view / names, libraries)

    sdk = Path("C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/DotNetSdk")
    csc = next((sdk / "sdk").glob("*/Roslyn/bincore/csc.dll"))
    compile_args = ["-target:library", "-nostdlib", "-optimize+", "-nologo", f'-out:"{managed / driver}"']
    compile_args.extend(f'-r:"{ref}"' for ref in sorted(managed.glob("*.dll")))
    sources = [p.resolve(strict=True) for p in args.source]
    for i, item in enumerate(sources):
        frozen = lab / f"Pruefquelle-{i}.cs"
        shutil.copyfile(item, frozen)
        compile_args.append(f'"{frozen}"')
    rsp = lab / "compile.rsp"
    rsp.write_text("\n".join(compile_args), encoding="utf-8-sig")
    subprocess.run([sdk / "dotnet.exe", csc, "-noconfig", "@" + str(rsp)], check=True)
    if args.spielstand:
        shutil.copyfile(args.spielstand.resolve(strict=True), evidence / "Startspielstand.json")
    write_json(evidence / "Herkunft.json", {
        "original": str(exe), "testExe": str(view / exe.name),
        "buildGuid": receipt["buildGuid"], "exeSha256": sha256(exe),
        "assemblyCSharpSha256": sha256(managed / "Assembly-CSharp.dll"),
        "identischeOriginaldateien": count, "qaVorher": previous, "qaNachher": candidates[0],
        "geaenderteLadelisten": {
            str(k): {"original": sha256(source / k), "pruefansicht": sha256(view / k)} for k in (loads, names)
        },
        "zusatzAssembly": driver, "zusatzAssemblySha256": sha256(managed / driver),
        "pruefquellen": {str(p): sha256(lab / f"Pruefquelle-{i}.cs") for i,p in enumerate(sources)},
        "startspielstandSha256": sha256(evidence / "Startspielstand.json") if args.spielstand else None,
    })
    print(view / exe.name)


if __name__ == "__main__":
    main()
