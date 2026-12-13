"""Bake licensed glTF geometry and PBR maps into the Fontanelles lot kit."""
from functools import lru_cache
from io import BytesIO
import base64
import json
from math import cos, radians, sin
from pathlib import Path
import re
from struct import Struct
from uuid import NAMESPACE_URL, uuid5

from PIL import Image, ImageChops, ImageOps


RES = Path("Assets/Resources")
DEST = RES / "FontanellesStarter/3D"
MATERIAL = RES / "NeonCity50/StoneCool.mat"
IMAGE_META = RES / "VillaSurfaceRefresh/Marble006/color.jpg.meta"
COMPONENT = {5120:("b",127), 5121:("B",255), 5122:("h",32767), 5123:("H",65535),
             5125:("I",4294967295), 5126:("f",None)}
CHANNELS = {"SCALAR":1,"VEC2":2,"VEC3":3,"VEC4":4}
IDENTITY = ((1,0,0,0),(0,1,0,0),(0,0,1,0),(0,0,0,1))


def meta(path, template):
    guid = uuid5(NAMESPACE_URL, f"neondistrict/wohnhoftool/{path.name}").hex
    path.with_name(path.name+".meta").write_text(
        re.sub(r"(?m)^guid: \w+", f"guid: {guid}", template, count=1), encoding="utf-8")
    return guid


def compose(left, right):
    return tuple(tuple(sum(row[k]*right[k][j] for k in range(4)) for j in range(4)) for row in left)


def apply(matrix, p):
    return tuple(row[0]*p[0]+row[1]*p[1]+row[2]*p[2]+row[3] for row in matrix[:3])


def node_matrix(node):
    if "matrix" in node:
        data = node["matrix"]
        return tuple(tuple(data[j*4+i] for j in range(4)) for i in range(4))
    x,y,z,w = node.get("rotation", (0,0,0,1))
    rotation = ((1-2*(y*y+z*z),2*(x*y-w*z),2*(x*z+w*y)),
                (2*(x*y+w*z),1-2*(x*x+z*z),2*(y*z-w*x)),
                (2*(x*z-w*y),2*(y*z+w*x),1-2*(x*x+y*y)))
    stretch = node.get("scale", (1,1,1))
    translation = node.get("translation", (0,0,0))
    return tuple(tuple(row[j]*stretch[j] for j in range(3))+(translation[i],)
                 for i,row in enumerate(rotation))+((0,0,0,1),)


def yaw(degrees):
    c,s = cos(radians(degrees)),sin(radians(degrees))
    return ((c,0,s,0),(0,1,0,0),(-s,0,c,0),(0,0,0,1))


def rgba(c):
    return "{r: %g, g: %g, b: %g, a: %g}" % tuple(c)


def set_float(text, key, value):
    return re.sub(r"(?m)^(    - "+key+r":) [^\n]+", lambda m:m[1]+" "+str(value), text)


def finish(name, color=None, normal=None, mask=None, ao=None, emission=None, *,
           rgb=(1,1,1,1), metallic=0, smoothness=.35, alpha=None, cutoff=.48, repeat=1, two_sided=False):
    """Create an instanced ordinary URP/Lit material using the game's own template."""
    DEST.mkdir(parents=True,exist_ok=True)
    meta(DEST,(RES/"QuartierFontanelles.meta").read_text(encoding="utf-8-sig"))
    source = MATERIAL if alpha != "BLEND" else RES/"FontanellesHouse/Materials/Window glass.mat"
    prefix,separator,text=source.read_text(encoding="utf-8-sig").partition("\nMaterial:\n")
    if not separator:
        raise ValueError(f"Missing Unity material in {source}")
    text = re.sub(r"(?m)^  m_Name:.*","  m_Name: "+name,text,count=1)
    text = re.sub(r"m_EnableInstancingVariants: [01]","m_EnableInstancingVariants: 1",text)
    textures = {"_BaseMap":color,"_MainTex":color,"_BumpMap":normal,
                "_MetallicGlossMap":mask,"_OcclusionMap":ao,"_EmissionMap":emission}
    for prop,guid in textures.items():
        ref = "{fileID: 2800000, guid: "+guid+", type: 3}" if guid else "{fileID: 0}"
        pattern = r"(- "+prop+r":\s*\n\s*m_Texture:) [^\n]+(\n\s*m_Scale:) [^\n]+"
        text = re.sub(pattern,lambda m:m[1]+" "+ref+m[2]+f" {{x: {repeat}, y: {repeat}}}",text)
    for prop in ("_Color","_BaseColor"):
        text = set_float(text,prop,rgba(rgb))
    text = set_float(text,"_EmissionColor",rgba((1,1,1,1) if emission else (0,0,0,1)))
    for prop,value in (("_Metallic",metallic),("_Smoothness",1 if mask else smoothness),
                       ("_BumpScale",.82),("_OcclusionStrength",.75),("_Cull",0 if two_sided else 2),
                       ("_AlphaClip",int(alpha=="MASK")),("_Cutoff",cutoff)):
        text = set_float(text,prop,value)
    state={"_NORMALMAP":normal,"_METALLICSPECGLOSSMAP":mask,"_OCCLUSIONMAP":ao,
           "_EMISSION":emission,"_ALPHATEST_ON":alpha=="MASK"}
    text = re.sub(r"(?m)^  - ("+"|".join(state)+r")\n","",text)
    keywords = "".join("  - "+key+"\n" for key,val in state.items() if val)
    if keywords:
        text = re.sub(r"(?m)^  m_ValidKeywords:.*$","  m_ValidKeywords:\n"+keywords.rstrip(),text)
    elif "  m_ValidKeywords:\n  m_InvalidKeywords:" in text:
        text=text.replace("m_ValidKeywords:\n  m_InvalidKeywords:","m_ValidKeywords: []\n  m_InvalidKeywords:")
    if alpha=="MASK":
        text=re.sub(r"m_CustomRenderQueue: [-\d]+","m_CustomRenderQueue: 2450",text)
        text=text.replace("RenderType: Opaque","RenderType: TransparentCutout")
    dest=DEST/(name+".mat")
    dest.write_text(prefix+separator+text,encoding="utf-8")
    meta(dest,source.with_name(source.name+".meta").read_text(encoding="utf-8-sig"))
    return dest.relative_to(RES).with_suffix("").as_posix()


