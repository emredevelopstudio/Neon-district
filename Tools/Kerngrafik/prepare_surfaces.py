"""Import the local, hash-pinned Poly Haven scans for the production material slots."""
import hashlib
import json
import re
import shutil
import uuid
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path("Assets/ExternalPacks/Materials/CityFacades")
FACADE = Path("Assets/Resources/NeonMapFacade")
KIT = Path("Assets/Art/NeonModernCity20261116/Candidate02/Materials")
FAMILIES = {
    "painted_plaster_wall": ("neo_clean_white_stucco", .44),
    "concrete_wall_003": ("neo_graphite_concrete", .16),
    "corrugated_iron_02": ("neo_ribbed_steel", .30),
    "brick_wall_001": ("FrontBrick", .24),
}
# Width and height of one scan in metres, from Poly Haven's /info dimensions (mm).
SCAN_METRES = {"painted_plaster_wall": 2., "concrete_wall_003": 3.,
               "corrugated_iron_02": 2.7, "brick_wall_001": 3.}


def guid(p):
    return uuid.uuid5(uuid.NAMESPACE_URL, "neondistrict/" + p.as_posix()).hex


def meta(p, template, settings=()):
    path = Path(str(p) + ".meta")
    text = template.read_text(encoding="utf-8-sig")
    # Keep a GUID assigned by an editor which imported the bake first.
    identity = re.search(r"^guid: (\w+)",path.read_text(),re.M)[1] if path.exists() else guid(p)
    text = re.sub(r"^guid: \w+", "guid: "+identity, text, flags=re.M)
    for key,value in settings:
        text = re.sub(r"^(\s*"+key+r": )[-.\d]+",r"\g<1>"+str(value),text,flags=re.M)
    path.write_text(text,encoding="utf8")
    return identity


def directory(p):
    p.mkdir(parents=True,exist_ok=True)
    meta(p,Path("Assets/Resources/NeonMapFacade.meta"))


def calibrate(src,dst,target):
    rgb = np.asarray(Image.open(src).convert("RGB"), dtype="f")/255
    rgb = np.where(rgb <= .04045,rgb/12.92,((rgb+.055)/1.055)**2.4)
    luma = rgb @ np.array([.2126,.7152,.0722], dtype="f")
    gain = target / np.median(luma)
    rgb *= gain
    # Smooth shoulder keeps a photographed white chip textured.
    rgb = np.minimum(rgb,.64)+.15*(1-np.exp(-np.maximum(rgb-.64,0)/.15))
    encoded = np.where(rgb <= .0031308,12.92*rgb,1.055*rgb**(1/2.4)-.055)
    Image.fromarray(np.rint(encoded*255).astype("uint8")).save(dst)
    return [float(x) for x in np.percentile(rgb @ np.array([.2126,.7152,.0722],dtype="f"),[1,50,99])]


def probe_meta(p):
    template = ROOT/"concrete_wall_003/AO-Roughness-Metallic.png.meta"
    meta(p, template, [("enableMipMap",0),("streamingMipmaps",0),("textureCompression",0),
         ("overridden",0),("textureFormat",-1),("nPOTScale",0),("filterMode",1),("aniso",1),("wrapU",1),("wrapV",1)])


def bind(name,refs,span):
    asset = KIT/(name+".mat")
    if name=="FrontBrick":
        asset=FACADE/"FrontBrick.mat"
        if not asset.exists():
            source=Path("Assets/Resources/NeonStreetAssets/Bricks029.mat")
            s=source.read_text().replace("m_Name: Bricks029","m_Name: FrontBrick").replace("933532a4fcc9baf4fa0491de14d08ed7","e17f07b07a0644b3978c0cdefb7eff1a")
            asset.write_text(s)
        meta(asset,Path("Assets/Resources/NeonStreetAssets/Bricks029.mat.meta"))
    s=asset.read_text(encoding="utf-8-sig")
    s=s.replace("m_ValidKeywords: []","m_ValidKeywords:")
    for key in ("_NORMALMAP","_NEON_FACADE_SCAN"):
        if not re.search(r"^  - "+key+r"$",s,re.M):
            s=s.replace("  m_ValidKeywords:\n","  m_ValidKeywords:\n  - "+key+"\n",1)
    for key,identity in {**refs,"_DetailAlbedoMap":refs["_WallDetailMap"]}.items():
        scale = f"{1/span:.8f}" if key == "_DetailAlbedoMap" else "1"
        block=f"    - {key}:\n        m_Texture: {{fileID: 2800000, guid: {identity}, type: 3}}\n        m_Scale: {{x: {scale}, y: {scale}}}\n        m_Offset: {{x: 0, y: 0}}\n"
        if "    - "+key+":\n" in s:
            s=re.sub(r"    - "+key+r":\n(?:        [^\n]+\n){3}",block,s)
        else:
            s=s.replace("    m_TexEnvs:\n","    m_TexEnvs:\n"+block,1)
    asset.write_text(s,encoding="utf8")


if __name__=="__main__":
    library=json.loads(Path("Tools/CityCompletion20261113/FacadeSources/Source-Library.json").read_bytes())
    directory(ROOT)
    sources=[]
    for family in library["models"]:
        if family["id"] not in FAMILIES:
            continue
        name,target=FAMILIES[family["id"]]
        folder=ROOT/family["id"]
        directory(folder)
        info={"source":family["source"],"license":family["license"],"maps":[]}
        refs={}
        for role in family["maps"]:
            src=Path(role["path"])
            assert hashlib.sha256(src.read_bytes()).hexdigest()==role["sha256"]
            assert Image.open(src).size==(2048,2048)
            slot,filename={"Diffuse":("_WallDetailMap","Albedo"),"nor_gl":("_WallDetailNormal","NormalGL"),
                           "arm":("_WallDetailArm","AO-Roughness-Metallic")}[role["role"]]
            dst=folder/(filename+".png")
            if filename=="Albedo":
                info["linearLuminanceP01P50P99"]=calibrate(src,dst,target)
            else:
                shutil.copyfile(src,dst)
            refs[slot]=meta(dst,Path(str(src)+".meta"),[("mipBias",0)])
            info["maps"].append({"asset":dst.name,"source":role["officialDownloadUrl"],"sourceSha256":role["sha256"]})
        info["scanSizeMetres"] = [SCAN_METRES[family["id"]]] * 2
        info["dimensionSource"] = "https://api.polyhaven.com/info/" + family["id"]
        bind(name,refs,SCAN_METRES[family["id"]])
        sources.append(info)
    (ROOT/"Sources.json").write_text(json.dumps(sources,indent=2)+"\n",encoding="utf8")
    directory(FACADE/"Irradiance")
    for p in (FACADE/"Irradiance").glob("*.png"):
        probe_meta(p)
    meta(FACADE/"DistrictIrradiance.hlsl",FACADE/"MapFacadeSurface.hlsl.meta")
