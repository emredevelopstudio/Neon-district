"""Build the URP projector atlas from the project's photographed cover, gravel and leaf bed."""
from pathlib import Path
import json
import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

out = Path("Assets/Resources/NeonDistrictAtmosphere/StreetWeathering.png")
out.parent.mkdir(exist_ok=True)
tile = 512
rng = np.random.default_rng(414)
v, u = np.mgrid[0:tile, 0:tile] / (tile - 1)
edge = np.clip(np.minimum.reduce([u, v, 1-u, 1-v]) * 9, 0, 1)
def noise(w, h):
    return cv2.resize(rng.random((h,w)).astype("float32"), (tile,tile), interpolation=cv2.INTER_CUBIC)
def photo(path):
    return np.array(Image.open(path).convert("RGB").resize((tile,tile),Image.Resampling.LANCZOS)).astype(float)
def rgba(rgb,alpha):
    a=np.zeros((tile,tile,4),dtype=np.uint8)
    a[:,:,:3]=np.clip(rgb,0,255)
    a[:,:,3]=np.clip(alpha,0,255)
    return Image.fromarray(a)

folder=Path("Assets/Art/CityExpansion20261111/water_manhole_cover")
g=json.loads(next(folder.glob("*.gltf")).read_text())
raw=(folder/g["buffers"][0]["uri"]).read_bytes()
def attr(i):
    a=g["accessors"][i];b=g["bufferViews"][a["bufferView"]]
    n={"SCALAR":1,"VEC2":2,"VEC3":3}[a["type"]]
    return np.frombuffer(raw,{5126:"<f4",5123:"<u2",5125:"<u4"}[a["componentType"]],a["count"]*n,b.get("byteOffset",0)+a.get("byteOffset",0)).reshape(-1,n)
# Orthographic top projection keeps the glTF model's original UV islands aligned.
photo_cover=np.array(Image.open(next((folder/"textures").glob("*diff*.jpg"))).convert("RGB"))
normal_cover=np.array(Image.open(next((folder/"textures").glob("*nor*.jpg"))).convert("RGB"))
lid=np.zeros((tile,tile,4),np.uint8)
for mesh in g["meshes"]:
    for prim in mesh["primitives"]:
        p=attr(prim["attributes"]["POSITION"]);uv=attr(prim["attributes"]["TEXCOORD_0"])
        tris=attr(prim["indices"]).reshape(-1,3)
        for tri in tris[np.argsort(p[tris,1].mean(axis=1))]:
            a,b,c=(p[tri][:,[0,2]] / .735 + .5)*(tile-1)
            det=(b-a)[0]*(c-a)[1]-(b-a)[1]*(c-a)[0]
            if abs(det)<.6:continue
            lo=np.maximum(0,np.floor(np.minimum.reduce([a,b,c])).astype(int));hi=np.minimum(tile,np.ceil(np.maximum.reduce([a,b,c])).astype(int)+1)
            yy,xx=np.mgrid[lo[1]:hi[1],lo[0]:hi[0]];xy=np.stack([xx-a[0],yy-a[1]],-1)
            w1=(xy[:,:,0]*(c-a)[1]-xy[:,:,1]*(c-a)[0])/det;w2=((b-a)[0]*xy[:,:,1]-(b-a)[1]*xy[:,:,0])/det
            mask=(w1>=0)&(w2>=0)&(w1+w2<=1)
            tex=uv[tri[0]]+w1[:,:,None]*(uv[tri[1]]-uv[tri[0]])+w2[:,:,None]*(uv[tri[2]]-uv[tri[0]])
            tx=np.minimum((tex[:,:,0]%1*photo_cover.shape[1]).astype(int),photo_cover.shape[1]-1)
            ty=np.minimum((tex[:,:,1]%1*photo_cover.shape[0]).astype(int),photo_cover.shape[0]-1)
            block=lid[lo[1]:hi[1],lo[0]:hi[0]]
            shade=.91+(normal_cover[ty,tx,1].astype(float)-128)*.003
            block[mask,:3]=np.clip(photo_cover[ty,tx][mask]*shade[mask,None],0,255)
            block[mask,3]=244
tiles=[Image.fromarray(lid)]
crack=Image.new("L",(tile,tile));d=ImageDraw.Draw(crack)
points=[(i,float(tile*(.5+.10*np.sin(i/48)+rng.normal(0,.018)))) for i in range(0,tile,7)]
d.line(points,fill=205,width=3)
for x,y in points[5:-4:6]:
    sign=rng.choice([-1,1])
    d.line([(x,y),(x+11,y+15*sign),(x+5,y+24*sign),(x+25,y+34*sign)],fill=135,width=2)
tiles.append(rgba([48,45,39],(np.asarray(crack)*.82+np.asarray(crack.filter(ImageFilter.GaussianBlur(2)))*.17)*edge))
leaf=photo("Assets/Resources/NeonLandscape/leafy_grass/leafy_grass_diff_2k.jpg")
gravel=photo("Assets/Resources/NeonLandscape/gravel_ground_01/gravel_ground_01_diff_2k.jpg")
patch=noise(11,9)*.65+noise(75,60)*.35
tiles.append(rgba(leaf*[.93,.82,.66],np.clip((patch-.50)*4,0,1)*edge*196))
tiles.append(rgba(gravel*[.73,.76,.65],np.clip((noise(7,5)+patch*.5-.38)*1.5,0,1)*edge*186))
streaks=np.clip(noise(83,3)*.78+noise(12,5)*.35-.26,0,1)
tiles.append(rgba([65,60,48],(v**1.8*90+streaks*(.18+v)*100)*edge))
tiles.append(rgba(leaf*[.66,.73,.55],np.clip((patch-.28)*2.3,0,1)*edge*140))
grate=Image.new("RGBA",(tile,tile));d=ImageDraw.Draw(grate)
d.rounded_rectangle((30,78,tile-30,tile-78),radius=12,fill=(68,64,58,235),outline=(95,86,69,244),width=7)
for x in range(45,tile-45,18):d.rounded_rectangle((x,91,x+8,tile-91),radius=3,fill=(29,30,28,250))
tiles.append(grate)
tiles.append(rgba(gravel*[.66,.55,.43],(1-np.clip(np.abs(v-.52)*3.8,0,1))*patch*edge*150))
atlas=Image.new("RGBA",(4*tile,2*tile))
for i,img in enumerate(tiles):atlas.paste(img,((i%4)*tile,(i//4)*tile))
atlas.save(out)
