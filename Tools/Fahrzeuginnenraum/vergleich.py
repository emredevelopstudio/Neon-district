"""vergleich.py <vorher> <nachher> <out.jpg> shot... - Vorher (oben) / Nachher (unten) nebeneinander"""
import sys, pathlib
from PIL import Image, ImageDraw
a, b, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]), sys.argv[3]; shots = sys.argv[4:]
W, H = 960, 540; sheet = Image.new('RGB', (W * len(shots), H * 2))
for k, s in enumerate(shots):
    for row, d in enumerate((a, b)):
        p = d / (s + '.png')
        if p.exists(): sheet.paste(Image.open(p).convert('RGB').resize((W, H), Image.LANCZOS), (k * W, row * H))
        ImageDraw.Draw(sheet).text((k * W + 8, row * H + 6), ('vorher ' if row == 0 else 'nachher ') + s, fill=(255, 255, 0))
sheet.save(out, quality=88)
