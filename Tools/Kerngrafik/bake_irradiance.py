"""Bake two diffuse bounces into directional probe atlases for the three facade districts.

Run from the Unity project with Python 3, numpy, Pillow, scipy and embreex.
All geometry inputs are read-only. One tile holds an XZ probe plane for one
axis of the ambient cube. The shader interpolates planes and directions.
"""
import json
import re
from functools import lru_cache
from pathlib import Path
from prepare_surfaces import probe_meta

import numpy as np
from embreex.mesh_construction import TriangleMesh
from embreex.rtcore_scene import EmbreeScene
from PIL import Image
from scipy.ndimage import distance_transform_edt

CITY = Path("Assets/Art/NeonModernCity20261116/Candidate02")
OUT = Path("Assets/Resources/NeonMapFacade/Irradiance")
CENTRES = [(-929, 664), (-1268, 707), (-313, 2749)]
N, LAYERS, RAYS = 33, 12, 128
SCALES = ((4.,3.), (16.,6.))
AXES = np.vstack((np.eye(3), -np.eye(3)))
SUN = np.array([[.763385, .326862, -.557140], [.72987, .45399, -.51542]])
KEY = np.array([[1., .845, .665], [.60, .70, .94]]) ** 2.2 * np.array([[78000 / 28000], [.28]])
SKY = np.array([[.52, .625, .75], [.185, .22, .32]]) ** 2.2
HORIZON = np.array([[.445, .515, .605], [.145, .16, .205]]) ** 2.2
MODELS = {}
MATERIALS = {p.read_text().split("guid: ")[1].splitlines()[0]:p.with_suffix("")
             for p in (CITY/"Materials").glob("*.mat.meta")}


@lru_cache(maxsize=None)
def scan_reflectance(family):
    folder=Path("Assets/ExternalPacks/Materials/CityFacades")/family
    rgb=np.asarray(Image.open(folder/"Albedo.png"))[::8,::8,:3]/255.
    linear=np.where(rgb<=.04045,rgb/12.92,((rgb+.055)/1.055)**2.4)
    metal=np.asarray(Image.open(folder/"AO-Roughness-Metallic.png").convert("RGB"))[::8,::8,2:3]/255.
    return np.mean(linear*(1-metal),axis=(0,1))


@lru_cache(maxsize=None)
def diffuse(material):
    scans={"neo_clean_white_stucco":"painted_plaster_wall","neo_graphite_concrete":"concrete_wall_003",
           "neo_ribbed_steel":"corrugated_iron_02","FrontBrick":"brick_wall_001"}
    if material.stem in scans:
        return scan_reflectance(scans[material.stem])
    if "glass" in material.stem or "glazing" in material.stem: return [.026,.031,.036]
    s=material.read_text()
    tint=re.search(r"- _BaseColor: \{r: ([^,]+), g: ([^,]+), b: ([^,]+)",s)
    rgb=np.array([float(x) for x in tint.groups()]) if tint else np.ones(3)
    metal=re.search(r"- _Metallic: ([\d.]+)",s)
    return rgb**2.2*(1-float(metal[1]) if metal else 1)*(.10 if "bitumen" in material.stem else .6)


