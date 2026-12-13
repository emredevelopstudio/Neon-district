"""Validate the shipped Boulevard meshes and their clearances against the native map banks."""
import hashlib
import json
import math
import re
from pathlib import Path
from shapely import STRtree
from shapely.geometry import LineString, Point, Polygon, box
from shapely.ops import unary_union
from BoulevardPlan import ROOT, ART, load, float_bits, rect, native_plants

NAMES=("HotelLumen","BureauSilex","HalleMercato","Bahnwerk","Auslieferung")
POINTS=r"\{x: ([-.0-9Ee+]+), y: [-.0-9Ee+]+, z: ([-.0-9Ee+]+)\}"


def bank_index(shapes):
    shapes=list(shapes)
    assert shapes
    tree=STRtree(shapes)
    def distance(poly):
        return round(poly.distance(shapes[tree.nearest(poly)]),3)
    return distance,len(shapes)


def models():
    receipts={};model_bounds={}
    for name in NAMES:
        doc=load(ART/(name+".districtmodel"))
        assert len(doc["levels"])==2
        levels=[];all_x=[];all_y=[];all_z=[]
        for level in doc["levels"]:
            triangles=0
            for s in level["surfaces"]:
                assert (ROOT/(s["material"]+".mat")).is_file()
                verts,uv,ids=s["vertices"],s["uv"],s["indices"]
                assert len(verts)//3*2==len(uv) and len(ids)%3==0 and min(ids)>=0 and max(ids)<len(verts)//3
                assert all(math.isfinite(n) for n in verts+uv)
                all_x.extend(verts[::3]);all_y.extend(verts[1::3]);all_z.extend(verts[2::3]);triangles+=len(ids)//3
                for ia,ib,ic in zip(ids[::3],ids[1::3],ids[2::3]):
                    pts=[verts[i*3:i*3+3] for i in (ia,ib,ic)]
                    a=[n-m for n,m in zip(pts[1],pts[0])];b=[n-m for n,m in zip(pts[2],pts[0])]
                    assert sum((a[(i+1)%3]*b[(i+2)%3]-a[(i+2)%3]*b[(i+1)%3])**2 for i in range(3))>1e-13
            levels.append(dict(dreiecke=triangles,materialgruppen=len(level["surfaces"]),screenRelative=level["screen"]))
        model_bounds[name]=[min(all_x),max(all_x),min(all_z),max(all_z),min(all_y),max(all_y)]
        if name in NAMES[:3]:
            assert max(map(abs,all_x))<=12 and max(map(abs,all_z))<=7
            assert len(doc["solids"])>=2 and doc["solids"][0]["size"][:3]==[23.99,.09,13.99]
        receipts[name]=dict(LODs=levels,boxCollider=len(doc["solids"]),echtzeitlichter=len(doc["lights"]),lodGrenzenLokalM=model_bounds[name])
    return receipts,model_bounds


