"""glb_tex.py <glb> <outdir> [material-regex]: lists materials with their textures; saves the images of matching materials."""
import json, struct, sys, re, os
glb, out = sys.argv[1], sys.argv[2]; pat = re.compile(sys.argv[3] if len(sys.argv) > 3 else ".", re.I)
d = open(glb, "rb").read(); jl = struct.unpack_from("<I", d, 12)[0]; j = json.loads(d[20:20+jl]); binoff = 20 + jl + 8
os.makedirs(out, exist_ok=True)
imgs = j.get("images", []); texs = j.get("textures", [])
def img_of(ti):
    if ti is None: return None
    return texs[ti].get("source")
saved = set()
for mi, m in enumerate(j.get("materials", [])):
    name = m.get("name", f"mat{mi}")
    slots = {}
    pbr = m.get("pbrMetallicRoughness", {})
    for k, v in (("base", pbr.get("baseColorTexture")), ("mr", pbr.get("metallicRoughnessTexture")), ("normal", m.get("normalTexture")), ("occ", m.get("occlusionTexture")), ("emis", m.get("emissiveTexture"))):
        if v: slots[k] = img_of(v["index"])
    line = f"{mi:3d} {name!r} " + " ".join(f"{k}=image_{v}({imgs[v].get('name','')})" for k, v in slots.items())
    print(line)
    if pat.search(name):
        for k, v in slots.items():
            if v in saved: continue
            saved.add(v); im = imgs[v]; bv = j["bufferViews"][im["bufferView"]]
            o = binoff + bv.get("byteOffset", 0); data = d[o:o+bv["byteLength"]]
            ext = ".png" if im.get("mimeType") == "image/png" else ".jpg"
            open(os.path.join(out, f"image_{v}_{k}{ext}"), "wb").write(data)
