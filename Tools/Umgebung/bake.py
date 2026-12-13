"""Bake daytime ground weights and visual bank sites from the installed map, in metres.

The red channel stores distance from asphalt, green stores crown cover, blue
stores bank relief (one metre at white). All geometry and navigation are read-only.
"""
import io
import json
import math
from pathlib import Path
import re
import struct
import uuid

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt, gaussian_filter

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "Assets"
RES = ASSETS / "Resources"
OUT = RES / "NeonLandscape/Day"
SIZE, STEP = 4096, 2.5
XMIN, ZMIN = -2110, -5110
POINT = rb"\{x: ([^,]+), y: [^,]+, z: ([^}]+)\}"
def cell(x, z):
    return (int((x-XMIN)//STEP), int((z-ZMIN)//STEP))

def meta(path, template, repeat=False):
    text = template.read_text(encoding="utf-8-sig")
    text = re.sub(r"(?m)^guid: \w+", "guid: "+uuid.uuid5(uuid.NAMESPACE_URL,"neon-day-land/"+path.name).hex,text,count=1)
    text = text.replace("maxTextureSize: 2048","maxTextureSize: 4096")
    if repeat: text=re.sub(r"(wrap[UVW]: )1",r"\g<1>0",text)
    Path(str(path)+".meta").write_text(text)

def bake():
    OUT.mkdir(parents=True,exist_ok=True)
    road = Image.new("L",(SIZE,SIZE))
    rd=ImageDraw.Draw(road)
    nav=(RES/"NeonMap/ExactNavigationBake.asset").read_bytes()
    assert b"sourceRevision: 83b3b2f0" in nav
    roads,other=nav.split(b"\n  roads:\n",1)[1].split(b"\n  lanes:\n")
    for record in roads.split(b"\n  - id: "):
        width=float(re.search(rb"    width: ([^\n]+)",record)[1])
        pts=[cell(float(x),float(z)) for x,z in re.findall(POINT,record)]
        if len(pts)>1: rd.line(pts,fill=255,width=max(2,math.ceil(width/STEP)))
    asphalt=distance_transform_edt(np.asarray(road)==0).astype(np.float32)*STEP
    reserve=road.copy()
    protected=ImageDraw.Draw(reserve)
    for x,z in re.findall(POINT,other):
        protected.point(cell(float(x),float(z)),fill=255)
    urban=json.loads(json.loads((RES/"NeonMap/UrbanLayout.json").read_text(encoding="utf-8-sig"))["payloadJson"])
    for parcel in urban["parcels"]:
        for part in parcel["parts"]:
            pts=[cell(p["x"],p["y"]) for p in part["points"]]
            if len(pts)>2: protected.polygon(pts,fill=255)
    for b in urban["buildings"]:
        if not b["placed"]: continue
        x,z=b["center"].values(); w,h=b["size"].values(); fx,fz=b["front"].values()
        protected.polygon([cell(x+a*w*fz/2+bv*h*fx/2,z-a*w*fx/2+bv*h*fz/2) for a,bv in ((-1,-1),(1,-1),(1,1),(-1,1))],fill=255)
    canopy=Image.new("L",(SIZE,SIZE))
    crowns=ImageDraw.Draw(canopy)
    def crown(x,z,r):
        a,b=cell(x,z); r=max(1,min(6,round(r/STEP)))
        crowns.ellipse((a-r,b-r,a+r,b+r),fill=245)
    for file in (RES/"NeonForest").glob("Chunk*_*.prefab"):
        for x,z,h,w in re.findall(POINT+rb"\s+height: ([\w.+-]+)\s+width: ([\w.+-]+)",file.read_bytes()):
            crown(float(x),float(z),float(h)*float(w)*.29)
    bank=(RES/"NeonMapNaturalAssets/Bank.asset").read_text()
    catalogue, placements=bank.split("\n  placements:\n")
    species=[(float(re.search(r"actualVertexRadius: ([^\n]+)",e)[1]),"tree: 1" in e) for e in catalogue.split("\n  species:")[1].split("\n  - id: ")[1:]]
    for item in placements.split("  - id: ")[1:]:
        x,z=map(float,re.search(POINT,item.encode()).groups())
        rad,tree=species[int(re.search(r"species: (\d+)",item)[1])]
        if tree: crown(x,z,rad*float(re.search(r"scale: ([^\n]+)",item)[1]))
    for file in (ASSETS/"ExternalPacks/Resources/ExteriorPack/Sites").glob("*.bytes"):
        s=io.BytesIO(file.read_bytes())
        version,count=struct.unpack("<ii",s.read(8))
        if version!=1: continue
        for _ in range(count):
            n,=struct.unpack("<i",s.read(4)); name=s.read(n).decode()
            x,z,_,_,scale=struct.unpack("<5f",s.read(20))
            radius={"norway-spruce":3.8,"silver-birch":3,"sugar-maple":4.6,"young-spruce":1.7}.get(name)
            if radius: crown(x,z,scale*radius)
            elif "fence" in name or "hedge" in name: crown(x,z,1)
    clearance=distance_transform_edt(np.asarray(reserve)==0).astype(np.float32)*STEP
    relief=np.zeros((SIZE,SIZE),np.uint8)
    rng=np.random.default_rng(41937)
    mounds=[]
    for cx,cz,spread,n in [(2232,2187,210,35),(2670,2490,320,42),(2950,2760,290,32),(1750,1600,450,28),(-1700,1560,300,24)]:
        for _ in range(n*18):
            if n==0: break
            x,z=np.array([cx,cz])+rng.uniform(-spread,spread,2)
            ix,iz=cell(x,z)
            rx,rz=rng.uniform(10,24),rng.uniform(6,12)
            if clearance[iz,ix]<rx+12 or any(math.hypot(x-a,z-b)<rx+r+6 for a,b,r,*_ in mounds): continue
            h=float(rng.uniform(.24,.68)); angle=float(rng.uniform(0,math.tau))
            mounds.append((x,z,rx,rz,h,angle)); n-=1
            r=math.ceil(rx/STEP)+2
            gx=(XMIN+(np.arange(ix-r,ix+r+1)+.5)*STEP-x)[None,:]
            gz=(ZMIN+(np.arange(iz-r,iz+r+1)+.5)*STEP-z)[:,None]
            u=(gx*math.cos(angle)+gz*math.sin(angle))/rx; v=(-gx*math.sin(angle)+gz*math.cos(angle))/rz
            relief[iz-r:iz+r+1,ix-r:ix+r+1]=np.rint(255*h*np.maximum(0,1-u*u-v*v)**2).astype(np.uint8)
    # Garden plots and all vehicle lanes are excluded. Cluster the understory
    # at real tree skirts and on the shoulders of certified open banks.
    canopy_pixels=np.asarray(canopy)
    edge=(gaussian_filter(canopy_pixels,1.6)>35) & (canopy_pixels<240) & (clearance>8)
    ez,ex=np.nonzero(edge)
    targets=[]
    for sample in rng.choice(len(ex),min(4200,len(ex)),replace=False):
        ix,iz=ex[sample],ez[sample]
        targets.append((XMIN+(ix+.5)*STEP,ZMIN+(iz+.5)*STEP))
    for x,z,rx,rz,h,angle in mounds:
        targets.append((x+rx*.37*math.cos(angle),z+rx*.37*math.sin(angle)))
    beds=[]
    for x,z in targets:
        for j in range(int(rng.integers(3,8))):
            px=x+rng.normal(0,1.05);pz=z+rng.normal(0,.87)
            ix,iz=cell(px,pz)
            if clearance[iz,ix]>7:
                beds.append((px,pz,float(rng.uniform(0,360)),float(rng.uniform(.38,.86))))
    from collections import Counter
    assert max(Counter((int(x//64),int(z//64)) for x,z,*_ in beds).values())<1024
    with (OUT/"Understory.bytes").open("wb") as f:
        f.write(struct.pack("<i",len(beds)))
        for row in beds:f.write(struct.pack("<4f",*row))
    with (OUT/"Banks.bytes").open("wb") as f:
        f.write(struct.pack("<i",len(mounds)))
        for row in mounds: f.write(struct.pack("<6f",*row))
    rgb=np.stack((np.uint8(np.clip(asphalt/30,0,1)*255),gaussian_filter(np.asarray(canopy),1.35),relief),axis=2)
    Image.fromarray(np.flipud(rgb)).save(OUT/"Habitat.png")
    # Generate a periodic optical density field; a directional cookie repeats at its edges.
    white=rng.normal(size=(256,256))
    field=gaussian_filter(white,(12,23),mode="wrap")+gaussian_filter(white,(4,8),mode="wrap")*.12
    t=np.clip((field-np.percentile(field,16))/(np.percentile(field,87)-np.percentile(field,16)),0,1)
    light=np.uint8(np.rint(255*(.76+.24*t*t*(3-2*t))))
    Image.fromarray(light).convert("RGB").save(OUT/"CloudTransmission.png")
    template=RES/"NeonMapFacade/Irradiance/Day.png.meta"
    for name in ["Habitat.png","CloudTransmission.png"]: meta(OUT/name,template,name.startswith("Cloud"))
    meta(OUT/"Banks.bytes",next((ASSETS/"ExternalPacks/Resources/ExteriorPack/Sites").glob("*.bytes.meta")))
    meta(OUT/"Understory.bytes",next((ASSETS/"ExternalPacks/Resources/ExteriorPack/Sites").glob("*.bytes.meta")))
    print(f"{len(beds)} fern positions; {len(mounds)} banks, minimum conservative clearance {min(clearance[cell(x,z)[1],cell(x,z)[0]]-rx for x,z,rx,*_ in mounds):.1f} m")

if __name__=="__main__": bake()
