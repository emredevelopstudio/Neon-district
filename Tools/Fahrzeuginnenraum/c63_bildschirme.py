"""c63_bildschirme.py <ordner> - Bildschirmbilder fuer den C63-Spenderinnenraum (eigene Motive, keine Logos):
c63_coupe-kombi.png   Kombiinstrument (2,5:1): Tacho 0-320 km/h links, Drehzahl 0-8 x1000 rechts, Mitte frei fuer
                      die Ziffernanzeige (Hintergrund dort einfarbig KOMBI_BG)
c63_coupe-ziffern.png Ziffernstreifen 0-9 auf KOMBI_BG (fuer drei Ziffernflaechen)
c63_coupe-mitte.png   Mittelbildschirm (1,72:1): Navigation mit Karte
Die Skalengeometrie (Mitten, Radius, Winkel) muss zu NeonCabinC63 passen: Mitten u=.2/.8, v=.5, Radius .42 der Hoehe,
Winkel 0 = -135 Grad, Endwert = +135 Grad (von 12 Uhr im Uhrzeigersinn)."""
import sys, math, os, random
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out = sys.argv[1]; os.makedirs(out, exist_ok=True)
F = 'C:/Windows/Fonts/'
def font(n, s): return ImageFont.truetype(F + n, s)
S = 2
KOMBI_BG = (10, 12, 16)

# ---------------- Kombi ----------------
W, H = 1250, 500
img = Image.new('RGB', (W * S, H * S), KOMBI_BG); d = ImageDraw.Draw(img)
# leichter Verlauf zum Rand
for r in range(0, 900, 6):
    pass
def dial(cx, cy, R, maxv, step, major, label, red_from=None, scale_txt=None):
    cx, cy, R = cx * S, cy * S, R * S
    # Grundring
    for k in range(40):
        a = k / 40
    d.ellipse([cx - R * 1.06, cy - R * 1.06, cx + R * 1.06, cy + R * 1.06], outline=(40, 44, 52), width=3 * S)
    d.ellipse([cx - R * .98, cy - R * .98, cx + R * .98, cy + R * .98], fill=(14, 16, 21))
    def ang(v): return math.radians(-135 + 270 * v / maxv)   # von 12 Uhr im Uhrzeigersinn
    def pt(v, rr): a = ang(v); return (cx + math.sin(a) * rr, cy - math.cos(a) * rr)
    if red_from is not None:
        a0, a1 = -135 + 270 * red_from / maxv, 135
        d.arc([cx - R * .96, cy - R * .96, cx + R * .96, cy + R * .96], a0 - 90, a1 - 90, fill=(210, 30, 40), width=int(R * .07))
    v = 0
    while v <= maxv + 1e-6:
        big = abs(v / major - round(v / major)) < 1e-6
        d.line([pt(v, R * (.80 if big else .88)), pt(v, R * .95)], fill=(235, 238, 242) if big else (150, 156, 166), width=(5 if big else 3) * S)
        if big:
            t = str(int(round(v if scale_txt is None else v / scale_txt)))
            f = font('seguisb.ttf', int(R * .15 / S) * S)
            x, y = pt(v, R * .64); tw = d.textlength(t, font=f)
            d.text((x - tw / 2, y - R * .09), t, font=f, fill=(235, 238, 242))
        v += step
    f = font('segoeui.ttf', int(R * .09 / S) * S); tw = d.textlength(label, font=f)
    d.text((cx - tw / 2, cy + R * .42), label, font=f, fill=(150, 156, 166))
    # Nabe
    d.ellipse([cx - R * .07, cy - R * .07, cx + R * .07, cy + R * .07], fill=(30, 33, 40), outline=(90, 94, 104), width=2 * S)
R = .42 * H
dial(.2 * W, .5 * H, R, 320, 10, 40, 'km/h')
dial(.8 * W, .5 * H, R, 8, .25, 1, '1/min x1000', red_from=7.0)
# Mitte: Rahmenlinien und Infozeilen (Ziffernbereich bleibt einfarbig)
cx = W * S / 2
d.line([(cx - 150 * S, 70 * S), (cx + 150 * S, 70 * S)], fill=(40, 44, 52), width=2 * S)
d.line([(cx - 150 * S, 430 * S), (cx + 150 * S, 430 * S)], fill=(40, 44, 52), width=2 * S)
f = font('seguisb.ttf', 26 * S)
for txt, y, col in (('SPORT+', 26, (210, 30, 40)), ('km/h', 318, (150, 156, 166))):
    tw = d.textlength(txt, font=f); d.text((cx - tw / 2, y * S), txt, font=f, fill=col)
f2 = font('segoeui.ttf', 22 * S)
for txt, y in (('21:47   |   14 \u00b0C', 444),):
    tw = d.textlength(txt, font=f2); d.text((cx - tw / 2, y * S), txt, font=f2, fill=(180, 186, 196))
img.resize((W, H), Image.LANCZOS).save(os.path.join(out, 'c63_coupe-kombi.png'))

