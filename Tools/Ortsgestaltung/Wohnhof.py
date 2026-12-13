"""Author the private Fontanelles caravan lot in the existing property's local metres."""
from math import cos, sin, pi
from pathlib import Path
import json
import random
import re
import uuid

from PIL import Image, ImageDraw, ImageFont
import Remisenhof
from Architecture import Model, ART, MET, BR, GLOW, STONE, RUB
from WohnhofImport import SOURCES, caravan, garden
from WohnhofAssets import load as load_asset, finish, texture, DEST


RES = Path("Assets/Resources")
OUT = RES / "FontanellesStarter"
HOME = "FontanellesHouse/Materials/"
SHELL = "FontanellesStarter/Elfenbeinlack"
GRAPHIC = "FontanellesStarter/Reiseandenken"
TEAL = ART + "Werkstattlack"
PAVERS = ART + "Kalksteinpflaster"
ROAD = "NeonCity50/Asphalt"
WOOD = HOME + "Pale timber floor"
LINEN = HOME + "Warm linen"
SILVER = HOME + "Steel"
SOIL = HOME + "Soil"
TIMBER = HOME + "Wood"


def metadata(path, template):
    meta = Path(str(template) + ".meta").read_text(encoding="utf-8-sig")
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "neondistrict/wohnwagen/" + path.name).hex
    Path(str(path) + ".meta").write_text(re.sub(r"(?m)^guid: \w+", "guid: " + guid, meta, count=1), encoding="utf-8")
    return guid


def surface_material(name, source, colors, smoothness, metallic, image=None, repeat=1):
    """Publish an instanced URP finish and an optional original seamless surface."""
    text = source.read_text(encoding="utf-8-sig")
    text = re.sub(r"(?m)^  m_Name: .*", "  m_Name: " + name, text, count=1)
    text = text.replace("m_EnableInstancingVariants: 0", "m_EnableInstancingVariants: 1")
    for prop in ("_Color", "_BaseColor", "_EmissionColor"):
        r, g, b = (0, 0, 0) if prop == "_EmissionColor" else colors
        text = re.sub(r"- " + prop + ": .*", f"- {prop}: {{r: {r}, g: {g}, b: {b}, a: 1}}", text)
    text = re.sub(r"- _Smoothness: .*", f"- _Smoothness: {smoothness}", text)
    text = re.sub(r"- _Metallic: .*", f"- _Metallic: {metallic}", text)
    if image is not None:
        texture = OUT / (name + ".png")
        image.save(texture, optimize=True)
        guid = metadata(texture, RES / "VillaSurfaceRefresh/Marble006/color.jpg")
        for prop in ("_BaseMap", "_MainTex"):
            pattern = r"(- " + prop + r":\s*\n\s*m_Texture:) [^\n]+(\n\s*m_Scale:) [^\n]+"
            text = re.sub(pattern, lambda m: m[1] + " {fileID: 2800000, guid: " + guid + ", type: 3}"
                          + m[2] + f" {{x: {repeat}, y: {repeat}}}", text)
    dest = OUT / (name + ".mat")
    dest.write_text(text, encoding="utf-8")
    metadata(dest, source)


def paint_fixtures(source):
    count = 256
    skin = Image.new("RGB", (count, count))
    rng = random.Random(7041)
    for j in range(count):
        v = j * 2 * pi / count
        for i in range(count):
            u = i * 2 * pi / count
            patina = 3*sin(u + 2*sin(v)) + 2.7*cos(2*v-u) + 1.8*cos(5*v+3*u) + rng.uniform(-3,3)
            skin.putpixel((i,j), tuple(int(c + patina) for c in (201,201,193)))
    surface_material("Elfenbeinlack", source, (1,1,1), .41,.22,skin,.49)


