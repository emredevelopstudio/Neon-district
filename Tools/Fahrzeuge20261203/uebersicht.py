"""Uebersichtsblatt aus Probe-Fotos.
py -3.12 uebersicht.py <ordner> <out.jpg> <muster> [<spalten> [<x0,y0,x1,y1>] [<breite>]]
Muster z.B. "*-hinten.png"; jedes Bild wird zugeschnitten, verkleinert und mit dem Dateinamen beschriftet."""
import sys
from pathlib import Path
from PIL import Image, ImageDraw

folder, out, pattern = Path(sys.argv[1]), sys.argv[2], sys.argv[3]
cols = int(sys.argv[4]) if len(sys.argv) > 4 else 4
box = tuple(int(v) for v in sys.argv[5].split(",")) if len(sys.argv) > 5 else (480, 230, 1440, 950)
width = int(sys.argv[6]) if len(sys.argv) > 6 else 480
files = sorted(folder.glob(pattern))
if not files:
    sys.exit("keine Bilder: " + pattern)
tiles = []
for f in files:
    im = Image.open(f).convert("RGB").crop(box)
    im = im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
    ImageDraw.Draw(im).text((6, 4), f.stem, fill=(255, 255, 0))
    tiles.append(im)
th = tiles[0].height
rows = (len(tiles) + cols - 1) // cols
sheet = Image.new("RGB", (cols * width, rows * th), (20, 20, 20))
for i, t in enumerate(tiles):
    sheet.paste(t, ((i % cols) * width, (i // cols) * th))
sheet.save(out, quality=88)
print(out, len(tiles), "Bilder")