def texture(name, image, treatment="color"):
    DEST.mkdir(parents=True,exist_ok=True)
    path=DEST/(name+".png")
    image.save(path,optimize=True)
    template=IMAGE_META.read_text(encoding="utf-8-sig")
    for key,value in (("textureType",int(treatment=="normal")),("sRGBTexture",int(treatment=="color")),
                      ("maxTextureSize",2048),("enableMipMap",1),("isReadable",0)):
        template=re.sub(r"(?m)^(\s*"+key+r": )\d+",lambda m:m[1]+str(value),template)
    return meta(path,template)


def fit_point(minimum, maximum, position, size=None, rotation=0):
    # Unmodified source proportions unless the caller supplies an explicit visual fit.
    middle=((minimum[0]+maximum[0])/2,minimum[1],(minimum[2]+maximum[2])/2)
    stretch=tuple(size[i]/(maximum[i]-minimum[i]) if size[i] else 1 for i in range(3)) if size else (1,1,1)
    matrix=yaw(rotation)
    def transform(p):
        local=tuple((p[i]-middle[i])*stretch[i] for i in range(3))
        rotated=apply(matrix,local)
        return tuple(value+displacement for value,displacement in zip(rotated,position))
    return transform


class Asset:
    def __init__(self, path):
        self.path = Path(path)
        if self.path.suffix==".glb":
            raw=self.path.read_bytes()
            magic,version,_,length=Struct("<4sIII").unpack_from(raw)
            if magic!=b"glTF" or version!=2 or raw[16:20]!=b"JSON":
                raise ValueError(f"Invalid GLB: {self.path}")
            self.doc=json.loads(raw[20:20+length])
            if raw[24+length:28+length]!=b"BIN\x00":
                raise ValueError(f"Missing binary payload: {self.path}")
            self.buffers=[raw[length+28:]]
        else:
            self.doc = json.loads(self.path.read_text(encoding="utf-8-sig"))
            self.buffers = [self.data(b["uri"]) for b in self.doc["buffers"]]
        self.parts = list(self.read_nodes(self.doc["scenes"][self.doc.get("scene",0)]["nodes"]))

    def data(self, uri):
        if uri.startswith("data:"):
            return base64.b64decode(uri.split(",",1)[1])
        return (self.path.parent/uri).read_bytes()

    def attribute(self, index):
        a=self.doc["accessors"][index]
        if "sparse" in a:
            raise ValueError(f"{self.path.name} has an unsupported sparse accessor")
        view=self.doc["bufferViews"][a["bufferView"]]
        fmt,limit=COMPONENT[a["componentType"]]
        reader=Struct("<"+fmt*CHANNELS[a["type"]])
        start=view.get("byteOffset",0)+a.get("byteOffset",0)
        stride=view.get("byteStride",reader.size)
        blob=self.buffers[view["buffer"]]
        values=[reader.unpack_from(blob,start+i*stride) for i in range(a["count"])]
        if a.get("normalized") and limit:
            values=[tuple(max(-1,value/limit) for value in row) for row in values]
        return values

    def read_nodes(self, indices, parent=IDENTITY, chain=""):
        for i in indices:
            node=self.doc["nodes"][i]
            matrix=compose(parent,node_matrix(node))
            name=chain+"/"+node.get("name",str(i))
            if "mesh" in node:
                for p in self.doc["meshes"][node["mesh"]]["primitives"]:
                    if p.get("mode",4)!=4:
                        raise ValueError(f"{name}: expected a triangle mesh")
                    pos=[apply(matrix,a) for a in self.attribute(p["attributes"]["POSITION"])]
                    uv=self.attribute(p["attributes"]["TEXCOORD_0"]) if "TEXCOORD_0" in p["attributes"] else [(0,0)]*len(pos)
                    faces=[i[0] for i in self.attribute(p["indices"])] if "indices" in p else list(range(len(pos)))
                    yield name,p.get("material"),pos,uv,faces
            yield from self.read_nodes(node.get("children",()),matrix,name)

    def picture(self, info):
        tex=self.doc["textures"][info["index"]]
        image=self.doc["images"][tex["source"]]
        if "uri" in image:
            return Image.open(BytesIO(self.data(image["uri"])))
        view=self.doc["bufferViews"][image["bufferView"]]
        start=view.get("byteOffset",0)
        return Image.open(BytesIO(self.buffers[view["buffer"]][start:start+view["byteLength"]]))

    @lru_cache(maxsize=None)
    def material(self, key, group, cutout=False, coated=False):
        mat=self.doc.get("materials",[{}])[key] if key is not None else {}
        pbr=mat.get("pbrMetallicRoughness",{})
        name=group+"-"+str(key if key is not None else 0)
        ids={}
        color=self.picture(pbr["baseColorTexture"]) if "baseColorTexture" in pbr else None
        for dest,info in (("normal",mat.get("normalTexture")),("emission",mat.get("emissiveTexture"))):
            if info:
                ids[dest]=texture(name+"-"+dest,self.picture(info),dest if dest!="emission" else "color")
        if "metallicRoughnessTexture" in pbr:
            im=self.picture(pbr["metallicRoughnessTexture"]).convert("RGB")
            ao,rough,metal=im.split()
            if "metallicFactor" in pbr:
                metal=metal.point(lambda x:int(x*pbr["metallicFactor"]))
            if "roughnessFactor" in pbr:
                rough=rough.point(lambda x:int(x*pbr["roughnessFactor"]))
            zero=Image.new("L",im.size)
            if coated and color is not None:
                # Repaint the bright exposed aluminium islands. Dark rubber,
                # blue banding, upholstery and timber stay on their own atlas colours.
                color=color.convert("RGB")
                brightness=ImageOps.grayscale(color).resize(im.size)
                paint=ImageChops.multiply(metal.point(lambda v:max(0,min(255,(v-120)*3))),
                                           brightness.point(lambda v:max(0,min(255,(v-95)*3))))
                color_paint=paint.resize(color.size,Image.Resampling.BILINEAR)
                r,g,b=color.split()
                ivory=Image.merge("RGB",(r.point(lambda v:.65*v+99),g.point(lambda v:.64*v+96),b.point(lambda v:.62*v+82)))
                color=Image.composite(ivory,color,color_paint)
                metal=Image.composite(metal.point(lambda v:v*.21),metal,paint)
                rough=Image.composite(Image.new("L",im.size,136),rough,paint)
            shared_ao=coated and mat.get("occlusionTexture")==pbr.get("metallicRoughnessTexture")
            ids["mask"]=texture(name+"-metallic",Image.merge("RGBA",(metal,ao if shared_ao else zero,zero,
                                                                      ImageOps.invert(rough))),"linear")
            if shared_ao:
                ids["ao"]=ids["mask"]
        if color is not None:
            ids["color"]=texture(name+"-color",color)
        rgb=pbr.get("baseColorFactor",[1,1,1,1])
        mode=mat.get("alphaMode","OPAQUE")
        if mat.get("extensions",{}).get("KHR_materials_transmission"):
            mode="BLEND";rgb=list(rgb[:3])+[.38]
        if cutout and mode=="BLEND":
            mode="MASK"
        return finish(name,**ids,rgb=rgb,metallic=pbr.get("metallicFactor",0),smoothness=1-pbr.get("roughnessFactor",.6),
                      alpha=mode,cutoff=mat.get("alphaCutoff",.48),two_sided=mat.get("doubleSided",False))

    def add(self, model, group, position=(0,0,0), size=None, rotation=0, *,
            select=lambda name:True, deform=None, mirrored=False, cutout=False, coated=False):
        parts=[part for part in self.parts if select(part[0])]
        bounds=tuple(zip(*((-x,y,z) for _,_,pos,_,_ in parts for x,y,z in pos)))
        if not bounds:
            raise ValueError(f"No mesh parts in {self.path}")
        transform=fit_point(tuple(map(min,bounds)),tuple(map(max,bounds)),position,size,rotation)
        for name,key,pos,uv,faces in parts:
            mat=self.material(key,group,cutout,coated)
            surface=model.s.setdefault(mat,dict(material=mat,vertices=[],uv=[],indices=[]))
            start=len(surface["vertices"])//3
            for p in pos:
                target=deform(name,p) if deform else transform((-p[0],p[1],p[2]))
                surface["vertices"].extend(round(x,5) for x in target)
            for u,v in uv:
                surface["uv"].extend((round(u,6),round(1-v,6)))
            for i in range(0,len(faces),3):
                a,b,c=faces[i:i+3]
                surface["indices"].extend((start+a,start+c,start+b) if deform is None or mirrored else (start+a,start+b,start+c))


@lru_cache(maxsize=None)
def load(path):
    return Asset(path)
