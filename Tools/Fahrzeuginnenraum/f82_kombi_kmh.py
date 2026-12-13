"""f82_kombi_kmh.py - BMW M4 F82: km/h speedometer + deg C oil temperature in the model's dial atlas.
Template: vorlagen/f82-zifferblaetter-dialslab-kmh.webp (real EU dials 0-330 km/h, 70-120-170 deg C; QUELLEN.txt).
The template is a slightly tilted product picture, so it is not pasted whole:
- numerals, "km/h" and "deg C" are cut from the template (the real lettering),
- scale arc, end ticks and tick shapes stay the model's own (vorlagen/f82-panel-original.png, image "panel" of
  f82_lod0.glb; same cluster housing for US and EU), re-divided like the template: tick every 10, number every 30.
Tachometer, fuel gauge and warning symbols are untouched. Output: bildschirme/bmw_m4_f82-kombi-kmh.png."""
import math, os
from PIL import Image, ImageDraw, ImageChops
T = os.path.dirname(os.path.abspath(__file__))
src = Image.open(T + '/vorlagen/f82-zifferblaetter-dialslab-kmh.webp').convert('L')
orig = Image.open(T + '/vorlagen/f82-panel-original.png').convert('RGBA')
A = orig.split()[0]                      # the atlas is grey 44 (face) .. 255 (lettering) in all four channels
CX, CY, R, HALF = 704.3, 311.4, 277.5, 120.0   # speedometer arc in the atlas; scale runs -120..+120 deg from the top


def ink(box, pad=0):
    """Lettering inside a template box as (L mask, cropped to its ink)."""
    c = src.crop((box[0] - pad, box[1] - pad, box[2] + pad, box[3] + pad)).point(lambda v: 0 if v < 150 else min(255, int((v - 150) * 255 / 70)))
    return c.crop(c.point(lambda v: 255 if v > 90 else 0).getbbox())


def polar_mask(r0, r1, a0, a1):
    m = Image.new('L', A.size, 0); p = m.load()
    for y in range(int(CY - r1) - 2, int(CY + r1) + 3):
        for x in range(int(CX - r1) - 2, int(CX + r1) + 3):
            if not (0 <= x < A.width and 0 <= y < A.height): continue
            dx, dy = x - CX, y - CY; r = math.hypot(dx, dy)
            if r0 <= r <= r1 and a0 <= math.degrees(math.atan2(dx, -dy)) <= a1: p[x, y] = 255
    return m


def turned(layer, deg):                  # clockwise about the dial centre
    return layer.rotate(-deg, resample=Image.BICUBIC, center=(CX, CY))


zero = Image.new('L', A.size, 0)
step = 2 * HALF / 20                     # mph dial: 21 ticks, every second one long
major = turned(Image.composite(A, zero, polar_mask(R - 34, R - 3.5, -HALF + 10 * step - 3, -HALF + 10 * step + 3)), 0)       # tick at 100 mph = top
minor = turned(Image.composite(A, zero, polar_mask(R - 34, R - 3.5, -HALF + 9 * step - 3, -HALF + 9 * step + 3)), step)       # tick at 90 mph -> top
major = major.point(lambda v: max(0, v - 44) * 255 // 211); minor = minor.point(lambda v: max(0, v - 44) * 255 // 211)

L = A.copy(); d = ImageDraw.Draw(L)
# clear numbers, "mph" and the inner ticks; keep the arc line and both end ticks
L.paste(44, mask=polar_mask(0, R - 34, -180, 180))
L.paste(44, mask=polar_mask(R - 34, R - 3.5, -HALF + 4, HALF - 4))
layer = Image.new('L', A.size, 0)
for v in range(10, 330, 10):
    layer = ImageChops.lighter(layer, turned(major if v % 30 == 0 else minor, -HALF + 2 * HALF * v / 330))

# numerals from the template (boxes in template pixels), set like the model's: a fixed gap inside the ticks
NUM = {0: (366, 663, 397, 697), 30: (348, 603, 392, 637), 60: (348, 545, 392, 579), 90: (373, 484, 414, 518), 120: (410, 437, 472, 473),
       150: (472, 415, 534, 447), 180: (545, 415, 607, 447), 210: (603, 446, 665, 481), 240: (645, 490, 707, 525),
       270: (663, 544, 725, 579), 300: (661, 601, 723, 636), 330: (645, 655, 707, 690)}
K = 1.30                                 # template -> atlas (numeral height like the model's own numbers)
for v, box in NUM.items():
    g = ink(box); g = g.resize((round(g.width * K), round(g.height * K)), Image.LANCZOS)
    a = math.radians(-HALF + 2 * HALF * v / 330)
    half = abs(math.sin(a)) * g.width / 2 + abs(math.cos(a)) * g.height / 2
    r = R - 34 - 13 - half
    layer.paste(255, (round(CX + r * math.sin(a) - g.width / 2), round(CY - r * math.cos(a) - g.height / 2)), g)
g = ink((508, 500, 564, 524)); g = g.resize((round(g.width * K), round(g.height * K)), Image.LANCZOS)
layer.paste(255, (round(CX - g.width / 2), round(222 - g.height / 2)), g)       # "km/h" where "mph" stood

# oil temperature: only the lettering changes (70 - 120 - 170, deg C); arc, ticks and symbol stay
TEMP = [((52, 143, 106, 174), (1380, 650, 1408, 672)), ((108, 95, 166, 126), (1422, 611, 1460, 634)),
        ((116, 145, 152, 174), (1425, 648, 1447, 668)), ((168, 143, 228, 174), (1464, 650, 1497, 672))]
for dst, sb in TEMP:
    old = A.crop(dst).point(lambda v: 255 if v > 150 else 0).getbbox()
    g = ink(sb); k = (old[3] - old[1]) / g.height
    if sb[0] == 1425: k = 21 / g.height                     # unit sign
    k *= .92
    g = g.resize((max(1, round(g.width * k)), max(1, round(g.height * k))), Image.LANCZOS)
    d.rectangle(dst, fill=44)
    layer.paste(255, (round((dst[0] + dst[2]) / 2 - g.width / 2), round((dst[1] + dst[3]) / 2 - g.height / 2)), g)

L = ImageChops.lighter(L, layer.point(lambda m: 44 + 211 * m // 255))
out = Image.merge('RGBA', (L, L, L, L))
# everything outside the two reworked dials is the original, bit for bit
keep = Image.new('L', A.size, 255); k = ImageDraw.Draw(keep); k.rectangle((410, 20, 1010, 480), fill=0); k.rectangle((40, 80, 240, 180), fill=0)
out = Image.composite(orig, out, keep)
os.makedirs(T + '/bildschirme', exist_ok=True)
out.save(T + '/bildschirme/bmw_m4_f82-kombi-kmh.png')
Image.merge('RGB', (L, L, L)).save(T + '/vorlagen/f82-kombi-kmh-vorschau.png')
print('ok')
