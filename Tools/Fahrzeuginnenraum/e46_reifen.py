"""BMW M3 E46: neue Reifentextur (Farbe + Normalen, 1024 x 1024) im UV-Aufbau des Modells.
Das Original ist 256 x 256 ohne erkennbares Profil. Aufbau (v von oben, gemessen am Modell):
  v .03-.24  innere Flanke (einmal um den Reifen), v .28-.47 aeussere Flanke (einmal um den Reifen),
  v .48-1.0  Laufflaeche, 32-mal um den Umfang wiederholt (eine Kachel = 6,5 cm), quer ueber die Breite.
Aufruf: python e46_reifen.py <zielordner>"""
import sys, math, os
from PIL import Image, ImageDraw, ImageFont, ImageFilter

N = 1024
out = sys.argv[1]
col = Image.new('RGB', (N, N), (40, 40, 42)); hgt = Image.new('L', (N, N), 128)
d = ImageDraw.Draw(col); h = ImageDraw.Draw(hgt)


def y(v): return round(v * N)


# ---- Flanken: feine Ringe, Felgenschutzkante, Schrift (nur aussen)
for v0, v1 in ((.03, .24), (.28, .47)):
    d.rectangle([0, y(v0) - 8, N, y(v1) + 4], fill=(46, 46, 48)); h.rectangle([0, y(v0) - 8, N, y(v1) + 4], fill=150)
    for k in range(1, 6):
        yy = y(v0 + (v1 - v0) * k / 6)
        d.line([0, yy, N, yy], fill=(30, 30, 32), width=2); h.line([0, yy, N, yy], fill=118, width=3)
    yy = y(v0 + (v1 - v0) * .12)
    d.rectangle([0, yy - 5, N, yy + 5], fill=(56, 56, 58)); h.rectangle([0, yy - 5, N, yy + 5], fill=190)
font = ImageFont.truetype('C:/Windows/Fonts/bahnschrift.ttf', 58)
band = Image.new('L', (N, y(.47) - y(.28)), 0); bd = ImageDraw.Draw(band)
for x, t in ((40, '255/40 ZR18'), (552, 'SPORT  M3')):
    bd.text((x, band.size[1] * .52), t, font=font, fill=255, anchor='lm')
band = band.transpose(Image.FLIP_TOP_BOTTOM)                     # Schriftkopf zeigt zur Laufflaeche (groesseres v)
col.paste(Image.new('RGB', band.size, (104, 104, 106)), (0, y(.28)), band)
hgt.paste(Image.new('L', band.size, 215), (0, y(.28)), band)

# ---- Laufflaeche: vier Laengsrillen, schraege Querrillen in den Schulterbloecken, Lamellen in der Mitte
t0, t1 = y(.48), N
d.rectangle([0, t0, N, t1], fill=(50, 50, 52)); h.rectangle([0, t0, N, t1], fill=200)
tread0 = y(.53); W = t1 - tread0
rillen = [.20, .40, .60, .80]
for r in rillen:
    yy = tread0 + round(W * r); b = round(W * .028)
    d.rectangle([0, yy - b, N, yy + b], fill=(7, 7, 8)); h.rectangle([0, yy - b, N, yy + b], fill=20)


def schraeg(v0, v1, versatz, neigung, breite, tief):
    y0, y1 = tread0 + round(W * v0), tread0 + round(W * v1)
    for k in (-1, 0, 1, 2):
        x0 = k * N // 2 + versatz
        pts = [(x0, y0), (x0 + breite, y0), (x0 + breite + neigung, y1), (x0 + neigung, y1)]
        d.polygon(pts, fill=(9, 9, 10)); h.polygon(pts, fill=tief)


schraeg(-.02, .17, 60, 150, 46, 30); schraeg(.83, 1.02, 60, -150, 46, 30)      # Schultern (zwei je Kachel)
schraeg(.23, .37, 250, 90, 14, 70); schraeg(.63, .77, 250, -90, 14, 70)        # feine Lamellen
schraeg(.43, .57, 120, 40, 10, 90)
d.rectangle([0, t0, N, tread0 - 6], fill=(44, 44, 46))                           # Schulterkante aussen

col = col.filter(ImageFilter.GaussianBlur(.7))
hb = hgt.filter(ImageFilter.GaussianBlur(1.6)); hp = hb.load()
nrm = Image.new('RGB', (N, N)); npx = nrm.load()
S = 3.0
for yy in range(N):
    for xx in range(N):
        dx = (hp[(xx + 1) % N, yy] - hp[(xx - 1) % N, yy]) / 255 * S
        dy = (hp[xx, min(N - 1, yy + 1)] - hp[xx, max(0, yy - 1)]) / 255 * S
        l = math.sqrt(dx * dx + dy * dy + 1)
        npx[xx, yy] = (round((-dx / l * .5 + .5) * 255), round((dy / l * .5 + .5) * 255), round((1 / l * .5 + .5) * 255))
os.makedirs(out, exist_ok=True)
col.save(os.path.join(out, 'bmw_m3_e46-reifen.png')); nrm.save(os.path.join(out, 'bmw_m3_e46-reifen-normal.png'))
print('fertig')
