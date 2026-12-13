"""Build distinct closed modern forms from original CC0 photographic modules.

Run with Python3.12. Outputs are staged input meshes, never live world placement.
Source FBX/UVs/textures remain unchanged. Coplanar wall tessellation is removed
only when its original UV map is demonstrably affine and the window holes and
surface area remain intact. Real window/door hardware survives the near LOD.
"""
from pathlib import Path
import sys,math,struct,json,hashlib,shutil,datetime,collections,ast
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[1]
sys.path.insert(0,str(HERE/'_deps312'))
import numpy as np
import shapely
from shapely.geometry import Polygon
from inspect_fbx import Fbx,child,prop

OUT=HERE/'Generated';OUT.mkdir(exist_ok=True)
ART=ROOT/'Assets/Art/NeonModernCity20261116';TEXTURES=ART/'Textures';TEXTURES.mkdir(parents=True,exist_ok=True)
sha=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest()
def digest(data):return hashlib.sha256(data).hexdigest()
def clean(value):return value.split('\x00')[0]
sources={}
optimization=[]

def optimize_planar_triangles(asset,name,triangles):
    """Merge only truly coplanar constant-normal, affine-original-UV islands.

    This is lossless surface cleanup, not a replacement window or texture bake.
    UV discontinuities, bevels, smooth-normal edges and holes are retained.
    """
    groups=collections.defaultdict(list);untouched=[]
    for material,tri in triangles:
        p=np.asarray([v[0] for v in tri]);n=np.asarray([v[1] for v in tri]);uv=np.asarray([v[2] for v in tri])
        geometric=np.cross(p[1]-p[0],p[2]-p[0]);length=np.linalg.norm(geometric)
        if length<1e-10 or np.max(np.abs(n-n[0]))>.00001:untouched.append((material,tri));continue
        geometric/=length;axis=int(np.argmax(np.abs(geometric)));axes=[i for i in range(3) if i!=axis]
        a=np.c_[p[:,axes],np.ones(3)]
        if abs(np.linalg.det(a))<1e-10:untouched.append((material,tri));continue
        affine=np.linalg.solve(a,uv);plane=float(np.dot(geometric,p[0]))
        key=(material,axis,*np.round(geometric,4),round(plane,4),*np.round(n[0],4),*np.round(affine.flatten(),3))
        groups[key].append((material,tri))
    result=list(untouched);before=len(triangles);accepted=0
    for key,items in groups.items():
        if len(items)<4:result.extend(items);continue
        axis=key[1];axes=[i for i in range(3) if i!=axis];positions=np.asarray([v[0] for _,tri in items for v in tri]);uvs=np.asarray([v[2] for _,tri in items for v in tri])
        a=np.c_[positions[:,axes],np.ones(len(positions))];affine=np.linalg.lstsq(a,uvs,rcond=None)[0]
        if np.max(np.abs(a@affine-uvs))>.0001:result.extend(items);continue
        p0=positions[0];normal=np.cross(positions[1]-p0,positions[2]-p0);normal/=np.linalg.norm(normal);constant=float(np.dot(normal,p0))
        if np.max(np.abs(positions@normal-constant))>.00001:result.extend(items);continue
        polygons=[Polygon([tuple(np.asarray(v[0])[axes]) for v in tri]) for _,tri in items]
        shape=shapely.union_all(polygons,grid_size=.000001);simple=shape.simplify(.000002,preserve_topology=True)
        holes=lambda s:sum(len(p.interiors) for p in shapely.get_parts(s))
        if not simple.is_valid or holes(shape)!=holes(simple) or abs(shape.area-simple.area)>.00001:result.extend(items);continue
        replacements=[]
        for polygon in shapely.get_parts(shapely.constrained_delaunay_triangles(simple)):
            tri=[]
            for u,v in list(polygon.exterior.coords)[:3]:
                p=np.zeros(3);p[axes]=[u,v];p[axis]=(constant-normal[axes[0]]*u-normal[axes[1]]*v)/normal[axis]
                uv=np.asarray([u,v,1])@affine;tri.append((tuple(p),items[0][1][0][1],tuple(uv)))
            geometric=np.cross(np.asarray(tri[1][0])-tri[0][0],np.asarray(tri[2][0])-tri[0][0])
            if np.dot(geometric,normal)<0:tri.reverse()
            replacements.append((items[0][0],tri))
        if len(replacements)<len(items):result.extend(replacements);accepted+=1
        else:result.extend(items)
    if len(result)<before:optimization.append(dict(source=asset,module=name,beforeTriangles=before,afterTriangles=len(result),planarOriginalUVIslands=accepted,allUVResidualsBelow=.0001,allPlaneResidualsBelow=.00001,holesPreserved=True))
    return result

