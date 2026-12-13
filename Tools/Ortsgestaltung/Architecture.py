"""Author local architectural kits in metres. The Unity importer bakes their LOD meshes."""
from pathlib import Path
import math,json,uuid,re
from PIL import Image,ImageDraw,ImageFont
from Oberflaechen import texture,material
ROOT=Path('Assets/Resources/QuartierFontanelles')
CITY='NeonCity50/'
ART='QuartierFontanelles/'
PAVE=ART+'Kalksteinpflaster';STONE=ART+'Werkbeton';SIG=ART+'Siebdruck'
MET=CITY+'MetalDark'; BR=CITY+'Bronze'; WOOD=CITY+'Wood'; WHITE=CITY+'PlasterCream'
GLASS=CITY+'ShopGlass'; BLUE=CITY+'GlassBlue'; GLOW=ART+'Lichtband'; ENAMEL=ART+'Werkstattlack'
BRICK=CITY+'BrickPale'; RED=CITY+'BrickRed'; GREEN=CITY+'PlasterSage'; RUB=CITY+'Rubber'
labels=[
 ('GLEIS 7','MOTORCLUB   /   FONTANELLES','night'),('ATELIER','F O N T A N E L L E S','rust'),
 ('Caffè Sera','ESPRESSO   /   PANINI','green'),('CASA LIDO','A P P A R T A M E N T I','sand'),
 ('FONTANELLES','T E R R A Z Z A   P A N O R A M I C A','green'),('OFFICINA','F O N T A N E L L E S    /    01','night'),
 ('01    /    02','GARAGE PERSONNEL','rust'),('CAFFÈ AL BINARIO','SERVIZIO   /   DAL 1984','sand')]
palette={'night':('#17302f','#e9eee0','#ebb375'),'rust':('#853e2e','#fff2d8','#f3ac79'),'green':('#385b50','#fff5dc','#ced7a7'),'sand':('#cfb897','#293b35','#623f31')}
font='C:/Windows/Fonts/bahnschrift.ttf'
def finishes():
    base=Path('Assets/Resources/NeonPhase2Glow.mat')
    for name,paint,emission in [('Lichtband','1, g: 0.91, b: 0.75','2.5, g: 2.12, b: 1.65'),
            ('Werkstattlack','0.34, g: 0.54, b: 0.49','0.025, g: 0.038, b: 0.035')]:
        s=base.read_text('utf-8-sig').replace('m_Name: NeonPhase2Glow','m_Name: '+name).replace('m_EnableInstancingVariants: 0','m_EnableInstancingVariants: 1')
        for key,color in [('_BaseColor',paint),('_EmissionColor',emission)]:
            s=re.sub(r'- '+key+r': .*','- '+key+': {r: '+color+', a: 1}',s)
        alias='0.33999997, g: 0.53999996, b: 0.49' if name=='Werkstattlack' else paint
        s=re.sub(r'- _Color: .*','- _Color: {r: '+alias+', a: 1}',s)
        path=ROOT/(name+'.mat');path.write_text(s,'utf-8')
        Path(str(path)+'.meta').write_text(re.sub(r'(?m)^guid: \w+','guid: '+uuid.uuid5(uuid.NAMESPACE_URL,'fontanelles-metres/'+name).hex,
                                         Path(str(base)+'.meta').read_text('utf-8-sig'),count=1),'utf-8')

