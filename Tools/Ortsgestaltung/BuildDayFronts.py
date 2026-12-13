"""Bake daylight frontage variations using the existing metric kit and its three material slots."""
from pathlib import Path
import BuildStreetFronts as kit


def chair(x, y, z):
    # Slatted seat, rear rail and four square-section steel legs.
    for offset in [-.15, -.05, .05, .15]:
        kit.box(1, x, y+.44, z+offset, .43, .036, .078)
    for dx in [-.18, .18]:
        for dz in [-.16, .16]:
            height = .84 if dz < 0 else .43
            kit.box(2, x+dx, y+height/2, z+dz, .029, height, .029)
    kit.box(1, x, y+.75, z-.16, .43, .14, .034)


def flower_box(x, y, z):
    kit.box(0,x,y+.13,z,.66,.26,.29)
    for side in [-1,1]:
        kit.box(1,x,y+.26,z+side*.14,.70,.052,.045)
    # Two wire arches for climbing plants.
    for dx in [-.19,.17]:
        kit.box(2,x+dx,y+.54,z-.09,.021,.54,.023)
    kit.box(2,x,y+.78,z-.09,.39,.025,.024)


def sunshade(x,y,z,width,depth):
    # Horizontal aluminium blades cantilever above the actual opening.
    for k in range(5):
        kit.box(1,x,y+.025*k,z+depth*(k+1)/5,width,.055,depth*.135)
    for dx in [-width*.42,width*.42]:
        kit.box(2,x+dx,y-.05,z+depth*.5,.06,.10,depth)


def add(name):
    if 'apartments' in name:
        for i,y in enumerate([6.02,9.02,12.02,15.02]):
            chair(2.3 if i%2 else 3.7,y,-.13)
            flower_box(3.8 if i%2 else 2.2,y,-.12)
        kit.hvac(-4.15,4.85,5.47)
    elif 'retail' in name:
        for x in [-5.9,5.95]:
            sunshade(x,4.96,5.72,4.64,.79)
            # Projecting shop blade, fixed backplate and its bracket.
            kit.box(2,x+2.3,3.95,6.08,.055,.075,.82)
            kit.box(1,x+2.3,3.60,6.26,.11,.66,.64)
    elif 'logistics' in name:
        for x in [-6.15,6.12]:
            kit.hvac(x,5.08,7.58)
            kit.box(1,x+1.09,3.08,7.69,.17,4.13,.18)
            for y in [1.8,3.1,4.5]:
                kit.box(2,x+1.09,y,7.70,.23,.075,.23)
        sunshade(0,6.59,7.56,10.6,.66)
    elif 'campus' in name:
        for x in [-9.1,9.1]:
            chair(x-.66,6.04,7.39)
            flower_box(x+.65,6.04,7.43)
            sunshade(x,4.78,7.06,4.4,.78)
    else:
        chair(-1.22,3.03,4.29)
        flower_box(-.55,3.03,4.34)
        kit.hvac(2.2,4.41,3.96)


if __name__ == "__main__":
    kit.out = Path("Assets/Resources/NeonCityFronts/Day")
    kit.out.mkdir(exist_ok=True)
    kit.meta(kit.out,Path("Assets/Resources/NeonCityFronts.meta").read_text())
    kit.build(add)