def load_source(asset):
    source=ROOT/'Assets/NeonNatureSources'/asset/(asset+'_1k.fbx');f=Fbx(source)
    objects={n['props'][0]:n for n in f.top('Objects')['children']};connections=f.top('Connections')['children'];links={}
    for n in connections:
        if n['props'][0]=='OO':links.setdefault(n['props'][2],[]).append(n['props'][1])
    models={clean(n['props'][1]):n for n in objects.values() if n['name']=='Model'}
    sources[asset]=dict(path=source,fbx=f,objects=objects,links=links,models=models,cache={})

def layer_value(layer,name,index,direct_size):
    direct=prop(layer,name,[]);mapping=prop(layer,'MappingInformationType');ref=prop(layer,'ReferenceInformationType')
    if mapping=='AllSame':index=0
    if ref=='IndexToDirect':index=prop(layer,name+'Index',[])[index]
    return tuple(direct[index*direct_size:(index+1)*direct_size])

def mesh(asset,name):
    source=sources[asset]
    if name in source['cache']:return source['cache'][name]
    model=source['models'][name];objects=source['objects'];links=source['links'][model['props'][0]]
    geo=next(objects[i] for i in links if objects[i]['name']=='Geometry')
    mats=[clean(objects[i]['props'][1]) for i in links if objects[i]['name']=='Material']
    positions=np.asarray(prop(geo,'Vertices'),dtype=float).reshape(-1,3);indices=prop(geo,'PolygonVertexIndex')
    normals=child(geo,'LayerElementNormal');uvs=child(geo,'LayerElementUV');materials=child(geo,'LayerElementMaterial')
    faces=[];current=[];polygon=0
    for corner,value in enumerate(indices):
        vi=-value-1 if value<0 else value
        normal=layer_value(normals,'Normals',corner,3);uv=layer_value(uvs,'UV',corner,2)
        current.append((tuple(positions[vi]),normal,uv))
        if value<0:
            mi=prop(materials,'Materials')[0 if prop(materials,'MappingInformationType')=='AllSame' else polygon]
            faces.append((mats[mi],current));current=[];polygon+=1
    # Original flat plaster modules have unnecessarily subdivided, affine-UV
    # planes. Preserve their exact boundary/window holes in a small mesh.
    source_triangles=sum(len(face)-2 for _,face in faces)
    if len(mats)==1 and np.ptp(positions[:,1])<.00002 and 'wall_' in name:
        points=[];uv_points=[];polys=[]
        for material,face in faces:
            coords=[(p[0],p[2]) for p,n,uv in face];poly=Polygon(coords)
            if poly.is_valid and poly.area>1e-12:polys.append(poly)
            points.extend([[p[0],p[2],1] for p,n,uv in face]);uv_points.extend([uv for p,n,uv in face])
        a=np.asarray(points);b=np.asarray(uv_points);transform=np.linalg.lstsq(a,b,rcond=None)[0]
        residual=float(np.max(np.abs(a@transform-b)))
        if residual<.0001 and polys:
            shape=shapely.union_all(polys,grid_size=.00001);simple=shape.simplify(.00002,preserve_topology=True)
            # Area and topology are explicit acceptance controls. A hole may
            # never be filled just to lower a triangle count.
            original_holes=sum(len(p.interiors) for p in shapely.get_parts(shape))
            new_holes=sum(len(p.interiors) for p in shapely.get_parts(simple))
            assert shape.is_valid and simple.is_valid and original_holes==new_holes and abs(shape.area-simple.area)<.0002,(name,'wall boundary changed')
            triangles=shapely.get_parts(shapely.constrained_delaunay_triangles(simple));new=[]
            normal=faces[0][1][0][1];plane=float(positions[:,1].mean())
            for triangle in triangles:
                face=[]
                for x,z in list(triangle.exterior.coords)[:3]:
                    uv=np.asarray([x,z,1])@transform;face.append(((x,plane,z),normal,tuple(uv)))
                # Match original winding on the source plane.
                p0,p1,p2=[np.array(p) for p,n,u in face]
                if np.dot(np.cross(p1-p0,p2-p0),np.array(normal))<0:face.reverse()
                new.append((mats[0],face))
            if len(new)<source_triangles:
                faces=new
                optimization.append(dict(source=asset,module=name,beforeTriangles=source_triangles,afterTriangles=len(new),windowHoles=original_holes,uvResidual=residual,boundaryAreaDifference=abs(shape.area-simple.area)))
    triangles=[]
    for material,face in faces:
        for i in range(1,len(face)-1):
            tri=[]
            for p,n,uv in [face[0],face[i],face[i+1]]:
                # Original source geometry is already metres; FBX display-grid
                # object translations/scales are deliberately not assembled.
                tri.append(((p[0]+3,p[2],-p[1]),(n[0],n[2],-n[1]),uv))
            triangles.append((material,tri))
    triangles=optimize_planar_triangles(asset,name,triangles)
    source['cache'][name]=triangles;return triangles

