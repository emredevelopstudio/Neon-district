"""Build the source-scanned sheet metal, mineral ground and fixtures of the starter lot."""
from functools import lru_cache
from hashlib import md5
import json
from math import ceil, cos, hypot, pi, sin
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageOps
from WohnhofAssets import finish, load, texture


SOURCES = Path(__file__).resolve().parent / "Quellen/Fontanelles"
ZINC = "FontanellesStarter/3D/Remise-Zink"
ROOF = "FontanellesStarter/3D/Remise-Dach"
WALL = "FontanellesStarter/3D/Remise-Kalkmauer"
YARD = "FontanellesStarter/3D/Remise-Hofboden"
STONE = "QuartierFontanelles/Werkbeton"
# Capture dimensions in metres, from Poly Haven's asset records.
SCANS = {"corrugated_iron_03": 2.0, "rusty_corrugated_iron": 2.0,
         "plaster_stone_wall_02": 2.12, "gravel_floor_02": 2.0,
         "grass_path_3": 1.0, "sparse_grass": 2.0}


@lru_cache(maxsize=None)
def catalog(asset):
    return json.loads((SOURCES/asset/"polyhaven-files.json").read_bytes())


def verified(path,entry):
    if md5(path.read_bytes()).hexdigest()!=entry["md5"]:
        raise ValueError("Poly Haven checksum mismatch for "+str(path))
    return path


@lru_cache(maxsize=None)
def scan(asset,channel):
    entries=catalog(asset)[channel]["1k"]
    extension="jpg" if "jpg" in entries else "png"
    path=verified(SOURCES/asset/(channel+"."+extension),entries[extension])
    with Image.open(path) as im:
        return im.convert("RGB")


def source_lamp():
    name="mounted_fluorescent_lights"
    entry=catalog(name)["gltf"]["1k"]["gltf"]
    path=verified(SOURCES/name/(name+"_1k.gltf"),entry)
    for relative,part in entry["include"].items():
        verified(path.parent/relative,part)
    return path


def pbr(name,color,normal,orm,repeat=1):
    ao,rough,metal=orm.split()
    # A shared URP mask carries red metallic, green occlusion and alpha smoothness.
    mask=texture(name+"-MRA",Image.merge("RGBA",(metal,ao,Image.new("L",ao.size),ImageOps.invert(rough))),"linear")
    return finish(name,color=texture(name+"-Farbe",color),normal=texture(name+"-Normal",normal,"normal"),
                  mask=mask,ao=mask,repeat=repeat)


def tile(asset,channel,extent,size):
    tile_size=(round(size[0]*SCANS[asset]/extent[0]),round(size[1]*SCANS[asset]/extent[1]))
    source=scan(asset,channel).resize(tile_size,Image.Resampling.LANCZOS)
    canvas=Image.new("RGB",size)
    for y in range(0,size[1],tile_size[1]):
        for x in range(0,size[0],tile_size[0]):
            canvas.paste(source,(x,y))
    # Mix three phases continuously in world space so the photographed patches
    # never line up in a grid. Tangent normals follow both mirrored axes.
    alt_x=ImageChops.offset(ImageOps.mirror(canvas),round(tile_size[0]*.47),round(tile_size[1]*.21))
    alt_y=ImageChops.offset(ImageOps.flip(canvas),round(tile_size[0]*.68),round(tile_size[1]*.58))
    if channel=="nor_gl":
        r,g,b=alt_x.split()
        alt_x=Image.merge("RGB",(ImageOps.invert(r),g,b))
        r,g,b=alt_y.split()
        alt_y=Image.merge("RGB",(r,ImageOps.invert(g),b))
    mx,my=variation(size)
    return Image.composite(alt_y,Image.composite(alt_x,canvas,mx),my)


@lru_cache(maxsize=None)
def variation(size):
    mx,my=Image.new("L",(256,192)),Image.new("L",(256,192))
    for j in range(192):
        for i in range(256):
            x,z=i/11,j/12
            u=.48+.52*sin(x*1.1+.66*z+1.91*sin(.82*z-.67*x))
            v=.43+.37*cos(.8*x-z+1.72*cos(.91*x+.53*z))
            mx.putpixel((i,j),round(255*max(0,min(1,u))))
            my.putpixel((i,j),round(255*v))
    return tuple(im.resize(size,Image.Resampling.BICUBIC) for im in (mx,my))


def wheel_paths(size):
    # The repeated approach to each place naturally presses two shallow paths
    # into the same gravel. Follow the four-metre-radius tested parking arcs.
    mask=Image.new("L",(768,512))
    draw=ImageDraw.Draw(mask)
    def pixel(x,z):
        return (round((x+16)*768/30),round((13-z)*512/20))
    for bay in (5.50,9.70):
        radius=4.2
        guide=[(-16,-3.10,0,1),(bay-radius,-3.10,0,1)]
        for j in range(1,43):
            a=pi*j/84
            guide.append((bay-radius+radius*sin(a),-3.10+radius*(1-cos(a)),-sin(a),cos(a)))
        guide.append((bay,3.5,-1,0))
        for side in (-.84,.84):
            trace=[pixel(x+side*nx,z+side*nz) for x,z,nx,nz in guide]
            draw.line(trace,fill=68,width=8,joint="curve")
    return mask.filter(ImageFilter.GaussianBlur(2.1)).resize(size,Image.Resampling.BICUBIC)


