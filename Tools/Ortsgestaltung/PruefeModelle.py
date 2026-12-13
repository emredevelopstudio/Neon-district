"""Check the actual district assets, project snapshot and parcel ownership, read-only."""
import hashlib
import json
import sys
from pathlib import Path
from shapely.affinity import rotate
from shapely.geometry import Polygon, box
from shapely.ops import unary_union

project = Path.cwd()
snapshot = Path(sys.argv[1]).resolve()
report = project / "Projektmaterial/Ortsgestaltung"
resources = Path("Assets/Resources/QuartierFontanelles")

def read(path):
    return json.loads(path.read_text("utf-8-sig"))

def digest(path):
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest()

def footprint(x, z, width, depth, yaw):
    rect = box(x-width/2, z-depth/2, x+width/2, z+depth/2)
    return rotate(rect, -yaw, origin=(x, z))

manifest = read(report / "Gepruefte-Quelldateien.json")
for filename, expected in manifest.items():
    assert digest(snapshot / filename) == expected == digest(project / filename), filename

layout = json.loads(read(snapshot / "Assets/Resources/NeonMap/UrbanLayout.json")["payloadJson"])
parcels = {parcel["id"]: unary_union([
    Polygon([(p["x"], p["y"]) for p in part["points"]]) for part in parcel["parts"]
]) for parcel in layout["parcels"]}
bodies = [footprint(b["center"]["x"], b["center"]["y"], b["size"]["x"],
                   b["size"]["y"], b["yaw"]) for b in layout["buildings"] if b["placed"]]
plan = read(project / resources / "Strassenfronten.json")
min_clearance = float("inf")
for site in plan["sites"]:
    rect = footprint(site["x"], site["z"], site["w"], site["d"], site["yaw"])
    assert parcels[site["parcel"]].covers(rect), site["parcel"]
    clearance = min(body.distance(rect) for body in bodies)
    assert clearance >= 2.14, site["parcel"]
    min_clearance = min(min_clearance, clearance)

inventory = {}
for path in sorted((project / resources).glob("*.districtmodel")):
    levels = []
    for level in read(path)["levels"]:
        triangles = 0
        for surface in level["surfaces"]:
            vertices = len(surface["vertices"]) // 3
            indices = surface["indices"]
            assert vertices == len(surface["uv"]) // 2, path
            assert len(indices) % 3 == 0 and 0 <= min(indices) <= max(indices) < vertices, path
            assert (project / ("Assets/Resources/" + surface["material"] + ".mat")).exists(), path
            triangles += len(indices) // 3
        levels.append(dict(dreiecke=triangles, materialSlots=len(level["surfaces"]),
                           bildhoehenAnteil=level["screen"]))
    inventory[path.stem] = levels
for site in plan["crowns"]:
    assert "Couronne" + str(site["kind"]) in inventory

files = ["Assets/OpenWorld/NeonDistrictOpenWorld.unity", "Assets/Resources/NeonMap/MasterPlan.txt"]
for path in files:
    assert digest(project / path) == digest(snapshot / path), path
summary = dict(architektur=inventory, laeden=len(plan["sites"]), dachabschluesse=len(plan["crowns"]),
               plaetze=len(plan["plazas"]), geringsterAbstandZuBestandsgrundrissMeter=round(min_clearance,3),
               dateienMitGleichemHash=len(manifest), HauptszeneSha256=digest(project/files[0]),
               MasterkarteSha256=digest(project/files[1]))
(report / "Geometrie-Inventar.json").write_text(json.dumps(summary, indent=2) + "\n", "utf-8")
print(len(inventory), "Modelle,", len(plan["sites"]), "geprüfte Ladenstandorte, Mindestabstand", round(min_clearance,3), "m")
