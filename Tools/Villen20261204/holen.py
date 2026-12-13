"""Download the CC0 furnishing models for the villas Sa Cala and Villa Stadtblick (04.12.2026) and record their sources.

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
    "sofa-three-seat": "bedroom-and-living-room-furniture-sofa-three-seat-6be9b44b",
    "corner-sofa-unit": "bedroom-and-living-room-furniture-corner-sofa-unit-c6974a3b",
    "armchair-lounge": "bedroom-and-living-room-furniture-armchair-lounge-6873b63b",
    "daybed-lounger": "bedroom-and-living-room-furniture-daybed-lounger-5b1b610f",
    "coffee-table-rect": "bedroom-and-living-room-furniture-coffee-table-rect-2efbd4f9",
    "console-table": "bedroom-and-living-room-furniture-console-table-08a31524",
    "bookcase-5-shelf": "bedroom-and-living-room-furniture-bookcase-5-shelf-8af13000",
    "chest-of-drawers": "bedroom-and-living-room-furniture-chest-of-drawers-6-50dcdf4d",
    "tallboy-5-drawer": "bedroom-and-living-room-furniture-tallboy-5-drawer-1589353e",
    "wardrobe-sliding-3do": "bedroom-and-living-room-furniture-wardrobe-sliding-3do-82b977ae",
    "double-bed-upholster": "bedroom-and-living-room-furniture-double-bed-upholster-4c7d1e0e",
    "floor-lamp-arc": "bedroom-and-living-room-furniture-floor-lamp-arc-7aa27d3a",
    "floor-lamp-drum": "bedroom-and-living-room-furniture-floor-lamp-drum-eb15aef6",
    "pendant-lamp-globe": "bedroom-and-living-room-furniture-pendant-lamp-globe-7a04ff33",
    "table-lamp-dome": "bedroom-and-living-room-furniture-table-lamp-dome-0c974308",
    "rug-wool-large": "bedroom-and-living-room-furniture-rug-wool-large-14b20ed0",
    "rug-round-jute": "bedroom-and-living-room-furniture-rug-round-jute-1be22f81",
    "curtains-linen-pair": "bedroom-and-living-room-furniture-curtains-linen-pair-d22db984",
    "cushion-set-4": "bedroom-and-living-room-furniture-cushion-set-4-803ec432",
    "throw-blanket-folded": "bedroom-and-living-room-furniture-throw-blanket-folded-b8e51506",
    "dining-table-6seat": "bedroom-and-living-room-furniture-dining-table-6seat-02f48ab1",
    "dining-chair-upholst": "bedroom-and-living-room-furniture-dining-chair-upholst-7ec33345",
    "pouffe-round": "bedroom-and-living-room-furniture-pouffe-round-fa2b1e24",
    "bed-king-made-flat": "hotel-and-resort-operations-bed-king-made-flat-1c9a024d",
    "nightstand": "hotel-and-resort-operations-nightstand-621f630f",
    "bath-freestanding": "fitted-kitchen-and-bathroom-builder-bath-freestanding-cf760e24",
    "walk-in-shower-enclosure": "hotel-and-resort-operations-walk-in-shower-enclosure-a5e9b3f0",
    "hotel-vanity-unit": "hotel-and-resort-operations-hotel-vanity-unit-7a3b63a4",
    "towel-shelf-and-rail": "hotel-and-resort-operations-towel-shelf-and-rail-afd61c1d",
    "folded-towel-stack": "hotel-and-resort-operations-folded-towel-stack-ef650a49",
    "heated-towel-rail": "hotel-and-resort-operations-heated-towel-rail-7168b7f0",
    "vanity-mirror-lit": "hotel-and-resort-operations-vanity-mirror-lit-7fe99800",
    "sun-lounger": "hotel-and-resort-operations-sun-lounger-5497fc1c",
    "relaxation-lounger": "hotel-and-resort-operations-relaxation-lounger-d840797b",
    "poolside-table-and-parasol": "hotel-and-resort-operations-poolside-table-and-parasol-2a52833a",
    "lobby-planter": "hotel-and-resort-operations-lobby-planter-67044c44",
    "lobby-sofa": "hotel-and-resort-operations-lobby-sofa-79174bf1",
    "lobby-armchair": "hotel-and-resort-operations-lobby-armchair-fd78af7a",
    "lobby-coffee-table": "hotel-and-resort-operations-lobby-coffee-table-c6ff93be",
    "floor-lamp": "hotel-and-resort-operations-floor-lamp-dab3f623",
    "table-lamp-square-shade": "hotel-and-resort-operations-table-lamp-square-shade-f944e032",
    "guest-armchair": "hotel-and-resort-operations-guest-armchair-bb3c4e37",
    "side-table-round": "hotel-and-resort-operations-side-table-round-4e5b49c8",
    "full-length-mirror": "hotel-and-resort-operations-full-length-mirror-8269ef2e",
    "lobby-fireplace-feature": "hotel-and-resort-operations-lobby-fireplace-feature-9700a482",
    "amenity-tray": "hotel-and-resort-operations-amenity-tray-ab925636",
    "kettle-and-tray-set": "hotel-and-resort-operations-kettle-and-tray-set-8d4fc0bf"
}

# Poly Haven model ids (1k glTF)
POLY_HAVEN = ["coffee_table_round_01", "mid_century_lounge_chair", "Ottoman_01", "wooden_display_shelves_01", "decorative_book_set_01", "book_encyclopedia_set_01", "ceramic_vase_02", "ceramic_vase_03", "ceramic_vase_04", "potted_plant_01", "potted_plant_02", "pachira_aquatica_01", "calathea_orbifolia_01", "fern_02", "anthurium_botany_01", "standing_picture_frame_01", "hanging_picture_frame_02", "chess_set", "wine_bottles_01", "bronze_shark_statue", "marble_bust_01", "modern_wooden_cabinet", "drawer_cabinet", "outdoor_table_chair_set_01", "wicker_basket_01", "wooden_bowl_01", "brass_vase_01", "tea_set_01", "throw_pillows_01", "lambis_shell", "lemon", "food_apple_01", "wooden_candlestick", "desk_lamp_arm_01"]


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
        if "gltf" not in files or "1k" not in files["gltf"]:
            print("ohne glTF, uebersprungen:", pid)
            continue
        gltf = files["gltf"]["1k"]["gltf"]
        folder = DEST / "polyhaven" / pid
        (folder / "polyhaven-files.json").parent.mkdir(parents=True, exist_ok=True)
        (folder / "polyhaven-files.json").write_text(json.dumps(files["gltf"]["1k"], indent=1), encoding="utf-8")
        data = fetch(gltf["url"], folder / Path(gltf["url"]).name)
        for rel, inc in gltf.get("include", {}).items():
            fetch(inc["url"], folder / rel)
        rows.append((pid, pid, "https://polyhaven.com/a/" + pid, gltf["url"], "CC0 1.0", hashlib.sha256(data).hexdigest()))
        print("polyhaven", pid, len(data))
    lines = ["# Quellen der Villen-Einrichtung Sa Cala und Villa Stadtblick (04.12.2026)", "",
             "Alle Modelle stehen unter CC0 1.0 (gemeinfrei). Anordnung, Farben und Raumaufteilung sind eine eigene Gestaltung.", "",
             "| Kurzname | Modell | Seite | Datei | Lizenz | sha256 |", "|---|---|---|---|---|---|"]
    lines += ["| %s | %s | %s | %s | %s | `%s` |" % row for row in rows]
    (DEST / "Quellen.md").write_text("\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
