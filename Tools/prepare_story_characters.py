"""Prepare the rigged story models from the CC0 sources in the credits."""
import argparse
from io import BytesIO
import json
import math
from pathlib import Path
import struct
import zipfile

from PIL import Image, ImageDraw, ImageFilter, ImageOps


def club_shirt(image):
    # Reuse unprinted fabric from the same UV island, then stitch a small
    # Gleis 7 track badge over the left breast.
    image = image.convert("RGB")
    w, h = image.size
    region = tuple(round(v * s) for v,s in zip((.495,.105,.627,.233),(w,h,w,h)))
    patch = image.crop((region[0], region[1]+int(.14*h), region[2], region[3]+int(.14*h)))
    mask = Image.new("L",patch.size)
    ImageDraw.Draw(mask).ellipse((0,0,patch.width-1,patch.height-1),fill=255)
    image.paste(patch, region[:2], mask.filter(ImageFilter.GaussianBlur(w*.003)))
    draw = ImageDraw.Draw(image)
    def pixel(x,y): return round(x*w),round(y*h)
    draw.rounded_rectangle((pixel(.587,.126),pixel(.618,.154)),radius=w*.003,
                           fill=(36,48,54),outline=(135,141,131),width=max(1,round(w*.001)))
    draw.line([pixel(.594,.132),pixel(.611,.132),pixel(.600,.149)],fill=(218,194,152),width=round(w*.002))
    return image


def skin_detail(image):
    # Fine-scale relief only. Large changes in skin pigmentation must not
    # become bumps. Martin already supplies his own authored normal map.
    gray = image.convert("L")
    gray.thumbnail((1024,1024), Image.Resampling.LANCZOS)
    x = gray.filter(ImageFilter.Kernel((3,3),(-1,0,1,-2,0,2,-1,0,1),scale=3,offset=128))
    y = gray.filter(ImageFilter.Kernel((3,3),(1,2,1,0,0,0,-1,-2,-1),scale=3,offset=128))
    return Image.merge("RGB",(x,y,Image.new("L",gray.size,255)))


