"""Public walks and shaded market arcades inside the mapped Innenstadt area.

Run after Parzellen.py. Roads, existing parcels, protected props and plant
locations are read-only clipping masks. Metres, X east and Z north.
"""
import json
import math
import re
import struct
import uuid
from pathlib import Path
from shapely import constrained_delaunay_triangles
from shapely.affinity import rotate
from shapely.geometry import LineString, Point, Polygon, box
from shapely.ops import unary_union
from Architecture import Model, ROOT, STONE, PAVE, MET, WOOD, BR, WHITE, GREEN, GLOW

resources = Path("Assets/Resources")
plan_path = ROOT / "Strassenfronten.json"
plan = json.loads(plan_path.read_text())
layout = json.loads(json.loads((resources/"NeonMap/UrbanLayout.json").read_text("utf-8-sig"))["payloadJson"])
region = box(-1007, 506, -835, 636)
master = resources/"NeonMap/MasterPlan.txt"
district_row = next(line for line in master.read_text("utf-8-sig").splitlines() if line.startswith("area Innenstadt :"))
district = Polygon([(float(x)*1000-2000, float(z)*1000-4000)
                    for x,z in (pair.split(",") for pair in district_row.split(":")[1].split())])
assert district.covers(region)
def bit(number):
    return struct.unpack("<f",struct.pack("<i",number))[0]
streets = []
for row in json.loads((resources/"NeonMap/ExactRoadBindings.json").read_text("utf-8-sig"))["lines"]:
    line=LineString([(bit(p["xBits"]),bit(p["zBits"])) for p in row["worldPointBits"]])
    if line.distance(region)<30:
        assert row["class"]=="Minor", row["id"]
        streets.append(line)
road=unary_union(streets)
protected=[road.buffer(8.5)]
lots={}
# Keep the genuine reviewed building lots for the architecture and its paving.
for parcel in layout["parcels"]:
    for part in parcel["parts"]:
        polygon=Polygon([(p["x"],p["y"]) for p in part["points"]])
        if polygon.intersects(region):protected.append(polygon.buffer(.35))
    lots[parcel["id"]]=unary_union([Polygon([(p["x"],p["y"]) for p in part["points"]]) for part in parcel["parts"]])
asset_start=len(protected)
for building in layout["buildings"]:
    x,z=building["center"].values(); w,d=building["size"].values()
    if building["placed"] and region.buffer(80).contains(Point(x,z)):
        protected.append(rotate(box(x-w/2,z-d/2,x+w/2,z+d/2),-building["yaw"],origin=(x,z)).buffer(2))
for feature in json.loads(Path("Assets/Editor/NeonExactPreview/ParcelFrontage/Accepted.plan.json").read_text("utf-8-sig"))["features"]:
    x,z=feature["center"].values();w,d=feature["size"].values()
    if region.buffer(40).contains(Point(x,z)):
        protected.append(rotate(box(x-w/2,z-d/2,x+w/2,z+d/2),-feature["yaw"],origin=(x,z)).buffer(1))
natural=(resources/"NeonMapNaturalAssets/Bank.asset").read_text("utf-8-sig").split("\n  placements:",1)[1]
for segment in natural.split("\n  - id: ")[1:]:
    match=re.search(r"position: \{x: ([-.0-9Ee+]+), y: [-.0-9Ee+]+, z: ([-.0-9Ee+]+)",segment)
    if match:
        p=Point(float(match[1]),float(match[2]))
        if region.buffer(12).contains(p):protected.append(p.buffer(4.3 if "/tree" in segment[:110] else 1.5))
props=(resources/"NeonMapParcelProps/Bank.asset").read_text("utf-8-sig").split("\n  placements:",1)[1]
for m in re.finditer(r"\n      e03: ([^\n]+).*?\n      e23: ([^\n]+)",props,re.S):
    p=Point(float(m[1]),float(m[2]))
    if region.buffer(10).contains(p):protected.append(p.buffer(2.25))
free=region.difference(unary_union(protected))

# Complete a row only where a second shop fits on the same approved parcel.
plan["sites"]=[s for s in plan["sites"] if not s.get("rowExtension")]
def shop_rect(s):
    x,z,w,d=s["x"],s["z"],s["w"],s["d"]
    return rotate(box(x-w/2,z-d/2,x+w/2,z+d/2),-s["yaw"],origin=(x,z))