def main():
    results,bounds=models()
    indexes={}
    def add(key,g):indexes[key]=bank_index(g)
    lines=load(ROOT/"NeonMap/ExactRoadBindings.json")["lines"]
    add("strassenachse",(LineString([(float_bits(p["xBits"]),float_bits(p["zBits"])) for p in line["worldPointBits"]]) for line in lines))
    previous=list(load(ART/"Strassenfronten.json")["plazas"])
    existing_yards=[]
    for place in previous:
        doc=load(ART/("Parvis"+str(place["kind"])+".districtmodel"))
        for s in doc["levels"][0]["surfaces"]:
            if s["material"] not in ("NeonCity50/Granite","QuartierFontanelles/Kalksteinpflaster"):continue
            pts=s["vertices"];ids=s["indices"]
            for a in range(0,len(ids),3):
                tri=Polygon([(pts[i*3]+place["x"],pts[i*3+2]+place["z"]) for i in ids[a:a+3]])
                if tri.area>.001:existing_yards.append(tri)
    add("vorplatzOderGartenpflaster",existing_yards)
    base=json.loads(load(ROOT/"NeonMap/UrbanLayout.json")["payloadJson"])
    add("originalBaukoerper",(rect(*v["center"].values(),*v["size"].values(),v["yaw"]) for v in base["buildings"] if v["placed"]))
    add("grundparzelle",(Polygon([(p["x"],p["y"]) for p in part["points"]]) for lot in base["parcels"] for part in lot["parts"]))
    front=load(Path("Assets/Editor/NeonExactPreview/ParcelFrontage/Accepted.plan.json"))["features"]
    add("bestandswegeUndVorplaetze",(rect(*v["center"].values(),*v["size"].values(),v["yaw"]) for v in front))
    trees=[];low=[];envelopes=[]
    for centre,is_tree,radius in native_plants():
        (trees if is_tree else low).append(centre)
        # Circumscribe the mathematical radius so the tessellation stays conservative.
        envelopes.append(centre.buffer(radius/math.cos(math.pi/16), quad_segs=4))
    add("bestandsbaumMitte",trees);add("niedrigeVegetationMitte",low)
    add("vegetationBisMeshAussenradius",envelopes)
    props=(ROOT/"NeonMapParcelProps/Bank.asset").read_text(encoding="utf-8-sig").split("\n  placements:",1)[1]
    add("stadtmoebelAnker",(Point(float(m[1]),float(m[2])) for m in re.finditer(r"\n      e03: ([^\n]+).*?\n      e23: ([^\n]+)",props,re.S)))
    pedestrians=(ROOT/"NeonMap/PedestrianBank.asset").read_text(encoding="utf-8-sig").split("\n  routes:",1)[1].split("\n  visuals:",1)[0]
    routes=[]
    for route in pedestrians.split("\n  - id: ")[1:]:
        points=re.findall(POINTS,route)
        if len(points)>=2:routes.append(LineString([(float(x),float(z)) for x,z in points]))
    add("gepruefteFussgaengerlinie",routes)
    nature_zones=[]
    for row in (ROOT/"NeonMap/MasterPlan.txt").read_text(encoding="utf-8-sig").splitlines():
        if row.startswith(("park ","water ","forest ")):
            nature_zones.append(Polygon([(float(x)*1000-2000,float(z)*1000-4000) for x,z in (pair.split(",") for pair in row.split(":")[1].split())]))
    add("naturUndWasserMaske",nature_zones)
    add("terrasseUndGaragenZufahrt",[box(-1046,633,-940,653),box(-905,641,-845,733)])
    sites=load(ART/"Boulevard.json")["sites"]
    plots=[rect(s["x"],s["z"],s["w"],s["d"],s["yaw"]) for s in sites]
    pads=[]
    for i,(p,s) in enumerate(zip(plots,sites)):
        distances={name:fn(p) for name,(fn,_) in indexes.items()}
        distances["andereNeueGrundstuecke"]=min(round(p.distance(b),3) for j,b in enumerate(plots) if i!=j)
        assert all(d>0 for d in distances.values()),(s,distances)
        assert distances["bestandsbaumMitte"]>=5 and distances["niedrigeVegetationMitte"]>=1.8
        assert distances["strassenachse"]>=8.55 and distances["gepruefteFussgaengerlinie"]>=1.0
        pads.append(dict(modell=NAMES[s["kind"]],zentrumXZ=[s["x"],s["z"]],pruefflaecheM=[s["w"],s["d"]],abstaendeM=distances))
    # Westbogen uses its private lot. The club uses the existing hall plus
    # unraised paint at the outer edge of the canopy, clear of the vehicle bays.
    dealership=rect(-1715,69,14,9,0)
    xmin,xmax,zmin,zmax,ymin,ymax=bounds["Bahnwerk"]
    rail=box(1722.6+zmin,-1922-xmax,1722.6+zmax,-1922-xmin)
    pois=[]
    for name,poly in [("Westbogen Auslieferung",dealership),("Gleis 7 Hallendach",rail)]:
        distances={key:indexes[key][0](poly) for key in ("strassenachse","gepruefteFussgaengerlinie","bestandsbaumMitte","niedrigeVegetationMitte","vegetationBisMeshAussenradius","stadtmoebelAnker","naturUndWasserMaske")}
        assert min(distances.values())>0,(name,distances)
        pois.append(dict(ort=name,abstaendeM=distances))
    model=load(ART/"Bahnwerk.districtmodel")
    assert not model["solids"] and not model["lights"]
    paint=next(s for s in model["levels"][0]["surfaces"] if s["material"]=="NeonCity50/RoadPaint")
    pts=paint["vertices"];ids=paint["indices"]
    assert all(abs(y-.018)<1e-5 for y in pts[1::3])
    strokes=unary_union([Polygon([(1722.6+pts[i*3+2],-1922-pts[i*3]) for i in ids[a:a+3]]) for a in range(0,len(ids),3)])
    yard=box(1680-79,-2000+16,1680+79,-2000+139)
    displays=unary_union([box(1680+x-3.6,-2000+z-3.8,1680+x+3.6,-2000+z+3.8) for x in (-8.6,8.6) for z in (67,79,91)])
    meet=LineString([(1674.3,-1949),(1655.3,-1949)]).buffer(5)
    assert yard.covers(strokes) and strokes.distance(displays)>5 and strokes.distance(meet)>8
    for level in model["levels"]:
        for s in level["surfaces"]:
            if s["material"]!="NeonCity50/RoadPaint":assert min(s["vertices"][1::3])>4.40
        stamps=next(s for s in level["surfaces"] if s["material"]=="QuartierFontanelles/BahnhofsEmaille")
        assert len(stamps["vertices"])==36 and len(stamps["indices"])==18
        for offset in (0,12,24):
            v=stamps["vertices"][offset:offset+12]
            assert max(v[2::3])==min(v[2::3]) and v[3]==v[0] and v[4]>v[1] and v[6]>v[0]
    signs=dict(beschriftung="GÜTERHALLE / FAHRERBÜRO",uhrDurchmesserM=3.38,schildM=[9.68,1.34],tafelnBeideLods=3,neueLichter=0,neueCollider=0,
               bodenfarbeDreiecke=len(ids)//3,bodenfarbeFlaecheM2=round(strokes.area,3),mittelgangFreiM=28.14,
               lackDistanzStrassenachseM=indexes["strassenachse"][0](strokes),lackDistanzFussgaengerlinieM=indexes["gepruefteFussgaengerlinie"][0](strokes),
               lackDistanzSchauplaetzeM=round(strokes.distance(displays),3),lackDistanzGruppenhaltMit5mPufferM=round(strokes.distance(meet),3))
    assert signs["lackDistanzStrassenachseM"]>8 and signs["lackDistanzFussgaengerlinieM"]>2
    report=dict(pruefung="PASS",art="Offline: beide Modell-LODs und statische Bankgeometrie des Hauptprojekts, Abstände in der XZ-Ebene. Am Gleis 7 Dach-/Fassadenelemente und flache Markierung auf der privaten Hallenfläche.",modelle=results,gepruefteBestandselemente={key:items for key,(_,items) in indexes.items()},grundstuecke=pads,minimumM={k:min(p["abstaendeM"][k] for p in pads) for k in pads[0]["abstaendeM"]},sonderorte=pois,hallenkante=signs,masterplanSHA256=hashlib.sha256((ROOT/"NeonMap/MasterPlan.txt").read_bytes()).hexdigest(),wegbindungSHA256=hashlib.sha256((ROOT/"NeonMap/ExactRoadBindings.json").read_bytes()).hexdigest())
    out=Path("Projektmaterial/Kapitel3-Szene/Boulevard-Geometrie.json")
    out.write_text(json.dumps(report,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    print(report["pruefung"],"Bankelemente",report["gepruefteBestandselemente"],"Minima",report["minimumM"],"Händler/Treff",pois)


if __name__=="__main__":
    main()