def paint_and_print():
    OUT.mkdir(exist_ok=True)
    metadata(OUT, RES / "QuartierFontanelles")
    source = RES / (TEAL + ".mat")
    paint_fixtures(source)

    # Printed souvenirs and the enamel number plate share one small mipmapped sheet.
    sheet = Image.new("RGB", (1024, 384), "#eee4c8")
    d = ImageDraw.Draw(sheet)
    def font(size, name="bahnschrift.ttf"):
        return ImageFont.truetype(str(Path("C:/Windows/Fonts") / name), size)
    d.rounded_rectangle((6, 6, 501, 181), radius=17, fill="#264b4a", outline="#c6b38c", width=6)
    d.text((28, 96), "04", font=font(108), fill="#f7eac9", anchor="lm")
    d.text((190, 72), "FONTANELLES", font=font(35), fill="#fff0ca", anchor="lm")
    d.text((191, 120), "COUR  DES  PINS", font=font(23), fill="#d7bc8a", anchor="lm")
    d.rectangle((518, 6, 1018, 181), fill="#e5d8bf")
    d.polygon([(525, 146), (695, 41), (770, 109), (873, 51), (1012, 151)], fill="#73918a")
    d.polygon([(525, 149), (657, 117), (761, 137), (870, 101), (1012, 131), (1012, 172), (525, 172)], fill="#546d5d")
    d.ellipse((908, 24, 949, 65), fill="#cb7959")
    d.text((540, 17), "STRADA ALTA", font=font(25, "georgia.ttf"), fill="#35494a")
    d.rectangle((8, 197, 502, 375), fill="#b8c4ab")
    for off in range(-250, 650, 18):
        d.arc((off, 210, off + 180, 393), 190, 340, fill="#859b85", width=2)
    route = [(29, 346), (98, 311), (132, 318), (203, 245), (272, 280), (339, 222), (404, 238), (470, 208)]
    d.line(route, fill="#fbf1d0", width=12)
    d.line(route, fill="#a66f52", width=4)
    d.text((28, 205), "ROUTE  07", font=font(33), fill="#294b48")
    d.rectangle((523, 196, 1018, 376), fill="#2d5453")
    d.text((770, 278), "Marée", font=font(95, "georgiai.ttf"), fill="#f4e7bc", anchor="mm")
    d.line((575, 343, 965, 343), fill="#e3a16c", width=4)
    tex = OUT / "Druckbogen.png"
    sheet.save(tex, optimize=True)
    tex_guid = metadata(tex, Path("Assets/Art/FontanellesQuartier/Schilderatlas.png"))
    source = RES / (ART + "Siebdruck.mat")
    material = source.read_text(encoding="utf-8-sig").replace("m_Name: Siebdruck", "m_Name: Reiseandenken")
    material = re.sub(r"(fileID: 2800000, guid: )\w+", lambda m: m[1] + tex_guid, material)
    material = re.sub(r"- _EmissionColor: .*", "- _EmissionColor: {r: 0.08, g: 0.075, b: 0.06, a: 1}", material)
    dest = OUT / "Reiseandenken.mat"
    dest.write_text(material, encoding="utf-8")
    metadata(dest, source)


def panel(m, region, x, y, z, w, h, north=False):
    u, v = (region % 2) * .5, .5 if region < 2 else 0
    dx = -w / 2 if north else w / 2
    m.face(GRAPHIC, [(x-dx,y-h/2,z), (x-dx,y+h/2,z), (x+dx,y+h/2,z), (x+dx,y-h/2,z)],
           [(u+.009,v+.016),(u+.009,v+.485),(u+.491,v+.485),(u+.491,v+.016)])


def solid(m, material, x, y, z, w, h, d):
    m.box(material,x,y,z,w,h,d)
    m.solid(x,y,z,w,h,d)


def top(m, material, x, z, w, d, height):
    a,b=x-w/2,x+w/2
    c,e=z-d/2,z+d/2
    m.face(material,[(a,height,c),(a,height,e),(b,height,e),(b,height,c)])


def tube(m, material, a, b, radius, sides=10):
    m.beam(material,a,b,radius,sides)


def garage_finishes():
    Remisenhof.prepare()


