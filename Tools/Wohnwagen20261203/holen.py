"""Download the CC0 furnishing models for the Fontanelles caravan and record their sources.

3dassets.dev: plain GLB (quantized geometry, flat or WebP materials), CC0 1.0.
Poly Haven: glTF with JPG/PNG maps (1k), CC0 1.0.
Usage: python holen.py   (skips files that are already present)
"""
import hashlib
import json
import sys
import urllib.request
from pathlib import Path

HERE = Path(__file__).parent
DEST = HERE / "Quellen"
UA = {"User-Agent": "asset-fetch"}

# short name -> 3dassets.dev slug
DREI_D = {
    "sofa-zweisitzer": "bedroom-and-living-room-furniture-sofa-two-seat-904fa140",
    "doppelbett": "bedroom-and-living-room-furniture-double-bed-upholster-4c7d1e0e",
    "kissen-set": "bedroom-and-living-room-furniture-cushion-set-4-803ec432",
    "decke-gefaltet": "bedroom-and-living-room-furniture-throw-blanket-folded-b8e51506",
    "vorhang-leinen": "bedroom-and-living-room-furniture-curtains-linen-pair-d22db984",
    "rollo": "bedroom-and-living-room-furniture-roller-blind-82ce0665",
    "teppich-jute-rund": "bedroom-and-living-room-furniture-rug-round-jute-1be22f81",
    "teppich-wolle": "bedroom-and-living-room-furniture-rug-wool-large-14b20ed0",
    "tischlampe": "bedroom-and-living-room-furniture-table-lamp-dome-0c974308",
    "haengelampe": "bedroom-and-living-room-furniture-pendant-lamp-dome-af25ab66",
    "beistelltisch-rund": "bedroom-and-living-room-furniture-side-table-round-13533cb3",
    "esstisch-rund": "bedroom-and-living-room-furniture-dining-table-round-4-31267413",
    "stuhl-holz": "bedroom-and-living-room-furniture-dining-chair-timber-b8b614f7",
    "kommode": "bedroom-and-living-room-furniture-chest-of-drawers-6-50dcdf4d",
    "pouf-rund": "bedroom-and-living-room-furniture-pouffe-round-fa2b1e24",
    "wandleuchte": "bedroom-and-living-room-furniture-wall-sconce-46123ebf",
    "kueche-schubladen": "fitted-kitchen-and-bathroom-builder-base-600-four-draw-241736e7",
    "kueche-spuele": "fitted-kitchen-and-bathroom-builder-base-600-sink-a65b92b5",
    "kueche-kochfeld": "fitted-kitchen-and-bathroom-builder-base-600-hob-cutou-304615bb",
    "kueche-geraet": "fitted-kitchen-and-bathroom-builder-base-600-appliance-a7e2f870",
    "kueche-schmal": "fitted-kitchen-and-bathroom-builder-base-300-add8ace1",
    "kueche-wandregal": "fitted-kitchen-and-bathroom-builder-wall-600-open-shel-803ad738",
    "kueche-haengeschrank": "fitted-kitchen-and-bathroom-builder-wall-600-8d2afd7f",
    "kueche-armatur": "fitted-kitchen-and-bathroom-builder-tap-basin-mixer-b37f7156",
    "kueche-seitenblende": "fitted-kitchen-and-bathroom-builder-end-panel-base-48a7d0c0",
}

# Poly Haven model ids (1k glTF)
POLY_HAVEN = [
    "throw_pillows_01", "anthurium_botany_01", "vintage_electric_kettle", "pot_enamel_01",
    "wooden_cutting_board", "ceramic_vase_02", "hanging_picture_frame_02", "wall_clock",
    "jug_01", "potted_plant_02",
    # Garage on the lot (two bays, reached on foot across the yard)
    "steel_frame_shelves_02", "worn_metal_rack", "wooden_table_02", "bench_vice_01",
    "cardboard_box_01", "plastic_crate_03", "metal_jerrycan", "metal_jerrycan_green", "oil_tin",
    "small_oil_can_01", "lubricant_spray", "rusted_wheel_rim_01", "old_tyre", "tire_pump",
    "ladder_sectioned_01", "garden_hose_wall_mounted_01", "dartboard", "painted_wooden_sofa",
    "industrial_coffee_table", "plastic_monobloc_chair_01",
    "metal_stool_02", "metal_toolbox", "sledgehammer_01", "handsaw_wood", "pipe_wrench",
    "power_box_01", "watering_can_metal_01", "boombox", "metal_tool_chest", "tool_cart",
]


def fetch(url, path):
    if path.exists() and path.stat().st_size > 0:
        return path.read_bytes()
    path.parent.mkdir(parents=True, exist_ok=True)
    data = urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60).read()
    path.write_bytes(data)
    return data


def api(url):
    return json.load(urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60))


def main():
    rows = []
    for short, slug in DREI_D.items():
        info = api("https://3dassets.dev/api/v1/assets/" + slug)["data"]
        lic = info["license"]["slug"]
        if lic != "cc0-1.0":
            sys.exit(f"{slug}: Lizenz {lic} ist nicht CC0")
        data = fetch(info["cdnUrl"], DEST / "3dassets" / short / "model.glb")
        rows.append((short, info["title"], info["url"], info["cdnUrl"], "CC0 1.0", hashlib.sha256(data).hexdigest()))
        print("3dassets", short, len(data))
    for pid in POLY_HAVEN:
        files = api("https://api.polyhaven.com/files/" + pid)
        gltf = files["gltf"]["1k"]["gltf"]
        folder = DEST / "polyhaven" / pid
        (folder / "polyhaven-files.json").parent.mkdir(parents=True, exist_ok=True)
        (folder / "polyhaven-files.json").write_text(json.dumps(files["gltf"]["1k"], indent=1), encoding="utf-8")
        data = fetch(gltf["url"], folder / Path(gltf["url"]).name)
        for rel, inc in gltf.get("include", {}).items():
            fetch(inc["url"], folder / rel)
        rows.append((pid, pid, "https://polyhaven.com/a/" + pid, gltf["url"], "CC0 1.0", hashlib.sha256(data).hexdigest()))
        print("polyhaven", pid, len(data))
    lines = ["# Quellen der Wohnwagen-Einrichtung (03.12.2026)", "",
             "Alle Modelle stehen unter CC0 1.0 (gemeinfrei). Die Anordnung im Wohnwagen ist eine eigene Gestaltung,",
             "Vorbild für Aufteilung und Materialien: ein restaurierter Wohnwagen von 1948 (Fotoreportage contemporist.com,",
             "'A Remodeled Vintage Travel Trailer Was Given A New Interior', 2022) - nur als Referenz angesehen, nichts übernommen.", "",
             "| Kurzname | Modell | Seite | Datei | Lizenz | sha256 |", "|---|---|---|---|---|---|"]
    lines += ["| %s | %s | %s | %s | %s | `%s` |" % row for row in rows]
    (DEST / "Quellen.md").write_text("\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