# ---------------- Ziffern ----------------
DW, DH = 96, 150
z = Image.new('RGB', (DW * 10 * S, DH * S), KOMBI_BG); dz = ImageDraw.Draw(z)
f = font('segoeuisl.ttf' if os.path.exists(F + 'segoeuisl.ttf') else 'segoeui.ttf', 150 * S)
for i in range(10):
    t = str(i); tw = dz.textlength(t, font=f); bb = dz.textbbox((0, 0), t, font=f)
    dz.text((i * DW * S + (DW * S - tw) / 2, (DH * S - (bb[3] - bb[1])) / 2 - bb[1]), t, font=f, fill=(240, 244, 250))
z.resize((DW * 10, DH), Image.LANCZOS).save(os.path.join(out, 'c63_coupe-ziffern.png'))

# ---------------- Mittelbildschirm ----------------
W, H = 1280, 744
m = Image.new('RGB', (W * S, H * S), (8, 10, 14)); dm = ImageDraw.Draw(m)
mp = Image.new('RGB', (W * S, (H - 70) * S), (24, 30, 38)); mm = ImageDraw.Draw(mp)
rnd = random.Random(11); mw, mh = mp.size
for _ in range(60):
    x, y = rnd.randrange(mw), rnd.randrange(mh)
    mm.rectangle([x, y, x + rnd.randrange(40, 160) * S, y + rnd.randrange(30, 110) * S], fill=(32, 38, 47))
mm.polygon([(0, mh * .8), (mw * .35, mh * .72), (mw * .6, mh), (0, mh)], fill=(18, 36, 60))
for gx in range(-2, 16):
    x = gx * 96 * S + 20 * S; mm.line([(x, 0), (x + 50 * S, mh)], fill=(58, 66, 78), width=5 * S)
for gy in range(-1, 9):
    y = gy * 90 * S; mm.line([(0, y), (mw, y - 40 * S)], fill=(58, 66, 78), width=5 * S)
mm.line([(0, mh * .3), (mw * .45, mh * .22), (mw, mh * .36)], fill=(170, 140, 80), width=12 * S)
route = [(mw * .5, mh * 1.0), (mw * .5, mh * .7), (mw * .42, mh * .5), (mw * .5, mh * .3), (mw * .66, mh * .2), (mw * .86, mh * .16)]
mm.line(route, fill=(10, 50, 90), width=24 * S, joint='curve'); mm.line(route, fill=(40, 150, 240), width=14 * S, joint='curve')
ex, ey = route[-1]; mm.ellipse([ex - 16 * S, ey - 16 * S, ex + 16 * S, ey + 16 * S], fill=(230, 60, 50), outline=(255, 255, 255), width=3 * S)
px, py = mw * .5, mh * .82
mm.polygon([(px, py - 32 * S), (px + 22 * S, py + 24 * S), (px, py + 11 * S), (px - 22 * S, py + 24 * S)], fill=(255, 255, 255))
m.paste(mp, (0, 70 * S))
# Kopfzeile
dm.rectangle([0, 0, W * S, 70 * S], fill=(12, 15, 20)); dm.line([(0, 70 * S), (W * S, 70 * S)], fill=(50, 60, 75), width=2 * S)
f = font('seguisb.ttf', 30 * S); dm.text((28 * S, 16 * S), 'Navigation', font=f, fill=(232, 236, 242))
f2 = font('segoeui.ttf', 26 * S)
for t, x in (('Radio', 330), ('Media', 470), ('Telefon', 610)): dm.text((x * S, 19 * S), t, font=f2, fill=(140, 150, 165))
dm.text(((W - 120) * S, 16 * S), '21:47', font=f, fill=(232, 236, 242))
# Zielkarte links oben, Abbiegehinweis rechts unten
dm.rounded_rectangle([24 * S, 96 * S, 470 * S, 214 * S], radius=10 * S, fill=(14, 18, 25), outline=(50, 60, 75), width=2 * S)
dm.text((44 * S, 106 * S), 'Neon Ring', font=f, fill=(232, 236, 242))
dm.text((44 * S, 154 * S), '12,4 km  \u00b7  Ankunft 21:58', font=f2, fill=(140, 160, 185))
dm.rounded_rectangle([(W - 250) * S, (H - 130) * S, (W - 24) * S, (H - 24) * S], radius=10 * S, fill=(14, 18, 25), outline=(50, 60, 75), width=2 * S)
ax, ay = (W - 205) * S, (H - 55) * S
dm.line([(ax, ay + 12 * S), (ax, ay - 30 * S), (ax + 34 * S, ay - 30 * S)], fill=(232, 236, 242), width=8 * S)
dm.polygon([(ax + 32 * S, ay - 44 * S), (ax + 50 * S, ay - 30 * S), (ax + 32 * S, ay - 16 * S)], fill=(232, 236, 242))
dm.text((ax + 70 * S, ay - 46 * S), '350 m', font=f, fill=(232, 236, 242))
m.resize((W, H), Image.LANCZOS).save(os.path.join(out, 'c63_coupe-mitte.png'))
print('ok')