def drive_distance(x,z):
    """Centreline distance to the entrance and the two tested garage turns."""
    nearest=hypot(max(-16-x,0,x-5.5),z+3.10)
    for bay in (5.50,9.70):
        pivot=bay-4.2
        if x>=pivot and z<=1.10:
            nearest=min(nearest,abs(hypot(x-pivot,z-1.10)-4.2))
        nearest=min(nearest,hypot(x-bay,max(1.10-z,0,z-4.2)))
    return nearest


def ramp(v):
    v=max(0,min(1,v))
    return v*v*(3-2*v)


def ground_maps():
    # A unique 30 x 20 m bake joins gravel, walked-through earth and dry grass.
    # World axes line up with both doors, so the fork and worn tyre tracks stay put.
    size=(2048,1536)
    transition,grass,contact=(Image.new("L",(384,256)) for _ in range(3))
    for j in range(256):
        z=13-20*(j+.5)/256
        for i in range(384):
            x=-16+30*(i+.5)/384
            irregular=.46*sin(.89*x+.33*z)+.25*cos(2.6*z-.83*x)+.09*sin(4.2*x+2.8*z)
            parking=ramp((drive_distance(x,z)-1.64+irregular*.57)/1.73)
            # The narrow corridor becomes two clear aprons. Between the gravel
            # and planting, leave ragged soil edges instead of a beige rectangle.
            apron=ramp((x-1.5)*.7)*ramp((13.9-x)*1.15)*ramp((z+.20)*1.19)*ramp((8-z)*1.15)
            margin=parking*(1-apron*.92)
            # The actual walker route leaves the deck, passes the pool and forks east.
            path_x=-4.06+.17*cos(.82*z)
            along=hypot(x-path_x,max(-.7-z,0,z-8))
            across=hypot(z-2.40,max(-4.3-x,0,x-3.1))
            pool=hypot(x+.68,z-5.25)-1.84
            distance=min(along,across,max(0,pool))
            lawn=ramp((distance-.39)*.95+irregular*.43)*.86
            lawn=max(lawn,ramp((abs(z+3.0)-2.1)*.5)*ramp((6.0-z)*.6)*.54)
            # Subtle ambient contact darkening, independent of the current sun.
            pool_contact=1-ramp((abs(pool)-.02)*2.25)
            deck_edge=hypot(max(-10.29-x,0,x+2.71),abs(z-5.70))
            wall_edge=min(abs(z-12.64),abs(x+13.30) if z>2.1 else 2)
            footings=ramp((x-2.13)*2)*ramp((13.12-x)*2)*ramp((.71-z)*4)*ramp((z-.11)*3.5)
            occlusion=max(pool_contact*.15,(1-ramp(deck_edge*1.8))*.22,(1-ramp(wall_edge*1.7))*.24,footings*.16)
            transition.putpixel((i,j),round(255*margin))
            grass.putpixel((i,j),round(255*lawn))
            contact.putpixel((i,j),round(255*(1-occlusion)))
    transition=transition.resize(size,Image.Resampling.BICUBIC)
    grass=grass.resize(size,Image.Resampling.BICUBIC)
    tracks=wheel_paths(size)
    layers=[]
    for channel in ("Diffuse","nor_gl","arm"):
        gravel=tile("gravel_floor_02",channel,(30,20),size)
        if channel=="Diffuse":
            red,green,blue=gravel.split()
            gravel=Image.merge("RGB",(red.point(lambda v:v*.89),green.point(lambda v:v*.90),blue.point(lambda v:v*.87)))
        bare=tile("grass_path_3",channel,(30,20),size)
        green=tile("sparse_grass",channel,(30,20),size)
        compacted=Image.composite(bare,gravel,tracks)
        ground=Image.composite(Image.composite(green,bare,grass),compacted,transition)
        if channel=="Diffuse":
            ground=ImageChops.multiply(ground,contact.resize(size,Image.Resampling.BICUBIC).convert("RGB"))
        layers.append(ground)
    return layers


def prepare():
    for name,asset in ((ZINC,"corrugated_iron_03"),(ROOF,"rusty_corrugated_iron"),(WALL,"plaster_stone_wall_02")):
        name=name.split("/")[-1]
        pbr(name,scan(asset,"Diffuse"),scan(asset,"nor_gl"),scan(asset,"arm"),1/SCANS[asset])
    pbr(YARD.split("/")[-1],*ground_maps())