def prepare(name, source, output, system_assets):
    raw = source.read_bytes()
    json_size = struct.unpack_from("<I", raw, 12)[0]
    model = json.loads(raw[20:20 + json_size])
    source_bin = raw[28 + json_size:]
    data = bytearray()
    views = []
    accessors = []

    def view(blob, properties=None):
        data.extend(bytes(-len(data) % 4))
        views.append(dict(properties or {}, buffer=0, byteOffset=len(data), byteLength=len(blob)))
        data.extend(blob)
        return len(views) - 1

    def read_view(index):
        entry = model["bufferViews"][index]
        start = entry.get("byteOffset", 0)
        return source_bin[start:start + entry["byteLength"]]

    remapped = {}
    copied_views = {}

    def accessor(index):
        if index not in remapped:
            entry = model["accessors"][index].copy()
            old = entry["bufferView"]
            if old not in copied_views:
                copied_views[old] = view(read_view(old), model["bufferViews"][old])
            entry["bufferView"] = copied_views[old]
            remapped[index] = len(accessors)
            accessors.append(entry)
        return remapped[index]

    # The original portable props are separate skinned meshes (phone or briefcase).
    # Empty hands work both at a roadside meeting and behind the wheel.
    kept_meshes = []
    for node in model["nodes"]:
        if "mesh" not in node:
            continue
        mesh = model["meshes"][node["mesh"]]
        if mesh["name"] == "Original held accessory":
            del node["mesh"], node["skin"]
            continue
        node["mesh"] = len(kept_meshes)
        kept_meshes.append(mesh)
        for part in mesh["primitives"]:
            part["indices"] = accessor(part["indices"])
            part["attributes"] = {k: accessor(i) for k, i in part["attributes"].items()}
            if name == "Martin" and mesh["name"] == "afro01":
                # Light the overlapping curls as a single volume. Planar card
                # normals otherwise leave bright rectangular bands in the hair.
                pos = accessors[part["attributes"]["POSITION"]]
                normals = accessors[part["attributes"]["NORMAL"]]
                pview, nview = (views[a["bufferView"]] for a in (pos, normals))
                center = [(lo+hi)*.5 for lo,hi in zip(pos["min"],pos["max"])]
                radius = [(hi-lo)*.5 for lo,hi in zip(pos["min"],pos["max"])]
                center[1] -= .035
                for i in range(pos["count"]):
                    p = struct.unpack_from("<3f", data, pview["byteOffset"]+pos.get("byteOffset",0)+i*pview.get("byteStride",12))
                    v = [(x-c)/(r*r) for x,c,r in zip(p,center,radius)]
                    length = math.sqrt(sum(x*x for x in v))
                    struct.pack_into("<3f",data,nview["byteOffset"]+normals.get("byteOffset",0)+i*nview.get("byteStride",12),
                                     *(x/length for x in v))
            if name == "Niko" and mesh["name"] == "short01":
                # Keep hair at the nape and temples; trim cards that cross the
                # underside of the new cap, where alpha hairs otherwise poke through.
                idx = accessors[part["indices"]]
                pos = accessors[part["attributes"]["POSITION"]]
                base = views[pos["bufferView"]]["byteOffset"] + pos.get("byteOffset", 0)
                ibase = views[idx["bufferView"]]["byteOffset"] + idx.get("byteOffset", 0)
                fmt = {5123:"H",5125:"I"}[idx["componentType"]]
                old = struct.unpack_from("<" + str(idx["count"])+fmt, data, ibase)
                kept = []
                for t in range(0, len(old), 3):
                    tri = old[t:t+3]
                    points = [struct.unpack_from("<3f",data,base+12*i) for i in tri]
                    if all(y <= 1.666 + .019*(z-.043)/.122 for _,y,z in points):
                        kept.extend(tri)
                idx.update(bufferView=view(struct.pack("<"+str(len(kept))+fmt,*kept)),byteOffset=0,
                           count=len(kept),min=[min(kept)],max=[max(kept)])
            if name == "Niko" and mesh["name"] == "base":
                # Sculpt only the jaw and nose within the face. Keep the eyes,
                # lips, neck seam and facial skin weights in their bind positions.
                pos = accessors[part["attributes"]["POSITION"]]
                start = views[pos["bufferView"]]["byteOffset"] + pos.get("byteOffset", 0)
                for i in range(pos["count"]):
                    at = start + 12 * i
                    x, y, z = struct.unpack_from("<3f", data, at)
                    if 1.51 < y < 1.68 and z > .06:
                        jaw = math.exp(-((y-1.554)/.031)**2 - ((abs(x)-.052)/.021)**2 - ((z-.109)/.042)**2)
                        nose = math.exp(-(x/.015)**2 - ((y-1.616)/.022)**2 - ((z-.155)/.025)**2)
                        struct.pack_into("<3f", data, at, x - math.copysign(.004 * jaw, x), y, z + .0035 * nose)
    model["meshes"] = kept_meshes
    for skin in model["skins"]:
        skin["inverseBindMatrices"] = accessor(skin["inverseBindMatrices"])
    model["animations"] = [a for a in model["animations"] if a["name"] in (
        "Idle_Standing", "Walk_Relaxed", "Walk_Brisk", "Jog", "Run", "Sit_Stand")]
    for anim in model["animations"]:
        for sampler in anim["samplers"]:
            for key in ("input", "output"):
                sampler[key] = accessor(sampler[key])

    def image_entry(image, label, alpha=False, normal=False):
        limit = 2048 if alpha or "skin" in label or "diffuse2" in label else 1024
        image.thumbnail((limit, limit), Image.Resampling.LANCZOS)
        dest = BytesIO()
        fmt = "PNG" if alpha or normal else "JPEG"
        image.convert("RGBA" if alpha else "RGB").save(dest, fmt, **({"quality": 94} if fmt == "JPEG" else {}))
        return {"name": label, "bufferView": view(dest.getvalue()), "mimeType": "image/" + fmt.lower()}

    extra_normal = None
    for i, old in enumerate(model["images"]):
        label = old["name"]
        blob = read_view(old["bufferView"])
        if name == "Niko" and "middleage_lightskinned_male" in label:
            blob = system_assets.read("skins/young_caucasian_male/young_lightskinned_male_diffuse.png")
            label = "Niko skin"
        image = Image.open(BytesIO(blob))
        if label.startswith("eyebrow"):
            alpha_channel = image.getchannel("A")
            brow = {"Niko": (51,34,28), "Leyla": (83,55,43), "Martin": (34,23,21)}[name]
            image = ImageOps.colorize(image.convert("L"), brow, (138,109,94))
            image.putalpha(alpha_channel)
        if name != "Martin" and ("lightskinned" in label or label == "Niko skin"):
            extra_normal = skin_detail(image)
        alpha = image.mode in ("RGBA", "LA") and image.getchannel("A").getextrema()[0] < 255
        model["images"][i] = image_entry(image, label, alpha, "normal" in label.lower() or "NRM" in label)

    for mat in model["materials"]:
        if mat["name"].endswith("body.low-poly"):
            mat["pbrMetallicRoughness"]["roughnessFactor"] = .29
        if ".eyebrow" in mat["name"]:
            # Keep fine brow hairs visible after filtering at conversation distance.
            mat["alphaCutoff"] = .16 if name == "Leyla" else .24
        if mat["name"].endswith(".afro01"):
            mat["alphaCutoff"] = .12
            mat["pbrMetallicRoughness"]["roughnessFactor"] = .94
            mat["extensions"]["KHR_materials_specular"]["specularFactor"] = .12
        if mat["name"].endswith("plum satin full-length top"):
            mat["pbrMetallicRoughness"].update(metallicFactor=0, roughnessFactor=.68)
            mat["extensions"]["KHR_materials_sheen"].update(sheenColorFactor=[.22,.16,.2], sheenRoughnessFactor=.76)
        if mat["name"].endswith("body.body") and extra_normal is not None:
            mat["normalTexture"] = {"index":len(model["textures"]), "scale":.32}
            model["textures"].append({"source":len(model["images"])})
            model["images"].append(image_entry(extra_normal, name+" skin detail", normal=True))
    if name == "Niko":
        fabric = Image.open(BytesIO(system_assets.read("clothes/male_casualsuit02/male_casualsuit02_diffuse.png")))
        textile = len(model["textures"])
        model["textures"].append({"source": len(model["images"])})
        model["images"].append(image_entry(club_shirt(fabric), "Club shirt and denim"))
        for mat in model["materials"]:
            if mat["name"].endswith(("original top", "original bottom")):
                pbr = mat["pbrMetallicRoughness"]
                pbr["baseColorTexture"] = {"index": textile}
                pbr["baseColorFactor"] = [1, 1, 1, 1]
        add_knit_cap(model, accessors, view)
    if name == "Leyla":
        fabric = Image.open(BytesIO(system_assets.read("clothes/female_casualsuit01/female_casualsuit01_diffuse.png")))
        denim = ImageOps.colorize(fabric.convert("L"), (13,16,20), (125,132,142))
        trousers = next(m for m in model["materials"] if m["name"].endswith("tailored trousers"))
        trousers["pbrMetallicRoughness"].update(baseColorTexture={"index":len(model["textures"])},baseColorFactor=[1,1,1,1])
        model["textures"].append({"source":len(model["images"])})
        model["images"].append(image_entry(denim,"Washed charcoal denim"))

    # Put a cabin-fitting landmark on the head bone. Keeping the landmark in
    # the mesh rig makes it follow the hair or hat in the sampled seated pose.
    positions = [accessors[p["attributes"]["POSITION"]] for mesh in kept_meshes for p in mesh["primitives"]]
    highest = max(positions, key=lambda a: a["max"][1])
    origin = views[highest["bufferView"]]["byteOffset"] + highest.get("byteOffset", 0)
    stride = views[highest["bufferView"]].get("byteStride", 12)
    top = max((struct.unpack_from("<3f", data, origin + i*stride) for i in range(highest["count"])), key=lambda p: p[1])
    head = next(i for i, node in enumerate(model["nodes"]) if node["name"] == "head")
    skin = model["skins"][0]
    bind = accessors[skin["inverseBindMatrices"]]
    start = views[bind["bufferView"]]["byteOffset"] + bind.get("byteOffset", 0) + 64 * skin["joints"].index(head)
    matrix = struct.unpack_from("<16f", data, start)
    local = [sum(matrix[col*4+row]*v for col,v in enumerate((*top,1))) for row in range(3)]
    model["nodes"][head].setdefault("children", []).append(len(model["nodes"]))
    model["nodes"].append({"name":"CabinCrown", "translation":local})

    model.update(accessors=accessors, bufferViews=views, buffers=[{"byteLength": len(data)}])
    model["scenes"][model.get("scene", 0)]["name"] = name
    write_glb(model, data, output)


