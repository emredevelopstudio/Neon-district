"""Acquire the CC0 3 m woodland scan used under dense crowns. Pin downloaded
files to the MD5 published by Poly Haven and record the original SHA-256s.
"""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
import hashlib
import io
import json
import re
import urllib.request
import uuid

from PIL import Image, ImageOps

root=Path(__file__).resolve().parents[2]
out=root/"Assets/ExternalPacks/Resources/LandscapeScans"
template=root/"Assets/ExternalPacks/Materials/forest_leaves_03"
def fetch(url):
    request=urllib.request.Request(url,headers={"User-Agent":"Mozilla/5.0 (Neon District landscape art)"})
    with urllib.request.urlopen(request,timeout=45) as response:return response.read()
def convert(entry):
    role,info=entry
    data=fetch(info["url"])
    if hashlib.md5(data).hexdigest()!=info["md5"]:raise ValueError(info["url"])
    image=Image.open(io.BytesIO(data)).convert("RGB")
    if image.size!=(2048,2048):raise ValueError(image.size)
    name={"Diffuse":"Base","nor_gl":"Normal","arm":"MetalSmooth"}[role]
    if role=="arm":
        ao,roughness,metallic=image.split()
        image=Image.merge("RGBA",(metallic,ao,Image.new("L",image.size),ImageOps.invert(roughness)))
    p=out/("ForestMoss"+name+".png")
    image.save(p)
    metadata=(template/(name+".png.meta")).read_text(encoding="utf-8-sig")
    guid=uuid.uuid5(uuid.NAMESPACE_URL,"neon-landscape/"+p.name).hex
    Path(str(p)+".meta").write_text(re.sub(r"(?m)^guid: \w+","guid: "+guid,metadata,count=1))
    return {"role":role,"url":info["url"],"md5":info["md5"],"sha256":hashlib.sha256(data).hexdigest()}
if __name__=="__main__":
    out.mkdir(parents=True,exist_ok=True)
    catalogue=json.loads(fetch("https://api.polyhaven.com/files/forest_leaves_02"))
    with ThreadPoolExecutor(max_workers=3) as pool:
        sources=list(pool.map(convert,[(r,catalogue[r]["2k"]["jpg"]) for r in ("Diffuse","nor_gl","arm")]))
    receipt={"name":"Forest Leaves 02","author":"Rob Tuytel","license":"CC0-1.0","source":"https://polyhaven.com/a/forest_leaves_02","tileMetres":3,"files":sources}
    (root/"Assets/ExternalPacks/Materials/ForestMoss-Source.json").write_text(json.dumps(receipt,indent=2))
    print("Verified 3 photographic 2048x2048 source maps.")
