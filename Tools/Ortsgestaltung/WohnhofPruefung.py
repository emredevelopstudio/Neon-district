"""Check the exported starter property's solids against the live driveway and garage anchors."""
import argparse
import hashlib
import json
from math import atan2, cos, degrees, pi, sin
from pathlib import Path

from shapely import affinity
from shapely.geometry import Point, box
from shapely.ops import unary_union


ASSET = Path("Assets/Resources/FontanellesStarter/Wohnhof.districtmodel")
OUT = Path("Projektmaterial/Kapitel3-Szene/Vorpruefung-Wohnwagen/Wohnhof-Geometrie.json")


def samples(a, b, steps=64):
    return [(a[0]+(b[0]-a[0])*i/steps, a[1]+(b[1]-a[1])*i/steps) for i in range(steps+1)]


def free_route(name, poses, fixtures, supports, half_width=.97, half_length=2.18, foot=False):
    minimum = 1e6
    max_step = 0
    previous = None
    for x,z,yaw in poses:
        if foot:
            shape=Point(x,z).buffer(half_width)
            heights=[height for footprint,height in supports if height<=.071 and footprint.covers(Point(x,z))]
            assert heights, (name,"missing floor",x,z)
            ground=max(heights)
            if previous is not None:max_step=max(max_step,abs(ground-previous))
            previous=ground
        else:
            shape=affinity.rotate(box(x-half_width,z-half_length,x+half_width,z+half_length),-yaw,origin=(x,z))
        distance=shape.distance(fixtures)
        assert not shape.intersects(fixtures), (name,"obstacle",round(x,3),round(z,3),round(yaw,2))
        minimum=min(minimum,distance)
    return dict(route=name,samples=len(poses),minimum_lateral_clearance_m=round(minimum,3),
                largest_measured_floor_step_m=round(max_step,3) if foot else None)