def write_glb(model, data, output):
    packed = json.dumps(model, separators=(",", ":"), ensure_ascii=False).encode()
    packed += b" " * (-len(packed) % 4)
    data.extend(bytes(-len(data) % 4))
    temporary = output.with_suffix(".glb.tmp")
    temporary.write_bytes(struct.pack("<4sIII4s", b"glTF", 2, 28+len(packed)+len(data), len(packed), b"JSON") +
                          packed + struct.pack("<I4s", len(data), b"BIN\0") + data)
    temporary.replace(output)


def prepare_mira(leyla, output):
    raw = leyla.read_bytes()
    json_size = struct.unpack_from("<I", raw, 12)[0]
    model = json.loads(raw[20:20 + json_size])
    data = bytearray(raw[28 + json_size:])
    for mesh in model["meshes"]:
        if mesh["name"] not in {"base", "ponytail01"}:
            continue
        for part in mesh["primitives"]:
            accessor = model["accessors"][part["attributes"]["POSITION"]]
            view = model["bufferViews"][accessor["bufferView"]]
            offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
            stride = view.get("byteStride", 12)
            coords = []
            for i in range(accessor["count"]):
                at = offset + i * stride
                x, y, z = struct.unpack_from("<3f", data, at)
                if mesh["name"] == "ponytail01" and z < -.03 and y < 1.52:
                    amount = min(1, (1.52-y)/.20) * min(1, (-.03-z)/.09)
                    y += .18 * amount
                    z += .037 * amount
                elif mesh["name"] == "base" and 1.46 < y < 1.54 and .06 < z < .165:
                    cheek = math.exp(-((y-1.504)/.023)**2 - ((abs(x)-.054)/.023)**2 - ((z-.118)/.031)**2)
                    x += math.copysign(.0055 * cheek, x)
                    y -= .003 * cheek
                struct.pack_into("<3f", data, at, x, y, z)
                coords.append((x, y, z))
            accessor["min"] = list(map(min, zip(*coords)))
            accessor["max"] = list(map(max, zip(*coords)))

    for mat in model["materials"]:
        name = mat["name"]
        pbr = mat.setdefault("pbrMetallicRoughness", {})
        if name.endswith("full-length top"):
            mat["name"] = "Mira | petrol courier jacket"
            pbr.update(baseColorFactor=[.12,.40,.34,1], roughnessFactor=.68)
        elif name.endswith("tailored trousers"):
            mat["name"] = "Mira | warm grey denim"
            pbr.update(baseColorFactor=[.82,.71,.62,1], roughnessFactor=.83)
        elif name.endswith("ponytail01"):
            mat["name"] = "Mira | short auburn ponytail"
            pbr["baseColorFactor"] = [.50,.29,.19,1]
    model["scenes"][model.get("scene", 0)]["name"] = "Mira"
    write_glb(model, data, output)