def garage(m,fine):
    siding = Remisenhof.ZINC
    roofing = Remisenhof.ROOF
    west, east, front, back = 2.55, 12.81, .64, 7.73
    center = (west + east) / 2
    # The pool-side door has a clear, level threshold. Low concrete curbs and
    # steel channels carry the galvanized skin on all four elevations.
    for start, end in ((front,1.46), (3.39,back)):
        Remisenhof.clad(m,siding,west,1.58,(start+end)/2,.22,3.08,end-start,fine,-1)
        m.box(Remisenhof.WALL,west,.19,(start+end)/2,.30,.30,end-start)
    Remisenhof.clad(m,siding,west,2.72,2.425,.22,.80,1.93,fine,-1)
    for z in (1.50,3.35):
        m.box(TEAL,west,1.175,z,.29,2.27,.075)
    m.box(TEAL,west,2.29,2.425,.29,.092,1.93)
    # Folded back flat against the inner wall, clear of the walking line.
    solid(m,TEAL,2.726,1.13,4.22,.058,2.16,1.64)
    if fine:
        m.box(SILVER,2.779,1.05,4.87,.05,.043,.16)
        m.box(TEAL,2.764,.83,4.22,.016,.88,1.40)

    Remisenhof.clad(m,siding,east,1.58,(front+back)/2,.22,3.08,back-front,fine,1)
    m.box(Remisenhof.WALL,east,.19,(front+back)/2,.30,.30,back-front)
    width = east-west+.26
    Remisenhof.clad(m,siding,center,1.58,back,width,3.08,.22,fine,1)
    m.box(Remisenhof.WALL,center,.19,back,width,.30,.30)
    if fine:
        # A local rally pennant and shelving for the owner's boxes and photo albums.
        m.box(WOOD,7.62,1.90,7.56,1.17,.61,.075)
        m.panel(6,7.62,1.90,7.516,1.12,.56)
    Remisenhof.furnish(m,fine)
    # Simple weathered backboard facing the pool. The rim and hanging net
    # are real silhouettes in both detail levels.
    m.box(MET,2.34,2.45,5.35,.22,.38,.45)
    m.box(SHELL,2.205,2.57,5.35,.085,.88,1.37)
    for z in (5.09,5.61):
        m.box(BR,2.157,2.48,z,.012,.33,.027)
    for y in (2.32,2.64):
        m.box(BR,2.157,y,5.35,.012,.027,.54)
    tube(m,MET,(2.16,2.32,5.35),(2.06,2.32,5.35),.025,6)
    n=16 if fine else 10
    for i in range(n):
        a,b=i*2*pi/n,(i+1)*2*pi/n
        rim=(1.83+.225*cos(a),2.32,5.35+.225*sin(a))
        end=(1.83+.225*cos(b),2.32,5.35+.225*sin(b))
        tube(m,roofing,rim,end,.015,5)
        if fine and i%2==0:
            mid=(1.83+.18*cos(b),2.17,5.35+.18*sin(b))
            low=(1.83+.13*cos(a),2.06,5.35+.13*sin(a))
            tube(m,LINEN,rim,mid,.0055,4)
            tube(m,LINEN,mid,low,.0055,4)

    # A shared lintel leaves the entire car entrance clear. The raised roller
    # shutter, its guides and its hood are visible from the road and courtyard.
    for x in (2.78,12.58):
        Remisenhof.clad(m,siding,x,1.58,front,.72,3.08,.26,fine,-1)
        m.box(Remisenhof.WALL,x,.19,front,.75,.30,.33)
    solid(m,STONE,center,2.94,front,9.08,.36,.29)
    for x in (3.15,12.21):
        m.box(MET,x,1.39,.70,.075,2.70,.097)
    m.box(MET,center,2.91,.90,9.25,.40,.47)
    m.box(TEAL,center,2.70,.98,9.09,.19,.075)
    m.box(RUB,center,2.586,.98,9.09,.04,.084)
    for y in (2.67,2.73,2.79):
        m.box(SILVER,center,y,.934,9.09,.012,.018)
    # A shaded timber fascia and stone-banded jambs make the broad
    # opening read as a small remisa instead of a retail loading bay.
    m.box(TIMBER,center,3.105,.282,10.50,.162,.155)
    for x in (2.71,12.65):
        m.box(Remisenhof.WALL,x,.51,.475,.60,.91,.11)
    for z in (1.48,3.37):
        m.box(TIMBER,2.409,1.225,z,.088,2.26,.085)
    m.box(TIMBER,2.409,2.322,2.425,.095,.108,1.98)
    # Oxidised roof drains to the back gutter. The metal's metre-scale UVs
    # run across the slope; the same roll profile continues along the eaves.
    Remisenhof.roof_skin(m,fine)
    underlay=[(13.14,3.27,.22),(13.14,3.09,8.08),(2.22,3.09,8.08),(2.22,3.27,.22)]
    m.face(siding,underlay)
    # A continuous up-facing liner below the flutes closes the sun shadow.
    # Its flat normal prevents gaps from caster bias on the adjacent tiny folds.
    m.face(siding,[(x,y+.012,z) for x,y,z in reversed(underlay)])
    m.solid(center,3.21,4.15,10.92,.18,7.86)
    for x in (2.40,12.96):
        fascia=[(x,3.07,.42),(x,3.36,.42),(x,3.19,7.92),(x,3.07,7.92)]
        m.face(MET,fascia)
        m.face(MET,fascia[::-1])
    m.box(roofing,center,3.22,.39,10.93,.31,.13)
    m.box(MET,center,3.12,7.96,10.93,.18,.14)
    if fine:
        tube(m,MET,(12.95,3.12,7.94),(12.95,.18,7.94),.054)
        for z in (2.15,4.68,7.14):
            m.box(MET,center,3.045,z,10.07,.14,.085)
    for xx in (5.50,9.70):
        for dx in (-1.45,1.45):
            for zz,sign in ((.50,1),(6.36,-1)):
                top(m,SHELL,xx+dx,zz+sign*.29,.055,.57,.057)
                top(m,SHELL,xx+dx-(.16 if dx>0 else -.16),zz,.37,.055,.057)


