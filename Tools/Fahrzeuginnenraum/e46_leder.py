"""BMW M3 E46: schwarze Lederfarbtextur mit verstaerkter Narbung (1024 x 1024, kachelbar wie die Vorlage).
Die Projektvorlage (Leather026_Color.jpg) ist sehr gleichmaessig; auf schwarzem Leder ging ihre Narbung unter.
Hier: Narbung = Helligkeit geteilt durch ihre weiche Fassung (nur die feine Struktur), verstaerkt, auf ein
neutrales Schwarzgrau gelegt. Aufruf: python e46_leder.py <Leather_Color.jpg> <ziel.png> [staerke] [grundton 0-255]"""
import sys
from PIL import Image, ImageFilter

src, out = sys.argv[1:3]
staerke = float(sys.argv[3]) if len(sys.argv) > 3 else 2.2
grund = float(sys.argv[4]) if len(sys.argv) > 4 else 36
N = 1024
g = Image.open(src).convert('L').resize((N, N), Image.LANCZOS)
# kachelbar weichzeichnen: Bild 3 x 3 auslegen, Mitte ausschneiden
gross = Image.new('L', (N * 3, N * 3))
for y in range(3):
    for x in range(3): gross.paste(g, (x * N, y * N))
weich = gross.filter(ImageFilter.GaussianBlur(14)).crop((N, N, 2 * N, 2 * N))
gp, wp = g.load(), weich.load()
res = Image.new('RGB', (N, N)); rp = res.load()
for y in range(N):
    for x in range(N):
        f = (gp[x, y] + 1) / (wp[x, y] + 1) - 1.0            # feine Struktur, um 0
        v = grund * (1.0 + staerke * f)
        v = max(6, min(150, v))
        rp[x, y] = (int(v), int(v), int(v * 1.03))
res.save(out)
print('fertig', out)
