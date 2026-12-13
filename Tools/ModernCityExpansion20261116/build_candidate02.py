"""Candidate02 modern architectural correction. Tools-only until explicit stage.

Real aperture meshes from the CC0 original kits, clean photographed stucco,
dark concrete and roofing membrane, framed curtain walls, physical projecting
balconies, roof parapets, canopies, HVAC and solar. No barred historic windows.
"""
from pathlib import Path
import sys,math,json,struct,hashlib,copy,datetime,shutil
import build_modular_families as b
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[1];OUT=HERE/'Candidate02';OUT.mkdir(exist_ok=True)
ART='Assets/Art/NeonModernCity20261116/Candidate02'
sha=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest()
WHITE='neo_clean_white_stucco';DARK='neo_graphite_concrete';METAL='neo_anodized_aluminium';ROOF='neo_bitumen_membrane';BLUE='neo_reflective_blue_glass';SILVER='neo_reflective_silver_glass';CLEAR='neo_clear_glazing';SOLAR='neo_solar_glass';STEEL='neo_ribbed_steel'
USAGE={}

class Local:
    def __init__(self,mesh,origin=(0,0,0),yaw=0,lod=0):self.mesh=mesh;self.origin=origin;self.c=math.cos(yaw);self.s=math.sin(yaw);self.lod=lod;self.yaw=yaw
    def point(self,p):x,y,z=p;return(self.origin[0]+self.c*x+self.s*z,self.origin[1]+y,self.origin[2]-self.s*x+self.c*z)
    def quad(self,mat,a,bb,c,d,uv=1.8):self.mesh.quad(mat,self.point(a),self.point(bb),self.point(c),self.point(d),uv)
    def box(self,mat,x0,y0,z0,x1,y1,z1):
        # Full physical thickness near camera; front faces at intermediate LOD.
        self.quad(mat,(x0,y0,z1),(x1,y0,z1),(x1,y1,z1),(x0,y1,z1))
        if self.lod>=1:return
        self.quad(mat,(x1,y0,z0),(x0,y0,z0),(x0,y1,z0),(x1,y1,z0))
        self.quad(mat,(x0,y0,z0),(x0,y0,z1),(x0,y1,z1),(x0,y1,z0))
        self.quad(mat,(x1,y0,z1),(x1,y0,z0),(x1,y1,z0),(x1,y1,z1))
        self.quad(mat,(x0,y1,z1),(x1,y1,z1),(x1,y1,z0),(x0,y1,z0))
        self.quad(mat,(x0,y0,z0),(x1,y0,z0),(x1,y0,z1),(x0,y0,z1))
    def source(self,name,material=WHITE,scale=(1,1,1)):
        # Original UV seams/aperture topology remain intact. Only the derived
        # facade material changes to appropriate clean modern photographic PBR.
        self.mesh.module(b.URBAN,name,self.origin,self.yaw,scale,self.lod,{b.PLASTER:material})
        if self.lod==0:USAGE[b.URBAN+'/'+name]=USAGE.get(b.URBAN+'/'+name,0)+1

def aperture(name):
    from shapely.geometry import Polygon
    polygons=[Polygon([(p[0],p[1]) for p,n,uv in triangle]) for material,triangle in b.mesh(b.URBAN,name)]
    shape=b.shapely.union_all(polygons,grid_size=.00001)
    holes=[p for part in b.shapely.get_parts(shape) for p in part.interiors]
    if holes:return max(holes,key=lambda p:Polygon(p).area).bounds
    # The genuine door aperture is open at ground level rather than an island.
    return(.5,0,2.5,2.4)

def pane(ctx,rect,mat=BLUE,z=-.055,frame=True):
    left,bottom,right,top=rect
    ctx.quad(mat,(left,bottom,z),(right,bottom,z),(right,top,z),(left,top,z))
    if not frame or ctx.lod>=3:return
    thick=.055 if ctx.lod==0 else .075
    if ctx.lod<2:
        for x in [left,right-thick]:ctx.box(METAL,x,bottom,z-.015,x+thick,top,z+.075)
        for y in [bottom,top-thick]:ctx.box(METAL,left,y,z-.015,right,y+thick,z+.075)
        if ctx.lod==0:ctx.box(METAL,(left+right)/2-.018,bottom,z,(left+right)/2+.018,top,z+.08)
    else:ctx.quad(METAL,(left,bottom,z+.01),(right,bottom,z+.01),(right,bottom+.07,z+.01),(left,bottom+.07,z+.01))

def curtain(ctx,floor,variant,clear=False):
    glass=CLEAR if clear else (SILVER if (floor+variant)%5==0 else BLUE)
    if ctx.lod>=2:pane(ctx,(.04,.26,2.96,2.88),glass,z=.015,frame=False)
    else:
        pane(ctx,(.05,.25,1.48,2.88),glass,z=.015)
        pane(ctx,(1.52,.25,2.95,2.88),glass,z=.015)
    ctx.quad(DARK,(0,0,.015),(3,0,.015),(3,.26,.015),(0,.26,.015))
    if ctx.lod<3:
        ctx.box(METAL,0,2.88,.015,3,3.0,.11)
        ctx.box(METAL,0,0,.015,.07,3,.11)
    if variant in [5,7] and ctx.lod<3:ctx.box(WHITE,0,0,.04,.13,3,.34)

