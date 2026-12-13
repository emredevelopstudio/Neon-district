"""Rebuild the five decorative frontage meshes from the existing metric modular kit. Run from the Unity project root."""
from pathlib import Path
import numpy as np,json,re,uuid
art=Path("Assets/Art/NeonModernCity20261116/Candidate02/Meshes")
out=Path("Assets/Resources/NeonCityFronts");out.mkdir(exist_ok=True)
kit=Path("Assets/Resources/Phase4Facade")
gltf=json.loads((kit/"modular_urban_apartments_facade_1k.gltf").read_bytes());binary=(kit/gltf["buffers"][0]["uri"]).read_bytes()
def attr(id):
 a=gltf["accessors"][id];v=gltf["bufferViews"][a["bufferView"]];size={"SCALAR":1,"VEC2":2,"VEC3":3}[a["type"]]
 return np.frombuffer(binary,{5126:"<f4",5123:"<u2",5125:"<u4"}[a["componentType"]],a["count"]*size,v.get("byteOffset",0)+a.get("byteOffset",0)).reshape(-1,size)
def emit(slot,P,uv,ind,normals=None):
 P=np.array(P,dtype=float);uv=np.array(uv,dtype=float);tri=np.array(ind).reshape(-1,3)
 v,i=groups[slot];start=len(v);a,b,c=P[tri[0]];st=uv[tri[0]]
 n=np.cross(b-a,c-a);n/=max(np.linalg.norm(n),1e-9)
 if normals is None:normals=np.tile(n,(len(P),1))
 du=st[1]-st[0];dv=st[2]-st[0];det=du[0]*dv[1]-dv[0]*du[1]
 t=((b-a)*dv[1]-(c-a)*du[1])/det if abs(det)>.000001 else np.array([1.,0,0])
 bt=((c-a)*du[0]-(b-a)*dv[0])/det if abs(det)>.000001 else np.array([0.,1,0])
 for pt,n,tex in zip(P,normals,uv):
  tangent=t-n*np.dot(t,n);tangent/=max(np.linalg.norm(tangent),1e-9)
  v.append([*pt,*n,*tangent,1 if np.dot(np.cross(n,tangent),bt)>0 else -1,*tex])
 i.extend((tri.flatten()+start).tolist())
def quad(slot,a,b,c,d):
 w=np.linalg.norm(np.subtract(b,a))*.75;h=np.linalg.norm(np.subtract(c,b))*.75
 emit(slot,[a,b,c,d],[(0,0),(w,0),(w,h),(0,h)],[0,1,2,0,2,3])
def box(slot,x,y,z,w,h,d):
 l,r=x-w/2,x+w/2;b,t=y-h/2,y+h/2;k,f=z-d/2,z+d/2
 quad(slot,(l,b,f),(r,b,f),(r,t,f),(l,t,f));quad(slot,(r,b,k),(l,b,k),(l,t,k),(r,t,k))
 quad(slot,(r,b,f),(r,b,k),(r,t,k),(r,t,f));quad(slot,(l,b,k),(l,b,f),(l,t,f),(l,t,k))
 quad(slot,(l,t,f),(r,t,f),(r,t,k),(l,t,k));quad(slot,(l,b,k),(r,b,k),(r,b,f),(l,b,f))
def trim(x,y,z,w,sy=.44):
 node=next(n for n in gltf["nodes"] if n["name"]=="crown_standard_standard_01")
 for pr in gltf["meshes"][node["mesh"]]["primitives"]:
  pos=attr(pr["attributes"]["POSITION"]).copy();uv=attr(pr["attributes"]["TEXCOORD_0"]).copy();norm=attr(pr["attributes"]["NORMAL"]).copy();idx=attr(pr["indices"]).ravel()
  scale=np.array([w/3,sy,.83]);pos=pos*scale+[x+w/2,y,z];norm=norm/scale;norm/=np.linalg.norm(norm,axis=1)[:,None]
  uv[:,1]=1-uv[:,1];emit(1,pos,uv,idx,norm)
def canopy(x,y,z,w,depth=1.28):
 for face in [[(x-w/2,y,z),(x+w/2,y,z),(x+w/2,y-.39,z+depth),(x-w/2,y-.39,z+depth)]]:
  quad(2,*face);quad(2,*face[::-1])
 box(2,x,y-.46,z+depth,w,.15,.07)
 for a in (x-w/2+.2,x+w/2-.2):box(1,a,y-.44,z+.37,.055,.075,.85);box(1,a,y-.34,z+.07,.085,.65,.11)
def hvac(x,y,z):
 box(1,x,y,z+.19,1.38,.82,.40)
 for k in range(6):box(2,x,y-.27+k*.105,z+.415,1.14,.042,.047)
