"""Grafik 2026-12-03: contact sheet. usage: raster.py <dir> <out.png> <sets comma> <views comma> [width]"""
import sys
from PIL import Image, ImageDraw
d, out, sets, views = sys.argv[1], sys.argv[2], sys.argv[3].split(','), sys.argv[4].split(',')
w = int(sys.argv[5]) if len(sys.argv) > 5 else 480
h = w * 9 // 16
sheet = Image.new('RGB', (w * len(sets), h * len(views)), 'black')
draw = ImageDraw.Draw(sheet)
for r, v in enumerate(views):
    for c, s in enumerate(sets):
        try:
            im = Image.open(f'{d}/{v}-{s}.png').convert('RGB').resize((w, h), Image.LANCZOS)
            sheet.paste(im, (c * w, r * h))
        except FileNotFoundError:
            pass
        draw.text((c * w + 6, r * h + 4), f'{v} {s}', fill=(255, 255, 0))
sheet.save(out)
