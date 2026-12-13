"""Place the Boulevard buildings on free, level downtown ground. All world inputs are read-only."""
import json
import math
import re
import struct
import uuid
from pathlib import Path
from shapely.affinity import rotate
from shapely.geometry import LineString, Point, Polygon, box
from shapely.ops import nearest_points, unary_union
from shapely.prepared import prep

ROOT = Path("Assets/Resources")
ART = ROOT / "QuartierFontanelles"
REGION = box(-1000, 457, -720, 636)


def float_bits(value):
    return struct.unpack("<f", struct.pack("<i", value))[0]


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def rect(x, z, width, depth, yaw):
    return rotate(box(x-width/2, z-depth/2, x+width/2, z+depth/2), -yaw, origin=(x,z))


def native_plants():
    data=(ROOT/"NeonMapNaturalAssets/Bank.asset").read_text(encoding="utf-8-sig")
    catalogue,placements=data.split("\n  placements:",1)
    species=[]
    for entry in catalogue.split("\n  species:",1)[1].split("\n  - id: ")[1:]:
        radius=float(re.search(r"actualVertexRadius: ([^\n]+)",entry)[1])
        tree=bool(int(re.search(r"tree: ([01])",entry)[1]))
        species.append((tree,radius))
    for place in placements.split("\n  - id: ")[1:]:
        match=re.search(r"position: \{x: ([-.0-9Ee+]+), y: [-.0-9Ee+]+, z: ([-.0-9Ee+]+)",place)
        if match:
            tree,radius=species[int(re.search(r"species: (\d+)",place)[1])]
            scale=float(re.search(r"scale: ([^\n]+)", place)[1])
            yield Point(float(match[1]),float(match[2])),tree,radius*scale


def metadata(target, template):
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "neondistrict/boulevard/"+target.name).hex
    source = Path(str(template)+".meta").read_text(encoding="utf-8-sig")
    Path(str(target)+".meta").write_text(re.sub(r"(?m)^guid: [a-z0-9]+", "guid: "+guid, source, count=1),encoding="utf-8")


def layout():
    district = next(row.split(":")[1] for row in (ROOT/"NeonMap/MasterPlan.txt").read_text(encoding="utf-8-sig").splitlines() if row.startswith("area Innenstadt :"))
    outline = Polygon([(float(x)*1000-2000, float(z)*1000-4000) for x,z in (s.split(",") for s in district.split())])
    assert outline.covers(REGION)
    roads = []
    for row in load(ROOT/"NeonMap/ExactRoadBindings.json")["lines"]:
        line = LineString([(float_bits(p["xBits"]),float_bits(p["zBits"])) for p in row["worldPointBits"]])
        if line.distance(REGION)<30:
            assert row["class"]=="Minor"
            roads.append(line)
    road = unary_union(roads)
    protected = [road.buffer(8.55), box(-1046,633,-940,653), box(-905,641,-845,733)]
    base = json.loads(load(ROOT/"NeonMap/UrbanLayout.json")["payloadJson"])
    props = load(Path("Assets/Editor/NeonExactPreview/ParcelFrontage/Accepted.plan.json"))["features"]
    for group,buffer in (([b for b in base["buildings"] if b["placed"]],2.3),(props,1.2)):
        for item in group:
            x,z=item["center"].values()
            if REGION.buffer(90).contains(Point(x,z)):
                protected.append(rect(x,z,*item["size"].values(),item["yaw"]).buffer(buffer))
    # Preserve native sidewalks and approved developable/reserved parcels, including their unused area.
    for lot in base["parcels"]:
        for part in lot["parts"]:
            poly=Polygon([(p["x"],p["y"]) for p in part["points"]])
            if poly.intersects(REGION):protected.append(poly.buffer(.6))
    previous=load(ART/"Strassenfronten.json")
    for s in previous["sites"]:
        protected.append(rect(s["x"],s["z"],s["w"],s["d"],s["yaw"]).buffer(2))
    for plaza in previous["plazas"]:
        p=load(ART/("Parvis"+str(plaza["kind"])+".districtmodel"))
        for surf in p["levels"][0]["surfaces"]:
            if surf["material"] not in ("QuartierFontanelles/Kalksteinpflaster","NeonCity50/Granite"):continue
            verts=surf["vertices"];ids=surf["indices"]
            for i in range(0,len(ids),3):
                triangle=Polygon([(verts[idx*3]+plaza["x"],verts[idx*3+2]+plaza["z"]) for idx in ids[i:i+3]])
                if triangle.area>.001:protected.append(triangle.buffer(.85,quad_segs=1))
    for point,tree,radius in native_plants():
        if REGION.buffer(20).contains(point):
            protected.append(point.buffer(max(5 if tree else 1.8, radius+.8)))
    native=(ROOT/"NeonMapParcelProps/Bank.asset").read_text(encoding="utf-8-sig").split("\n  placements:",1)[1]
    for match in re.finditer(r"\n      e03: ([^\n]+).*?\n      e23: ([^\n]+)",native,re.S):
        point=Point(float(match[1]),float(match[2]))
        if REGION.buffer(15).contains(point):protected.append(point.buffer(2.6))
    protected_area=unary_union(protected)
    free=REGION.difference(protected_area)
    # Cluster larger streetfronts around actual road junctions. Limit the number per block face.
    sites=[]
    for ax,az in [(-979,614),(-934,605),(-883,625),(-874,590),(-832,548),(-916,522),(-963,554),(-814,487),(-755,550)]:
        candidates=[]
        allowed=prep(free)
        for x in range(ax-23,ax+24,3):
            for z in range(az-24,az+25,3):
                point=Point(x,z)
                approach=nearest_points(point,road)[1]
                dx,dz=approach.x-x,approach.y-z
                yaw=90 if dx < 0 else 270
                if abs(dz)>abs(dx):yaw=0 if dz<0 else 180
                for w,d in [(34,19),(29,16),(23,13),(19,11)]:
                    solid=box(x-(w if yaw%180==0 else d)/2,z-(d if yaw%180==0 else w)/2,
                              x+(w if yaw%180==0 else d)/2,z+(d if yaw%180==0 else w)/2)
                    if not allowed.covers(solid):continue
                    clearance=solid.distance(road)
                    if clearance>38:continue
                    score=point.distance(Point(ax,az))*.3+abs(clearance-11)*.33 - w*.29
                    candidates.append((score,x,z,w,d,yaw,clearance,solid))
        if candidates:
            _,x,z,w,d,yaw,clearance,foot=min(candidates,key=lambda c:c[:6])
            sites.append(dict(x=x,z=z,w=w,d=d,yaw=yaw,kind=len(sites)%3))
            assert not foot.intersects(protected_area)
            free=free.difference(foot.buffer(4.5,join_style="mitre"))
    assert len(sites)>=4,sites
    file=ART/"Boulevard.json"
    file.write_text(json.dumps(dict(sites=sites),indent=2)+"\n",encoding="utf-8")
    metadata(file,ART/"Strassenfronten.json")
    print(sites)
    print("Road clearance",min(rect(s["x"],s["z"],s["w"],s["d"],s["yaw"]).distance(road) for s in sites))


if __name__=="__main__":
    layout()
