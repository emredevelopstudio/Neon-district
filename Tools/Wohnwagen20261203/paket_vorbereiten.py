"""Fill the separate bundle project with the Wohnhof model, its materials and textures.

python Tools/Wohnwagen20261203/paket_vorbereiten.py <BundleProjekt>   (run from the Unity project root)

Copies Assets/Resources/FontanellesStarter/Wohnhof.districtmodel, every material it uses and every texture
those materials reference, each with its .meta (same GUIDs). The URP Lit shader reference of the copied
materials is pointed at the bundle project's placeholder shader (Hidden/NeonWohnhofPlatzhalter), so the
bundle carries no URP shader; the game swaps in its own URP Lit when it loads the bundle
(NeonFontanellesHouse.CaravanModel).
"""
import json
import os
import re
import shutil
import sys
from pathlib import Path

URP_LIT = "933532a4fcc9baf4fa0491de14d08ed7"
PLACEHOLDER = "6e3f1c2a9b8d4e57a1c0f2d3b4a59687"
MODEL = Path("Assets/Resources/FontanellesStarter/Wohnhof.districtmodel")


def guid_map(root):
    found = {}
    for folder, _, files in os.walk(root):
        for name in files:
            if not name.endswith(".meta"):
                continue
            path = Path(folder) / name
            with open(path, encoding="utf-8", errors="ignore") as f:
                for line in f:
                    if line.startswith("guid:"):
                        found[line.split()[1]] = path.with_suffix("")
                        break
    return found


def copy(src, dest_root):
    dest = dest_root / src
    dest.parent.mkdir(parents=True, exist_ok=True)
    if not dest.exists() or dest.stat().st_mtime < src.stat().st_mtime or dest.stat().st_size != src.stat().st_size:
        shutil.copy2(src, dest)
    meta = Path(str(src) + ".meta")
    shutil.copy2(meta, Path(str(dest) + ".meta"))
    return dest


def main():
    project = Path(sys.argv[1])
    doc = json.loads(MODEL.read_text(encoding="utf-8"))
    materials = sorted({s["material"] for level in doc["levels"] for s in level["surfaces"]})
    guids = guid_map(Path("Assets"))
    textures = set()
    for name in materials:
        src = Path("Assets/Resources") / (name + ".mat")
        text = src.read_text(encoding="utf-8")
        shader = re.search(r"m_Shader: \{fileID: \d+, guid: (\w+)", text)
        if not shader or shader.group(1) != URP_LIT:
            sys.exit(f"{src}: Shader ist nicht URP Lit ({shader.group(1) if shader else '-'})")
        dest = copy(src, project)
        # Editor-only URP version stamp (DontSaveInBuild) would be a missing script in the bundle project.
        text = re.sub(r"--- !u!114 &-?\d+\nMonoBehaviour:\n(?:  .*\n)*?(?=--- |\Z)", "", text)
        text = text.replace("guid: " + URP_LIT, "guid: " + PLACEHOLDER)
        dest.write_text(text, encoding="utf-8")
        for guid in re.findall(r"m_Texture: \{fileID: 2800000, guid: (\w+)", text):
            if guid not in guids:
                sys.exit(f"{src}: Textur {guid} nicht gefunden")
            textures.add(guids[guid])
    for tex in sorted(textures):
        copy(tex, project)
    copy(MODEL, project)
    print(f"{len(materials)} Materialien, {len(textures)} Texturen, Modell {MODEL.stat().st_size} Bytes -> {project}")


if __name__ == "__main__":
    main()