def garden_pool(m,fine):
    # The pool's solid footprint stays between the deck and the side entrance.
    cx,cz,r = -.68,5.25,1.86
    load_asset(SOURCES/"innerscene-pool.glb").add(m,"Pool-3D",(cx,.057,cz),(3.72,.87,3.72))
    # Consecutive slices approximate the rounded footprint without square corner obstructions.
    for j in range(12):
        offset=(j+.5)*r/6-r
        span=2*(r*r-offset*offset)**.5
        m.solid(cx,.476,cz+offset,span,.86,r/6)
    # External ladder leans against the front edge of the coping.
    for x in (cx-.24,cx+.24):
        tube(m,SILVER,(x,.06,cz-r-.42),(x,1.11,cz-r-.03),.031,7)
        tube(m,SILVER,(x,1.11,cz-r-.03),(x,1.14,cz-r+.16),.031,7)
        tube(m,SILVER,(x,1.14,cz-r+.16),(x,.80,cz-r+.25),.031,7)
    for y in (.30,.52,.74):
        z=cz-r-.42+(y-.06)*.37
        tube(m,SILVER,(cx-.24,y,z),(cx+.24,y,z),.027,7)
    if fine:
        for j in range(24):
            a,b=j*2*pi/24,(j+1)*2*pi/24
            for k in range(6):
                def ring(t,s):
                    rad=.32+.092*cos(s)
                    return (cx+.64+rad*cos(t),.852+.084*sin(s),cz+.50+rad*sin(t))
                u,v=k*pi/3,(k+1)*pi/3
                m.face(BR,[ring(a,u),ring(a,v),ring(b,v),ring(b,u)])


def footstones(m, fine):
    stone="NeonCity50/StoneWarm"
    rng=random.Random(451)
    centres=[(-4.09+.09*sin(i*.96),2.58+i*.45) for i in range(8)]
    centres.extend((-3.45+i*.46,2.39+.06*cos(i*.92)) for i in range(13))
    for i,(x,z) in enumerate(centres):
        along=i<8
        w,d=(rng.uniform(.70,.86),.39) if along else (.392,rng.uniform(.65,.78))
        hw,hd=w/2,d/2
        if fine:
            corners=[(-hw+.08,-hd),(-hw,-hd+.09),(-hw,hd-.06),(-hw+.11,hd),
                     (hw-.09,hd),(hw,hd-.11),(hw,-hd+.07),(hw-.07,-hd)]
        else:
            corners=[(-hw,-hd),(-hw,hd),(hw,hd),(hw,-hd)]
        for j in range(0,len(corners),2):
            path=[(x,.051,z)]+[(x+corners[k%len(corners)][0],.051,z+corners[k%len(corners)][1])
                                for k in (j,j+1,j+2)]
            m.face(stone,path,[(px,pz) for px,_,pz in path])


