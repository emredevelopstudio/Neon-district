"""idrive_bild.py <out.png> - iDrive-Bildschirm (E92-Generation, CIC-Stil) fuer den E92-Spenderinnenraum.
Eigenes Motiv: dunkles Menue links, Kartenansicht mit Route rechts, Statusleiste. Keine Logos."""
import sys, math, random
from PIL import Image, ImageDraw, ImageFilter, ImageFont

W, H = 1536, 585  # 21 x 8 cm Bildschirm (Seitenverhaeltnis 2,63)
S = 2             # Supersampling
img = Image.new('RGB', (W * S, H * S), (6, 9, 14))
d = ImageDraw.Draw(img)
F = 'C:/Windows/Fonts/'
def font(name, size): return ImageFont.truetype(F + name, size * S)
reg, semi, bold = 'segoeui.ttf', 'seguisb.ttf', 'segoeuib.ttf'

# Hintergrund: senkrechter Verlauf dunkelblau -> fast schwarz
for y in range(H * S):
    t = y / (H * S)
    c = (int(10 + 8 * (1 - t)), int(16 + 12 * (1 - t)), int(26 + 20 * (1 - t)))
    d.line([(0, y), (W * S, y)], fill=c)

# Statusleiste
d.rectangle([0, 0, W * S, 52 * S], fill=(16, 22, 32))
d.line([(0, 52 * S), (W * S, 52 * S)], fill=(60, 80, 105), width=2 * S)
d.text((26 * S, 9 * S), 'Navigation', font=font(semi, 26), fill=(225, 232, 240))
d.text((W * S - 330 * S, 11 * S), 'NEON FM  101,4', font=font(reg, 23), fill=(150, 165, 185))
d.text((W * S - 108 * S, 9 * S), '21:47', font=font(semi, 26), fill=(225, 232, 240))
# kleines Empfangssymbol
for i in range(4):
    x = W * S - 372 * S + i * 9 * S
    d.rectangle([x, (40 - 6 * i) * S, x + 5 * S, 42 * S], fill=(150, 165, 185))

# Menue links
menu = ['Navigation', 'Radio', 'Multimedia', 'Telefon', 'Fahrzeuginfo', 'Einstellungen']
mx, my, mw, mh = 24, 76, 470, 72
for i, item in enumerate(menu):
    y = my + i * (mh + 8)
    if i == 0:
        # Auswahlbalken: hellblauer Chromverlauf
        for k in range(mh * S):
            t = k / (mh * S)
            c = (int(70 + 60 * (1 - t)), int(110 + 60 * (1 - t)), int(160 + 55 * (1 - t)))
            d.line([(mx * S, y * S + k), ((mx + mw) * S, y * S + k)], fill=c)
        d.rectangle([mx * S, y * S, (mx + mw) * S, (y + mh) * S], outline=(190, 215, 240), width=2 * S)
        col = (8, 14, 24)
    else:
        d.rectangle([mx * S, y * S, (mx + mw) * S, (y + mh) * S], fill=(18, 26, 38), outline=(40, 54, 72), width=S)
        col = (205, 214, 226)
    d.text(((mx + 26) * S, (y + 14) * S), item, font=font(semi if i == 0 else reg, 31), fill=col)
    d.text(((mx + mw - 34) * S, (y + 12) * S), '\u203a', font=font(reg, 36), fill=col)

# Karte rechts
kx0, ky0, kx1, ky1 = 524, 76, W - 24, H - 24
map_img = Image.new('RGB', ((kx1 - kx0) * S, (ky1 - ky0) * S), (28, 34, 30))
m = ImageDraw.Draw(map_img)
rnd = random.Random(7)
mw2, mh2 = map_img.size
# Flaechen: Parks, Wasser, Bebauung
for _ in range(26):
    x, y = rnd.randrange(mw2), rnd.randrange(mh2); w, h = rnd.randrange(60, 220) * S, rnd.randrange(40, 160) * S
    m.rectangle([x, y, x + w, y + h], fill=(36, 44, 38))
