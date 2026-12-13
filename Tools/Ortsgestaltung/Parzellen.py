"""Lay out street-facing infill only on reviewed buildable parcel fragments.
Requires Shapely 2.x. Coordinates and clearances are in metres.
"""
import json, math, re
from pathlib import Path
from shapely.affinity import rotate
from shapely.geometry import box, Point, Polygon
from shapely.ops import unary_union
R=Path("Assets/Resources")
layout=json.loads(json.loads((R/"NeonMap/UrbanLayout.json").read_text("utf-8-sig"))["payloadJson"])
features=json.loads(Path("Assets/Editor/NeonExactPreview/ParcelFrontage/Accepted.plan.json").read_text("utf-8-sig"))["features"]
region=box(-984,312,-639,672)
def footprint(item):
    x,z=item["center"].values(); w,d=item["size"].values()
    return rotate(box(x-w/2,z-d/2,x+w/2,z+d/2),-item["yaw"],origin=(x,z))
blocked=[footprint(b).buffer(2.15) for b in layout["buildings"] if b["placed"] and region.buffer(100).contains(Point(*b["center"].values()))]
blocked.extend(footprint(f).buffer(1.8) for f in features if region.buffer(35).contains(Point(*f["center"].values())))
pos=re.compile(r"position: \{x: ([-.0-9Ee+]+), y: [-.0-9Ee+]+, z: ([-.0-9Ee+]+)")
for file in [R/"NeonMapNaturalAssets/Bank.asset",R/"NeonMapParcelProps/Bank.asset"]:
    data=file.read_text("utf-8-sig").split("\n  placements:",1)[1]
    if 'Natural' in file.as_posix():
        for row in data.split("\n  - id: ")[1:]:
            m=pos.search(row)
            if not m: continue
            pt=Point(*map(float,m.groups()))
            if region.buffer(15).contains(pt): blocked.append(pt.buffer(6.0 if '/tree' in row[:110] else 2.0))
    else:
        for m in re.finditer(r"\n      e03: ([^\n]+).*?\n      e23: ([^\n]+)",data,re.S):
            pt=Point(float(m[1]),float(m[2]))
            if region.buffer(12).contains(pt):blocked.append(pt.buffer(3.0))
obstacles=unary_union(blocked)
sites=[]
for parcel in layout["parcels"]:
    pieces=[Polygon([(p['x'],p['y']) for p in part['points']]) for part in parcel['parts']]
    free=unary_union(pieces).intersection(region).buffer(-1.5).difference(obstacles)
    if free.is_empty or free.area<105:continue
    x0,z0,x1,z1=free.bounds; chosen=None
    for w,d in [(26,11),(21,10),(17,9),(13,8),(11,7)]:
        options=[]
        for angle in (0,90):
            sx,sz=(w,d) if angle==0 else (d,w)
            for x in range(math.ceil(x0+sx/2),math.floor(x1-sx/2)+1,2):
                for z in range(math.ceil(z0+sz/2),math.floor(z1-sz/2)+1,2):
                    rect=box(x-sx/2,z-sz/2,x+sx/2,z+sz/2)
                    if free.covers(rect):
                        options.append((min(rect.distance(free.boundary),4),x,z,angle,rect))
        if options:
            _,x,z,angle,rect=max(options,key=lambda o:(o[0],o[2],-o[1]))
            chosen=dict(parcel=parcel['id'],x=x,z=z,w=w,d=d,yaw=angle,kind=len(sites)%3)
            assert free.covers(rect) and not rect.intersects(obstacles)
            obstacles=obstacles.union(rect.buffer(2))
            break
    if chosen:sites.append(chosen)
assert len(sites)>=6
out=R/'QuartierFontanelles'/'Strassenfronten.json'
crowns=[dict(x=b['center']['x'],z=b['center']['y'],w=b['size']['x'],d=b['size']['y'],height=b['height'],yaw=b['yaw'],kind=i%3) for i,b in enumerate(layout['buildings']) if b['placed'] and region.contains(Point(*b['center'].values())) and b['height']>30 and b['id'].endswith('/building')]
heights=sorted({s['height'] for s in crowns})
for s in crowns:s['kind']+=3*heights.index(s['height'])
out.write_text(json.dumps({'sites':sites,'crowns':crowns},indent=2)+'\n','utf-8')
print(len(sites),sites)
# Use the actual parcel polygons for the public paving. Existing beds, architecture,
# street furniture and native vegetation keep their current footprints and margins.
from shapely import constrained_delaunay_triangles
from Architecture import Model,PAVE,STONE
plazas=[]
for parcel in layout['parcels']:
    if parcel['id'] not in {s['parcel'] for s in sites}:continue
    parts=unary_union([Polygon([(p['x'],p['y']) for p in part['points']]) for part in parcel['parts']])
    courtyard=parts.buffer(-.55,join_style='mitre').difference(obstacles).simplify(.17,preserve_topology=True)
    groups=[courtyard] if courtyard.geom_type=='Polygon' else list(courtyard.geoms)
    groups=[g for g in groups if g.geom_type=='Polygon' and g.area>23]
    if not groups:continue
    center=parts.centroid;model=Model()
    verts=[];uv=[];inds=[]
    for g in groups:
        for t in constrained_delaunay_triangles(g).geoms:
            if not g.covers(t.representative_point()):continue
            v=list(t.exterior.coords)[:3];a,b,c=v
            # Unity Y-up top surface, projected x/z winding is clockwise.
            if (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])>0:v=[a,c,b]
            start=len(verts)//3
            for x,z in v:verts.extend((round(x-center.x,3),.085,round(z-center.y,3)));uv.extend((round(x,3),round(z,3)))
            inds.extend((start,start+1,start+2))
        for ring in [g.exterior,*g.interiors]:
            points=list(ring.coords)
            for a,b in zip(points,points[1:]):
                x,z=a[0]-center.x,a[1]-center.y;u,v=b[0]-center.x,b[1]-center.y
                model.face(STONE,[(x,-.12,z),(x,.085,z),(u,.085,v),(u,-.12,v)])
    model.s[PAVE]=dict(material=PAVE,vertices=verts,uv=uv,indices=inds)
    name='Parvis'+str(len(plazas))
    doc=dict(levels=[dict(screen=.004,surfaces=list(model.s.values()))],solids=[],walkSurface=True)
    (out.parent/(name+'.districtmodel')).write_text(json.dumps(doc,separators=(',',':')),'utf-8')
    plazas.append(dict(x=round(center.x,4),z=round(center.y,4),kind=len(plazas)))
out.write_text(json.dumps({'sites':sites,'crowns':crowns,'plazas':plazas},indent=2)+'\n','utf-8')