def mesh_data(mesh):
    s=mesh.read_text()
    raw=bytes.fromhex(re.search(r"_typelessdata: ([0-9a-fA-F]+)",s)[1])
    count=int(re.search(r"m_VertexCount: (\d+)",s)[1])
    positions=np.frombuffer(raw,"<f4").reshape(count,-1)[:,:3]
    fmt="<u4" if "m_IndexFormat: 1" in s else "<u2"
    ids=np.frombuffer(bytes.fromhex(re.search(r"m_IndexBuffer: ([0-9a-fA-F]+)",s)[1]),fmt)
    counts=[int(n)//3 for n in re.findall(r"    indexCount: (\d+)",s)]
    triangles=positions[ids].reshape(-1,3,3)
    assert sum(counts)==len(triangles)
    return triangles,counts


def model(name):
    if name not in MODELS:
        mesh = CITY / "Meshes" / (name + "_LOD1.asset")
        if not mesh.is_file():
            return None
        triangles,counts=mesh_data(mesh)
        prefab=(CITY/"Prefabs"/(name+".prefab")).read_text().split("m_Name: LOD1\n")[1]
        entries=re.search(r"  m_Materials:\n((?:  - \{fileID: 2100000, guid: [^\n]+\n)+)",prefab)[1]
        ids=re.findall(r"guid: (\w+)",entries)
        assert len(ids)==len(counts)
        colors=np.repeat([diffuse(MATERIALS[g]) for g in ids],counts,axis=0)
        front=Path("Assets/Resources/NeonCityFronts/Day")/(name+".asset")
        if front.exists():
            trim,counts=mesh_data(front)
            trim_colors=np.repeat([scan_reflectance("brick_wall_001"),[.24,.22,.19],[.06,.07,.08]],counts,axis=0)
            triangles=np.concatenate((triangles,trim))
            colors=np.concatenate((colors,trim_colors))
        MODELS[name] = triangles,colors
    return MODELS[name]


def envelope(b):
    width, height, depth = b["size"]["x"], b["height"], b["size"]["y"]
    vertices = np.array([[x * width / 2, y * height, z * depth / 2]
                         for y in (0, 1) for z in (-1, 1) for x in (-1, 1)])
    return vertices[[[0,1,5],[0,5,4],[2,6,7],[2,7,3],[0,4,6],[0,6,2],
                     [1,3,7],[1,7,5],[4,5,7],[4,7,6]]]


def geometry(buildings, cx, cz,extent):
    groups, colors = [], []
    for b in buildings:
        x, z = b["center"]["x"] - cx, b["center"]["y"] - cz
        if not b["placed"] or max(abs(x), abs(z)) > extent+64:
            continue
        source = model(b["sourceAssetId"])
        if source is None:
            triangles=envelope(b)
            color=np.broadcast_to([.26,.25,.23],(len(triangles),3))
        else:
            triangles, color=source
            triangles=triangles*b["uniformScale"]
        yaw = np.radians(b["yaw"])
        c, s = np.cos(yaw), np.sin(yaw)
        groups.append(triangles @ np.array([[c,0,-s],[0,1,0],[s,0,c]]) + [x, 0, z])
        colors.append(color)
    # The authored street fronts can be closer to the pavement than the kit walls.
    district=Path("Assets/Resources/QuartierFontanelles")
    fronts=json.loads((district/"Strassenfronten.json").read_bytes())
    boulevard=json.loads((district/"Boulevard.json").read_bytes())
    for layout,key in ((fronts,"sites"),(fronts,"crowns"),(boulevard,"sites")):
        for b in layout[key]:
            x,z=b["x"]-cx,b["z"]-cz
            if max(abs(x),abs(z))>extent+64: continue
            if layout is boulevard:
                name=("HotelLumen","BureauSilex","HalleMercato")[b["kind"]]
                scale=[b["w"]/24,1,b["d"]/14]
            elif key=="crowns":
                name="Couronne"+str(b["kind"])
                scale=[b["w"]*.075,1,b["d"]*.08]
            else:
                name="Maison"+str(b["kind"])
                scale=[b["w"]/18,1,b["d"]/9]
            c,s=np.cos(np.radians(b["yaw"])),np.sin(np.radians(b["yaw"]))
            y=b.get("height",0)-.12 if key=="crowns" else 0
            for m in json.loads((district/(name+".districtmodel")).read_bytes())["levels"][0]["surfaces"]:
                v=np.asarray(m["vertices"]).reshape(-1,3)*scale
                tri=(v @ np.array([[c,0,-s],[0,1,0],[s,0,c]])+[x,y,z])[np.asarray(m["indices"]).reshape(-1,3)]
                groups.append(tri)
                color=[.032,.035,.039] if "Glass" in m["material"] else [.24,.21,.18]
                colors.append(np.broadcast_to(color,(len(tri),3)))
    floor=extent+160
    groups.append(np.array([[[-floor,0,-floor],[-floor,0,floor],[floor,0,floor]],
                            [[-floor,0,-floor],[floor,0,floor],[floor,0,-floor]]]))
    colors.append(np.tile([.105,.104,.097], (2,1)))
    tri = np.concatenate(groups).astype("f")
    scene = EmbreeScene()
    mesh = TriangleMesh(scene, tri)
    return scene, mesh, np.concatenate(colors).astype("f")


def trace(scene, origins, directions):
    return scene.run(np.ascontiguousarray(origins, dtype="f"),
                     np.ascontiguousarray(directions, dtype="f"), output=1)


def incident(scene, rho, origins, directions, depth, rng):
    hit = trace(scene, origins, directions)
    mask = hit["primID"] >= 0
    altitude = np.maximum(directions[:, 1:2], 0)
    result = (HORIZON[:,None] + (SKY-HORIZON)[:,None] * altitude).astype("f")
    if not mask.any():
        return result
    n = hit["Ng"][mask]
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    n *= np.where((n * directions[mask]).sum(1, keepdims=True) > 0, -1, 1)
    p = origins[mask] + directions[mask] * hit["tfar"][mask,None] + n * .012
    outgoing = np.zeros((2, len(n), 3), dtype="f")
    for scenario in range(2):
        key = SUN[scenario]
        occluded = trace(scene, p, np.broadcast_to(key, p.shape))["primID"] >= 0
        outgoing[scenario] = KEY[scenario] * (np.maximum(n @ key, 0) * ~occluded)[:,None]
    # A cosine-weighted random direction supplies the Lambertian integral
    # without an extra cosine/pdf factor. Both scenarios use identical paths.
    v = rng.normal(size=n.shape).astype("f")
    v /= np.linalg.norm(v, axis=1, keepdims=True)
    bounce = n + v
    bounce /= np.maximum(np.linalg.norm(bounce, axis=1, keepdims=True), 1e-9)
    if depth:
        outgoing += incident(scene, rho, p, bounce, depth - 1, rng)
    else:
        escapes = trace(scene, p, bounce)["primID"] < 0
        outgoing += escapes[:,None] * (HORIZON[:,None] + (SKY-HORIZON)[:,None] * np.maximum(bounce[:,1:2],0))
    result[:,mask] = outgoing * rho[hit["primID"][mask]]
    return result


def bake(buildings, cx, cz,spacing,vertical):
    scene, mesh, rho = geometry(buildings, cx, cz,N//2*spacing)
    iy, iz, ix = np.indices((LAYERS,N,N))
    probes = np.stack(((ix-N//2)*spacing, .35 + iy*vertical,
                       (iz-N//2)*spacing), -1).reshape(-1,3)
    # Regular solid-angle sampling gives stable integrals at adjacent probes.
    t = np.arange(RAYS) + .5
    y = 1 - 2*t/RAYS
    phi = t*np.pi*(3-np.sqrt(5))
    r = np.sqrt(1-y*y)
    dirs = np.stack((r*np.cos(phi), y, r*np.sin(phi)), -1).astype("f")
    weights = np.maximum(0, dirs @ AXES.T)
    weights /= weights.sum(0)
    fields = np.zeros((2,len(probes),6,3), dtype="f")
    invalid = np.zeros(len(probes), dtype=bool)
    rng = np.random.default_rng(7191)
    for start in range(0,len(probes),128):
        block = probes[start:start+128]
        p = np.repeat(block, RAYS, axis=0)
        d = np.tile(dirs, (len(block),1))
        radiance = incident(scene,rho,p,d,1,rng).reshape(2,len(block),RAYS,3)
        fields[:,start:start+len(block)] = np.einsum("sprc,rf->spfc",radiance,weights)
        # Enclosed probes have no path to the sky in any upward hemisphere
        # direction. Dilate exterior irradiance into the solid for filtering.
        up = dirs[dirs[:,1]>.05][::4]
        hits = trace(scene,np.repeat(block,len(up),axis=0),np.tile(up,(len(block),1)))
        invalid[start:start+len(block)] = (hits["primID"].reshape(len(block),-1)>=0).all(1)
    grid = fields.reshape(2,LAYERS,N,N,6,3)
    nearest = distance_transform_edt(invalid.reshape(LAYERS,N,N), return_distances=False,return_indices=True)
    return grid[(slice(None),*nearest)]


if __name__ == "__main__":
    doc = json.loads(Path("Assets/Resources/NeonMap/UrbanLayout.json").read_bytes())
    buildings = json.loads(doc["payloadJson"])["buildings"]
    atlas = np.zeros((2,len(SCALES)*len(CENTRES)*6*N,LAYERS*N,3), dtype=np.uint8)
    for cascade,(spacing,vertical) in enumerate(SCALES):
        for site, centre in enumerate(CENTRES):
            grid = bake(buildings,*centre,spacing,vertical)
            for scenario, gain in enumerate((1,8)):
                for face in range(6):
                    for layer in range(LAYERS):
                        row = ((cascade*len(CENTRES)+site)*6+face)*N
                        color = grid[scenario,layer,:,:,face,:] * gain
                        atlas[scenario,row:row+N,layer*N:(layer+1)*N] = np.rint(255*np.sqrt(np.clip(color,0,1)))
            print("Baked",centre,spacing,flush=True)
    OUT.mkdir(parents=True,exist_ok=True)
    for i, name in enumerate(("Day","Night")):
        path = OUT/(name+".png")
        Image.fromarray(atlas[i,::-1]).save(path)
        probe_meta(path)