def plinth(x,z,w):
 box(0,x,.28,z+.045,w,.55,.13);box(1,x,.59,z+.064,w+.08,.075,.20)
 for a in (x-w/2+.25,x+w/2-.25):box(0,a,1.75,z+.065,.49,3.40,.20);box(1,a,3.45,z+.12,.64,.12,.27)
def entrance(x,z,w):
 for a in (x-w/2,x+w/2):box(2,a,1.43,z+.13,.12,2.86,.24)
 box(2,x,2.83,z+.13,w+.12,.14,.25);box(2,x,2.22,z+.095,w,.075,.15);box(1,x,.065,z+.18,w+.30,.13,.47)
def housing():
 for x,z,w in [(-4.49,5.47,5.92),(3.07,-.53,8.66)]:
  plinth(x,z,w);trim(x,17.94,z+.02,w)
  for y in [3.02,6.02,9.02,12.02,15.02]:box(1,x,y,z+.11,w,.14,.30)
 entrance(1.8,-.53,1.64);canopy(1.8,2.99,-.50,2.26,.91);hvac(5.93,4.34,-.5)
def retail():
 for x,w in [(-6.15,5.9),(.05,5.9),(6.16,5.87)]:
  plinth(x,5.64,w);canopy(x,3.42,5.67,w-.58);box(0,x,3.86,5.69,w-.24,.67,.22)
 trim(0,4.21,5.68,18.1);trim(0,5.88,5.70,18.15,.40);entrance(.15,5.74,1.62)
def industrial():
 for x in [-9,-3,3,9]:
  for dx in [-2.68,2.68]:box(0,x+dx,1.95,7.54,.46,3.9,.26)
  canopy(x,3.96,7.53,4.86,1.20)
 box(1,0,6.18,7.56,24,.14,.31);box(2,0,7.55,7.54,24,.17,.42)
 for x in [-10.82,10.72]:hvac(x,5.62,7.54)
def campus():
 for x in [-9.10,9.10]:plinth(x,7.03,5.6);canopy(x,3.42,7.06,5.02);trim(x,3.62,7.06,5.66)
 entrance(0,1.03,2.16);canopy(0,3.02,1.06,3.8)
def townhouse():
 plinth(0,3.94,5.97);entrance(1.37,3.97,1.42);canopy(1.37,2.91,3.97,1.91,.77);trim(0,5.94,3.96,5.95,.34)

def roof_sampler(name):
 # Sample the actual triangles. A flat patch must support the entire enclosure.
 text=(art/(name+"_LOD0.asset")).read_text()
 points=np.frombuffer(bytes.fromhex(re.search(r"_typelessdata: ([a-fA-F0-9]+)",text)[1]),"<f4").reshape(-1,12)[:,:3]
 indices=np.frombuffer(bytes.fromhex(re.search(r"m_IndexBuffer: ([a-fA-F0-9]+)",text)[1]),"<u2").reshape(-1,3)
 triangles=points[indices]
 flat=triangles[(np.ptp(triangles[:,:,1],axis=1)<.01) & (triangles[:,:,1].min(axis=1)>4)]
 def height(x,z):
  a,b,c=flat[:,0],flat[:,1],flat[:,2]
  den=(b[:,2]-c[:,2])*(a[:,0]-c[:,0])+(c[:,0]-b[:,0])*(a[:,2]-c[:,2])
  valid=np.abs(den)>.00001; den=np.where(valid,den,1)
  u=((b[:,2]-c[:,2])*(x-c[:,0])+(c[:,0]-b[:,0])*(z-c[:,2]))/den
  v=((c[:,2]-a[:,2])*(x-c[:,0])+(a[:,0]-c[:,0])*(z-c[:,2]))/den
  inside=valid&(u>=-.0001)&(v>=-.0001)&(1-u-v>=-.0001)
  return float(a[inside,1].max()) if inside.any() else None
 return height
def roof_units(name):
 height=roof_sampler(name)
 for x,z,w,d,h,stairs in [(-2.4,-1.6,1.9,1.4,1.03,False),(2,-1.8,2.05,2.6,2.22,True),(-6.7,3,1.52,1.12,.81,False)]:
  support=[height(x+dx*w,z+dz*d) for dx,dz in [(-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5),(0,0)]]
  if None in support or max(support)-min(support)>.07:continue
  y=max(support)
  box(1,x,y+h/2,z,w,h,d)
  box(2,x,y+h+.037,z,w+.12,.075,d+.12)
  if stairs:
   box(2,x,y+.98,z+d/2+.022,.84,1.96,.044)
   box(1,x+.29,y+1.04,z+d/2+.053,.16,.034,.055)
   box(1,x+w*.32,y+h+.91,z,.048,1.7,.048)
   for k in range(3):box(2,x+w*.32,y+h+1.23+k*.20,z,.85-.15*k,.028,.036)
  else:
   for k in range(5):box(2,x,y+.15+h*.13*k,z+d/2+.025,w*.82,.042,.06)
