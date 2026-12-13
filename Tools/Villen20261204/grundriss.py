"""Draw a floor plan from a <Villa>-inventur.tsv of VillaEinrichtungProbe (villa-local metres).
python grundriss.py <inventur.tsv> <floorY> <out.png> [xmin xmax zmin zmax] [--labels]
Colliders: grey outline, renderers between floor and floor+2.6 m: coloured footprint with name."""
import csv, sys, hashlib
from PIL import Image, ImageDraw, ImageFont

tsv, floor, out = sys.argv[1], float(sys.argv[2]), sys.argv[3]
box = [float(v) for v in sys.argv[4:8]] if len(sys.argv) >= 8 else None
rows = list(csv.DictReader(open(tsv, encoding="utf-8"), delimiter="\t"))
for r in rows:
    for k in ("minx", "miny", "minz", "maxx", "maxy", "maxz"):
        r[k] = float(r[k])
if box is None:
    xs = [r[k] for r in rows if r["kind"] == "C" for k in ("minx", "maxx")]
    zs = [r[k] for r in rows if r["kind"] == "C" for k in ("minz", "maxz")]
    box = [min(xs), max(xs), min(zs), max(zs)]
x0, x1, z0, z1 = box
S = 40  # px per metre
W, H = int((x1 - x0) * S) + 80, int((z1 - z0) * S) + 80
im = Image.new("RGB", (W, H), (250, 250, 248))
d = ImageDraw.Draw(im)
def P(x, z): return (40 + (x - x0) * S, H - 40 - (z - z0) * S)
font = ImageFont.load_default()
for gx in range(int(x0), int(x1) + 1):
    d.line([P(gx, z0), P(gx, z1)], fill=(225, 225, 225) if gx % 5 else (180, 180, 200))
    if gx % 2 == 0: d.text((P(gx, z0)[0] + 2, H - 30), str(gx), fill=(90, 90, 90), font=font)
for gz in range(int(z0), int(z1) + 1):
    d.line([P(x0, gz), P(x1, gz)], fill=(225, 225, 225) if gz % 5 else (180, 180, 200))
    if gz % 2 == 0: d.text((4, P(x0, gz)[1] - 6), str(gz), fill=(90, 90, 90), font=font)
def colour(name):
    h = hashlib.md5(name.encode()).digest()
    return (60 + h[0] % 150, 60 + h[1] % 150, 60 + h[2] % 150)
labels = []
for r in rows:
    if r["active"] != "1": continue
    if r["maxy"] < floor - .15 or r["miny"] > floor + 2.6: continue
    a, b = P(r["minx"], r["maxz"]), P(r["maxx"], r["minz"])
    if r["kind"] == "C":
        d.rectangle([a, b], outline=(40, 40, 40), width=2)
    elif r["kind"] == "R":
        area = (r["maxx"] - r["minx"]) * (r["maxz"] - r["minz"])
        if area > 40: continue  # floors and ceilings
        name = r["path"].split("/")[-1]
        group = r["path"].split("/")[1] if "/" in r["path"] else ""
        c = colour(group + "/" + name.split(" ")[0])
        d.rectangle([a, b], outline=c, width=1)
        if area > .12 and "--labels" in sys.argv:
            labels.append((a, name[:28], c))
    elif r["kind"] == "L":
        p = P(r["minx"], r["minz"]); d.ellipse([p[0] - 4, p[1] - 4, p[0] + 4, p[1] + 4], fill=(255, 190, 0))
seen = set()
for a, name, c in labels:
    key = (int(a[0] / 30), int(a[1] / 12), name)
    if key in seen: continue
    seen.add(key)
    d.text((a[0] + 2, a[1] + 2), name, fill=c, font=font)
im.save(out)
print(out, W, H)