def add_knit_cap(model, accessors, view):
    # Ring profile includes a turned-up cuff and a slightly dropped back.
    # The ribbed crown is skinned to the original head joint, including in the car.
    profile = [(0, .962), (.002, .991), (.006, 1.0), (.030, 1.015), (.034, 1.0),
               (.036, .975), (.038, .984), (.065, .965), (.087, .85),
               (.104, .66), (.115, .42), (.122, .18), (.124, .005)]
    sides = 192
    pos, norm, indices = [], [], []
    for j, (height, radius) in enumerate(profile):
        for i in range(sides):
            angle = 2 * math.pi * i / sides
            s, c = math.sin(angle), math.cos(angle)
            rib = 1 + .009 * math.cos(48*angle)
            pos.append((.092*s*radius*rib, 1.662 + .019*c*(1-height/.124) + height,
                        .043 + .122*c*radius*rib - .009*(height/.124)**2))
            if j < len(profile)-1:
                a = j*sides+i
                b = j*sides+(i+1)%sides
                indices.extend((a,b,a+sides,b,b+sides,a+sides))
    def diff(a,b): return tuple(x-y for x,y in zip(a,b))
    for j in range(len(profile)):
        for i in range(sides):
            dx=diff(pos[j*sides+(i+1)%sides],pos[j*sides+(i-1)%sides])
            dy=diff(pos[min(j+1,len(profile)-1)*sides+i],pos[max(0,j-1)*sides+i])
            v=(dx[1]*dy[2]-dx[2]*dy[1],dx[2]*dy[0]-dx[0]*dy[2],dx[0]*dy[1]-dx[1]*dy[0])
            norm.append(tuple(x/math.sqrt(sum(a*a for a in v)) for x in v))
    def attr(rows, fmt, component, kind, bounds=False):
        entry={"bufferView":view(b"".join(struct.pack("<"+fmt,*v) for v in rows)), "componentType":component,
               "type":kind,"count":len(rows)}
        if bounds:
            entry.update(min=list(map(min,zip(*rows))),max=list(map(max,zip(*rows))))
        accessors.append(entry)
        return len(accessors)-1
    nodes = model["nodes"]
    head = model["skins"][0]["joints"].index(next(i for i,n in enumerate(nodes) if n["name"]=="head"))
    primitive={"attributes":{"POSITION":attr(pos,"3f",5126,"VEC3",True),"NORMAL":attr(norm,"3f",5126,"VEC3"),
                             "JOINTS_0":attr([(head,0,0,0)]*len(pos),"4B",5121,"VEC4"),
                             "WEIGHTS_0":attr([(1,0,0,0)]*len(pos),"4f",5126,"VEC4")},
               "indices":attr([(i,) for i in indices],"H",5123,"SCALAR"),"material":len(model["materials"])}
    model["materials"].append({"name":"Niko | graphite rib knit","pbrMetallicRoughness":{
        "baseColorFactor":[.033,.048,.049,1],"metallicFactor":0,"roughnessFactor":.96}})
    parent=next(n for n in nodes if any(nodes[c].get("mesh")==0 for c in n.get("children",[])))
    parent["children"].append(len(nodes))
    nodes.append({"name":"Nikos Strickmuetze","mesh":len(model["meshes"]),"skin":0})
    model["meshes"].append({"name":"Nikos Strickmuetze","primitives":[primitive]})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("maya", "jordan", "system_zip"):
        parser.add_argument(key, type=Path, nargs="?")
    parser.add_argument("--mira-from-prepared", action="store_true", help="Nur Mira aus dem vorbereiteten und lizenzierten GlTF erzeugen.")
    args = parser.parse_args()
    resources = Path(__file__).resolve().parents[1] / "Assets/Resources"
    dest = resources / "StoryCharacters"
    dest.mkdir(exist_ok=True)
    if not args.mira_from_prepared:
        if not all((args.maya, args.jordan, args.system_zip)):
            parser.error("maya, jordan und system_zip sind für die Originalimporte erforderlich")
        with zipfile.ZipFile(args.system_zip) as pack:
            for name, source in (("Niko", resources/"GarageCharacter/sam-locomotion.glb"), ("Leyla", args.maya), ("Martin", args.jordan)):
                prepare(name, source, dest/(name+".glb"), pack)
    prepare_mira(dest/"Leyla.glb", dest/"Mira.glb")