def rail(x,y,z,w,existing_slab=False):
 if not existing_slab:box(0,x,y-.09,z+.38,w,.18,.78)
 for k in range(5):
  box(2,x-w*.5+k*w/4,y+.49,z+.72,.035,.98,.036)
 for dy in [.33,.68,1.0]:box(1,x,y+dy,z+.72,w+.08,.047,.052)
 for dx in [-w/2,w/2]:box(1,x+dx,y+1,z+.38,.045,.047,.68)
def downpipe(x,z,top):
 box(1,x,top*.5,z+.115,.105,top,.105)
 for y in np.arange(.66,top,2.9):box(2,x,y,z+.115,.14,.048,.14)
def service(x,z):
 # Shallow street cabinet and small masonry planter sit inside the entrance recess.
 box(2,x,.49,z+.22,.67,.98,.41);box(1,x,1,z+.22,.72,.055,.45)
 for dy in [.16,.24,.32]:box(1,x,dy,z+.438,.46,.027,.02)
 # Closed wheeled refuse bin beside the cabinet, kept against the service wall.
 box(2,x+.66,.42,z+.24,.48,.76,.43);box(1,x+.66,.83,z+.24,.53,.08,.49)
 box(2,x+.66,.72,z+.48,.28,.045,.07)
 box(0,x-1.17,.19,z+.23,1.19,.38,.47);box(1,x-1.17,.39,z+.23,1.24,.075,.52)

def courtyard(x,z,w,d,opening):
 # Entire court fits inside the missing wing of the L/H footprint. Keep an open path to the entrance.
 box(0,x,.028,z,w,.056,d)
 for dx in [-w*.5,w*.5]:
  box(0,x+dx,.19,z,.16,.38,d)
  box(1,x+dx,.39,z,.19,.06,d+.08)
 for left,right in [(x-w/2,opening-.77),(opening+.77,x+w/2)]:
  if right-left<.4:continue
  mid=(left+right)/2;span=right-left
  box(0,mid,.205,z+d/2,span,.41,.19)
  box(1,mid,.44,z+d/2,span+.04,.07,.23)
  for h in [.55,.78]:box(2,mid,h,z+d/2,span,.038,.039)
  n=max(2,int(span/.84))
  for i in range(n+1):
   box(2,left+i*span/n,.60,z+d/2,.039,.35,.039)
 # Shallow planting beds flank the pedestrian gate.
 for bx in [x-w/2+.78,x+w/2-.78]:
  box(0,bx,.15,z+d/2-.78,1.37,.30,.89)
  box(1,bx,.315,z+d/2-.78,1.41,.04,.91)


def window_reveals(name):
 # Locate the specific LOD0 renderer; renderer order in the prefab is not LOD order.
 source=art/(name+"_LOD0.asset");data=source.read_text()
 mesh_guid=re.search(r"guid: (\w+)",Path(str(source)+".meta").read_text())[1]
 chunks=(art.parent/"Prefabs"/(name+".prefab")).read_text().split("--- !u!")
 mesh_filter=next(c for c in chunks if c.startswith("33 ") and mesh_guid in c)
 owner=re.search(r"m_GameObject: (.+)",mesh_filter)[1]
 renderer=next(c for c in chunks if c.startswith("23 ") and ("m_GameObject: "+owner+"\n") in c)
 ids=re.findall(r"guid: (\w+)",re.search(r"m_Materials:\n((?:  - .+\n)+)",renderer)[1])
 glazing={re.search(r"guid: (\w+)",f.read_text())[1] for f in (art.parent/"Materials").glob("*reflective*glass.mat.meta")}
 vertices=np.frombuffer(bytes.fromhex(re.search(r"_typelessdata: ([a-fA-F0-9]+)",data)[1]),"<f4").reshape(-1,12)
 indices=np.frombuffer(bytes.fromhex(re.search(r"m_IndexBuffer: ([a-fA-F0-9]+)",data)[1]),"<u2")
 submeshes=re.findall(r"firstByte: (\d+)\n    indexCount: (\d+)",data.split("  m_Shapes:")[0])
 panes=[]
 for guid,(offset,count) in zip(ids,submeshes):
  if guid not in glazing:continue
  start=int(offset)//2
  for i in range(start,start+int(count)-5,6):
   ids4=np.unique(indices[i:i+6])
   if len(ids4)!=4:continue
   v=vertices[ids4];low=v[:,:3].min(0);high=v[:,:3].max(0)
   w,h,d=high-low;x,y,z=(high+low)*.5
   if d<.005 and .72<w<3.25 and .72<h<2.7 and 2.70<y<14.0 and v[:,5].mean()>.85:
    panes.append((float(y),float(x),float(z),float(w),float(h)))
 # Near-storey details use the original masonry and metal slots, including in shadow passes.
 for y,x,z,w,h in sorted(panes)[:20]:
  for dx in [-w*.5,w*.5]:box(1,x+dx,y,z+.070,.059,h+.12,.16)
  box(1,x,y+h*.5+.028,z+.074,w+.12,.067,.19)
  if h<2.12:box(0,x,y-h*.5-.035,z+.106,w+.18,.080,.26)

