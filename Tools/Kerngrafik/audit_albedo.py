"""Measure linear reflectance of the source texels, excluding alpha-cut foliage holes."""
from pathlib import Path
import csv
import re
import subprocess
import tempfile

import numpy as np
from PIL import Image

def srgb(v):
    v=np.asarray(v,dtype="f")
    return np.where(v<=.04045,v/12.92,((v+.055)/1.055)**2.4)


def tint(s,key):
    m=re.search(r"- "+key+r": \{r: ([^,]+), g: ([^,]+), b: ([^,]+)",s)
    return [float(x) for x in m.groups()] if m else [1.,1.,1.]


def inventory():
    paths=set()
    for folder in ("Assets/Art/NeonModernCity20261116/Candidate02/Materials",
                   "Assets/Resources/NeonCity50","Assets/Resources/QuartierFontanelles",
                   "Assets/Resources/NeonLandscape","Assets/Resources/NeonForest",
                   "Assets/Art/NeonMatureTrees20261113","Assets/Resources/NeonCityGreen"):
        paths.update(Path(folder).rglob("*.mat"))
    paths.add(Path("Assets/Resources/NeonMapFacade/FrontBrick.mat"))
    for folder in Path("Assets/ExternalPacks/Materials").iterdir():
        if any(k in folder.name for k in ("birch","maple","spruce")):
            paths.update(folder.glob("*.mat"))
    rows=[]
    for path in sorted(paths):
        s=path.read_text(encoding="utf-8-sig")
        scanned="_NEON_FACADE_SCAN" in s
        has_room_atlas=re.search(r"- _RoomAtlas:\n\s+m_Texture: \{fileID: 2800000,",s)
        slots=["_DetailAlbedoMap" if scanned else "_RoomAtlas" if has_room_atlas else "_BaseMap"]
        if path.name=="Meadow.mat": slots.append("_DryMap")
        for slot in slots:
            block=re.search(r"    - "+slot+r":\n\s+m_Texture: \{([^}]+)",s)
            identity=re.search("guid: (\\w+)",block[1]) if block else None
            color=[1.,1.,1.] if scanned else srgb(tint(s,"_BaseColor"))
            if slot=="_DryMap":
                # Cover tint is a linear Vector rather than a ShaderLab Color.
                color=color*tint(s,"_MeadowCoverTint")
            cutoff=re.search(r"    - _Cutoff: ([\d.]+)",s)
            alpha=float(cutoff[1]) if "_ALPHATEST_ON" in s and cutoff else 0.
            rows.append((path,slot,identity[1] if identity else "",np.asarray(color),alpha))
    return rows


def textures(ids):
    with tempfile.NamedTemporaryFile(mode="w",delete=False) as pat:
        pat.writelines("guid: "+key+"\n" for key in ids if key)
    try:
        result=subprocess.run(["rg","--no-heading","-F","-f",pat.name,"-g","*.meta","Assets"],
                              capture_output=True,check=True)
    finally:
        Path(pat.name).unlink()
    return {k:Path(p) for p,k in re.findall(r"^(.+)\.meta:guid: (\w+)",result.stdout.decode("utf8"),re.M)}


if __name__=="__main__":
    rows=inventory()
    paths=textures({row[2] for row in rows})
    output=Path("Projektmaterial/Kerngrafik/Albedo-linear.csv")
    lut=srgb(np.arange(256)/255.)
    with output.open("w",newline="",encoding="utf-8-sig") as f:
        w=csv.writer(f)
        w.writerow(["Material","Slot","Quelle","sichtbare Texel","Y min","Y P01","Y Median","Y P99","Y max","RGB max","Sättigung P99"])
        for mat,slot,key,color,alpha in rows:
            texture=paths.get(key)
            if key and not texture: raise ValueError((mat,key))
            if texture and texture.suffix.lower() not in (".png",".tga",".jpeg",".jpg",".tif",".bmp",".psd"):
                w.writerow([mat,slot,texture,"separates Unity-Asset"])
                continue
            if mat.name=="LawnNear.mat":
                mesh=mat.with_name("LawnBlades.asset")
                s=mesh.read_text()
                channels=re.search(r"m_Channels:\n(.*?)m_DataSize:",s,re.S)[1]
                offsets=re.findall(r"- stream: (\d+)\n\s*offset: (\d+)\n\s*format: (\d+)\n\s*dimension: (\d+)",channels)
                stream,offset,fmt,dimension=map(int,offsets[3])
                assert (stream,fmt,dimension)==(0,0,4)
                count=int(re.search(r"m_VertexCount: (\d+)",s)[1])
                raw=bytes.fromhex(re.search(r"_typelessdata: ([0-9a-f]+)",s)[1])
                rgb=np.ndarray((count,3),dtype="<f4",buffer=raw,offset=offset,strides=(len(raw)//count,4))*color
                texture=mesh
                slot="COLOR.rgb"
            elif texture:
                rgba=np.asarray(Image.open(texture).convert("RGBA"))
                pixels=rgba[:,:,:3][rgba[:,:,3]>=max(1,alpha*255)]
                if not len(pixels): continue
                rgb=lut[pixels]*color.astype("f")
            else:
                rgb=color[None,:]
            y=rgb @ np.array([.2126,.7152,.0722],dtype="f")
            peak=rgb.max(axis=-1)
            saturation=1-rgb.min(axis=-1)/np.maximum(peak,.0001)
            values=[*np.percentile(y,[0,1,50,99,100]),peak.max(),np.percentile(saturation,99)]
            w.writerow([mat.as_posix(),slot,texture or "Farbwert",len(y),*(round(float(x),5) for x in values)])