def balcony(ctx,width=2.7,projection=.82):
    x0=(3-width)/2;x1=x0+width
    # Slab top, visible fascia and transparent glazing preserve its silhouette.
    ctx.quad(WHITE,(x0,-.04,projection),(x1,-.04,projection),(x1,-.04,-.04),(x0,-.04,-.04))
    ctx.quad(WHITE,(x0,-.18,projection),(x1,-.18,projection),(x1,-.04,projection),(x0,-.04,projection))
    ctx.quad(CLEAR,(x0,.08,projection-.035),(x1,.08,projection-.035),(x1,.98,projection-.035),(x0,.98,projection-.035))
    if ctx.lod>=2:return
    for x in [x0,x1-.035]:ctx.box(METAL,x,-.04,projection-.06,x+.035,1.03,projection)
    ctx.box(METAL,x0,.98,projection-.06,x1,1.025,projection)
    for x,reverse in [(x0,False),(x1,True)]:
        ctx.quad(CLEAR,(x,.08,-.02),(x,.08,projection-.04),(x,.98,projection-.04),(x,.98,-.02))

def canopy(ctx):
    if ctx.lod>=3:return
    ctx.quad(CLEAR,(.02,2.67,1.25),(2.98,2.67,1.25),(2.98,2.67,-.04),(.02,2.67,-.04))
    if ctx.lod<2:
        ctx.box(METAL,0,2.60,1.18,3,2.69,1.27)
        for x in [.08,2.84]:ctx.box(METAL,x,2.58,-.04,x+.08,2.67,1.27)

def roof_detail(output,x,z,y,lod,variant):
    ctx=Local(output,(x,y,z),lod=lod)
    if lod<3:
        # Tilted solar module with real metre-scale thickness and supports.
        ctx.quad(SOLAR,(.3,.16,2.55),(2.65,.16,2.55),(2.65,.55,1.25),(.3,.55,1.25))
        if lod<2:
            ctx.box(METAL,.27,.13,2.52,2.68,.19,2.60)
            if lod==0:
                for k in range(1,7):
                    u=.3+2.35*k/7;ctx.quad(METAL,(u,.16,2.55),(u+.009,.16,2.55),(u+.009,.55,1.25),(u,.55,1.25))
    if lod<2 and variant%2==0:
        # Proper equipment enclosure, louvres and top fan, not wall-scan boxes.
        ctx.box(METAL,.5,0,.25,1.55,.65,1.05)
        if lod==0:
            for k in range(7):ctx.box(DARK,.57,.08+k*.07,1.055,1.48,.10+k*.07,1.075)
            centre=(1.025,.66,.65);radius=.32
            for k in range(16):
                a=2*math.pi*k/16;bb=2*math.pi*(k+1)/16
                ctx.quad(DARK,(centre[0]+radius*math.cos(a),centre[1],centre[2]+radius*math.sin(a)),(centre[0]+(radius-.025)*math.cos(a),centre[1],centre[2]+(radius-.025)*math.sin(a)),(centre[0]+(radius-.025)*math.cos(bb),centre[1],centre[2]+(radius-.025)*math.sin(bb)),(centre[0]+radius*math.cos(bb),centre[1],centre[2]+radius*math.sin(bb)))