@lru_cache(maxsize=None)
def profile(asset):
    # Average a short vertical strip of the photographed displacement. Keeping
    # one profile per metal preserves the actual shape of its flute at the eave.
    height=scan(asset,"Displacement").convert("L")
    line=height.crop((0,height.height//4,height.width,height.height//2)).resize((256,1),Image.Resampling.BOX)
    lo,hi=line.getextrema()
    return [(line.getpixel((i,0))-lo)/max(hi-lo,1) for i in range(256)]


def depth(asset,x):
    u=(x/SCANS[asset])%1*256
    line=profile(asset)
    i=int(u)
    return .009*(line[i%256]*(1-(u-i))+line[(i+1)%256]*(u-i))


def clad(model,material,x,y,z,w,h,d,fine,outward):
    model.solid(x,y,z,w,h,d)
    model.box(material,x,y,z,w,h,d)
    if not fine:return
    along_z=d>w
    start=(z-d/2) if along_z else (x-w/2)
    length=d if along_z else w
    side=(x+outward*w/2) if along_z else (z+outward*d/2)
    count=ceil(length*128)
    def vertex(s,height):
        face=side+outward*(.003+depth("corrugated_iron_03",s))
        return (face,height,s) if along_z else (s,height,face)
    for i in range(count):
        left=start+length*i/count;right=start+length*(i+1)/count
        a,b=y-h/2,y+h/2
        verts=[vertex(left,a),vertex(left,b),vertex(right,b),vertex(right,a)]
        uv=[(left,a),(left,b),(right,b),(right,a)]
        reverse=(outward<0) if along_z else (outward>0)
        model.face(material,verts[::-1] if reverse else verts,uv[::-1] if reverse else uv)


def roof_skin(model,fine):
    count=ceil(10.92*128) if fine else 1
    for i in range(count):
        a=2.22+10.92*i/count;b=2.22+10.92*(i+1)/count
        da=depth("rusty_corrugated_iron",a) if fine else 0
        db=depth("rusty_corrugated_iron",b) if fine else 0
        verts=[(a,3.38+da,.22),(a,3.20+da,8.08),(b,3.20+db,8.08),(b,3.38+db,.22)]
        model.face(ROOF,verts,[(px,pz) for px,_,pz in verts])
        if fine:
            model.face(ROOF,[(a,3.31,.22),(a,3.38+da,.22),(b,3.38+db,.22),(b,3.31,.22)],
                       [(a,0),(a,.07+da),(b,.07+db),(b,0)])


def furnish(model,fine):
    for x in (5.02,10.44):
        model.solid(x,1.14,7.25,1.12,2.18,.53)
    if not fine:return
    rack=load(Path("Assets/Resources/Workshop42/steel_frame_shelves_01/steel_frame_shelves_01_1k.gltf"))
    lamp=load(source_lamp())
    for x in (5.02,10.44):
        rack.add(model,"Garagenregal",(x,.046,7.25),(1.098,2.14,.502))
    for x in (5.50,9.70):
        lamp.add(model,"Garagenlicht",(x,2.943,4.68),(1.25,.045,.059),select=lambda n:n.endswith("_d"))
    crate=load(Path("Assets/Art/WorldLife/Downloaded/plastic_crate_02/plastic_crate_02_1k.gltf"))
    # The source declares BLEND although its RGB texture has no alpha; its
    # handholds and side perforations are present in the actual imported mesh.
    crate.add(model,"Garagenkiste",(4.92,.69,7.25),(.505,.254,.405),rotation=4,cutout=True)
    crate.add(model,"Garagenkiste",(10.40,.18,7.25),(.505,.254,.405),rotation=-3,cutout=True)
    # 2026-12-03: workshop wall, storage and a sitting corner from CC0 models.
    import sys
    sys.path.insert(0,str(Path(__file__).resolve().parent.parent/"Wohnwagen20261203"))
    import Garage
    Garage.einrichten(model)


def grounds(model):
    a,b,c,d=-16,14,-7,13
    margins=((-7,-13.84,11.60),(-6.48,-15.16,12.42),(-4.51,-16,13.08),(-3.51,-16,13.79),
             (-1.44,-16,14),(.78,-14.58,14),(3.65,-13.86,13.94),(6.28,-13.77,13.85),
             (9.28,-13.93,13.88),(12.64,-13.47,13.88),(13,-11.36,13.48))
    for (z0,l0,r0),(z1,l1,r1) in zip(margins,margins[1:]):
        quad=[(l0,.044,z0),(l1,.044,z1),(r1,.044,z1),(r0,.044,z0)]
        model.face(YARD,quad,[((x-a)/(b-a),(z-c)/(d-c)) for x,_,z in quad])
    # The inside of the shed has its own physically continuous trowelled slab.
    pad=[(2.39,.054,.52),(2.39,.054,7.84),(12.98,.054,7.84),(12.98,.054,.52)]
    model.face(STONE,pad,[(px,pz) for px,_,pz in pad])