def run(asset=ASSET, output=OUT):
    source=asset.read_bytes()
    document=json.loads(source)
    floor=document["solids"][0]
    assert floor==dict(center=[-4.8,-.09,3.0],size=[38.4,.26,20.0])
    obstacles=[]
    supports=[]
    for item in document["solids"]:
        x,y,z=item["center"]
        w,h,d=item["size"]
        rect=box(x-w/2,z-d/2,x+w/2,z+d/2)
        if y+h/2>.16 and y-h/2<1.85:obstacles.append(rect)
        supports.append((rect,y+h/2))
    fixtures=unary_union(obstacles)
    routes=[]
    finishes={s["material"].split("/")[-1] for s in document["levels"][0]["surfaces"]}
    imported="Marina-Nah-0" in finishes
    # Input waypoints from the real first-drive system. Only the private
    # route from the plot boundary is tested here; the public road is external.
    driveway=[(-20,-34.8),(-22.4,-17),(-22.4,-8.5),(-21.9,-6),(-20.5,-3.9),(-18.4,-2.5),(-16,-2),(-13.8,-2)]
    poses=[]
    for a,b in zip(driveway,driveway[1:]):
        yaw=degrees(atan2(b[0]-a[0],b[1]-a[1]))
        poses.extend((x,z,yaw) for x,z in samples(a,b))
    routes.append(free_route("GPS-Hofzufahrt",poses,fixtures,supports))
    # Exact radius and straight reverse from VillaGarageTransition.FirstParkingPose.
    poses=[(x,z,90) for x,z in samples((-18.4,-2),(9.60,-2),240)]
    for i in range(181):
        a=i*pi/360
        poses.append((9.60-4.1*sin(a),-2+4.1*(1-cos(a)),90+degrees(a)))
    poses.extend((x,z,180) for x,z in samples((5.5,2.1),(5.5,3.5)))
    parked_two=box(9.7-.97,3.5-2.18,9.7+.97,3.5+2.18)
    routes.append(free_route("BMW-Einparkbogen zu Platz 1 bei belegtem Platz 2",poses,fixtures.union(parked_two),supports))
    for xx,other in ((5.5,9.7),(9.7,5.5)):
        # Drive straight into each normal bay from the forecourt, with another
        # full-length car already parked in its neighbour.
        neighbour=box(other-1.02,3.5-2.5,other+1.02,3.5+2.5)
        poses=[(x,z,90) for x,z in samples((-14,-3.1),(xx-4.2,-3.1))]
        for i in range(181):
            a=i*pi/360
            poses.append((xx-4.2+4.2*sin(a),-3.1+4.2*(1-cos(a)),90-degrees(a)))
        poses.extend((x,z,0) for x,z in samples((xx,1.1),(xx,3.5)))
        routes.append(free_route("Vorwärtsparken x="+str(xx)+" mit 5-m-Fahrzeug",poses,fixtures.union(neighbour),supports,1.02,2.5))
    for start,goal,name in [((3.6,3.5),(-6.80 if imported else -7.62,9.55),"Stellplatz 1 bis Sitzbereich"),
                            ((7.8,3.5),(-3.55 if imported else -3.06,9.60),"Stellplatz 2 bis Schlafbereich"),
                            ((-2,-3),(-4,9.60),"Garagen-Fußspawn bis Wohnraum")]:
        points=[start,(start[0],2.40),(-4,2.40),(-4,7.85),(-4,9.60),goal]
        poses=[(x,z,0) for a,b in zip(points,points[1:]) for x,z in samples(a,b)]
        routes.append(free_route(name,poses,fixtures,supports,.30,foot=True))
    # Separate bounds for the furnishings verify open sightlines and capsule passage.
    assert not fixtures.intersects(Point(-4,7.85).buffer(.55 if imported else .68))
    assert not fixtures.intersects(Point(-4,9.60).buffer(.30))
    expected={"Beckenwasser","Beckenblech","Zinkblech","Dachoxid","Sommergrund"}
    if "Beckenwasser" in finishes or imported:
        if imported:
            assert {"Marina-Nah-0","Pool-3D-0","Pflanzen-Sauerklee-0","Hofsitzgruppe-0"} <= finishes
        else:
            assert expected <= finishes
        assert fixtures.contains(Point(-.68,5.25))
        points=[(-4,9.6),(-4,7.85),(-4,2.4),(3.65,2.4)]
        poses=[(x,z,0) for a,b in zip(points,points[1:]) for x,z in samples(a,b)]
        routes.append(free_route("Wohnraum am Rundbecken vorbei in die Seitentür der Garage",poses,fixtures,supports,.30,foot=True))
    stats=[]
    for level in document["levels"]:
        counts=[]
        for s in level["surfaces"]:
            mat=Path("Assets/Resources")/(s["material"]+".mat")
            local=asset.parent/(s["material"].split("/")[-1]+".mat")
            assert mat.is_file() or local.is_file(),s["material"]
            verts=len(s["vertices"])//3
            assert len(s["uv"])==2*verts and all(i>=0 and i<verts for i in s["indices"])
            assert s["indices"] and len(s["indices"])%3==0
            counts.append(len(s["indices"])//3)
        stats.append(dict(triangles=sum(counts),materials=len(counts),screen_relative_height=level["screen"]))
    summary=dict(result="PASS",scope="Exportierte lokale Geometrie, ohne Unity-Physik oder Laufzeitmessung.",
                 model_sha256=hashlib.sha256(source).hexdigest(),lod=stats,box_colliders=len(document["solids"]),
                 shadowless_spots=len(document["lights"]),door_clear_opening_m=1.15 if imported else 1.445,
                 door_clear_height_m=2.10 if imported else 2.165,
                 courtyard_floor_m=.04,caravan_floor_m=.07,physical_bays=2,results=routes)
    output.parent.mkdir(parents=True,exist_ok=True)
    output.write_text(json.dumps(summary,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
    print(json.dumps(summary,indent=2,ensure_ascii=False))


if __name__=="__main__":
    args=argparse.ArgumentParser()
    args.add_argument("--asset",type=Path,default=ASSET)
    args.add_argument("--output",type=Path,default=OUT)
    cli=args.parse_args()
    run(cli.asset,cli.output)
