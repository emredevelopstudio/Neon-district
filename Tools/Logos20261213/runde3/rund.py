import sys
from pathlib import Path
from PIL import Image, ImageDraw
folder = Path(sys.argv[1]); car = sys.argv[2]; out = sys.argv[3]
shots = sys.argv[4].split(',') if len(sys.argv) > 4 else ["rad-vl","rad-hl","rad-vr","reifen","bremse","lenkrad","cockpit","sitze","seite","vorne-nah","hinten-nah","haube","heck-oben"]
w = int(sys.argv[5]) if len(sys.argv) > 5 else 640; cols = 3
tiles = []
for s in shots:
    f = list(folder.glob(f"*-{car}-{s}.png"))
    if not f: continue
    im = Image.open(f[0]).convert("RGB")
    im = im.crop((240, 0, 1680, 1080)) if s not in ("seite","cockpit","sitze") else im
    im = im.resize((w, round(im.height*w/im.width)), Image.LANCZOS)
    d = ImageDraw.Draw(im); d.rectangle((0,0,150,20), fill=(0,0,0)); d.text((5,4), s, fill=(255,230,0))
    tiles.append(im)
h = max(t.height for t in tiles); rows = (len(tiles)+cols-1)//cols
sheet = Image.new("RGB", (cols*w, rows*h), (20,20,20))
for i,t in enumerate(tiles): sheet.paste(t, ((i%cols)*w, (i//cols)*h))
sheet.save(out, quality=85); print(out, len(tiles))