def build(recipe,lod):
    output=b.Mesh();levels=recipe['levels'];variant=recipe['variant'];industrial=recipe.get('industrial');showroom=recipe.get('showroom');height=3.6 if industrial else 3
    for floor,occupied in enumerate(levels):
        for x,z in sorted(occupied):
            edges=[((x,z+1),0,(0,1)),((x+1,z+1),math.pi/2,(1,0)),((x+1,z),math.pi,(0,-1)),((x,z),-math.pi/2,(-1,0))]
            for (sx,sz),yaw,(nx,nz) in edges:
                if (x+nx,z+nz) in occupied:continue
                ctx=Local(output,(sx*3,floor*height,sz*3),yaw,lod)
                entrance=floor==0 and nz==1 and x==min(a for a,bb in occupied)+1
                if industrial:
                    if floor==0 and nz==1:
                        if x%2:continue
                        for l,bot,r,top in [(0,0,.34,height),(5.66,0,6,height),(.34,3.014,5.66,height)]:ctx.quad(STEEL,(l,bot,0),(r,bot,0),(r,top,0),(l,top,0),2)
                        output.module(b.FACTORY,'door_garage_door_01',(sx*3+3,floor*height,sz*3),yaw,(1,1.1,1),min(lod,2),{b.FACTORY+'_brick_doors':METAL,b.FACTORY+'_garage':STEEL})
                        if lod==0:USAGE[b.FACTORY+'/door_garage_door_01']=USAGE.get(b.FACTORY+'/door_garage_door_01',0)+1
                    elif floor==1:
                        ctx.quad(STEEL,(0,0,0),(3,0,0),(3,.75,0),(0,.75,0),2)
                        ctx.quad(STEEL,(0,2.35,0),(3,2.35,0),(3,height,0),(0,height,0),2)
                        pane(ctx,(.04,.75,2.96,2.35),SILVER,z=-.02)
                    else:ctx.quad(STEEL,(0,0,0),(3,0,0),(3,height,0),(0,height,0),2)
                    if lod<2:ctx.box(METAL,0,0,.015,.09,height,.12)
                    continue
                curtain_style=variant in [5,6,7,9] or (variant==1 and floor==0)
                if entrance:
                    ctx.source('wall_door_centered_large_01',WHITE)
                    pane(ctx,(.5,.02,2.5,2.4),CLEAR if showroom else BLUE,z=-.025)
                    canopy(ctx)
                elif curtain_style:curtain(ctx,floor,variant,clear=showroom)
                else:
                    have_balcony=floor>0 and nz==1 and ((x+variant)%2==0 or variant in [2,3])
                    wall='wall_door_centered_large_01' if have_balcony else 'wall_window_centered_large_01';ctx.source(wall,DARK if variant==1 and x%3==0 else WHITE)
                    rect=(.5,.02,2.5,2.4) if have_balcony else aperture(wall)
                    pane(ctx,rect,SILVER if (floor+x+variant)%5==0 else BLUE)
                    # Horizontal slab articulation and genuine projecting decks.
                    if lod<3:ctx.box(WHITE,0,2.88,.01,3,3.02,.13)
                    if have_balcony:balcony(ctx,projection=.82 if variant!=2 else 1.0)
                    elif variant==4 and floor==0 and nz==1:canopy(ctx)
                if variant==4 and nx==1 and lod<2:ctx.box(METAL,2.83,0,.015,2.98,3,.22)
            if floor==len(levels)-1 or (x,z) not in levels[floor+1]:
                y=(floor+1)*height
                output.quad(ROOF,(x*3,y,z*3+3),(x*3+3,y,z*3+3),(x*3+3,y,z*3),(x*3,y,z*3),20)
                for (sx,sz),yaw,(nx,nz) in edges:
                    if (x+nx,z+nz) in occupied:continue
                    ctx=Local(output,(sx*3,y,sz*3),yaw,lod)
                    # Flat-roof parapets; no old ornamental cornice.
                    if lod<2:ctx.box(WHITE,0,0,-.15,3,.32,.02)
                    else:ctx.quad(WHITE,(0,0,.02),(3,0,.02),(3,.32,.02),(0,.32,.02))
                if (x+z+variant)%4==0:roof_detail(output,x*3,z*3,y,lod,variant)
    if showroom and lod<3:
        # Visible real showroom floor, slim supports and raised display dais.
        for floor in [0,3]:output.quad(WHITE,(.12,floor,8.88),(8.88,floor,8.88),(8.88,floor,.12),(.12,floor,.12),2)
        if lod<2:
            ctx=Local(output,lod=lod);ctx.box(DARK,2.8,.02,2.8,6.2,.22,6.2)
            for x,z in [(3,3),(6,3),(3,6),(6,6)]:ctx.box(METAL,x-.07,0,z-.07,x+.07,6,z+.07)
    return output

def write_mesh(recipe,lods):
    old_out=b.OUT;b.OUT=OUT
    try:row=b.write_family(recipe,lods)
    finally:b.OUT=old_out
    row['designRevision']='ModernCandidate02';return row

def recipes():
    result=copy.deepcopy(b.FAMILIES)
    for recipe in result:
        if recipe['variant']==5:recipe['levels']=[b.cells(3,3)]*9+[b.cells(2,3)]*2+[b.cells(2,2)]
    return result

if __name__=='__main__':
    for asset in [b.URBAN,b.FACTORY]:b.load_source(asset)
    models=[];used=set()
    for recipe in recipes():
        USAGE.clear()
        lods=[build(recipe,lod) for lod in range(4)];used.update(key for lod in lods for key in lod.parts)
        row=write_mesh(recipe,lods);assert row['lodTriangles'][3]<=row['lodTriangles'][0]/3 and row['lodTriangles'][3]<=2500,row
        row['sourceModuleUsageLOD0']=dict(USAGE);row['customGeometry']='Architectural massing, aluminium frames, glass curtain wall, balconies, canopies, parapets, HVAC, solar and showroom display structure are engineered parametric geometry; not downloaded complete buildings'
        models.append(row);print(row['id'],row['lodTriangles'],[round(n,2) for n in row['size']],flush=True)
    (OUT/'Geometry-Only.UNREVIEWED.json').write_text(json.dumps(dict(format=1,utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),generatorPath=Path(__file__).relative_to(ROOT).as_posix(),generatorSha256=sha(__file__),models=models,usedMaterials=sorted(used),sourceFilesChanged=False,currentWorldChanged=False,geometryReviewed=False,productionApproval=False),indent=2)+'\n')