obstacles=unary_union(protected[asset_start:]+[shop_rect(s).buffer(2.4) for s in plan["sites"]])
for first in list(plan["sites"]):
    owned=lots[first["parcel"]].intersection(region).buffer(-1.5).difference(obstacles.buffer(.25))
    if owned.is_empty:continue
    options=[]
    for w,d in [(18,8.5),(14,8),(11,7)]:
        for angle in (0,90):
            for x in range(math.ceil(owned.bounds[0]),math.floor(owned.bounds[2])+1,2):
                for z in range(math.ceil(owned.bounds[1]),math.floor(owned.bounds[3])+1,2):
                    trial=dict(parcel=first["parcel"],x=x,z=z,w=w,d=d,yaw=angle,kind=(first["kind"]+1)%3,rowExtension=True)
                    rect=box(x-(w if angle==0 else d)/2,z-(d if angle==0 else w)/2,
                             x+(w if angle==0 else d)/2,z+(d if angle==0 else w)/2)
                    if owned.covers(rect):options.append((rect.distance(shop_rect(first)),x,z,trial,rect))
        if options:break
    if options:
        _,_,_,trial,rect=min(options,key=lambda v:v[:3]);plan["sites"].append(trial)
        obstacles=obstacles.union(rect.buffer(2.4))
# Turn the shop signs towards the nearest road when either orientation has
# exactly the same reviewed footprint.
from shapely.ops import nearest_points
for s in plan["sites"]:
    center=Point(s["x"],s["z"]);stem=s["yaw"]%180
    if not region.contains(center):continue
    near=nearest_points(center,road)[1];heading=math.radians(stem)
    dot=(near.x-center.x)*-math.sin(heading)+(near.y-center.y)*-math.cos(heading)
    s["yaw"]=stem if dot>=0 else stem+180

def pieces(g):
    if g.geom_type=="Polygon":return [g]
    if not hasattr(g,"geoms"):return []
    return [p for child in g.geoms for p in pieces(child)]

def paving(model,name,ground,x0,z0,y):
    s=model.s.setdefault(name,dict(material=name,vertices=[],uv=[],indices=[]))
    for part in pieces(ground):
        for t in constrained_delaunay_triangles(part).geoms:
            pts=list(t.exterior.coords)[:3]
            a,b,c=pts
            if (b[0]-a[0])*(c[1]-a[1])>(b[1]-a[1])*(c[0]-a[0]):pts.reverse()
            start=len(s["vertices"])//3
            for x,z in pts:
                s["vertices"].extend((round(x-x0,3),y,round(z-z0,3)));s["uv"].extend((round(x,3),round(z,3)))
            s["indices"].extend((start,start+1,start+2))

def bench(m,x,z):
    m.solid(x,.47,z,2.45,.80,.62)
    for k in range(4):m.box(WOOD,x,.51,z-.21+k*.14,2.45,.10,.115)
    for dx in (-.88,.88):m.box(MET,x+dx,.28,z,.12,.44,.52)
    for h in (.75,.91):m.box(WOOD,x,h,z+.29,2.45,.13,.08)
    for dx in (-.88,.88):m.box(MET,x+dx,.64,z+.29,.07,.70,.07)

