"""Zusaetzliche CC0-Modelle fuer die Villen-Einrichtung (13.12.2026), Poly Haven glTF 1k.

python Tools/Villen20261213/holen.py   (aus dem Unity-Projektordner; vorhandene Dateien werden uebersprungen)
Legt die Modelle neben die vom 04.12. (Tools/Villen20261204/Quellen/polyhaven/<id>), damit Villen.py sie mit ph() findet,
und schreibt die Quellen nach Tools/Villen20261213/Quellen-Nachtrag.md.
"""
import hashlib
import json
import sys
from pathlib import Path

HERE = Path(__file__).parent
sys.path.insert(0, str(HERE.parent / "Villen20261204"))
import holen as alt  # noqa: E402

DEST = HERE.parent / "Villen20261204" / "Quellen"
NEU = ["hanging_picture_frame_01", "hanging_picture_frame_03", "standing_picture_frame_02", "wall_clock",
       "mantel_clock_01", "decorative_book_set_01", "wooden_display_shelves_01", "bronze_whale_statue",
       "bronze_ray_statue", "horse_statue_01", "brass_vase_03", "antique_ceramic_vase_01", "ceramic_vase_01",
       "wicker_basket_02", "potted_plant_04", "side_table_tall_01", "modern_arm_chair_01", "brass_candleholders"]


def main():
    rows = []
    for pid in NEU:
        files = alt.api("https://api.polyhaven.com/files/" + pid)
        info = alt.api("https://api.polyhaven.com/info/" + pid)
        if "gltf" not in files or "1k" not in files["gltf"]:
            print("ohne glTF, uebersprungen:", pid)
            continue
        gltf = files["gltf"]["1k"]["gltf"]
        folder = DEST / "polyhaven" / pid
        folder.mkdir(parents=True, exist_ok=True)
        (folder / "polyhaven-files.json").write_text(json.dumps(files["gltf"]["1k"], indent=1), encoding="utf-8")
        data = alt.fetch(gltf["url"], folder / Path(gltf["url"]).name)
        for rel, inc in gltf.get("include", {}).items():
            alt.fetch(inc["url"], folder / rel)
        rows.append((pid, info.get("name", pid), "https://polyhaven.com/a/" + pid, gltf["url"], "CC0 1.0",
                     hashlib.sha256(data).hexdigest()))
        print("polyhaven", pid, len(data), info.get("polycount"))
    lines = ["# Nachtrag Quellen Villen-Einrichtung (13.12.2026)", "",
             "Alle Modelle von Poly Haven unter CC0 1.0 (gemeinfrei). Anordnung und Farben sind eine eigene Gestaltung.", "",
             "| Kurzname | Modell | Seite | Datei | Lizenz | sha256 |", "|---|---|---|---|---|---|"]
    lines += ["| %s | %s | %s | %s | %s | `%s` |" % row for row in rows]
    (HERE / "Quellen-Nachtrag.md").write_text("\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