def yard(m,fine):
    # First and only garage support selected by the play code. Adjacent strips
    # connect this flat pad to the existing driveway without entering the street.
    m.solid(-4.8,-.09,3.0,38.4,.26,20.0)
    m.solid(-20,-.09,-20.95,8.0,.26,27.9)
    top(m,ROAD,-20,-14.50,8.0,40.8,.041)
    Remisenhof.grounds(m)
    footstones(m,fine)
    top(m,WOOD,-6.50,6.80,7.58,2.18,.068)
    m.solid(-6.50,.053,6.80,7.58,.03,2.18)
    if fine:
        for j in range(13):
            top(m,TIMBER,-6.50,5.78+j*.16,7.56,.009,.069)
    wall=Remisenhof.WALL
    for x,z,w,d,h in ((.20,12.65,27.12,.20,1.02),(-13.31,7.42,.21,10.45,.88),
                       (-9.95,-5.68,6.95,.21,.72),(13.84,9.89,.20,5.67,.95)):
        solid(m,wall,x,.04+h/2,z,w,h,d)
        m.box(STONE,x,h+.071,z,w+.075,.061,d+.075)
    garden_pool(m,fine)
    garden(m,fine)
    festoon(m,fine)
    m.box(TEAL,-15.60,.81,-8.30,.13,1.54,.13)
    m.box(TEAL,-15.60,1.32,-8.30,1.07,.48,.11)
    panel(m,0,-15.60,1.32,-8.365,1.04,.41)
    m.solid(-15.60,.82,-8.30,1.07,1.55,.13)
    # Two planted stone pockets sit against the short street-facing wall.
    for x,w in ((-11.78,2.57),(-8.28,2.83)):
        m.box(Remisenhof.WALL,x,.172,-5.47,w,.27,1.10)
        m.box(SOIL,x,.306,-5.47,w-.17,.023,.94)
        m.solid(x,.167,-5.47,w,.258,1.10)
    for xx,z in [(-4.82,7.69),(2.55,.51),(2.365,2.84)]:
        m.box(MET,xx,2.07,z,.15,.28,.12)
        m.box(GLOW,xx,2.07,z-.07,.105,.19,.045)


# 13.12.2026: string lights over the sitting area and the pool path, so the yard is lit at night (user: the home
# must have lights at night). Two timber posts; the strands hang from the awning's front corners (y 2.14).
BULB = "FontanellesStarter/3D/Lichterkette-Birne"
FESTOON_POSTS = ((-12.30,2.70),(-2.90,.90))  # east post clear of the view onto the caravan front
FESTOON_STRANDS = (((-7.00,2.05,4.65),(-12.30,2.55,2.70)),((-12.30,2.55,2.70),(-2.90,2.55,.90)),
                   ((-2.90,2.55,.90),(-2.35,2.05,4.65)),((-2.35,2.05,4.65),(2.45,2.40,5.80)))
FESTOON_LIGHTS = [
    dict(name="Lichterkette Sitzplatz",position=[-9.40,2.25,3.50],aim=[-9.40,.05,3.60],
         color=[1,.78,.52],range=6.5,angle=150,intensity=2.2),
    dict(name="Lichterkette Poolweg",position=[-1.20,2.25,4.30],aim=[-1.10,.05,4.20],
         color=[1,.78,.52],range=6.5,angle=150,intensity=2.0)]