def raised_bed(m,x,z):
    m.solid(x,.23,z,3.8,.46,1.45)
    m.box(STONE,x,.23,z,3.8,.41,1.45)
    m.box("NeonCity50/Soil",x,.445,z,3.53,.05,1.19)
    for i in range(9):
        cx=x-1.48+(i%5)*.69;cz=z-.25+(i//5)*.49
        for a in range(4):
            angle=(i*47+a*72)*math.pi/180; dx=.39*math.cos(angle);dz=.39*math.sin(angle)
            m.face("NeonForest/Fern",[(cx-.06*dz,.46,cz+.06*dx),(cx+dx*.75-dz*.46,.82,cz+dz*.75+dx*.46),
                  (cx+dx+dz*.46,.79,cz+dz-dx*.46),(cx+.06*dz,.46,cz-.06*dx)],[(0,0),(0,1),(1,1),(1,0)])

def lamp(m,x,z):
    m.solid(x,2.15,z,.12,4.18,.16)
    m.box(MET,x,2.15,z,.12,4.18,.16);m.box(BR,x,4.21,z+.43,.17,.13,1.0)
    m.box(GLOW,x,4.135,z+.55,.13,.035,.68)

def arcade(m,x,z,length):
    # Wide public passage with alternating solid and open skylight bays.
    depth=4.5
    for edge in (-depth/2,depth/2):
        for k in range(5):
            xx=x-length/2+k*length/4
            m.solid(xx,1.85,z+edge,.46,3.7,.48)
            m.box(STONE,xx,.43,z+edge,.46,.75,.48)
            m.box(BR,xx,2.0,z+edge,.20,3.25,.23)
        m.box(WHITE,x,3.67,z+edge,length+.67,.34,.39)
    for k in range(4):
        xx=x-length*.375+k*length/4
        if k!=1:m.box(GREEN,xx,3.78,z,length*.25-.15,.15,depth+.88)
        for j in range(8):
            m.box(WOOD,xx-length*.105+j*length*.030,3.50,z,.10,.13,depth+.72)
    for dx in (-length*.32,length*.32):bench(m,x+dx,z-.55)

# Along rather than across the public roads. Planted islands break up hardscape.
walks=[
  ("Giardino della terrazza",(-981,580),box(-1005,513,-958.5,635),
   [[(-963,634),(-969,611),(-988,587),(-987,552),(-966,516)],
    [(-1000,607),(-984,601),(-962,579)]]),
  ("Piazza del mercato",(-893,573),box(-940,507,-836,634),
   [[(-939,620),(-909,610),(-898,586),(-896,545),(-877,511)],
    [(-938,575),(-915,572),(-882,569),(-836,581)],
    [(-936,530),(-902,536),(-885,548),(-836,546)]]),
]
plan["plazas"]=[p for p in plan["plazas"] if p["kind"]<11]
audit=[]
for label,(x0,z0),bounds,lines in walks:
    available=free.intersection(bounds)
    strip=unary_union([LineString(line).buffer(3.1 if i==0 else 2.15,quad_segs=4) for i,line in enumerate(lines)])
    # Widen the market into a genuine square around an open, walk-through arcade.
    candidates=[]
    for x in range(math.ceil(bounds.bounds[0])+10,math.floor(bounds.bounds[2])-9,2):
        for z in range(math.ceil(bounds.bounds[1])+4,math.floor(bounds.bounds[3])-3,2):
            rect=box(x-9,z-3.2,x+9,z+3.2)
            if available.covers(rect):
                candidates.append((Point(x,z).distance(strip),abs(x-x0)+abs(z-z0),x,z))
    assert candidates,label
    _,_,ax,az=min(candidates)
    apron=box(ax-13,az-8,ax+13,az+8).buffer(1.2,quad_segs=3)
    lawn_islands=[Point(ax+8,az-5).buffer(1.7,quad_segs=8),Point(ax-8,az+5).buffer(1.7,quad_segs=8)]
    ground=unary_union([strip,apron]).intersection(available).difference(unary_union(lawn_islands))
    ground=unary_union([p for p in pieces(ground) if p.area>10])
    assert ground.distance(road)>=8.49 and available.covers(ground.buffer(-.01))
    model=Model();arcade(model,ax-x0,az-z0,15.2)
    used=box(ax-9,az-3.3,ax+9,az+3.3)
    count=0
    for x in range(math.ceil(bounds.bounds[0])+4,math.floor(bounds.bounds[2])-3,6):
        for z in range(math.ceil(bounds.bounds[1])+3,math.floor(bounds.bounds[3])-2,5):
            pad=box(x-2.1,z-.9,x+2.1,z+.9)
            if ground.covers(pad) and not used.intersects(pad):
                if count%3==0:raised_bed(model,x-x0,z-z0)
                elif count%3==1:bench(model,x-x0,z-z0)
                else:lamp(model,x-x0,z-z0)
                used=used.union(pad.buffer(5.5));count+=1
    border=ground.difference(ground.buffer(-.28))
    paving(model,"NeonCity50/Granite",border,x0,z0,.080)
    paving(model,PAVE,ground.difference(border),x0,z0,.082)
    # Last submesh is the traversable wearing course. Its 8 cm change of level
    # is below the existing character step height.
    index=len(plan["plazas"]); filename=ROOT/("Parvis"+str(index)+".districtmodel")
    far=Model()
    for dx in (-7.6,0,7.6):
        for dz in (-2.25,2.25):far.box(BR,ax-x0+dx,1.85,az-z0+dz,.3,3.7,.3)
    far.box(GREEN,ax-x0,3.7,az-z0,15.8,.28,5.1)
    for material in ("NeonCity50/Granite",PAVE):far.s[material]=model.s[material]
    levels=[dict(screen=.07,surfaces=list(model.s.values())),dict(screen=.0035,surfaces=list(far.s.values()))]
    filename.write_text(json.dumps(dict(levels=levels,solids=model.solids,walkMaterials=[PAVE,"NeonCity50/Granite"],walkSurface=True),separators=(",",":")),"utf-8")
    meta=Path(str(filename)+".meta")
    meta.write_text(re.sub(r"(?m)^guid: \w+","guid: "+uuid.uuid5(uuid.NAMESPACE_URL,filename.as_posix()).hex,
                           (ROOT/"Parvis0.districtmodel.meta").read_text(),count=1),"utf-8")
    plan["plazas"].append(dict(x=x0,z=z0,kind=index))
    audit.append(dict(ort=label,pflasterM2=round(ground.area),minAbstandStrassenachseM=round(ground.distance(road),2),
                 moebelgruppen=count,arkade=[ax,az],quellparzellenAusgespart=True))
plan_path.write_text(json.dumps(plan,indent=2)+"\n","utf-8")
Path("Projektmaterial/Ortsgestaltung/Freianlagen.json").write_text(json.dumps(audit,indent=2,ensure_ascii=False)+"\n","utf-8")
print(audit)