class Mesh:
    def __init__(self):self.parts={};self.lookups={}
    def triangle(self,material,vertices):
        if material not in self.parts:self.parts[material]=[[],[]];self.lookups[material]={}
        points,indices=self.parts[material];lookup=self.lookups[material]
        for p,n,uv in vertices:
            key=tuple(round(v,7) for v in (*p,*n,*uv))
            if key not in lookup:lookup[key]=len(points);points.append((*p,*n,*uv))
            indices.append(lookup[key])
    def module(self,asset,name,position,yaw=0,scale=(1,1,1),lod=0,material_map=None):
        c,s=math.cos(yaw),math.sin(yaw)
        for material,triangle in mesh(asset,name):
            # Successive real LODs retain source front UVs/window holes, while
            # removing back/recess hardware that cannot be seen from outside.
            if lod>=1 and not name.startswith(('wall_','cornice','dado','base')):
                front=sum(n[2] for p,n,uv in triangle)/3
                if front<(.05 if lod==1 else .97):continue
                if lod>=3 and not ('glass' in material):continue
            vertices=[]
            for p,n,uv in triangle:
                x,y,z=[p[k]*scale[k] for k in range(3)];nx,ny,nz=[n[k]/scale[k] for k in range(3)];length=math.sqrt(nx*nx+ny*ny+nz*nz) or 1
                vertices.append(((position[0]+c*x+s*z,position[1]+y,position[2]-s*x+c*z),((c*nx+s*nz)/length,ny/length,(-s*nx+c*nz)/length),uv))
            self.triangle((material_map or {}).get(material,material),vertices)
    def quad(self,mat,a,b,c,d,uv_scale=1):
        normal=np.cross(np.array(b)-a,np.array(c)-a);normal=normal/(np.linalg.norm(normal) or 1)
        width=np.linalg.norm(np.array(b)-a)/uv_scale;height=np.linalg.norm(np.array(d)-a)/uv_scale
        v=[(a,normal,(0,0)),(b,normal,(width,0)),(c,normal,(width,height)),(d,normal,(0,height))]
        self.triangle(mat,[v[0],v[1],v[2]]);self.triangle(mat,[v[0],v[2],v[3]])
    def box(self,mat,x0,y0,z0,x1,y1,z1):
        self.quad(mat,(x0,y0,z1),(x1,y0,z1),(x1,y1,z1),(x0,y1,z1),2)
        self.quad(mat,(x1,y0,z0),(x0,y0,z0),(x0,y1,z0),(x1,y1,z0),2)
        self.quad(mat,(x0,y0,z0),(x0,y0,z1),(x0,y1,z1),(x0,y1,z0),2)
        self.quad(mat,(x1,y0,z1),(x1,y0,z0),(x1,y1,z0),(x1,y1,z1),2)
        self.quad(mat,(x0,y1,z1),(x1,y1,z1),(x1,y1,z0),(x0,y1,z0),2)
    @property
    def triangles(self):return sum(len(part[1])//3 for part in self.parts.values())

URBAN='modular_urban_apartments_facade';FACTORY='modular_factory_facade'
PLASTER=URBAN+'_plaster';GLASS=URBAN+'_glass'

def cells(w,d,predicate=lambda x,z:True):return {(x,z) for x in range(w) for z in range(d) if predicate(x,z)}
FAMILIES=[
 dict(id='neo_courtyard_apartments',profiles=['urban-neighborhood','urban-mixed','residential'],levels=[cells(6,5,lambda x,z:x<2 or x>=4 or z<2)]*5,cap=240,spacing=45,variant=0),
 dict(id='neo_l_corner_apartments',profiles=['downtown-block','urban-neighborhood','residential'],levels=[cells(5,4,lambda x,z:x<2 or z<2)]*6,cap=240,spacing=38,variant=1),
 dict(id='neo_stepped_terraces',profiles=['urban-neighborhood','urban-mixed','residential'],levels=[cells(6,3)]*3+[cells(4,3)]*2+[cells(2,3)],cap=220,spacing=40,variant=2),
 dict(id='neo_linear_apartment_homes',profiles=['residential','urban-neighborhood'],levels=[cells(6,2)]*4,cap=300,spacing=30,variant=3),
 dict(id='neo_compact_townhomes',profiles=['residential'],levels=[cells(2,3)]*2+[cells(2,2)],cap=350,spacing=18,variant=4),
 dict(id='neo_slender_business_tower',profiles=['downtown-tower','downtown-block'],levels=[cells(3,3)]*12,cap=120,spacing=80,variant=5),
 dict(id='neo_h_campus_offices',profiles=['urban-mixed','downtown-block'],levels=[cells(8,5,lambda x,z:x<2 or x>=6 or z==2)]*3,cap=180,spacing=55,variant=6),
 dict(id='neo_retail_podium_tower',profiles=['downtown-tower','downtown-block','urban-mixed'],levels=[cells(6,4)]*2+[{(x+1,z+1) for x,z in cells(3,2)}]*9,cap=140,spacing=65,variant=7),
 dict(id='neo_metal_logistics_hall',profiles=['industry-hall'],levels=[cells(8,5)]*2,cap=300,spacing=38,variant=8,industrial=True),
 dict(id='neo_glazed_auto_showroom',profiles=['industry-hall','urban-mixed'],levels=[cells(3,3)]*2,cap=180,spacing=24,variant=9,showroom=True,overallScale=.9),
]

def build_family(recipe,lod):
    output=Mesh();levels=recipe['levels'];industrial=recipe.get('industrial',False);showroom=recipe.get('showroom',False)
    height=3.0 if not industrial else 3.6
    exposed=0;source_modules=0
    for floor,occupied in enumerate(levels):
        for x,z in sorted(occupied):
            # +Z is the facade/entrance. Original3m modules are rotated around
            # the exact lattice edge; this produces closed exterior perimeters.
            edges=[((x,z+1),0,(0,1)),((x+1,z+1),math.pi/2,(1,0)),((x+1,z),math.pi,(0,-1)),((x,z),-math.pi/2,(-1,0))]
            for (sx,sz),angle,(nx,nz) in edges:
                if (x+nx,z+nz) in occupied:continue
                exposed+=1;entrance=floor==0 and nz==1 and x==min(a for a,b in occupied)+1
                pos=(sx*3,floor*height,sz*3)
                # Large logistics shell uses real PBR metal panels and source
                # loading-bay hardware. No historical brick wall is assembled.
                if industrial:
                    c,s=math.cos(angle),math.sin(angle);a=np.array(pos);right=np.array((c*3,0,-s*3));up=np.array((0,height,0))
                    if floor==0 and nz==1:
                        # The original loading shutter is centred in a 6m bay,
                        # not anchored to the 3m apartment module's left edge.
                        # Cut its genuine aperture instead of hiding the door
                        # behind an opaque metal facade panel.
                        if x%2==1:continue
                        opening_left=.33999795;opening_right=5.6599946;opening_top=2.73999954*1.1
                        for left,bottom,right_edge,top in [(0,0,opening_left,height),(opening_right,0,6,height),(opening_left,opening_top,opening_right,height)]:
                            output.quad('neo_corrugated_metal',(pos[0]+left,pos[1]+bottom,pos[2]),(pos[0]+right_edge,pos[1]+bottom,pos[2]),(pos[0]+right_edge,pos[1]+top,pos[2]),(pos[0]+left,pos[1]+top,pos[2]),2)
                        output.module(FACTORY,'door_garage_door_01',(pos[0]+3,pos[1],pos[2]),angle,(1,1.1,1),min(lod,2));source_modules+=1
                    elif floor==1 and (x+z)%2==0:
                        # Keep the source wall's exact window aperture, with
                        # modern corrugated PBR instead of plaster/old brick.
                        output.module(URBAN,'wall_window_centered_large_01',pos,angle,(1,1.2,1),lod,{PLASTER:'neo_corrugated_metal'})
                        output.module(URBAN,'window_centered_large_01',pos,angle,(1,1.2,1),lod);source_modules+=2
                    else:output.quad('neo_corrugated_metal',tuple(a),tuple(a+right),tuple(a+right+up),tuple(a+up),2)
                    continue
                if showroom:
                    # Source glazing and frame assembly over a full-height dark
                    # shopfront plane; metre-sized columns, not a solid proxy box.
                    c,s=math.cos(angle),math.sin(angle);a=np.array(pos);right=np.array((c*3,0,-s*3));up=np.array((0,height,0))
                    output.quad(GLASS,tuple(a),tuple(a+right),tuple(a+right+up),tuple(a+up),3)
                    output.module(URBAN,'wall_pier_standard_01',pos,angle,(1,1,1),lod);source_modules+=1
                    if floor==0 and entrance:output.module(URBAN,'door_centered_large_01',pos,angle,(1,1,1),lod);source_modules+=1
                    continue
                # Variants01/02 retain the original scanned window hardware,
                # but their plaster sheet can be exactly planar-merged. Variant03
                # contains thousands of reveal-grid faces and is unnecessary for
                # these new modern forms, especially in distant LODs.
                variant=1 if recipe['variant']%2 else (x*3+z+floor+recipe['variant'])%2+1
                wall='wall_door_centered_large_01' if entrance else ('wall_window_centered_double_0'+str(variant) if recipe['variant']%2 else 'wall_window_centered_large_0'+str(variant))
                hardware='door_centered_large_01' if entrance else ('window_centered_double_0'+str(variant) if recipe['variant']%2 else 'window_centered_large_0'+str(variant))
                output.module(URBAN,wall,pos,angle,(1,1,1),lod);output.module(URBAN,hardware,pos,angle,(1,1,1),lod);source_modules+=2
                if lod<2 and floor==0:output.module(URBAN,'dado_door_centered_large_01' if entrance else 'dado_standard_standard_01',pos,angle,(1,1,1),lod);source_modules+=1
                if floor==len(levels)-1 or (x,z) not in levels[floor+1]:
                    if lod<3:output.module(URBAN,'cornice_standard_standard_01',(pos[0],pos[1]+height-.04,pos[2]),angle,(1,1,1),lod);source_modules+=1
            # Exposed roofs follow each real occupied cell, including courtyards
            # and stepped setbacks; no top cap spans a hole in the floorplan.
            if floor==len(levels)-1 or (x,z) not in levels[floor+1]:
                output.quad('neo_roof_concrete',(x*3,(floor+1)*height,z*3+3),(x*3+3,(floor+1)*height,z*3+3),(x*3+3,(floor+1)*height,z*3),(x*3,(floor+1)*height,z*3),2)
                if lod<2 and (x+z)%4==0:
                    output.box('neo_roof_concrete',x*3+.7,(floor+1)*height,z*3+.7,x*3+2,(floor+1)*height+.34,z*3+2)
    return output,exposed,source_modules

def string(stream,value):
    raw=value.encode();stream.write(struct.pack('<I',len(raw)));stream.write(raw)

def write_family(recipe,lods):
    scale=recipe.get('overallScale',1)
    points=[np.asarray(p[:3])*scale for mesh in lods for part in mesh.parts.values() for p in part[0]];bounds=np.array(points);lo=bounds.min(axis=0);hi=bounds.max(axis=0);shift=np.array((-(lo[0]+hi[0])*.5,-lo[1],-(lo[2]+hi[2])*.5))
    path=OUT/(recipe['id']+'.ndmesh')
    with path.open('wb') as stream:
        stream.write(b'NDMC01');stream.write(struct.pack('<I',len(lods)))
        for mesh in lods:
            stream.write(struct.pack('<I',len(mesh.parts)))
            for key,(vertices,indices) in sorted(mesh.parts.items()):
                string(stream,key);stream.write(struct.pack('<II',len(vertices),len(indices)))
                for v in vertices:stream.write(struct.pack('<8f',*(np.asarray(v[:3])*scale+shift),*v[3:]))
                stream.write(struct.pack('<'+str(len(indices))+'I',*indices))
    # JSON stores complete footprint recipes and source hashes; never hides a
    # randomly generated building inside an opaque name or approximate bbox.
    data={k:v for k,v in recipe.items() if k!='levels'};data['levels']=[[[x,z] for x,z in sorted(level)] for level in recipe['levels']]
    return dict(id=recipe['id'],meshPath=path.relative_to(ROOT).as_posix(),meshSha256=sha(path),recipe=data,
        recipeSha256=digest(json.dumps(data,sort_keys=True,separators=(',',':')).encode()),size=(hi-lo).tolist(),boundsCenter=[0,float((hi[1]-lo[1])/2),0],
        lodTriangles=[m.triangles for m in lods],profiles=recipe['profiles'],maxInstances=recipe['cap'],minimumSameTypeDistance=recipe['spacing'],
        license='CC0-1.0',licenseURL='https://polyhaven.com/license',sourceUrl='https://polyhaven.com/a/'+(FACTORY if recipe.get('industrial') else URBAN),
        originalSha256=sha(sources[FACTORY if recipe.get('industrial') else URBAN]['path']),geometryReviewed=False,productionApproval=False)

def textures(used):
    specs=[];pins=[]
    def copy(path):
        p=ROOT/path;target=TEXTURES/p.name
        if target.exists():assert sha(target)==sha(p),'Previously staged texture differs'
        else:shutil.copy2(p,target)
        pins.append(dict(original=Path(path).as_posix(),originalSha256=sha(p),staged=target.relative_to(ROOT).as_posix(),stagedSha256=sha(target)))
        return target.relative_to(ROOT).as_posix()
    for asset,parts in [(URBAN,['plaster','objects','trim_01','trim_02']),(FACTORY,['garage','windows','doors'])]:
        for part in parts:
            prefix=f'Assets/NeonNatureSources/{asset}/';stem=asset+'_'+part
            material_key=asset+'_brick_doors' if asset==FACTORY and part=='doors' else stem
            if material_key not in used:continue
            base=Path(prefix+part+'_UnityRGBA.png') if (ROOT/(prefix+part+'_UnityRGBA.png')).exists() else Path(prefix+stem+'_diff_2k.png')
            if not (ROOT/base).exists():continue
            specs.append(dict(key=material_key,albedo=copy(base),normal=copy(prefix+stem+'_nor_gl_2k.png'),mask=copy(prefix+part+'_UnityMask.png'),glass=False))
    # Existing original CC0 PBR scans are shared across all ten derivatives.
    library=json.loads((ROOT/'Tools/CityCompletion20261113/FacadeSources/Source-Library.json').read_text())
    for ident,key in [('corrugated_iron_02','neo_corrugated_metal'),('concrete_wall_003','neo_roof_concrete')]:
        source=next(m for m in library['models'] if m['id']==ident);maps={m['role']:m['path'] for m in source['maps']};arm=ROOT/maps['arm']
        # Copy diffuse/normal originals. Convert the ORIGINAL ARM photograph
        # to Unity R-metallic/A-smoothness with no invented height or detail.
        from PIL import Image
        image=Image.open(arm).convert('RGBA');pixels=np.asarray(image).copy();mask=np.empty_like(pixels);mask[:,:,0]=pixels[:,:,2];mask[:,:,1]=pixels[:,:,0];mask[:,:,2]=0;mask[:,:,3]=255-pixels[:,:,1]
        target=TEXTURES/(ident+'_UnityMask.png');Image.fromarray(mask,'RGBA').save(target)
        pins.append(dict(original=maps['arm'],originalSha256=sha(arm),staged=target.relative_to(ROOT).as_posix(),stagedSha256=sha(target),conversion='Original ARM: R=metallic(B), G=AO(R), A=1-roughness(G)'))
        specs.append(dict(key=key,albedo=copy(maps['Diffuse']),normal=copy(maps['nor_gl']),mask=target.relative_to(ROOT).as_posix(),glass=False))
    for key in [URBAN+'_glass',FACTORY+'_windows_glass']:
        if key in used:specs.append(dict(key=key,albedo='',normal='',mask='',glass=True))
    return specs,pins

def ledger(models,pins):
    """Pin original downloads separately from every derivative and its recipe."""
    source_files={};derived={}
    def original(path,url):
        path=Path(path);relative=path.relative_to(ROOT).as_posix() if path.is_absolute() else path.as_posix()
        source_files[relative]=dict(path=relative,sha256=sha(ROOT/relative),sourceUrl=url,license='CC0-1.0',licenseUrl='https://polyhaven.com/license')
    def derivative(path):
        path=Path(path);relative=path.relative_to(ROOT).as_posix() if path.is_absolute() else path.as_posix();derived[relative]=dict(path=relative,sha256=sha(ROOT/relative))
    for asset,source in sources.items():
        official='https://polyhaven.com/a/'+asset;original(source['path'],official)
        provenance=source['path'].parent/'SOURCE.json';derivative(provenance)
        data=json.loads(provenance.read_text());catalog={row['file']:row for row in data['files']+data['textures']}
        assert hashlib.md5(source['path'].read_bytes()).hexdigest()==catalog[source['path'].name]['md5'],'Original source FBX differs from official download hash'
        used_parts={Path(p['original']).name[len(asset)+1:].split('_diff_')[0].split('_nor_gl_')[0] for p in pins if asset in p['original'] and Path(p['original']).name.startswith(asset+'_')}
        # The source Unity masks/RGBA combine these exact original photographs.
        for row in data['textures']:
            name=row['file'];part=name[len(asset)+1:]
            if any(part.startswith(k+'_') for k in used_parts):
                path=source['path'].parent/name;assert hashlib.md5(path.read_bytes()).hexdigest()==row['md5'],'Original source PBR photograph differs from official download hash';original(path,official)
    library=json.loads((ROOT/'Tools/CityCompletion20261113/FacadeSources/Source-Library.json').read_text())
    for pin in pins:
        path=ROOT/pin['original']
        if 'Unity' in path.name:derivative(path)
        elif 'NeonMapFacade20261113' in pin['original']:
            material=next(m for m in library['models'] if any(p['path']==pin['original'] for p in m['maps']));original(path,material['source'])
        derivative(ROOT/pin['staged'])
    recipe_path=OUT/'Generation-Recipes.json';recipe_path.write_text(json.dumps(dict(format=1,coordinateSystem='Metres Unity Y-up centered grounded front+Z',families=[m['recipe'] for m in models],geometryCleanups=optimization),indent=2)+'\n')
    for model in models:derivative(ROOT/model['meshPath'])
    for path in [Path(__file__),HERE/'inspect_fbx.py',HERE/'requirements-tools.txt',ROOT/'Assets/Editor/ModernCityExpansion20261116/NeonModernCityAssetPrepare.cs',recipe_path,HERE/'Original-Module-Inventory.json']:derivative(path)
    if (OUT/'Interim-Distant-Glass-Optimization.json').exists():derivative(OUT/'Interim-Distant-Glass-Optimization.json')
    document=dict(format=1,sourceFiles=sorted(source_files.values(),key=lambda p:p['path']),derivedFiles=sorted(derived.values(),key=lambda p:p['path']),sourceFilesChanged=False,currentWorldChanged=False,productionApproval=False)
    path=OUT/'Asset-Source-Ledger.UNAPPROVED.json';path.write_text(json.dumps(document,indent=2)+'\n');return path

def recover_complete_mesh(recipe):
    """Recover our completed current-run meshes after a material-binding failure.

    The generation log independently pins every LOD count and physical extent;
    all vertex/index records are parsed before accepting the existing output.
    """
    from finalize_distant_glass import read_part
    path=OUT/(recipe['id']+'.ndmesh');counts=[];used=set();minimum=np.array([math.inf]*3);maximum=-minimum
    with path.open('rb') as stream:
        assert stream.read(6)==b'NDMC01' and struct.unpack('<I',stream.read(4))[0]==4
        for lod in range(4):
            count=0
            for _ in range(struct.unpack('<I',stream.read(4))[0]):
                key,vertices,indices=read_part(stream);used.add(key);count+=len(indices)//3
                points=np.asarray(vertices)[:,:3];assert np.isfinite(points).all() and min(indices)>=0 and max(indices)<len(points)
                minimum=np.minimum(minimum,points.min(axis=0));maximum=np.maximum(maximum,points.max(axis=0))
            counts.append(count)
        assert stream.read()==b''
    line=next(line for line in (OUT/'Generation.log').read_text().splitlines() if line.startswith(recipe['id']+' '))
    raw_counts,raw_size=line[len(recipe['id'])+1:].split('] [');logged_counts=ast.literal_eval(raw_counts+']');logged_size=ast.literal_eval('['+raw_size)
    final_far_valid=False;interim=OUT/'Interim-Distant-Glass-Optimization.json'
    if interim.exists():
        proof=json.loads(interim.read_text());row=next((m for m in proof['models'] if m['id']==recipe['id']),None)
        final_far_valid=bool(row and row['finalMeshSha256']==sha(path) and row['nearLodBytesUnchanged'] and counts[:3]==logged_counts[:3] and counts[3]<=logged_counts[3] and proof['postprocessorSha256']==sha(HERE/'finalize_distant_glass.py'))
    assert (counts==logged_counts or final_far_valid) and np.max(np.abs(maximum-minimum-logged_size))<.00001, 'Existing mesh differs from completed current generation log or exact recorded far-only pass'
    assert abs(minimum[1])<.00001 and max(abs((minimum+maximum)[0]),abs((minimum+maximum)[2]))<.00001
    data={k:v for k,v in recipe.items() if k!='levels'};data['levels']=[[[x,z] for x,z in sorted(level)] for level in recipe['levels']]
    primary=FACTORY if recipe.get('industrial') else URBAN
    return dict(id=recipe['id'],meshPath=path.relative_to(ROOT).as_posix(),meshSha256=sha(path),recipe=data,recipeSha256=digest(json.dumps(data,sort_keys=True,separators=(',',':')).encode()),size=(maximum-minimum).tolist(),boundsCenter=((maximum+minimum)/2).tolist(),lodTriangles=counts,profiles=recipe['profiles'],maxInstances=recipe['cap'],minimumSameTypeDistance=recipe['spacing'],license='CC0-1.0',licenseURL='https://polyhaven.com/license',sourceUrl='https://polyhaven.com/a/'+primary,originalSha256=sha(sources[primary]['path']),geometryReviewed=False,productionApproval=False),used

if __name__=='__main__':
    assert sys.version_info[:2]==(3,12),'Use py -3.12 so the local binary geometry dependencies are reproducible'
    for asset in [URBAN,FACTORY]:load_source(asset)
    if '--finalize-existing' in sys.argv:
        # Reproduce the audited source-plane cleanups without rebuilding any
        # already completed near/mid mesh or touching their original bytes.
        for name in ['wall_window_centered_large_01','wall_window_centered_large_02','wall_window_centered_double_01','wall_door_centered_large_01','window_centered_large_01','window_centered_large_02','window_centered_double_01','door_centered_large_01','wall_pier_standard_01','dado_standard_standard_01','dado_door_centered_large_01','cornice_standard_standard_01']:
            mesh(URBAN,name)
        mesh(FACTORY,'door_garage_door_01')
    models=[];used=set()
    for recipe in FAMILIES:
        if '--finalize-existing' in sys.argv and not (recipe.get('industrial') and '--refresh-industrial' in sys.argv):
            row,keys=recover_complete_mesh(recipe);models.append(row);used.update(keys);print('Recovered',row['id'],row['lodTriangles'],flush=True);continue
        lods=[]
        for level in range(4):m,edges,modules=build_family(recipe,level);lods.append(m);used.update(m.parts)
        row=write_family(recipe,lods);models.append(row);print(row['id'],row['lodTriangles'],row['size'],flush=True)
    materials,pins=textures(used)
    available={m['key'] for m in materials};assert used<=available,used-available
    source_ledger=ledger(models,pins)
    manifest=dict(format=1,utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),sourceKind='Derived closed modern architectural forms from original photographic PolyHaven modules, not ten independently downloaded building packs',
        license='CC0-1.0',licenseURL='https://polyhaven.com/license',generatorPath=Path(__file__).relative_to(ROOT).as_posix(),generatorSha256=sha(__file__),
        importerMethod='NeonModernCityAssetPrepare.Run',models=models,materials=materials,texturePins=pins,sourceModels=[dict(path=s['path'].relative_to(ROOT).as_posix(),sha256=sha(s['path']),sourceUrl='https://polyhaven.com/a/'+k,license='CC0-1.0') for k,s in sources.items()],
        sourceLedgerPath=source_ledger.relative_to(ROOT).as_posix(),sourceLedgerSha256=sha(source_ledger),
        optimizedOriginalModules=optimization,meshCoordinateSystem='Metres, Unity Y-up, origin centered and grounded, front+Z',
        sourceFilesChanged=False,currentWorldChanged=False,geometryReviewed=False,productionApproval=False)
    (OUT/'Modern-Families.UNREVIEWED.json').write_text(json.dumps(manifest,indent=2)+'\n');print('Prepared actual fourLOD meshes and original PBR textures. Unity import/visual/placement review remains required.')
