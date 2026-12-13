"""Derive daytime woodland cover and the forest shoulder from the native road centre lines."""
import re
import struct
import uuid
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

ROOT = Path(__file__).resolve().parents[2]
DAY = ROOT / "Assets/Resources/NeonLandscape/Day"


def build():
    # Average the photographed tree footprints over a stand. Isolated street
    # trees retain their original fine canopy mask.
    src = Image.open(DAY / "Habitat.png").convert("RGB")
    crowns = np.asarray(src.getchannel("G").resize((1024, 1024), Image.Resampling.BOX), dtype=np.float32) / 255
    density = gaussian_filter(crowns, 2.2)
    stand = np.clip((density - .075) / .20, 0, 1)
    # The low forest west of the northern pass also contains streamed tree belts.
    # They are absent from the serialized crown footprints. Author the continuous
    # forest floor across this stand, with a gradual transition onto the meadow.
    row,col=np.ogrid[:1024,:1024]
    wx=-2110+(col+.5)*10
    wz=-5110+(1023.5-row)*10
    for cx,cz,rx,rz in ((1850,2735,190,145),(1995,2830,235,180),(2195,2790,180,160)):
        distance=np.hypot((wx-cx)/rx,(wz-cz)/rz)
        stand=np.maximum(stand,np.clip((1.22-distance)/.38,0,1))
    output = Image.fromarray(np.uint8(255 * stand * stand * (3 - 2 * stand)))
    output.save(DAY / "Woodland.png")
    # Pre-integrated diffuse for subpixel middle/far turf. These are linear-light
    # averages of the calibrated scans, sampled over a five-metre cell.
    habitat=np.asarray(src.resize((2048,2048),Image.Resampling.BOX),dtype=np.float32)/255
    grove=np.maximum(habitat[:,:,1],np.asarray(output.resize((2048,2048),Image.Resampling.BILINEAR),dtype=np.float32)/255)
    rim=1-np.clip((habitat[:,:,0]*30-.20)/.82,0,1)
    mean=np.array([.0547,.131,.0242])[None,None,:]
    mean=mean*(1-grove[:,:,None])+np.array([.047,.043,.014])[None,None,:]*grove[:,:,None]
    mean=mean*(1-rim[:,:,None])+np.array([.101,.093,.058])[None,None,:]*rim[:,:,None]
    Image.fromarray(np.uint8(np.clip(1.055*mean**(1/2.4)-.055,0,1)*255+.5)).save(DAY/"LawnRoot.png")

    origin = (1976, 1931)
    rows, cols = np.mgrid[:1024, :1024]
    x, z = origin[0] + (cols + .5) * .5, origin[1] + (rows + .5) * .5
    clearance = np.full(x.shape, 6.0)
    road_file = ROOT / "Assets/Resources/NeonMap/ExactNavigationBake.asset"
    roads = road_file.read_bytes().split(b"\n  roads:\n", 1)[1].split(b"\n  lanes:\n", 1)[0]
    for record in roads.split(b"\n  - id: "):
        half = float(re.search(rb"    width: ([^\n]+)", record)[1]) / 2
        points = [(float(a), float(b)) for a, b in re.findall(rb"\{x: ([^,]+), y: [^,]+, z: ([^}]+)\}", record)]
        for (ax, az), (bx, bz) in zip(points, points[1:]):
            pad = half + 7
            lo = np.maximum(0, np.floor((np.minimum([ax, az], [bx, bz]) - origin - pad) * 2)).astype(int)
            hi = np.minimum(1024, np.ceil((np.maximum([ax, az], [bx, bz]) - origin + pad) * 2)).astype(int)
            if np.any(hi <= lo): continue
            area = np.s_[lo[1]:hi[1], lo[0]:hi[0]]
            dx, dz = bx - ax, bz - az
            px, pz = x[area] - ax, z[area] - az
            t = np.clip((px*dx + pz*dz) / max(.000001, dx*dx + dz*dz), 0, 1)
            clearance[area] = np.minimum(clearance[area], np.hypot(px-dx*t, pz-dz*t) - half)
    Image.fromarray(np.uint8(np.clip((clearance[::-1]+2) / 8, 0, 1) * 255)).save(DAY / "ForestShoulder.png")
    rng=np.random.default_rng(18561)
    # Small groups outside the asphalt. A 0.75 m radius also clears the edge
    # after the map's half-metre sampling uncertainty.
    rz,rx=np.nonzero((clearance>1.25)&(clearance<2.5)&((x-2232)**2+(z-2187)**2<150**2))
    stems=[]
    for index in rng.permutation(len(rx)):
        xx,zz=x[rz[index],rx[index]],z[rz[index],rx[index]]
        if any((xx-a)**2+(zz-b)**2<3.5**2 for a,b,_,_ in stems):continue
        stems.append((xx,zz,rng.uniform(0,360),rng.uniform(.15,.34)))
        if len(stems)>=64:break
    (DAY/"ShoulderPlants.bytes").write_bytes(struct.pack("<i",len(stems))+b"".join(struct.pack("<4f",*s) for s in stems))
    old=(DAY/"Understory.bytes.meta").read_text()
    (DAY/"ShoulderPlants.bytes.meta").write_text(re.sub(r"(?m)^guid: \w+","guid: "+uuid.uuid5(uuid.NAMESPACE_URL,"NeonDistrict/Tagesboden/ShoulderPlants").hex,old,count=1))
    template = (DAY / "Habitat.png.meta").read_text()
    for name in ("Woodland", "ForestShoulder", "LawnRoot"):
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "NeonDistrict/Tagesboden/" + name).hex
        meta=template.replace("sRGBTexture: 0","sRGBTexture: 1") if name=="LawnRoot" else template
        (DAY / (name + ".png.meta")).write_text(re.sub(r"(?m)^guid: \w+", "guid: " + guid, meta, count=1))


if __name__ == "__main__": build()