def details(name):
 roof_units(name);window_reveals(name)
 if 'apartments' in name:
  for y in [6.02,9.02,12.02,15.02]:rail(3.0,y,-.53,2.72,existing_slab=True)
  downpipe(-6.98,5.47,17.85);service(6.35,-.53);courtyard(3.10,1.92,8.40,4.66,1.80)
 elif 'retail' in name:
  for x in [-8.55,8.55]:downpipe(x,5.64,5.85)
  for x in [-5.82,5.97]:entrance(x,5.66,1.05)
 elif 'logistics' in name:
  for x in [-11.42,6.02,11.40]:downpipe(x,7.54,7.51)
  service(-8.4,7.54)
 elif 'campus' in name:
  for x in [-9.1,9.1]:rail(x,6.04,7.03,2.82)
  downpipe(2.91,1.03,8.92);service(-2.9,1.03);courtyard(0,3.31,5.74,4.33,0)
 else:
  downpipe(-2.68,3.94,5.90);rail(-1.16,3.03,3.94,1.94)

def vec(x):return "{x: %.6g, y: %.6g, z: %.6g}"%tuple(x)
def bounds(v,indent):
 p=np.array(v)[:,:3];a=p.min(axis=0);b=p.max(axis=0)
 return indent+"m_Center: "+vec((a+b)*.5)+"\n"+indent+"m_Extent: "+vec((b-a)*.5)+"\n"
def meta(p,source):
 target=Path(str(p)+".meta")
 if not target.exists():target.write_bytes(re.sub("guid: [0-9a-f]+","guid: "+uuid.uuid4().hex,source,count=1).encode())
def save(name):
 s=(art/(name+"_LOD0.asset")).read_text()
 head=s[:s.index("  - serializedVersion: 2")].replace(name+"_LOD0",name+" / street frontage")
 body=s[s.index("  m_Shapes:"):s.index("    m_SubMeshes:",s.index("  m_MeshLodInfo:"))]
 v=[];i=[]
 for verts,indices in groups:
  head+="  - serializedVersion: 2\n    firstByte: %d\n    indexCount: %d\n    topology: 0\n    baseVertex: 0\n    firstVertex: %d\n    vertexCount: %d\n    localAABB:\n"%(len(i)*2,len(indices),len(v),len(verts))+bounds(verts,"      ")
  i.extend(np.array(indices)+len(v));v.extend(verts)
 body=re.sub(r"m_VertexCount: \d+","m_VertexCount: "+str(len(v)),body)
 body=re.sub(r"m_IndexBuffer: [^\n]*","m_IndexBuffer: "+np.asarray(i,dtype="<u2").tobytes().hex(),body)
 data=np.array(v,dtype="<f4").tobytes();body=re.sub(r"m_DataSize: \d+\n    _typelessdata: [^\n]+","m_DataSize: "+str(len(data))+"\n    _typelessdata: "+data.hex(),body)
 body=re.sub(r"  m_LocalAABB:\n    m_Center:[^\n]+\n    m_Extent:[^\n]+\n","  m_LocalAABB:\n"+bounds(v,"    "),body)
 path=out/(name+".asset")
 path.write_bytes((head+body+"    m_SubMeshes:\n"+("    - serializedVersion: 2\n      m_Levels:\n      - serializedVersion: 1\n        m_IndexStart: 0\n        m_IndexCount: 0\n"*3)).encode())
 meta(path,(art/(name+"_LOD0.asset.meta")).read_text());print(name,len(i)//3)
def build(extra=None):
 global groups
 meta(out,Path("Assets/Resources/NeonMapFacade.meta").read_text())
 for name,make in [("neo_l_corner_apartments",housing),("neo_retail_podium_tower",retail),("neo_metal_logistics_hall",industrial),("neo_h_campus_offices",campus),("neo_compact_townhomes",townhouse)]:
  groups=[([],[]) for _ in range(3)];make();details(name)
  if extra:extra(name)
  save(name)

if __name__ == "__main__":
 build()
