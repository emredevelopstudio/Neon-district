"""Grafik 2026-12-03: before/after sheet. usage: vergleich.py <before dir> <after dir> <out.png> <set> <views comma> [width]
Rows = views, left = before, right = after (same file name <view>-<set>.png in both dirs)."""
import sys
from PIL import Image, ImageDraw
a, b, out, s, views = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5].split(',')
w = int(sys.argv[6]) if len(sys.argv) > 6 else 640
h = w * 9 // 16
sheet = Image.new('RGB', (w * 2 + 4, h * len(views)), 'black')
d = ImageDraw.Draw(sheet)
for r, v in enumerate(views):
    for c, (folder, tag) in enumerate(((a, 'vorher'), (b, 'nachher'))):
        try:
            im = Image.open(f'{folder}/{v}-{s}.png').convert('RGB').resize((w, h), Image.LANCZOS)
            sheet.paste(im, (c * (w + 4), r * h))
        except FileNotFoundError:
            pass
        d.text((c * (w + 4) + 6, r * h + 4), f'{v} {s} {tag}', fill=(255, 255, 0))
sheet.save(out)
