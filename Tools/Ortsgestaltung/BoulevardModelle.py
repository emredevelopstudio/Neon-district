"""Street-level Fontanelles architecture, using the existing streamed building importer and surfaces."""
import math
import re
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
from Architecture import Model, ROOT, ART, MET, BR, STONE, WHITE, WOOD, GLOW
from Oberflaechen import texture
from BoulevardPlan import metadata

FACADE="NeonMapFacade/Materials/"
ROOM=[FACADE+"edd2fb9a00803eb5",FACADE+"5563dc5c541d56d8",FACADE+"e56281eea3839bb9"]
SHOP=FACADE+"0c8904c3bfb0ecfa"
FAR="NeonMapFacade/DistantWindows"
FACE=[FACADE+"74ba1aa590120141",FACADE+"ab7d346f6cbc7df4",FACADE+"a5897aaf83905e0e"]
PAVE=ART+"BoulevardPlatten"
PRINT=ART+"BoulevardSchrift"
ENAMEL=ART+"BahnhofsEmaille"
FERN="NeonForest/Fern"
UV=[(0,0),(0,1),(1,1),(1,0)]
NAMES=("HotelLumen","BureauSilex","HalleMercato")


def materials():
    """Reuse existing scans and rain/room shader paths. One shared business sign atlas."""
    source=ROOT/"Kalksteinpflaster.mat"
    dest=ROOT/"BoulevardPlatten.mat"
    s=source.read_text(encoding="utf-8-sig").replace("m_Name: Kalksteinpflaster","m_Name: BoulevardPlatten")
    guid=re.search(r"(?m)^guid: (\w+)",Path("Assets/Resources/NeonLandscape/GroundWorld.shader.meta").read_text())[1]
    s=re.sub(r"(m_Shader: \{fileID: 4800000, guid: )\w+",lambda m:m[1]+guid,s)
    s=re.sub(r"m_ValidKeywords:\n(?:  - \w+\n)+","m_ValidKeywords: []\n",s)
    s=s.replace("    m_Floats:\n","    m_Floats:\n    - _WeatherResponse: 1\n    - _DryAmount: 0\n    - _MacroStrength: 0.06\n    - _MetresPerTile: 2.1\n")
    dest.write_text(s,encoding="utf-8");metadata(dest,source)
    img=Image.new("RGB",(1024,1024))
    draw=ImageDraw.Draw(img)
    labels=[
        ("LUMEN","H O T E L   •   F O N T A N E L L E S","#b49a77","#f9f4de","georgia.ttf"),
        ("S I L E X","A R C H I T E C T U R E   &   D E S I G N","#284d54","#edf4ee","bahnschrift.ttf"),
        ("MERCATO","PANETTERIA    /    TAVOLA  CALDA","#773c31","#fff0d3","georgia.ttf"),
        ("DA LUCIA","OSTERIA    /    DAL  1978","#274d3f","#ebd2a2","georgiai.ttf"),
        ("WESTBOGEN","AUSLIEFERUNG    /    SERVICE","#243e44","#e9ce9c","bahnschrift.ttf"),
        ("GÜTERHALLE 7","WERKHALLE    /    ABSTELLGLEIS","#6a3d32","#ecdab1","bahnschrift.ttf"),
        ("FON-EST","F O N T A N E L L E S    /    S T A D T M A R K T","#dde0cd","#344d40","bahnschrift.ttf"),
        ("FAHRERBÜRO","ANMELDUNG    /    CLUBABEND","#334c4b","#f0dcb5","bahnschrift.ttf")]
    for i,(name,sub,bg,ink,font) in enumerate(labels):
        x=(i%2)*512;y=(i//2)*256
        draw.rectangle((x,y,x+511,y+255),fill=bg)
        draw.line((x+31,y+35,x+480,y+35),fill=ink,width=2)
        draw.line((x+31,y+217,x+480,y+217),fill=ink,width=2)
        size=81
        while True:
            f=ImageFont.truetype("C:/Windows/Fonts/"+font,size)
            if draw.textlength(name,font=f)<=450:break
            size-=1
        draw.text((x+256,y+108),name,font=f,fill=ink,anchor="mm")
        draw.text((x+256,y+183),sub,font=ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf",18),fill=ink,anchor="mm")
    tex=texture("Boulevard-Gewerbe",img,"color")
    original=ROOT/"Siebdruck.mat";dest=ROOT/"BoulevardSchrift.mat"
    s=original.read_text().replace("m_Name: Siebdruck","m_Name: BoulevardSchrift")
    s=re.sub(r"(fileID: 2800000, guid: )\w+",lambda m:m[1]+tex,s)
    dest.write_text(s,encoding="utf-8");metadata(dest,original)


def station_enamel():
    # One shared, mipmapped enamel atlas for both LODs. A light face and dark
    # printed indices keep the historical clock legible underneath the roof shadow.
    img=Image.new("RGB",(1024,512),"#253332")
    d=ImageDraw.Draw(img)
    d.ellipse((6,6,506,506),fill="#9c835d")
    d.ellipse((14,14,498,498),fill="#213536")
    d.ellipse((23,23,489,489),fill="#f3e5bd")
    d.ellipse((38,38,474,474),outline="#c7b694",width=2)
    ox=oy=256
    def clockpoint(degrees,r):
        a=math.radians(degrees)
        return (ox+math.sin(a)*r,oy-math.cos(a)*r)
    for n in range(60):
        heavy=n%5==0
        d.line([clockpoint(n*6,183 if heavy else 203),clockpoint(n*6,222)],
               fill="#1c2c2c" if heavy else "#82785f",width=12 if heavy else 4)
    for n in [12,3,6,9]:
        d.text(clockpoint(n*30,152),str(n),anchor="mm",font=ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf",55),fill="#263637")
    def hand(deg,length,width):
        d.polygon([clockpoint(deg+180,32),clockpoint(deg-90,width),
                   clockpoint(deg,length),clockpoint(deg+90,width)],fill="#152526")
    hand(304,122,15);hand(48,184,10)
    d.ellipse((244,244,268,268),fill="#a24e35")
    for i,(title,colour) in enumerate([("GÜTERHALLE","#7d4030"),("FAHRERBÜRO","#29494b")]):
        y=i*256
        d.rectangle((515,y+79,1020,y+174),fill="#eadfbd")
        d.rectangle((521,y+83,1014,y+169),outline=colour,width=2)
        d.rectangle((529,y+89,542,y+164),fill=colour)
        size=76
        while True:
            font=ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf",size)
            if d.textlength(title,font=font)<=427:break
            size-=1
        d.text((774,y+128),title,font=font,fill="#233234",anchor="mm",stroke_width=1)
    tex=texture("Bahnhofsuhr-und-Tafeln",img,"color")
    template=ROOT/"Siebdruck.mat";out=ROOT/"BahnhofsEmaille.mat"
    s=template.read_text().replace("m_Name: Siebdruck","m_Name: BahnhofsEmaille")
    s=re.sub(r"(fileID: 2800000, guid: )\w+",lambda m:m[1]+tex,s)
    s=re.sub(r"- _EmissionColor: .*","- _EmissionColor: {r: 0.92, g: 0.87, b: 0.76, a: 1}",s)
    out.write_text(s,encoding="utf-8");metadata(out,template)


def station_plate(m,region,x,y,z,w,h):
    left,top,right,bottom=region
    uv=[(left/1024,1-bottom/512),(left/1024,1-top/512),
        (right/1024,1-top/512),(right/1024,1-bottom/512)]
    m.face(ENAMEL,[(x-w/2,y-h/2,z),(x-w/2,y+h/2,z),
                   (x+w/2,y+h/2,z),(x+w/2,y-h/2,z)],uv)


def panel(m,slot,x,y,z,w,h,back=False):
    before="QuartierFontanelles/Siebdruck"
    m.panel(slot,x,y,z,w,h,back)
    small=m.s.pop(before)
    target=m.s.setdefault(PRINT,dict(material=PRINT,vertices=[],uv=[],indices=[]))
    start=len(target["vertices"])//3
    target["vertices"].extend(small["vertices"]);target["uv"].extend(small["uv"])
    target["indices"].extend(start+t for t in small["indices"])


def window(m,mat,x,y,z,w,h,axis):
    # Each pane gets a full virtual room. Tangents come from its actual opening.
    hx,hz=[(w/2,0),(-w/2,0),(0,w/2),(0,-w/2)][axis]
    m.face(mat,[(x-hx,y-h/2,z-hz),(x-hx,y+h/2,z-hz),(x+hx,y+h/2,z+hz),(x+hx,y-h/2,z+hz)],UV)


def shade(m,x,y,z,w,depth,color):
    m.face(color,[(x-w/2,y+.16,z+depth/2),(x+w/2,y+.16,z+depth/2),
                  (x+w/2,y-.12,z-depth/2),(x-w/2,y-.12,z-depth/2)])
    m.box(color,x,y-.21,z-depth/2,w,.19,.045)


def planting(m,x,z,length,close):
    # Low grasses and ferns fill a soil bed between the pedestrian path and shop.
    m.box(STONE,x,.22,z,length,.40,1.05)
    m.box("NeonCity50/Soil",x,.429,z,length-.20,.025,.84)
    m.solid(x,.22,z,length,.44,1.05)
    if not close:return
    for j in range(int(length*2.5)):
        dx=(j*.398)%(length-.4)-(length-.4)/2;dz=math.sin(j*1.7)*.27
        for k in range(3):
            a=j*1.91+k*2.12
            bend=.26+math.sin(j*2.2+k)*.09
            xx=math.cos(a)*bend;zz=math.sin(a)*bend
            tip=.72+(j%4)*.047
            m.face(FERN,[(x+dx-.04,.45,z+dz),(x+dx+xx-.14,tip,z+dz+zz),
                     (x+dx+xx+.14,tip,z+dz+zz),(x+dx+.04,.45,z+dz)],UV)


def tables(m,x,z):
    for dz in (-.69,.69):
        for dx in (-.58,.58):
            m.box(WOOD,x+dx,.49,z+dz,.39,.075,.38)
            m.box(MET,x+dx,.26,z+dz,.14,.45,.13)
    m.box(WOOD,x,.81,z,1.31,.10,.8);m.box(MET,x,.44,z,.17,.66,.17)


def street_building(k,close):
    """24 × 14 m footprint. Shop doors and pavement face local -Z."""
    m=Model();body=FACE[k];trim=[BR,MET,MET][k];glass=ROOM[k] if close else FAR
    m.box(PAVE,0,.05,0,23.99,.10,13.99)
    m.solid(0,.045,0,23.99,.09,13.99)
    m.box(STONE,10.75,.108,-5.98,1.59,.03,1.52)
    m.box("NeonCity50/Grate",10.75,.131,-5.98,1.37,.019,1.30)
    m.box(body,0,2.02,1.12,23.2,3.88,9.78);m.solid(0,1.99,1.12,23.2,3.98,9.78)
    for i in range(7):
        x=-9.72+i*3.24
        window(m,SHOP if close else FAR,x,1.90,-3.799,2.94,2.95,0)
        if close:m.box(trim,x,2.72,-3.828,2.94,.055,.07)
    # Project the entrance and clear an accessible passage between the canopies.
    m.box(trim,.07,1.52,-3.86,1.29,2.65,.16)
    window(m,SHOP if close else FAR,.07,1.51,-3.955,.99,2.24,0)
    m.box(trim,.48,1.35,-4.02,.04,.47,.10)
    m.box(trim,0,3.48,-4.28,23.55,.20,1.71)
    if close:
        m.box(GLOW,0,3.36,-5.07,20.8,.025,.065)
        for side in (-1,1):shade(m,side*6.02,2.95,-4.55,7.6,1.64,[FACE[0],FACE[1],FACE[2]][k])
        for x,slot in [(-5.75,k),(5.78,3 if k==2 else k)]:
            m.box(trim,x,2.84,-5.43,6.9,.76,.10);panel(m,slot,x,2.84,-5.486,6.7,.63)
        if k in (0,2):
            tables(m,-7.55,-5.85);tables(m,6.5,-5.85)
        planting(m,-2.93,-6.08,2.67,True)
    floors=(4,3,2)[k];top=3.98
    for level in range(floors):
        step=level==floors-1 and k!=2
        width=20.4 if step else 23.05
        depth=8.8 if step else 10.25
        y=top+level*3.0
        m.box(body,0,y+1.48,1.04,width,2.98,depth)
        m.box(trim,0,y+.10,1.04,width+.18,.18,depth+.18)
        columns=7 if k!=2 else 6
        for i in range(columns):
            x=(i-(columns-1)/2)*(width-.7)/columns
            w=(width-1.5)/columns*(.78 if k==0 else .89)
            for axis in (0,1):
                side=-1 if axis==0 else 1
                z=1.04+side*(depth*.5+.018)
                window(m,glass,x,y+1.66,z,w,1.96,axis)
                if close and k==0 and axis==0:
                    m.box(body,x,y+.55,z-.28,w+.36,.14,.70)
                    m.box(trim,x,y+.96,z-.56,w+.31,.06,.055)
        for axis in (2,3):
            side=1 if axis==2 else -1
            for i in range(3):
                z=1.04+(i-1)*depth/3.1
                window(m,glass,side*(width*.5+.018),y+1.65,z,depth*.25,1.94,axis)
    roof=top+floors*3
    if k==0:
        m.box(body,0,roof+.31,1.04,20.67,.68,9.05)
        m.box(trim,0,roof+.68,1.04,20.88,.11,9.20)
        m.box(body,4.18,roof+1.16,2.05,5.45,1.13,2.35)
        if close:panel(m,0,-7.10,top+1.77,-4.22,5.85,.88)
    elif k==1:
        for x in (-10.4,-7.8,7.8,10.4):
            m.box(trim,x,top+4.44,-4.35,.22,9.09,.88)
        m.box(body,4.2,roof+.78,1.86,7.9,1.55,4.14)
        m.box(trim,4.2,roof+1.62,1.86,8.26,.14,4.52)
    else:
        # Saw-tooth clerestory roofs identify the market halls from the terrace.
        for i in range(4):
            a=-11.58+i*5.79;b=a+5.79
            for z,sign in ((-4.13,-1),(6.21,1)):
                pts=[(a,roof,z),(a,roof+.31,z),(b,roof+1.95,z),(b,roof,z)]
                m.face(body,pts if sign==-1 else list(reversed(pts)))
            m.face(trim,[(a,roof+.31,-4.13),(a,roof+.31,6.21),(b,roof+1.95,6.21),(b,roof+1.95,-4.13)])
            m.face(glass,[(b,roof+.02,-4.10),(b,roof+1.88,-4.10),(b,roof+1.88,6.18),(b,roof+.02,6.18)],UV)
    return m


def rail_hall(close):
    """Clerestory and historic clock above the existing brick shed. Local Z faces the forecourt."""
    m=Model()
    for side in (-1,1):
        x=side*33.2
        m.box(FACE[2],x,8.8,4.85,13.6,2.86,5.08)
        m.box(MET,x,10.29,4.85,14.35,.25,5.52)
        for i in range(5):window(m,SHOP if close else FAR,x+(i-2)*2.45,8.91,2.29,2.20,1.67,0)
        m.box(MET,x,7.91,2.27,13.78,.12,.30)
    # The original central club sign and emergency access remain fully visible.
    m.box(FACE[2],21.7,8.94,5.2,4.35,3.50,4.29)
    m.box(BR,21.7,10.78,5.2,4.74,.24,4.73)
    m.box(MET,21.7,8.96,2.995,3.43,3.43,.12)
    station_plate(m,(2,2,510,510),21.7,8.96,2.91,3.38,3.38)
    for i,x in enumerate((-31.8,29.2)):
        # Mount at the outer lip of the existing gallery canopy; the central
        # GLEIS 7 plaque, counters and public passage occupy the other bays.
        m.box(MET,x,5.22,-11.92,9.85,1.46,.17)
        station_plate(m,(514,256*i+77,1022,256*i+176),x,5.22,-12.018,9.68,1.34)
    if close:
        # Painted pockets along the private hall edge. Only horizontal faces:
        # no kerb, barrier, collider or obstacle at the central access gap.
        paint="NeonCity50/RoadPaint"
        def stroke(x,z,w,d):
            m.face(paint,[(x-w/2,.018,z-d/2),(x-w/2,.018,z+d/2),
                          (x+w/2,.018,z+d/2),(x+w/2,.018,z-d/2)])
        for side in (-1,1):
            for x in (16,20,24,28,32,36):stroke(side*x,-14.45,2.60,.16)
            for x in (14.15,37.85):stroke(side*x,-13.82,.16,1.42)
    return m


def delivery(close):
    """Westbogen handover pavilion, facing south, outside the customer drive and inventory."""
    m=Model();m.box(PAVE,0,.05,0,13.95,.10,8.92);m.solid(0,.055,0,13.95,.11,8.92)
    for x in (-6.2,6.2):
        m.box(STONE,x,.64,2.96,.60,1.18,.64)
        m.box(BR,x,2.52,2.96,.20,3.91,.22)
        m.solid(x,2.22,2.96,.6,4.44,.64)
    m.box(WHITE,0,4.53,.34,13.86,.30,7.6)
    m.box(BR,0,4.33,.34,14.0,.12,7.76)
    m.box(MET,0,3.88,-3.23,7.05,.70,.17)
    panel(m,4,0,3.88,-3.33,6.85,.56)
    m.box(FACE[1],0,1.60,3.64,12.5,3.15,.37)
    m.solid(0,1.6,3.64,12.5,3.2,.37)
    for i in range(4):window(m,SHOP if close else FAR,-4.4+2.91*i,1.72,3.435,2.62,2.28,0)
    if close:
        for i in range(13):m.box(WOOD,-6.16+i*1.02,4.22,.34,.105,.12,7.45)
        m.box(GLOW,0,4.20,-2.87,12.8,.045,.10)
        planting(m,-5.85,1.5,1.80,True)
        m.box(STONE,3.43,.49,2.84,3.94,.85,.62);m.box(WOOD,3.43,.95,2.84,4.02,.14,.70)
    return m


def build(name,make):
    high=make(True);low=make(False)
    high.save(name,low,.079,.0032)
    metadata(ROOT/(name+".districtmodel"),ROOT/"Maison0.districtmodel")
    print(name,[(sum(len(s["indices"])//3 for s in m.s.values()),len(m.s)) for m in (high,low)])


if __name__=="__main__":
    materials()
    station_enamel()
    for k,name in enumerate(NAMES):build(name,lambda close:street_building(k,close))
    build("Bahnwerk",rail_hall)
    build("Auslieferung",delivery)