m.polygon([(0, mh2 * .78), (mw2 * .3, mh2 * .7), (mw2 * .55, mh2 * .86), (mw2 * .55, mh2), (0, mh2)], fill=(22, 38, 58))
for _ in range(40):
    x, y = rnd.randrange(mw2), rnd.randrange(int(mh2 * .7))
    m.rectangle([x, y, x + rnd.randrange(30, 90) * S, y + rnd.randrange(20, 60) * S], fill=(44, 48, 52))
# Strassen: Raster, Ring, Autobahn
for gx in range(-2, 14):
    x = gx * 92 * S + 30 * S
    m.line([(x, 0), (x + 40 * S, mh2)], fill=(70, 74, 80), width=5 * S)
for gy in range(-1, 8):
    y = gy * 84 * S + 20 * S
    m.line([(0, y), (mw2, y - 30 * S)], fill=(70, 74, 80), width=5 * S)
m.line([(0, mh2 * .35), (mw2 * .4, mh2 * .25), (mw2, mh2 * .4)], fill=(196, 150, 70), width=12 * S, joint='curve')
cx, cy, r = mw2 * .68, mh2 * .62, 120 * S
m.ellipse([cx - r, cy - r, cx + r, cy + r], outline=(150, 150, 140), width=8 * S)
# Route (hellblau) bis zum Ziel
route = [(mw2 * .5, mh2 * .98), (mw2 * .5, mh2 * .74), (mw2 * .43, mh2 * .55), (mw2 * .47, mh2 * .31), (mw2 * .62, mh2 * .2), (mw2 * .83, mh2 * .14)]
m.line(route, fill=(20, 60, 110), width=22 * S, joint='curve')
m.line(route, fill=(80, 170, 255), width=13 * S, joint='curve')
ex, ey = route[-1]
m.ellipse([ex - 16 * S, ey - 16 * S, ex + 16 * S, ey + 16 * S], fill=(230, 60, 50), outline=(255, 255, 255), width=3 * S)
# Fahrzeugpfeil
px, py = mw2 * .5, mh2 * .8
m.polygon([(px, py - 30 * S), (px + 20 * S, py + 22 * S), (px, py + 10 * S), (px - 20 * S, py + 22 * S)], fill=(255, 255, 255), outline=(20, 30, 40))
img.paste(map_img, (kx0 * S, ky0 * S))
d.rectangle([kx0 * S, ky0 * S, kx1 * S, ky1 * S], outline=(60, 80, 105), width=2 * S)
# Info-Box auf der Karte
bx, by = kx0 + 18, ky0 + 16
d.rectangle([bx * S, by * S, (bx + 380) * S, (by + 104) * S], fill=(12, 18, 28), outline=(60, 80, 105), width=S)
d.text(((bx + 16) * S, (by + 8) * S), 'Ziel: Neon Ring', font=font(semi, 28), fill=(230, 236, 244))
d.text(((bx + 16) * S, (by + 52) * S), '12,4 km   \u00b7   Ankunft 21:58', font=font(reg, 24), fill=(150, 170, 195))
# Abbiegehinweis unten rechts
d.rectangle([(kx1 - 206) * S, (ky1 - 96) * S, (kx1 - 14) * S, (ky1 - 14) * S], fill=(12, 18, 28), outline=(60, 80, 105), width=S)
ax, ay = (kx1 - 150) * S, (ky1 - 40) * S
d.line([(ax, ay + 10 * S), (ax, ay - 26 * S), (ax + 30 * S, ay - 26 * S)], fill=(230, 236, 244), width=7 * S)
d.polygon([(ax + 28 * S, ay - 38 * S), (ax + 44 * S, ay - 26 * S), (ax + 28 * S, ay - 14 * S)], fill=(230, 236, 244))
d.text((ax + 56 * S, ay - 38 * S), '350 m', font=font(semi, 28), fill=(230, 236, 244))

img = img.resize((W, H), Image.LANCZOS)
img.save(sys.argv[1])
print('ok', img.size)
