"""Vergleichsblatt der E92-Rueckleuchten: eine Zeile pro Variante, Spalten Tag aus / Tag an / Nacht an.
py -3.12 vergleich.py <Fotoordner> <Ausgabe.jpg> [basis] [variante ...]
"basis" = die Grundfotos (tag-1-licht-aus-nah usw.), sonst v-<name>-...-nah.png."""
import sys
from pathlib import Path
from PIL import Image

d = Path(sys.argv[1]); out_path = Path(sys.argv[2]); names = sys.argv[3:]
box = (420, 380, 1460, 800)
rows = []
for n in names:
    if n == "basis":
        files = ["tag-1-licht-aus-nah", "tag-2-ruecklicht-nah", "nacht-2-ruecklicht-nah"]
    else:
        files = [f"v-{n}-tag-aus-nah", f"v-{n}-tag-an-nah", f"v-{n}-nacht-an-nah"]
    rows.append([Image.open(d / (f + ".png")).crop(box) for f in files])
w, h = rows[0][0].size
sheet = Image.new("RGB", (w * 3, h * len(rows)))
for r, ims in enumerate(rows):
    for c, im in enumerate(ims):
        sheet.paste(im, (c * w, r * h))
sheet = sheet.resize((sheet.width * 2 // 3, sheet.height * 2 // 3))
sheet.save(out_path, quality=88)
print(out_path, sheet.size)
