"""Kontaktbogen aus Trailer-Vorschaubildern.
python kontakt.py <aus.jpg> <take-ordner>...   (je Take bis zu 4 gleichmaessig verteilte Bilder in einer Zeile, Name links oben)"""
import sys, pathlib
from PIL import Image, ImageDraw, ImageFont

out, dirs = sys.argv[1], [pathlib.Path(d) for d in sys.argv[2:]]
W, H, N = 480, 270, 4
sheet = Image.new("RGB", (W * N, H * len(dirs)), (20, 20, 20))
draw = ImageDraw.Draw(sheet)
font = ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf", 22)
for row, d in enumerate(dirs):
    frames = sorted(d.glob("f*.jpg"))
    picks = [frames[round(i * (len(frames) - 1) / max(1, N - 1))] for i in range(N)] if frames else []
    for col, f in enumerate(picks):
        sheet.paste(Image.open(f).convert("RGB").resize((W, H)), (col * W, row * H))
    draw.text((8, row * H + 6), d.name + ("" if frames else "  (keine Bilder)"), fill=(255, 230, 0), font=font, stroke_width=2, stroke_fill=(0, 0, 0))
sheet.save(out, quality=88)
print(out)