def signage():
    img=Image.new('RGB',(1024,1024));d=ImageDraw.Draw(img)
    for i,(title,desc,scheme) in enumerate(labels):
        x=(i%2)*512;y=(i//2)*256;bg,fg,acc=palette[scheme];d.rectangle((x,y,x+511,y+255),fill=bg)
        d.line((x+32,y+38,x+480,y+38),fill=acc,width=3)
        size=70
        while d.textlength(title,font=ImageFont.truetype(font,size))>450:size-=2
        d.text((x+30,y+70),title,font=ImageFont.truetype(font,size),fill=fg,stroke_width=0)
        d.text((x+32,y+187),desc,font=ImageFont.truetype(font,18),fill=acc)
    material('Siebdruck',texture('Schilderatlas',img,'color'),'','',1)
    path=ROOT/'Siebdruck.mat';s=path.read_text().replace('m_LightmapFlags: 4','m_LightmapFlags: 1')
    s=s.replace('m_ValidKeywords: []','m_ValidKeywords:\n  - _EMISSION')
    if '  - _EMISSION\n' not in s:s=s.replace('m_ValidKeywords:\n','m_ValidKeywords:\n  - _EMISSION\n',1)
    atlas=re.search(r'- _BaseMap:\s*\n\s*m_Texture: (.+)',s)[1]
    s=re.sub(r'(- _EmissionMap:\s*\n\s*m_Texture:) [^\n]+',lambda m:m[1]+' '+atlas,s)
    s=re.sub(r'- _EmissionColor: .*','- _EmissionColor: {r: 0.34, g: 0.32, b: 0.29, a: 1}',s)
    path.write_text(s,'utf-8')
class Model:
    def __init__(self):self.s={};self.solids=[];self.lights=[]
    def face(self,mat,pts,uv=None):
        s=self.s.setdefault(mat,dict(material=mat,vertices=[],uv=[],indices=[]));n=len(s['vertices'])//3
        if uv is None:
            w=math.dist(pts[0],pts[-1]);h=math.dist(pts[0],pts[1])
            uv=[(0,0),(0,h),(w,h),(w,0)]
        for p,t in zip(pts,uv):s['vertices'].extend(round(v,4) for v in p);s['uv'].extend(round(v,5) for v in t)
        s['indices'].extend(n+i for i in (0,1,2,0,2,3))
    def box(self,m,x,y,z,w,h,d):
        a,b=x-w/2,x+w/2;c,e=y-h/2,y+h/2;f,g=z-d/2,z+d/2
        for q in [[(a,c,f),(a,e,f),(b,e,f),(b,c,f)],[(b,c,g),(b,e,g),(a,e,g),(a,c,g)],[(a,c,g),(a,e,g),(a,e,f),(a,c,f)],[(b,c,f),(b,e,f),(b,e,g),(b,c,g)],[(a,e,f),(a,e,g),(b,e,g),(b,e,f)],[(a,c,g),(a,c,f),(b,c,f),(b,c,g)]]:self.face(m,q)
    def solid(self,x,y,z,w,h,d):self.solids.append(dict(center=[x,y,z],size=[w,h,d]))
    def panel(self,number,x,y,z,w,h,back=False):
        u=(number%2)*.5;v=1-(number//2+1)*.25
        tex=[(u+.002,v+.002),(u+.002,v+.248),(u+.498,v+.248),(u+.498,v+.002)]
        dx=-w/2 if back else w/2
        self.face(SIG,[(x-dx,y-h/2,z),(x-dx,y+h/2,z),(x+dx,y+h/2,z),(x+dx,y-h/2,z)],tex)
    def beam(self,mat,start,end,r,n=8):
        import math
        def sub(a,b):return [x-y for x,y in zip(a,b)]
        def cross(a,b):return [a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]]
        def unit(a):return [x/math.sqrt(sum(y*y for y in a)) for x in a]
        axis=unit(sub(end,start));u=unit(cross(axis,(0,1,0) if abs(axis[1])<.9 else (1,0,0)));v=cross(axis,u)
        def ring(p,t):return tuple(p[i]+r*(u[i]*math.cos(t)+v[i]*math.sin(t)) for i in range(3))
        for j in range(n):
            a=j*2*math.pi/n;b=(j+1)*2*math.pi/n
            self.face(mat,[ring(start,a),ring(start,b),ring(end,b),ring(end,a)])
    def save(self,name,low,threshold=.052,cull=.004):
        levels=[dict(screen=threshold,surfaces=list(self.s.values())),dict(screen=cull,surfaces=list(low.s.values()))]
        (ROOT/(name+'.districtmodel')).write_text(json.dumps(dict(levels=levels,solids=self.solids,lights=self.lights),separators=(',',':')),'utf-8')
def shop(k,close):
    m=Model(); floors=[3,2,4][k]; stone=[BRICK,RED,WHITE][k]; accent=[BR,MET,GREEN][k]
    m.box(PAVE,0,.095,0,18,.19,9);m.box(stone,0,1.83,.65,16.8,3.38,6.9)
    m.solid(0,1.78,.65,16.8,3.56,6.9)
    m.box(GLASS,0,1.79,-2.85,16.15,2.75,.13);m.box(accent,0,3.28,-3.32,17.6,.19,1.6)
    for x in [-8,-4,0,4,8]:m.box(stone,x,1.78,-3.47,.26,3.37,.42)
    for n in range(floors):
        y=3.58+n*3.02
        w=15.9 if k!=1 or n==0 else 12.7
        z=.74+.36*(k==1 and n!=0)
        m.box(stone,0,y+1.48,z,w,2.96,6.7)
        for side in (-1,1):
            line=z+side*3.37
            m.box([BLUE,GLASS,CITY+'GlassSlate'][k],0,y+1.48,line,w-.52,1.95,.12)
            m.box(accent,0,y+.46,line,.99*w,.13,.33)
            if close:
                for col in range(-int(w/2)+1,int(w/2),2):m.box(accent,col,y+1.48,line+side*.09,.12,2.03,.16)
        for side in (-1,1):
            m.box(BLUE,side*(w*.5+.025),y+1.5,z,.09,1.85,4.95)
            if close:m.box(accent,side*(w*.5+.08),y+1.5,z,.14,1.96,.12)
        if k==2:
            m.box(WHITE,0,y+.13,-2.8,w+.8,.21,1.25)
            m.box(BR,0,y+.77,-3.35,w+.7,.09,.09)
            if close:
                for xx in [-6,-3,0,3,6]:m.box(BR,xx,y+.48,-3.35,.045,.63,.045)
    top=3.58+floors*3.02
    m.box(MET,0,top+.1,.77,16.2,.21,6.9);m.box(stone,3.4,top+.79,1.4,5.6,1.43,3.2)
    if close:
        for xx in (-7,-5,-3,1,3,5,7):m.box(MET,xx,1.69,-2.96,.06,2.72,.08)
        m.box(MET,-1.4,1.35,-2.99,.86,2.35,.12)
        m.box(GLOW,3.8,2.94,-2.97,5.2,.06,.10)
        m.box(MET,-4.9,2.49,-3.7,4.6,.94,.11);m.panel([1,2,3][k],-4.9,2.49,-3.762,4.5,.86)
        for x in (4.0,6.6):m.box(WOOD,x,.57,-3.83,1.5,.1,.48);m.box(MET,x,.32,-3.83,.58,.42,.30)
        for x in (-4.9,.1,5.1):
            cloth=[GREEN,WHITE,BR][k]
            m.face(cloth,[(x-2.25,3.07,-2.95),(x+2.25,3.07,-2.95),(x+2.25,2.79,-4.2),(x-2.25,2.79,-4.2)])
            m.box(cloth,x,2.72,-4.17,4.5,.145,.05)
        for x in (-6.8,2.1,6.6):
            m.box(WOOD,x,1.04,-3.03,1.6,.14,.39);m.box(GLOW,x,2.70,-3.05,1.56,.035,.07)
    return m
def terrace(close):
    m=Model()
    # Separate viewing terrace at the south-west rim. The BMW and both traffic lanes are north of it.
    m.box(PAVE,-1.0,-.13,-1.84,19,.25,3.08)
    m.box(STONE,-1,-.57,-3.08,19,.85,.49)
    m.solid(-1,-.14,-1.84,19,.27,3.08)
    m.solid(-1,.48,-3.27,19,1,.08)
    for x in (-10.48,8.48):
        m.box(BR,x,.98,-1.77,.06,.065,3.03);m.solid(x,.48,-1.77,.08,1,3.03)
    for x in [-9.7,-5.6,-1.5,2.6,7.7]:
        m.box(BR,x,.48,-3.26,.064,.98,.075)
    m.box(BR,-1.0,.98,-3.26,17.7,.065,.085)
    for x in [-9,-4.75]:
        m.box(BR,x,1.50,-1.94,.11,3,.11);m.box(BR,x,1.50,-.54,.11,3,.11)
    m.box(MET,-6.87,3.02,-1.25,5.35,.13,2.47)
    if close:
        for i in range(21):m.box(WOOD,-9.35+i*.245,2.92,-1.25,.145,.095,2.39)
        m.box(GLOW,-6.87,2.92,-.21,4.75,.028,.06)
        m.box(STONE,4.7,.37,-1.61,3.55,.74,.33);m.panel(4,4.7,.4,-1.425,3.42,.62,True)
        for x in (1.,7.1):m.box(WOOD,x,.45,-2.53,2.3,.12,.52);m.box(STONE,x,.20,-2.53,1.62,.4,.39)
    return m
def garage(close):
    m=Model()
    m.box(STONE,0,.0409,0,25.34,.0016,15.32)
    # Rear wall visible on arrival. Keep the apartment doorway at x=-5.65 fully open.
    for x,w in [(-9.75,4.4),(.2,8.15),(8.5,7.4)]:
        m.box(STONE,x,1.63,7.51,w,2.45,.10)
        m.box(MET,x,.60,7.42,w,1.12,.10)
        m.box(BR,x,1.19,7.35,w,.035,.045)
    m.box(ENAMEL,-.35,1.85,7.33,5.55,1.11,.10)
    m.box(WOOD,-.35,.98,7.02,5.55,.13,.74);m.box(ENAMEL,-.35,.50,7.04,5.25,.9,.64)
    m.solid(-.35,.54,7.04,5.5,1.08,.73)
    m.panel(5,-.55,2.27,7.235,4.08,.40)
    m.box(MET,-.35,2.55,7.24,5.62,.085,.25);m.box(GLOW,-.35,2.50,7.16,5.42,.034,.065)
    m.lights=[dict(name='Werkbankleuchte',position=[-.35,2.52,5.58],aim=[-.35,1.35,7.20],color=[1,.87,.69],range=5.8,angle=100,intensity=9),
              dict(name='Stellplatzleuchte',position=[7.28,2.56,1.28],aim=[7.65,.80,4.45],color=[.88,.94,1],range=7.8,angle=95,intensity=6)]
    for x in (-9.35,10.85):
        m.box(MET,x,1.18,7.05,2.72,.09,.82);m.box(MET,x,2.03,7.05,2.72,.09,.82)
        for xx in (x-1.32,x+1.32):m.box(MET,xx,1.1,6.73,.07,2.2,.07);m.box(MET,xx,1.1,7.36,.07,2.2,.07)
    for x in (-2.8,2.6,8.8):
        for z in (-3.1,3.3):
            m.box(MET,x,2.63,z,.22,.09,4.33);m.box(GLOW,x,2.574,z,.14,.028,4.16)
    for x in (5.5,9.7):
        for edge in (x-1.73,x+1.73):m.box(BR,edge,.053,3.54,.037,.008,5.51)
    if close:
        m.panel(6,8.2,1.86,7.40,3.3,.83)
        for x in (-2.42,-.7,1.04):
            for y in (.3,.51,.72):m.box(BR,x,y,6.703,1.31,.036,.033)
        for i in range(10):
            x=-2.45+i*.44;size=.24+i%4*.06
            m.beam(BR,(x,1.48,7.24),(x+.07,1.48+size,7.24),.024)
            m.box(MET,x+.08,1.52+size,7.24,.11,.09,.05)
        for x in (-9.9,-9.36,-8.82):m.box(RED,x,1.47,7.06,.44,.46,.42)
        for x in (10.24,10.9,11.54):m.box(GREEN,x,.37,7.06,.54,.59,.55)
    return m
def club(close):
    m=Model()
    # Hall-local axes, glazing and canopies face the actual parking apron.
    for x in (-32,-16,0,16,32):
        m.box(RED,x,1.77,0,15.8,3.5,.38);m.box(GLASS,x,1.79,-.26,14.0,2.68,.15)
        m.box(MET,x,3.61,-.72,15.9,.24,2.00)
        if close:
            for dx in (-6.9,-4.6,-2.3,0,2.3,4.6,6.9):m.box(BR,x+dx,1.80,-.39,.083,2.73,.1)
            m.box(GLOW,x,3.45,-.93,13.6,.045,.09)
    m.box(MET,0,4.17,-.31,14,1.00,.22);m.panel(0,0,4.17,-.43,13.65,.91)
    m.box(BR,0,5.43,-12.08,19.2,1.76,.32)
    m.panel(0,0,5.43,-12.25,18.93,1.57)
    for x in (-31,-8,17):
        m.box(MET,x,7.78,5.54,13.5,1.40,4.4)
        m.box(BLUE,x,7.87,3.25,13.20,1.21,.16)
        m.box(WHITE,x,8.55,5.22,14.05,.20,5.15)
        if close:
            for dx in (-6.4,-4.25,-2.12,0,2.12,4.25,6.4):
                m.box(BR,x+dx,7.86,3.12,.13,1.28,.12)
    for x in (-16.5,16.5):
        m.box(ENAMEL,x,2.98,-6.65,9,.20,3.3)
        for dx in (-4.3,4.3):m.box(BR,x+dx,1.53,-8.04,.11,2.91,.11)
        m.box(GLOW,x,2.85,-8.20,8.69,.045,.09)
        m.box(WOOD,x,1.04,-6.10,6.9,.15,.64)
        m.box(ENAMEL,x,.52,-6.08,6.80,.94,.48)
        if close:
            for dx in (-2.15,0,2.15):
                m.box(BR,x+dx,.37,-7.10,.10,.69,.10);m.box(WOOD,x+dx,.74,-7.10,.54,.09,.49)
    if close:m.panel(7,-23,2.62,-.42,6.8,.95)
    return m
def kiosk(close):
    m=Model();m.box(PAVE,0,.08,0,9.4,.16,6.9);m.box(GREEN,0,1.50,.8,6.9,2.84,3.4)
    m.solid(0,1.50,.8,6.9,2.84,3.4);m.box(MET,0,3.04,0,7.65,.24,5.76)
    m.box(GLASS,0,1.62,-.95,5.63,1.59,.12);m.box(WOOD,0,1.02,-1.23,6.1,.12,.68)
    m.box(BR,0,2.59,-2.05,5.8,.51,.11);m.panel(7,0,2.59,-2.113,5.62,.48)
    for x in (-3.31,3.31):m.box(BR,x,1.57,-2.47,.11,2.93,.11)
    if close:
        for xx in range(-14,15):m.box(WOOD,xx*.216,.52,-.98,.104,.78,.11)
        for x in (-2,0,2):m.box(MET,x,1.72,-1.03,.06,1.62,.08)
    return m
if __name__=='__main__':
    finishes()
    signage()
    for k in range(3):shop(k,True).save('Maison'+str(k),shop(k,False),.065,.0035)
    for name,fn in [('Belvedere',terrace),('AtelierGarage',garage),('Halle7',club),('CafeDuRail',kiosk)]:fn(True).save(name,fn(False),.065,.004)
def crown(k,close,height):
    m=Model()
    structural=[BR,MET,WHITE][k]
    for i in range(3 if k==1 else 2):
        w=10-i*(2.2 if k!=2 else 1.25);d=8.7-i*1.9;h=(2.05 if k!=2 else 1.55)
        x=(-.55*i if k==1 else .45*i);y=i*h
        m.box(BLUE,x,y+h/2,0,w,h,d);m.box(structural,x,y+h,0,w+.12,.14,d+.12)
        if close:
            for column in range(-4,5):
                xx=x+column*(w-.3)/8
                for side in (-1,1):m.box(structural,xx,y+h/2,side*d*.5,.095,h,.15)
    if k==0:m.box(BR,3.8,2.55,0,.18,5.35,8.9)
    # These local metres are scaled by the measured dimensions of the existing
    # tower. Two full-height elevations meet at its corner and stay connected
    # to the original podium. Preserve the other two sides and the roof profile.
    base=-height+.12; lobby=3.2; cornice=-.24; bottom=base+lobby
    pitch=(cornice-bottom)/max(6,round((height-lobby)/3.25))
    floors=round((cornice-bottom)/pitch)
    finish=[WHITE,BR,MET][k]
    rooms='NeonMapFacade/Materials/'
    glazing=rooms+['edd2fb9a00803eb5','5563dc5c541d56d8','e56281eea3839bb9'][k]
    cladding=['NeonStreetAssets/Bricks029',STONE,WHITE][k]
    def pane(material,x,y,z,width,ht,west=False):
        # One 0..1 room per opening. The two elevations face +Z and -X.
        dx,dz=(0,-width/2) if west else (-width/2,0)
        m.face(material,[(x-dx,y-ht/2,z-dz),(x-dx,y+ht/2,z-dz),
                         (x+dx,y+ht/2,z+dz),(x+dx,y-ht/2,z+dz)],
                        [(0,0),(0,1),(1,1),(1,0)])
    # North elevation faces the terrace. West returns connect the shops to
    # the skyline as the car comes down the ramp.
    m.box(cladding,0,(bottom+cornice)/2,6.24,13.36,cornice-bottom,.23)
    m.box(cladding,-6.66,(bottom+cornice)/2,1.44,.19,cornice-bottom,9.68)
    for floor in range(floors):
        y=bottom+(floor+.54)*pitch
        for col in range(6):
            x=(col-2.5)*2.14
            pane(glazing,x,y,6.365,1.81,pitch*.71)
            if close:
                m.box(finish,x,y-pitch*.355-.05,6.42,1.94,.10,.24)
                m.box(MET,x,y,6.38,.055,pitch*.71,.05)
        for col in range(4):
            pane(glazing,-6.768,y,1.44+(col-1.5)*2.32,1.89,pitch*.71,west=True)
    for i in range(floors+1):
        y=bottom+i*pitch
        m.box(finish,0,y,6.38,13.46,.19 if k!=1 else .11,.25)
        m.box(finish,-6.78,y,1.46,.19,.19 if k!=1 else .11,9.79)
    if k==0:
        for x in (-6.36,-2.08,2.08,6.36):
            m.box(finish,x,(bottom+cornice)/2,6.48,.23,cornice-bottom,.21)
    elif k==1:
        for x in (-5.92,-5.35,-4.78,-.31,.31,4.78,5.35,5.92):
            m.box(BR,x,(bottom+cornice)/2,6.48,.093,cornice-bottom,.27)
    else:
        for i in range(1,floors,2):
            x=-2.9 if i%4==1 else 2.9
            m.box(WHITE,x,bottom+i*pitch,6.53,6.35,.24,.47)
            m.box(BR,x,bottom+i*pitch+.60,6.72,6.31,.072,.065)
            if close:
                for baluster in range(9):
                    m.box(BR,x+(baluster-4)*.73,bottom+i*pitch+.32,6.72,.046,.55,.046)
    m.box(STONE,0,base+lobby*.5,6.13,13.48,lobby,.31)
    for shop in range(3):
        x=(shop-1)*4
        pane(rooms+'0c8904c3bfb0ecfa',x,base+1.59,6.38,3.77,2.80)
        if close:
            m.face(finish,[(x-1.93,base+3.13,6.38),(x-1.93,base+2.91,7.00),
                           (x+1.93,base+2.91,7.00),(x+1.93,base+3.13,6.38)])
            m.box(finish,x,base+2.86,7.0,3.86,.11,.065)
    m.box(finish,0,bottom,6.38,13.61,.24,.52)
    if close:
        for x in (-5.9,-3.93,-1.96,0,1.96,3.93,5.9):
            m.box(MET,x,base+lobby*.50,6.40,.072,lobby-.32,.09)
        for z in (-3.01,-.85,1.3,3.45,5.61):
            m.box(finish,-6.79,(bottom+cornice)/2,z,.15,cornice-bottom,.095)
    return m
if __name__=='__main__':
    plan=json.loads((ROOT/'Strassenfronten.json').read_text('utf-8'))
    for kind,height in sorted({(s['kind'],s['height']) for s in plan['crowns']}):
        crown(kind%3,True,height).save('Couronne'+str(kind),crown(kind%3,False,height),.055,.0035)
