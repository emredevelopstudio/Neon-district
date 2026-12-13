"""Place the licensed caravan and garden assets in the established Fontanelles lot."""
from math import cos, radians, sin
from pathlib import Path

from WohnhofAssets import load


SOURCES = Path(__file__).parent / "Quellen/Fontanelles"


def open_caravan_door(x, z):
    # Rotate the actual door and its glazing about the model's hinge.
    hx,hz = -1.22475,-1.357
    angle = radians(156)
    dx,dz = x-hx,z-hz
    return hx+cos(angle)*dx+sin(angle)*dz, hz-sin(angle)*dx+cos(angle)*dz


def fit_caravan(name, xyz):
    x,y,z = xyz
    if name.startswith("/door/"):
        x,z=open_caravan_door(x,z)
    if y < .599:
        height=.07+(y-.599)*.21
    elif y < 2:
        height=.07+(y-.599)*1.55
    else:
        height=.07+(2-.599)*1.55+(y-2)*.61
    if name.startswith("/wheel_"):
        # The fitted cabin shares the old, near-level entry. Keep the tread
        # outside its wall after that fit and close to the ground.
        x += .35 if x>0 else -.35
        height=.034+y*.78
    along=z+1.70
    if abs(along)<.343:
        length=along*1.68
    else:
        length=(.343*1.68+(abs(along)-.343)*1.22)*(1 if along>0 else -1)
    return -4-length,height,9.70+x*1.51


def prop(m, key, name, position, size, rotation=0, **kwargs):
    return load(SOURCES/key/(key+"_1k.gltf")).add(m,name,position,size,rotation,**kwargs)


def caravan(m, fine):
    model=SOURCES/("tevy-trailer" if fine else "tevy-trailer-medium")/"model.gltf"
    if fine:
        # 2026-12-03: the stretched stock interior of the shell is cut away and the
        # caravan is furnished from CC0 models (Tools/Wohnwagen20261203/Einrichtung.py).
        import sys
        sys.path.insert(0,str(Path(__file__).parent.parent/"Wohnwagen20261203"))
        import Einrichtung
        Einrichtung.stell(m,model,group="Marina-Nah",deform=fit_caravan,coated=True,
                          keep=Einrichtung.furniture_of_old_shell)
    else:
        load(model).add(m,"Marina-Mittel",deform=fit_caravan,coated=True)
    # Keep the career's entry and low threshold.
    m.solid(-5.62,.028,9.70,7.86,.084,3.56)
    m.solid(-5.62,2.67,9.70,7.86,.12,3.55)
    m.solid(-5.64,1.27,11.53,7.85,2.40,.12)
    for left,right in ((-9.62,-4.60),(-3.40,-1.74)):
        m.solid((left+right)/2,1.26,7.85,right-left,2.43,.108)
    m.solid(-4,2.38,7.85,1.22,.36,.104)
    m.solid(-9.52,1.28,9.69,.15,2.51,3.33)
    m.solid(-1.78,1.28,9.69,.13,2.51,3.33)
    for z in (7.66,11.74):
        m.solid(-5.38,.27,z,.88,.48,.31)
    # Timber-lined wheel housing on the door side; the back one sits inside the galley.
    m.box("FontanellesHouse/Materials/Wood",-5.38,.304,7.96,1.08,.47,.22)
    m.solid(-5.38,.304,7.96,1.08,.47,.22)
    if fine:
        def floor(material,x,z,w,d,height):
            a,b,c,e=x-w/2,x+w/2,z-d/2,z+d/2
            m.face(material,[(a,height,c),(a,height,e),(b,height,e),(b,height,c)])
        Einrichtung.einrichten(m,floor)
    else:
        m.box("FontanellesHouse/Materials/Wood",-5.38,.304,11.44,1.08,.47,.22)


def garden(m, fine):
    # The existing arrival sweep stays free. Group real planting at the
    # perimeter and introduce a sheltered sitting area away from the cars.
    olive=SOURCES/("tevy-olivenbaum" if fine else "tevy-olivenbaum-fern")/"model.gltf"
    olive_mesh=load(olive)
    olive_mesh.add(m,"Olivenbaum-Nah" if fine else "Olivenbaum-Fern",
                   (-11.50,.055,10.62),(5.05,4.45,4.69),202,cutout=True)
    olive_mesh.add(m,"Olivenbaum-Nah" if fine else "Olivenbaum-Fern",
                   (1.41,.054,11.18),(3.80,3.45,3.60),324,cutout=True)
    m.solid(-11.50,.92,10.62,.60,1.68,.68)
    m.solid(1.41,.71,11.18,.49,1.35,.49)
    cypresses=load(SOURCES/"tevy-zypresse/model.gltf")
    for x,z,w,h,yaw in ((-12.39,11.93,1.66,6.77,61),(-7.55,11.87,1.72,7.83,162),
                        (-3.10,11.96,1.62,6.19,246),(4.48,11.93,1.75,8.56,309),
                        (10.45,12.05,1.51,6.92,114)):
        cypresses.add(m,"Zypresse-Mediterran",(x,.041,z),(w,h,w),yaw,cutout=True)
        m.solid(x,.82,z,.32,1.56,.32)
    hedges=load(SOURCES/("tevy-hecke" if fine else "tevy-hecke-fern")/"model.gltf")
    for i,(x,z,w,h,rot) in enumerate((
        (-11.14,12.32,2.58,1.62,4),(-8.66,12.22,2.59,1.38,176),
        (-6.08,12.40,2.58,1.76,4),(-3.57,12.47,2.69,1.66,173),
        (-.93,12.34,2.75,1.89,9),(1.70,12.43,2.71,1.57,187),
        (4.19,12.17,2.71,1.64,3),(6.84,12.35,2.82,1.84,179),
        (9.59,12.50,2.81,1.63,0),(12.04,12.41,2.44,1.88,189),
        (-12.91,9.92,2.21,1.39,89),(-12.91,7.83,2.18,1.63,264),
        (-12.98,5.91,1.94,1.25,95)
    )):
        hedges.add(m,"Hofhecke-Nah" if fine else "Hofhecke-Fern",
                   (x,.07,z),(w,h,.97+(i%3)*.09),rot,cutout=True)
    for j,(x,z,w,h) in enumerate([
        (-12.27,9.27,.78,.29),(-11.50,8.77,.72,.22),(-1.24,8.21,.81,.26),
        (-12.56,5.49,.93,.38),(1.46,9.35,.82,.29),(-11.56,4.22,.78,.25)
    ]):
        if fine:
            prop(m,"shrub_sorrel_01","Pflanzen-Sauerklee",(x,.045,z),(w,h,.56),j*71,cutout=True,
                 select=lambda name:name[-1] in "abce")
    if fine:
        for j,x in enumerate((-12.46,-11.76,-11.04,-9.09,-8.41,-7.65)):
            prop(m,"shrub_sorrel_01","Pflanzen-Sauerklee",(x,.30,-5.51),
                 (.52,.29+(j%3)*.07,.56),j*114,cutout=True,select=lambda name:name[-1] in "abce")
        prop(m,"outdoor_table_chair_set_01","Hofsitzgruppe",(-9.14,.055,4.37),(2.80,None,1.63),346)
        m.solid(-9.14,.47,4.37,2.18,.84,1.32)
        for i,(x,z,h) in enumerate([(-10.12,6.14,.58),(-5.35,6.12,.55)]):
            prop(m,"potted_plant_04","Pflanzen-Kuebel",(x,.061,z),(.46,h,.46),i*127,
                 select=lambda name:not name.endswith("_ground"))
            m.solid(x,.223,z,.34,.34,.34)