def bulb_material():
    # Warm 2200 K glow; the shared Lichtband (2.5, 2.12, 1.65) burns out to white cubes at night exposure.
    name=BULB.split("/")[-1]
    glow=texture(name+"-Gluehen",Image.new("RGB",(4,4),(255,178,96)))
    finish(name,emission=glow,rgb=(1,.93,.82,1),smoothness=.6,two_sided=True)
    path=DEST/(name+".mat")
    text,count=re.subn(r"(- _EmissionColor:) \{[^}]*\}",r"\1 {r: 2.4, g: 2.4, b: 2.4, a: 1}",path.read_text(encoding="utf-8"))
    assert count==1
    path.write_text(text,encoding="utf-8")


def festoon(m,fine):
    for x,z in FESTOON_POSTS:
        solid(m,TIMBER,x,1.35,z,.10,2.70,.10)
        m.box(MET,x,2.60,z,.14,.05,.14)
    if not fine:return
    for a,b in FESTOON_STRANDS:
        steps=max(4,round(((b[0]-a[0])**2+(b[2]-a[2])**2)**.5/.55))
        # Parabolic sag of 22 cm at mid span; a bulb hangs under every node except the two ends.
        pts=[tuple(a[k]+(b[k]-a[k])*t/steps for k in range(3)) for t in range(steps+1)]
        pts=[(x,y-.88*(t/steps)*(1-t/steps),z) for t,(x,y,z) in enumerate(pts)]
        for p,q in zip(pts,pts[1:]):tube(m,MET,p,q,.006,4)
        for x,y,z in pts[1:-1]:
            m.box(MET,x,y-.035,z,.022,.035,.022)
            m.beam(BULB,(x,y-.052,z),(x,y-.112,z),.024,8)
            m.box(BULB,x,y-.118,z,.032,.012,.032)


def build(fine):
    m=Model()
    yard(m,fine)
    garage(m,fine)
    caravan(m,fine)
    return m


def write_model():
    paint_and_print()
    garage_finishes()
    bulb_material()
    near,far=build(True),build(False)
    # At the distant switch even the individual upholstery and fittings are
    # subpixel. Preserve the caravan skin, transparency, windows, accent
    # graphics and lit fixtures while coalescing the secondary finishes.
    distant_alias={BR:SILVER, RUB:MET, LINEN:SHELL, SOIL:MET}
    for source,target in distant_alias.items():
        detail=far.s.pop(source,None)
        if detail is None:continue
        surface=far.s.setdefault(target,dict(material=target,vertices=[],uv=[],indices=[]))
        offset=len(surface["vertices"])//3
        surface["vertices"].extend(detail["vertices"])
        surface["uv"].extend(detail["uv"])
        surface["indices"].extend(i+offset for i in detail["indices"])
    levels=[]
    for screen,model in ((.31,near),(.013,far)):
        for surface in model.s.values():
            # Rounded end panel quads collapse to one triangle at their tips.
            indices=surface["indices"]
            v=surface["vertices"]
            filtered=[]
            for i in range(0,len(indices),3):
                triangle=indices[i:i+3]
                a,b,c=[v[index*3:index*3+3] for index in triangle]
                ab=[b[j]-a[j] for j in range(3)]
                ac=[c[j]-a[j] for j in range(3)]
                area=sum((ab[j]*ac[(j+1)%3]-ab[(j+1)%3]*ac[j])**2 for j in range(3))
                if area>1e-15:filtered.extend(triangle)
            surface["indices"]=filtered
        levels.append(dict(screen=screen,surfaces=list(model.s.values())))
    from Einrichtung import LIGHTS
    fixtures=LIGHTS+FESTOON_LIGHTS+[
              dict(name="Garagenlicht",position=[7.65,2.82,4.9],aim=[7.65,.1,3.6],
                   color=[1,.91,.76],range=8,angle=121,intensity=5.4),
              dict(name="Wandleuchte am Hofweg",position=[2.26,2.12,2.72],aim=[-.45,.06,2.67],
                   color=[1,.72,.44],range=6.2,angle=97,intensity=3.3)]
    path=OUT/"Wohnhof.districtmodel"
    path.write_text(json.dumps(dict(levels=levels,solids=near.solids,lights=fixtures),
                               separators=(",",":"),allow_nan=False),encoding="utf-8")
    metadata(path,RES/"QuartierFontanelles/Bahnwerk.districtmodel")
    return path


if __name__=="__main__":
    print(write_model())
