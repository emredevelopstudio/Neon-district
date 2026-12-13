"""BMW M5 F90: Klimaanzeige der Spender-Kabine von Fahrenheit auf Celsius (68 F -> 20.0 C, 72 F -> 22.0 C).
Aufruf: python m5_klima_celsius.py <Originaltextur 1024x256> <ziel.png>
Die Originaltextur ist Bild 55 (JPEG) in Assets/Resources/GarageVehicles/bmw_m5_f90.glb."""
import sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter
src = Image.open(sys.argv[1]).convert('RGB'); S = 8
assert src.size == (1024, 256)
FD = 'C:/Windows/Fonts/'


def schrift(px, name='SemiBold SemiCondensed'):
    f = ImageFont.truetype(FD + 'bahnschrift.ttf', px)
    f.set_variation_by_name(name)
    return f


def feld(box, x, y, text, links_, rechts_):
    """box: Flaeche der alten Schrift, wird zeilenweise mit dem Anzeigegrund gefuellt; Text mit Farbverlauf."""
    x0, y0, x1, y1 = box; p = src.load()
    for yy in range(y0, y1):
        a, b = p[x0 - 1, yy], p[x1, yy]
        for xx in range(x0, x1):
            t = (xx - x0 + 1) / (x1 - x0 + 1); p[xx, yy] = tuple(round(a[i] * (1 - t) + b[i] * t) for i in range(3))
    bx, by, bw, bh = x - 4, y - 30, 110, 40
    m = Image.new('L', (bw * S, bh * S), 0); d = ImageDraw.Draw(m)
    base = (y - by) * S; cx = (x - bx) * S
    gross, klein = schrift(31 * S), schrift(23 * S)
    d.text((cx, base), text, font=gross, fill=255, anchor='ls'); cx += d.textlength(text, font=gross) + 1.2 * S
    d.ellipse([cx + .4 * S, base - 20.6 * S, cx + 6 * S, base - 15 * S], outline=255, width=round(1.7 * S)); cx += 7.2 * S
    d.text((cx, base), 'C', font=klein, fill=255, anchor='ls')
    m = m.resize((bw, bh), Image.LANCZOS).filter(ImageFilter.GaussianBlur(.35))
    g = Image.new('RGB', (bw, bh)); q = g.load()
    for yy in range(bh):
        for xx in range(bw):                                  # Verlauf schraeg: links unten -> rechts oben wie im Original
            t = min(1, max(0, .75 * (xx - 4) / 84 + .25 * (bh - 10 - yy) / 21))
            q[xx, yy] = tuple(round(links_[i] * (1 - t) + rechts_[i] * t) for i in range(3))
    src.paste(g, (bx, by), m)


feld((303, 150, 376, 184), 301, 177, '20.0', (250, 252, 255), (226, 232, 240))
feld((630, 150, 712, 184), 628, 177, '22.0', (248, 168, 200), (176, 112, 246))
src.save(sys.argv[2])
