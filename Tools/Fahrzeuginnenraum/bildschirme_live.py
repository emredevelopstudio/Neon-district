"""bildschirme_live.py <ausgabe> [<vorschau>] - markentypische Live-Mittelbildschirme.

BMW M8 (iDrive-7-Stil), Porsche 911 GT3 RS (PCM-6-Stil), Porsche 911 GT2 RS (PCM-4-Stil) und
Mercedes S65 W222 (COMAND-Stil). Eigene Motive, keine Logos.

Je Seite zwei Bilder: <id>-s<n>.png (alles aus) und <id>-s<n>-an.png (alle Lampen an, Drehzahl-
anzeige voll). Dazu Ziffernatlanten <id>-z<k>.png und die Layoutdatei <id>-bildschirm.txt, die
NeonCabinScreens (NeonCabinDonors.dll) liest und daraus zur Laufzeit das Bild zusammensetzt:
  feld   Text (Tempo, Drehzahl, Gang, Uhr) aus dem Ziffernatlas
  lampe  Rechteck aus dem An-Bild, wenn die Lampe an ist
  balken/bogen  Pixel aus dem An-Bild bis zum Drehzahlanteil (gerade bzw. Kreisbogen)
Mit <vorschau> entstehen zusaetzlich zusammengesetzte Beispielbilder (gleicher Algorithmus)."""
import sys, os, math, random
from PIL import Image, ImageDraw, ImageFont, ImageFilter

FD = 'C:/Windows/Fonts/'
S = 3  # Supersampling


def font(file, size, var=None):
    f = ImageFont.truetype(FD + file, max(1, round(size * S)))
    if var:
        f.set_variation_by_name(var)
    return f


def bahn(size, var='Regular'): return font('bahnschrift.ttf', size, var)
def segoe(size, w='r'):
    return font({'l': 'segoeuil.ttf', 'sl': 'segoeuisl.ttf', 'r': 'segoeui.ttf', 'sb': 'seguisb.ttf', 'b': 'segoeuib.ttf'}[w], size)


def mix(a, b, t): return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


class Canvas:
    def __init__(s, W, H, bg=(0, 0, 0)):
        s.W, s.H = W, H
        s.im = Image.new('RGB', (W * S, H * S), bg)
        s.d = ImageDraw.Draw(s.im)

    @staticmethod
    def p(*v): return [round(x * S) for x in v]

    def rect(s, x0, y0, x1, y1, fill=None, r=0, outline=None, w=1):
        s.d.rounded_rectangle(s.p(x0, y0, x1, y1), radius=round(r * S), fill=fill, outline=outline, width=max(1, round(w * S)))

    def grad(s, x0, y0, x1, y1, c0, c1, r=0, horiz=False):
        w, h = round((x1 - x0) * S), round((y1 - y0) * S)
        n = w if horiz else h
        g = Image.new('RGB', (n, 1))
        for i in range(n):
            g.putpixel((i, 0), mix(c0, c1, i / max(1, n - 1)))
        g = g.resize((w, h)) if horiz else g.resize((h, 1)).rotate(-90, expand=True).resize((w, h))
        m = Image.new('L', (w, h), 0)
        ImageDraw.Draw(m).rounded_rectangle([0, 0, w - 1, h - 1], radius=round(r * S), fill=255)
        s.im.paste(g, (round(x0 * S), round(y0 * S)), m)

    def glow(s, cx, cy, rx, ry, col, k):
        m = Image.new('L', s.im.size, 0)
        ImageDraw.Draw(m).ellipse(s.p(cx - rx, cy - ry, cx + rx, cy + ry), fill=round(255 * k))
        m = m.filter(ImageFilter.GaussianBlur(min(rx, ry) * S * .6))
        s.im.paste(Image.new('RGB', s.im.size, col), (0, 0), m)

    def text(s, x, y, t, f, fill, anchor='ls'):
        s.d.text((x * S, y * S), t, font=f, fill=fill, anchor=anchor)

    def line(s, pts, fill, w=1):
        s.d.line([(x * S, y * S) for x, y in pts], fill=fill, width=max(1, round(w * S)), joint='curve')

    def circle(s, cx, cy, r, fill=None, outline=None, w=1):
        s.d.ellipse(s.p(cx - r, cy - r, cx + r, cy + r), fill=fill, outline=outline, width=max(1, round(w * S)))

    def arc(s, cx, cy, r, a0, a1, fill, w):
        s.d.arc(s.p(cx - r, cy - r, cx + r, cy + r), a0, a1, fill=fill, width=max(1, round(w * S)))

    def poly(s, pts, fill=None, outline=None):
        s.d.polygon([(x * S, y * S) for x, y in pts], fill=fill, outline=outline)

    def paste(s, img, x, y, r=0):
        m = Image.new('L', img.size, 0)
        ImageDraw.Draw(m).rounded_rectangle([0, 0, img.size[0] - 1, img.size[1] - 1], radius=round(r * S), fill=255)
        s.im.paste(img, (round(x * S), round(y * S)), m)

    def out(s): return s.im.resize((s.W, s.H), Image.LANCZOS)


# ---------------------------------------------------------------- Symbole (eigene Linienzeichnungen)
def icon(c, kind, cx, cy, sz, col, bg=(0, 0, 0)):
    w = max(1.2, sz / 11)
    h = sz / 2
    if kind == 'home':
        c.line([(cx - h * .9, cy - h * .05), (cx, cy - h * .85), (cx + h * .9, cy - h * .05)], col, w)
        c.line([(cx - h * .62, cy - h * .3), (cx - h * .62, cy + h * .8), (cx + h * .62, cy + h * .8), (cx + h * .62, cy - h * .3)], col, w)
        c.rect(cx - h * .18, cy + h * .3, cx + h * .18, cy + h * .8, outline=col, w=w * .8)
    elif kind == 'nav':
        c.poly([(cx, cy - h * .9), (cx + h * .7, cy + h * .85), (cx, cy + h * .45), (cx - h * .7, cy + h * .85)], fill=col)
    elif kind == 'media':
        c.circle(cx - h * .45, cy + h * .55, h * .27, fill=col)
        c.circle(cx + h * .45, cy + h * .4, h * .27, fill=col)
        c.line([(cx - h * .2, cy + h * .55), (cx - h * .2, cy - h * .7), (cx + h * .7, cy - h * .85), (cx + h * .7, cy + h * .4)], col, w)
        c.line([(cx - h * .2, cy - h * .35), (cx + h * .7, cy - h * .5)], col, w)
    elif kind == 'phone':
        c.rect(cx - h * .45, cy - h * .85, cx + h * .45, cy + h * .85, outline=col, w=w, r=h * .18)
        c.line([(cx - h * .14, cy + h * .6), (cx + h * .14, cy + h * .6)], col, w)
    elif kind == 'car':
        c.poly([(cx - h * .95, cy + h * .35), (cx - h * .9, cy - h * .02), (cx - h * .5, cy - h * .12), (cx - h * .25, cy - h * .5),
                (cx + h * .35, cy - h * .5), (cx + h * .65, cy - h * .1), (cx + h * .95, cy), (cx + h * .95, cy + h * .35)], fill=col)
        for x in (-.5, .55):
            c.circle(cx + h * x, cy + h * .38, h * .25, fill=bg)
            c.circle(cx + h * x, cy + h * .38, h * .17, fill=col)
    elif kind == 'gear':
        pts = []
        for k in range(32):
            a = k / 32 * 2 * math.pi
            r = h * (.88 if (k // 2) % 2 == 0 else .66)
            pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
        c.poly(pts, fill=col)
        c.circle(cx, cy, h * .3, fill=bg)
    elif kind in ('licht', 'fern'):
        # Scheinwerfer: halbe Ellipse rechts, Lichtstrahlen links (abgeblendet schraeg, Fernlicht gerade)
        c.d.chord(c.p(cx - h * .35, cy - h * .6, cx + h * .85, cy + h * .6), 270, 90, fill=col)
        for k in range(5):
            y = cy - h * .5 + k * h * .25
            if kind == 'fern':
                c.line([(cx - h * .95, y), (cx - h * .35, y)], col, w)
            else:
                c.line([(cx - h * .95, y + h * .22), (cx - h * .35, y)], col, w)
    elif kind == 'warn':
        def tri(r, ww):
            c.line([(cx, cy - r), (cx + r * .87, cy + r * .5), (cx - r * .87, cy + r * .5), (cx, cy - r), (cx + r * .87, cy + r * .5)], col, ww)
        tri(h * .95, w * 1.1); tri(h * .45, w * .9)
    elif kind == 'bremse':
        c.circle(cx, cy, h * .5, outline=col, w=w)
        c.arc(cx, cy, h * .85, 125, 235, col, w)
        c.arc(cx, cy, h * .85, -55, 55, col, w)
        c.circle(cx, cy, h * .2, fill=col)
    elif kind == 'abbiegen':
        c.line([(cx - h * .5, cy + h * .9), (cx - h * .5, cy - h * .1), (cx + h * .45, cy - h * .1)], col, w * 1.6)
        c.poly([(cx + h * .3, cy - h * .5), (cx + h * .9, cy - h * .1), (cx + h * .3, cy + h * .3)], fill=col)
    elif kind == 'signal':
        for k in range(4):
            x = cx - h * .8 + k * h * .48
            c.rect(x, cy + h * .7 - (k + 1) * h * .38, x + h * .3, cy + h * .7, fill=col)


LAMPEN = [('licht', 'Abblendlicht', (88, 214, 120)), ('fern', 'Fernlicht', (70, 150, 255)),
          ('warn', 'Warnblinker', (240, 70, 60)), ('bremse', 'Bremslicht', (240, 60, 50))]


# ---------------------------------------------------------------- Karte (Nachtmodus)
def karte(w, h, pal, route, seed, labels, font_label):
    """Nachtkarte mit Strassen, Wasser, Park und Route, leicht gedreht. Liefert (Bild, Autoposition)."""
    rnd = random.Random(seed)
    big = Canvas(int(w * 1.7), int(h * 1.7) + 40, pal['grund'])
    W2, H2 = big.W, big.H
    # Wasser und Park
    big.poly([(0, H2 * .72), (W2 * .35, H2 * .62), (W2 * .7, H2 * .7), (W2, H2 * .64), (W2, H2 * .8), (W2 * .6, H2 * .86), (0, H2 * .9)], fill=pal['wasser'])
    big.rect(W2 * .58, H2 * .2, W2 * .76, H2 * .38, fill=pal['park'], r=6)
    # Haeuserbloecke zwischen den Strassen
    xs = [0]
    while xs[-1] < W2:
        xs.append(xs[-1] + rnd.randint(36, 62))
    ys = [0]
    while ys[-1] < H2 * .66:
        ys.append(ys[-1] + rnd.randint(30, 52))
    for i in range(len(xs) - 1):
        for j in range(len(ys) - 1):
            if rnd.random() < .85:
                big.rect(xs[i] + 4, ys[j] + 4, xs[i + 1] - 4, ys[j + 1] - 4, fill=pal['block'], r=2)
    for x in xs:
        big.line([(x, 0), (x, H2 * .68)], pal['strasse'], 3)
    for y in ys:
        big.line([(0, y), (W2, y)], pal['strasse'], 3)
    mx = [xs[len(xs) // 3], xs[2 * len(xs) // 3]]
    my = ys[len(ys) // 2]
    for x in mx:
        big.line([(x, 0), (x, H2)], pal['haupt_rand'], 9); big.line([(x, 0), (x, H2)], pal['haupt'], 6)
    big.line([(0, my), (W2, my)], pal['haupt_rand'], 9); big.line([(0, my), (W2, my)], pal['haupt'], 6)
    # Route: von unten die erste Hauptstrasse hoch, dann rechts auf die Querstrasse
    pts = [(mx[0], H2), (mx[0], my), (mx[1], my), (mx[1], ys[1])]
    big.line(pts, mix(route, (0, 0, 0), .45), 12)
    big.line(pts, route, 8)
    for txt, (x, y) in zip(labels, [(mx[0] + 10, my + 34), (mx[0] + 70, my - 9), ((mx[0] + mx[1]) / 2 + 60, ys[2] - 8)]):
        big.text(x, y, txt, font_label, pal['schrift'])
    im = big.im.rotate(-14, resample=Image.BICUBIC, center=(mx[0] * S, (my + 60) * S), fillcolor=pal['grund'])
    # Ausschnitt: Kreuzung leicht ueber der Mitte, Auto 60 px darunter auf der Route
    cx, cy = mx[0] * S, (my + 60) * S
    ox, oy = cx - w * .42 * S, cy - h * .7 * S
    tile = im.crop((round(ox), round(oy), round(ox + w * S), round(oy + h * S)))
    return tile, (w * .42, h * .7)


def auto_pfeil(c, x, y, sz, col, rand):
    c.circle(x, y, sz * 1.05, fill=mix(col, (0, 0, 0), .6))
    c.poly([(x, y - sz * .8), (x + sz * .6, y + sz * .65), (x, y + sz * .3), (x - sz * .6, y + sz * .65)], fill=rand)


# ---------------------------------------------------------------- Ziffernatlas
class Spec:
    def __init__(s, W, H, level):
        s.W, s.H = W, H
        s.lines = [f'groesse {W} {H}', f'pegel {level}']
        s.fonts = []

    def schrift(s, ident, f, chars, out, stretch=1.0):
        asc, desc = f.getmetrics()
        dig = max(f.getlength(ch) for ch in '0123456789')
        advs = [dig if ch.isdigit() else f.getlength(ch) for ch in chars]
        cw = math.ceil(max(advs) / S) + 2
        ch_ = math.ceil((asc + desc) / S) + 2
        img = Image.new('L', (cw * len(chars) * S, ch_ * S), 0)
        d = ImageDraw.Draw(img)
        for i, ch in enumerate(chars):
            off = (advs[i] - f.getlength(ch)) / 2
            d.text((i * cw * S + S + off, S + asc), ch, font=f, fill=255, anchor='ls')
        if stretch != 1.0:
            cw2 = math.ceil(cw * stretch); img = img.resize((cw2 * len(chars) * S, ch_ * S), Image.LANCZOS)
            advs = [a_ * stretch for a_ in advs]; cw = cw2
        img = img.resize((cw * len(chars), ch_), Image.LANCZOS)
        rgba = Image.new('RGBA', img.size, (255, 255, 255, 0)); rgba.putalpha(img)
        name = f'{out}-z{len(s.fonts)}.png'
        s.fonts.append(dict(id=ident, img=rgba, file=name, chars=chars, cw=cw, ch=ch_, adv=[a / S for a in advs], base=1 + asc / S))
        s.lines.append(f'schrift {len(s.fonts) - 1} {os.path.basename(name)} {chars} {cw} {ch_} ' + ' '.join(f'{a / S:.2f}' for a in advs))
        return len(s.fonts) - 1

    def feld(s, seite, wert, k, x, baseline, align, col):
        top = round(baseline - s.fonts[k]['base'])
        s.lines.append(f'feld {seite} {wert} {k} {round(x)} {top} {align} {col[0]} {col[1]} {col[2]}')

    def lampe(s, seite, art, x0, y0, x1, y1):
        s.lines.append(f'lampe {seite} {art} {round(x0)} {round(y0)} {round(x1 - x0)} {round(y1 - y0)}')

    def balken(s, seite, x0, y0, x1, y1, seg):
        s.lines.append(f'balken {seite} {round(x0)} {round(y0)} {round(x1 - x0)} {round(y1 - y0)} {seg}')

    def balken_seg(s, seite, x0, y0, x1, y1, n):
        # Schnitt mitten in der Luecke vor einem Segment (Luecke = 28 % der Teilung, siehe seg_balken)
        g = (x1 - x0) / n * .28 / 2
        s.balken(seite, x0 - g, y0, x1 - g, y1, n)

    def bogen_seg(s, seite, cx, cy, r, a0, sweep, n, wdt, extra=''):
        g = sweep / n * .28 / 2
        s.bogen(seite, cx, cy, r + wdt / 2 + 2, a0 - g, sweep, n, extra)

    def bogen(s, seite, cx, cy, r, a0, sweep, seg, extra=''):
        s.lines.append(f'bogen {seite} {round(cx - r)} {round(cy - r)} {round(2 * r)} {round(2 * r)} {cx:.1f} {cy:.1f} {a0} {sweep} {seg}' + (' ' + extra if extra else ''))


def seg_balken(c, x0, y0, x1, y1, n, on, farben, aus):
    gap = (x1 - x0) / n * .28
    for k in range(n):
        t = (k + .5) / n
        col = farben[0] if t < .72 else farben[1] if t < .88 else farben[2]
        a = x0 + k * (x1 - x0) / n
        c.rect(a, y0, a + (x1 - x0) / n - gap, y1, fill=col if on else aus, r=1)


def seg_bogen(c, cx, cy, r, a0, sweep, n, wdt, on, farben, aus):
    for k in range(n):
        t = (k + .5) / n
        col = farben[0] if t < .72 else farben[1] if t < .88 else farben[2]
        s0 = a0 + sweep * k / n
        s1 = a0 + sweep * (k + .72) / n
        c.arc(cx, cy, r, min(s0, s1), max(s0, s1), col if on else aus, wdt)


# ================================================================= BMW M8 - iDrive 7
def bmw_m8(out):
    W, H = 1024, 356
    sp = Spec(W, H, .8)
    weiss, grau, dunkel = (236, 241, 247), (138, 151, 168), (62, 74, 90)
    blau = (38, 150, 232)
    m_farben = [(0, 158, 227), (40, 58, 140), (220, 38, 30)]
    kz = sp.schrift('gross', bahn(112, 'SemiBold'), '0123456789', out)
    kg = sp.schrift('gang', bahn(124, 'SemiBold'), '0123456789NR', out)
    km = sp.schrift('mittel', bahn(62, 'SemiLight'), '0123456789.', out)
    ku = sp.schrift('uhr', bahn(21, 'SemiLight'), '0123456789:', out)
    for seite in (0, 1):
        for an in (False, True):
            c = Canvas(W, H, (8, 12, 18))
            c.grad(0, 0, W, H, (16, 23, 34), (6, 9, 14))
            c.glow(W * .55, H * .15, W * .45, H * .5, (24, 40, 66), .55)
            # Statusleiste
            titel = 'Sportanzeigen' if seite == 0 else 'Navigation'
            if seite == 0:
                for i, col in enumerate(m_farben):
                    c.rect(96 + i * 7, 13, 101 + i * 7, 29, fill=col)
                c.text(124, 29, titel, bahn(21, 'SemiLight'), weiss)
            else:
                c.text(96, 29, titel, bahn(21, 'SemiLight'), weiss)
            icon(c, 'signal', W - 108, 20, 16, grau)
            sp.feld(seite, 'uhr', ku, W - 22, 29, 'r', weiss) if not an else None
            c.line([(84, 40), (W, 40)], (34, 46, 62), 1)
            # Seitenleiste mit Symbolen
            c.grad(0, 0, 76, H, (12, 17, 25), (8, 11, 17))
            c.line([(76, 0), (76, H)], (34, 46, 62), 1)
            sym = ['home', 'nav', 'media', 'phone', 'car', 'gear']
            sel = 4 if seite == 0 else 1
            for i, k in enumerate(sym):
                y = 32 + i * 58
                if i == sel:
                    c.rect(0, y - 24, 4, y + 24, fill=blau)
                    c.glow(36, y, 30, 26, (30, 52, 84), .8)
                icon(c, k, 38, y, 28, weiss if i == sel else grau, (10, 14, 21))
            if seite == 0:
                kach = [(90, 52, 384, 296), (396, 52, 770, 296), (782, 52, 1012, 296)]
                for (x0, y0, x1, y1) in kach:
                    c.grad(x0, y0, x1, y1, (26, 35, 49), (15, 21, 30), r=10)
                    c.rect(x0, y0, x1, y1, outline=(42, 55, 73), r=10, w=1)
                lf = bahn(17, 'SemiLight')
                c.text(108, 82, 'Geschwindigkeit', lf, grau)
                sp.feld(0, 'tempo', kz, 237, 208, 'c', weiss) if not an else None
                c.text(237, 252, 'km/h', bahn(20, 'Light'), grau, 'ms')
                c.text(414, 82, 'Motordrehzahl', lf, grau)
                sp.feld(0, 'drehzahl', km, 662, 176, 'r', weiss) if not an else None
                c.text(670, 176, 'U/min', bahn(19, 'Light'), grau, 'ls')
                seg_balken(c, 416, 214, 750, 244, 34, an, [(214, 224, 236), (245, 150, 40), (232, 44, 32)], (38, 49, 64))
                if not an:
                    sp.balken_seg(0, 416, 212, 750, 246, 34)
                for k in range(9):
                    x = 416 + k * (750 - 416) / 8
                    c.line([(x, 252), (x, 258)], dunkel, 1)
                c.text(416, 282, '0', bahn(14, 'Light'), dunkel, 'ms')
                c.text(750, 282, 'max', bahn(14, 'Light'), dunkel, 'ms')
                c.text(800, 82, 'Gang', lf, grau)
                sp.feld(0, 'gang', kg, 897, 230, 'c', weiss) if not an else None
                c.text(897, 272, 'M Steptronic', bahn(15, 'Light'), grau, 'ms')
                # Lampenleiste
                c.grad(90, 306, 1012, 346, (20, 28, 40), (13, 18, 26), r=8)
                for i, (art, name, farbe) in enumerate(LAMPEN):
                    x = 110 + i * 228
                    icon(c, art, x + 14, 326, 24, farbe if an else dunkel, (16, 22, 32))
                    c.text(x + 38, 333, name, bahn(16, 'SemiLight'), weiss if an else grau)
                    if not an:
                        sp.lampe(0, art, x - 6, 309, x + 190, 344)
            else:
                pal = dict(grund=(17, 22, 30), block=(24, 31, 41), strasse=(45, 55, 68), haupt=(92, 102, 118), haupt_rand=(30, 37, 48),
                           wasser=(14, 27, 46), park=(21, 36, 32), schrift=(110, 122, 138))
                tw, th = 560, 300
                tile, (ax, ay) = karte(tw, th, pal, (52, 150, 245), 8, ['Neon Boulevard', 'Hafenstraße', 'Parkallee'], bahn(12, 'Regular'))
                c.paste(tile, 88, 48, r=10)
                auto_pfeil(c, 88 + ax, 48 + ay, 13, (52, 150, 245), (245, 248, 252))
                # Manoeverhinweis
                c.rect(100, 60, 330, 124, fill=(12, 17, 25), r=8)
                icon(c, 'abbiegen', 132, 92, 34, weiss)
                c.text(164, 90, '300 m', bahn(24, 'SemiBold'), weiss)
                c.text(164, 113, 'Neon Boulevard', bahn(15, 'Light'), grau)
                c.rect(100, 306, 330, 336, fill=(12, 17, 25), r=8)
                c.text(116, 327, '12,4 km  ·  18 min', bahn(16, 'SemiLight'), weiss)
                # Fahrzeugstatus
                c.grad(660, 48, 1012, 348, (26, 35, 49), (15, 21, 30), r=10)
                c.rect(660, 48, 1012, 348, outline=(42, 55, 73), r=10, w=1)
                c.text(680, 80, 'Fahrzeugstatus', bahn(19, 'SemiLight'), weiss)
                for i, (art, name, farbe) in enumerate(LAMPEN):
                    y = 122 + i * 58
                    c.line([(676, y - 29), (996, y - 29)], (36, 47, 62), 1)
                    icon(c, art, 700, y, 26, farbe if an else dunkel, (20, 28, 40))
                    c.text(728, y + 7, name, bahn(18, 'SemiLight'), weiss if an else grau)
                    c.rect(930, y - 13, 992, y + 13, fill=mix(farbe, (20, 28, 40), .55) if an else (30, 40, 54), r=13)
                    c.text(961, y + 6, 'Ein' if an else 'Aus', bahn(15, 'SemiBold' if an else 'Regular'), weiss if an else grau, 'ms')
                    if not an:
                        sp.lampe(1, art, 682, y - 22, 996, y + 22)
            c.out().save(f'{out}-s{seite}{"-an" if an else ""}.png')
        sp.lines.append(f'seite {seite} {os.path.basename(out)}-s{seite}.png {os.path.basename(out)}-s{seite}-an.png')
    return sp


# ---------------------------------------------------------------- gemeinsame Bausteine
def status_liste(c, sp, seite, an, x0, y0, x1, y1, titel, f_titel, f_name, f_pill, weiss, grau, dunkel, karte_col, trenn, pill_aus, rad=6):
    c.rect(x0, y0, x1, y1, fill=karte_col, r=rad)
    c.text(x0 + 18, y0 + 30, titel, f_titel, weiss)
    dy = (y1 - y0 - 52) / 4
    for i, (art, name, farbe) in enumerate(LAMPEN):
        y = y0 + 52 + dy * (i + .5)
        c.line([(x0 + 14, y - dy / 2), (x1 - 14, y - dy / 2)], trenn, 1)
        icon(c, art, x0 + 38, y, 25, farbe if an else dunkel, karte_col)
        c.text(x0 + 64, y + 7, name, f_name, weiss if an else grau)
        c.rect(x1 - 76, y - 13, x1 - 14, y + 13, fill=mix(farbe, karte_col, .5) if an else pill_aus, r=13)
        c.text(x1 - 45, y + 6, 'Ein' if an else 'Aus', f_pill, weiss if an else grau, 'ms')
        if not an:
            sp.lampe(seite, art, x0 + 10, y - dy / 2 + 3, x1 - 10, y + dy / 2 - 3)


def nav_karte(c, x0, y0, x1, y1, pal, route, seed, f_lab, f_gross, f_klein, weiss, grau, box, rad):
    tile, (ax, ay) = karte(x1 - x0, y1 - y0, pal, route, seed, ['Neon Boulevard', 'Hafenstraße', 'Parkallee'], f_lab)
    c.paste(tile, x0, y0, r=rad)
    auto_pfeil(c, x0 + ax, y0 + ay, 13, route, (245, 248, 252))
    c.rect(x0 + 12, y0 + 12, x0 + 236, y0 + 74, fill=box, r=rad)
    icon(c, 'abbiegen', x0 + 44, y0 + 43, 32, weiss)
    c.text(x0 + 76, y0 + 41, '300 m', f_gross, weiss)
    c.text(x0 + 76, y0 + 63, 'Neon Boulevard', f_klein, grau)
    c.rect(x0 + 12, y1 - 42, x0 + 236, y1 - 12, fill=box, r=rad)
    c.text(x0 + 28, y1 - 21, '12,4 km  ·  18 min', f_klein, weiss)


def seite_fertig(c, sp, out, seite, an):
    c.out().save(f'{out}-s{seite}{"-an" if an else ""}.png')
    if an:
        sp.lines.append(f'seite {seite} {os.path.basename(out)}-s{seite}.png {os.path.basename(out)}-s{seite}-an.png')


# ================================================================= Porsche 911 GT3 RS (992) - PCM 6
def porsche_gt3(out):
    W, H = 1024, 348
    sp = Spec(W, H, .8)
    weiss, grau, dunkel = (240, 241, 243), (141, 146, 153), (60, 63, 68)
    karte_col, trenn = (22, 23, 26), (38, 40, 44)
    kz = sp.schrift('gross', segoe(100, 'l'), '0123456789', out)
    kg = sp.schrift('gang', segoe(104, 'sb'), '0123456789NR', out)
    km = sp.schrift('klein', segoe(25, 'r'), '0123456789.', out)
    ku = sp.schrift('uhr', segoe(20, 'r'), '0123456789:', out)
    for seite in (0, 1):
        for an in (False, True):
            c = Canvas(W, H)
            c.grad(0, 0, W, H, (12, 13, 15), (3, 3, 4))
            # Im GT3 RS verdecken Armaturentafel und Gehaeuse den unteren Rand (ab ~y 310) und die rechte
            # obere Ecke der Bildschirmflaeche (Fototest 23.11.): Inhalt bleibt links/oberhalb davon.
            c.rect(0, 0, 70, H, fill=(13, 14, 16)); c.line([(70, 0), (70, H)], trenn, 1)
            sel = 4 if seite == 0 else 1
            for i, k in enumerate(['home', 'nav', 'media', 'phone', 'car', 'gear']):
                y = 28 + i * 48
                if i == sel:
                    c.rect(11, y - 21, 59, y + 21, fill=(40, 42, 46), r=6)
                icon(c, k, 35, y, 24, weiss if i == sel else grau, (40, 42, 46) if i == sel else (13, 14, 16))
            c.text(88, 28, 'Sport Chrono' if seite == 0 else 'Navigation', segoe(20, 'sl'), weiss)
            icon(c, 'signal', 742, 19, 15, grau)
            if not an:
                sp.feld(seite, 'uhr', ku, 812, 28, 'r', weiss)
            c.line([(82, 40), (958, 40)], trenn, 1)
            if seite == 0:
                for (x0, y0, x1, y1) in [(82, 50, 318, 302), (328, 50, 640, 302)]:
                    c.rect(x0, y0, x1, y1, fill=karte_col, r=6)
                c.text(100, 80, 'Geschwindigkeit', segoe(16), grau)
                if not an:
                    sp.feld(0, 'tempo', kz, 200, 200, 'c', weiss)
                c.text(200, 240, 'km/h', segoe(19, 'l'), grau, 'ms')
                cx, cy, r = 484, 170, 100
                seg_bogen(c, cx, cy, r, 135, 270, 34, 11, an, [(232, 234, 237), (245, 150, 40), (213, 0, 28)], (44, 46, 50))
                for k in range(9):
                    a = math.radians(135 + 270 * k / 8)
                    c.line([(cx + math.cos(a) * (r - 13), cy + math.sin(a) * (r - 13)), (cx + math.cos(a) * (r - 20), cy + math.sin(a) * (r - 20))], dunkel, 1.5)
                if not an:
                    sp.bogen_seg(0, cx, cy, r, 135, 270, 34, 11)
                    sp.feld(0, 'gang', kg, cx, cy + 34, 'c', weiss)
                    sp.feld(0, 'drehzahl', km, cx, 270, 'c', weiss)
                c.text(cx, 290, 'U/min', segoe(14, 'l'), grau, 'ms')
                status_liste(c, sp, 0, an, 650, 50, 958, 302, 'Fahrzeug', segoe(18, 'sl'), segoe(17), segoe(14, 'sb' if an else 'r'),
                             weiss, grau, dunkel, karte_col, trenn, (34, 36, 40))
            else:
                pal = dict(grund=(19, 20, 22), block=(27, 28, 31), strasse=(48, 50, 54), haupt=(108, 110, 116), haupt_rand=(32, 33, 36),
                           wasser=(15, 24, 36), park=(22, 32, 26), schrift=(118, 122, 128))
                nav_karte(c, 82, 50, 630, 302, pal, (40, 160, 255), 21, segoe(11), segoe(23, 'sb'), segoe(14), weiss, grau, (12, 13, 15), 6)
                status_liste(c, sp, 1, an, 640, 50, 958, 302, 'Fahrzeug', segoe(18, 'sl'), segoe(17), segoe(14, 'sb' if an else 'r'),
                             weiss, grau, dunkel, karte_col, trenn, (34, 36, 40))
            seite_fertig(c, sp, out, seite, an)
    return sp


# ================================================================= Porsche 911 GT2 RS (991.2) - PCM 4
def porsche_gt2(out):
    W, H = 768, 472
    sp = Spec(W, H, .8)
    weiss, grau, dunkel = (236, 237, 239), (146, 150, 156), (62, 64, 68)
    karte_col, trenn = (20, 21, 23), (40, 42, 45)
    kz = sp.schrift('gross', segoe(96, 'l'), '0123456789', out)
    kg = sp.schrift('gang', segoe(132, 'sb'), '0123456789NR', out)
    km = sp.schrift('klein', segoe(30, 'r'), '0123456789.', out)
    ku = sp.schrift('uhr', segoe(22, 'r'), '0123456789:', out)
    for seite in (0, 1):
        for an in (False, True):
            c = Canvas(W, H)
            c.grad(0, 0, W, H, (10, 10, 11), (2, 2, 3))
            c.grad(0, 0, W, 50, (52, 54, 58), (20, 21, 23))
            c.line([(0, 50), (W, 50)], (78, 80, 84), 1)
            c.text(W / 2, 33, 'SPORT CHRONO' if seite == 0 else 'NAVIGATION', segoe(19, 'sb'), weiss, 'ms')
            icon(c, 'signal', 30, 26, 16, grau)
            if not an:
                sp.feld(seite, 'uhr', ku, W - 20, 33, 'r', weiss)
            if seite == 0:
                c.rect(12, 62, 410, 462, fill=karte_col, r=4)
                cx, cy, r = 211, 268, 152
                seg_bogen(c, cx, cy, r, 135, 270, 40, 15, an, [(232, 233, 236), (255, 128, 0), (225, 30, 20)], (44, 45, 48))
                for k in range(9):
                    a = math.radians(135 + 270 * k / 8)
                    c.line([(cx + math.cos(a) * (r - 18), cy + math.sin(a) * (r - 18)), (cx + math.cos(a) * (r - 28), cy + math.sin(a) * (r - 28))], dunkel, 2)
                if not an:
                    sp.bogen_seg(0, cx, cy, r, 135, 270, 40, 15)
                    sp.feld(0, 'gang', kg, cx, cy + 46, 'c', weiss)
                    sp.feld(0, 'drehzahl', km, cx, 408, 'c', weiss)
                c.text(cx, 434, 'U/min', segoe(17, 'l'), grau, 'ms')
                c.rect(420, 62, 756, 250, fill=karte_col, r=4)
                c.text(438, 94, 'Geschwindigkeit', segoe(18), grau)
                if not an:
                    sp.feld(0, 'tempo', kz, 588, 206, 'c', weiss)
                c.text(588, 238, 'km/h', segoe(20, 'l'), grau, 'ms')
                for i, (art, name, farbe) in enumerate(LAMPEN):
                    x0 = 420 + (i % 2) * 171; y0 = 260 + (i // 2) * 104
                    feld_col = mix(farbe, karte_col, .82) if an else karte_col
                    c.rect(x0, y0, x0 + 165, y0 + 98, fill=feld_col, r=4)
                    icon(c, art, x0 + 82, y0 + 36, 30, farbe if an else dunkel, feld_col)
                    c.text(x0 + 82, y0 + 80, name, segoe(16), weiss if an else grau, 'ms')
                    if not an:
                        sp.lampe(0, art, x0 - 1, y0 - 1, x0 + 166, y0 + 99)
            else:
                pal = dict(grund=(20, 20, 21), block=(29, 29, 31), strasse=(50, 51, 54), haupt=(118, 112, 100), haupt_rand=(34, 33, 32),
                           wasser=(16, 24, 34), park=(23, 32, 25), schrift=(120, 122, 126))
                nav_karte(c, 12, 62, 478, 462, pal, (60, 165, 250), 34, segoe(11), segoe(24, 'sb'), segoe(15), weiss, grau, (12, 12, 13), 4)
                status_liste(c, sp, 1, an, 488, 62, 756, 462, 'Fahrzeug', segoe(19, 'sl'), segoe(17), segoe(14, 'sb' if an else 'r'),
                             weiss, grau, dunkel, karte_col, trenn, (36, 37, 40), rad=4)
            seite_fertig(c, sp, out, seite, an)
    return sp


# ================================================================= Mercedes S65 (W222) - COMAND
def mercedes_s65(out):
    W, H = 1024, 348
    sp = Spec(W, H, .8)
    weiss, grau, dunkel = (238, 242, 247), (150, 160, 172), (58, 66, 78)
    hellblau = (96, 196, 255)
    karte_col, trenn = (14, 19, 27), (34, 42, 54)
    kz = sp.schrift('gross', segoe(98, 'l'), '0123456789', out)
    kg = sp.schrift('gang', segoe(66, 'sl'), '0123456789NR', out)
    km = sp.schrift('klein', segoe(26, 'r'), '0123456789.', out)
    ku = sp.schrift('uhr', segoe(19, 'r'), '0123456789:', out)
    for an in (False, True):
        c = Canvas(W, H)
        c.grad(0, 0, W, H, (4, 6, 10), (8, 14, 24))
        c.glow(W * .5, 30, W * .5, 70, (22, 36, 58), .6)
        c.grad(0, 0, W, 44, (40, 44, 50), (12, 14, 18))
        c.line([(0, 44), (W, 44)], (70, 78, 90), 1)
        for i, t in enumerate(['Navi', 'Radio', 'Media', 'Telefon', 'Fahrzeug']):
            x = 120 + i * 170
            selected = t == 'Fahrzeug'
            if selected:
                c.glow(x, 44, 70, 10, hellblau, .55)
                c.line([(x - 52, 43), (x + 52, 43)], hellblau, 2)
            c.text(x, 29, t, segoe(19, 'r' if selected else 'l'), weiss if selected else grau, 'ms')
        if not an:
            sp.feld(0, 'uhr', ku, W - 18, 29, 'r', weiss)
        for i, t in enumerate(['AMG Performance', 'Motordaten', 'Assistenz', 'Komfort', 'Einstellungen']):
            y0 = 56 + i * 57
            if i == 0:
                c.grad(10, y0, 292, y0 + 50, (52, 78, 108), (22, 34, 50), r=3)
                c.rect(10, y0, 14, y0 + 50, fill=hellblau)
            else:
                c.line([(18, y0 - 4), (286, y0 - 4)], trenn, 1)
            c.text(30, y0 + 32, t, segoe(18, 'r' if i == 0 else 'l'), weiss if i == 0 else grau)
        c.rect(304, 56, 694, 338, fill=karte_col, r=3, outline=trenn)
        c.text(322, 86, 'Geschwindigkeit', segoe(16, 'l'), grau)
        if not an:
            sp.feld(0, 'tempo', kz, 444, 200, 'c', weiss)
        c.text(444, 232, 'km/h', segoe(18, 'l'), grau, 'ms')
        c.circle(612, 152, 56, outline=(70, 80, 94), w=2)
        c.arc(612, 152, 56, 200, 340, (200, 30, 40), 3)
        if not an:
            sp.feld(0, 'gang', kg, 612, 176, 'c', weiss)
        c.text(612, 232, 'Gang', segoe(16, 'l'), grau, 'ms')
        c.text(322, 278, 'Drehzahl', segoe(16, 'l'), grau)
        if not an:
            sp.feld(0, 'drehzahl', km, 616, 280, 'r', weiss)
        c.text(622, 280, 'U/min', segoe(15, 'l'), grau)
        seg_balken(c, 322, 294, 676, 318, 40, an, [(226, 232, 240), (245, 150, 40), (215, 25, 35)], (36, 44, 56))
        if not an:
            sp.balken_seg(0, 322, 292, 676, 320, 40)
        status_liste(c, sp, 0, an, 706, 56, 1014, 338, 'Licht', segoe(18, 'l'), segoe(17, 'l'), segoe(14, 'sb' if an else 'r'),
                     weiss, grau, dunkel, karte_col, trenn, (30, 38, 50), rad=3)
        seite_fertig(c, sp, out, 0, an)
    return sp


# ================================================================= BMW M8 - Kombiinstrument (echte Anzeige)
def bmw_m8_kombi(out, schild=None):
    """Hintergrund: Foto der echten M8-Anzeige im M-Modus (vom Projektinhaber geliefert,
    vorlagen/bmw-m8-tacho-vorlage.png, 768x512). Eingebrannte Werte (Gang P, Tempo 0, Uhr) werden
    ueberdeckt und live gesetzt; die beiden Drehzahlbalken fuellen sich live von 0 bis 8000."""
    src = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'vorlagen', 'bmw-m8-tacho-vorlage.png')).convert('RGB')
    X0, Y0, WS = 29, 142, 732                     # Ausschnitt, symmetrisch um die Anzeigemitte x = 395
    W, H = 1024, 444
    k = W / WS
    img = src.crop((X0, Y0, X0 + WS, Y0 + round(H / k))).resize((W, H), Image.LANCZOS).filter(ImageFilter.UnsharpMask(1.4, 70, 2))
    def P(x, y): return ((x - X0) * k, (y - Y0) * k)
    if schild == '5':                             # BMW M5: dieselbe Anzeige, Schriftzug M5 statt M8 (die 8 wird im selben Schriftbild zur 5)
        S8 = 8; x0, y0 = P(407.6, 197.6); x1, y1 = P(422.8, 208.2); w8, h8 = round((x1 - x0) * S8), round((y1 - y0) * S8)
        ImageDraw.Draw(img).rectangle([math.floor(x0) - 2, math.floor(y0) - 2, math.ceil(x1) + 2, math.ceil(y1) + 2], fill=(1, 1, 3))
        z = Image.new('L', (w8, h8), 0); dz = ImageDraw.Draw(z)
        t = h8 * .255; lx = w8 * .06; rx = w8 * .96; st = w8 * .26; mo = h8 * .37; f = h8 * .22
        o, u = h8 * .03, h8 * .97
        dz.polygon([(lx, o), (rx, o), (rx, o + t), (lx + st, o + t), (lx + st, mo), (rx - f, mo), (rx, mo + f), (rx, u - f), (rx - f, u),
                    (lx, u), (lx, u - t), (rx - st, u - t), (rx - st, mo + t), (lx, mo + t)], fill=255)
        z = z.resize((math.ceil(x1 - x0), math.ceil(y1 - y0)), Image.LANCZOS).filter(ImageFilter.GaussianBlur(.45))
        img.paste(Image.new('RGB', z.size, (246, 246, 248)), (round(x0), round(y0)), z)
    def R(x0, y0, x1, y1): return [round(v) for v in (*P(x0, y0), *P(x1, y1))]
    sp = Spec(W, H, .9)
    weiss = (244, 244, 244)
    kg = sp.schrift('gang', bahn(64, 'Bold'), '0123456789NRPD', out, stretch=1.3)
    kz = sp.schrift('tempo', bahn(40, 'Bold'), '0123456789', out, stretch=1.3)
    ku = sp.schrift('uhr', segoe(20, 'sb'), '0123456789:', out)
    # Balkenflaeche links (zwischen aeusserer und innerer Kontur), rechts gespiegelt an x = 395
    aussen = [(300, 68), (180, 225), (100, 315), (64, 405), (86, 500), (126, 600), (166, 690), (200, 772)]
    innen = [(268, 764), (240, 690), (205, 600), (176, 500), (166, 405), (190, 315), (246, 215), (326, 88)]
    links = [(220 + x / 4, 180 + y / 4) for x, y in aussen + innen]
    rechts = [(790 - x, y) for x, y in links]
    marken = [180 + y / 4 for y in (768, 683, 597, 500, 405, 317, 232, 158, 90)]   # 0..8 (x1000 U/min)
    maske = Image.new('L', (W * 3, H * 3), 0); dm = ImageDraw.Draw(maske)
    for poly in (links, rechts):
        dm.polygon([(P(x, y)[0] * 3, P(x, y)[1] * 3) for x, y in poly], fill=255)
    maske = maske.filter(ImageFilter.MinFilter(5)).resize((W, H), Image.LANCZOS)   # leicht nach innen: Kontur bleibt
    for an in (False, True):
        im = img.copy(); d = ImageDraw.Draw(im)
        for box in ((366, 256, 430, 302), (348, 311, 440, 344), (194, 387, 248, 408), (728, 356, 758, 386)):
            d.rectangle(R(*box), fill=(1, 1, 1))
        if not an:
            d.rectangle(R(0, 334, 53, 381), fill=(1, 1, 1))            # Lichtsymbole + gruener Schein
        # Balken: aus = dunkles Glas, an = rote Fuellung mit feinem Punktraster wie im Original
        if an:
            f = Image.new('RGB', (W, H)); px = f.load()
            for y in range(H):
                for x in range(W):
                    dot = .82 + .18 * (((x // 3) + (y // 3)) % 2)
                    px[x, y] = (round(214 * dot), round(30 * dot), round(24 * dot))
            im.paste(f, (0, 0), maske.point(lambda v: v * 235 // 255))
        else:
            im.paste(Image.new('RGB', (W, H), (20, 15, 17)), (0, 0), maske.point(lambda v: v * 240 // 255))
        im.save(f'{out}-s0{"-an" if an else ""}.png')
    sp.lines.append(f'seite 0 {os.path.basename(out)}-s0.png {os.path.basename(out)}-s0-an.png')
    for poly in (links, rechts):
        xs = [P(x, y)[0] for x, y in poly]; ys = [P(x, y)[1] for x, y in poly]
        sp.lines.append(f'saeule 0 {math.floor(min(xs)) - 2} {math.floor(min(ys)) - 2} {math.ceil(max(xs) - min(xs)) + 4} {math.ceil(max(ys) - min(ys)) + 4} 8 '
                        + ' '.join(f'{P(0, m)[1]:.1f}' for m in marken) + ' drehzahl 8000')
    sp.feld(0, 'gang', kg, P(395, 0)[0], P(0, 297.5)[1], 'c', weiss)
    sp.feld(0, 'tempo', kz, P(395, 0)[0], P(0, 339)[1], 'c', weiss)
    sp.feld(0, 'uhr', ku, P(198, 0)[0], P(0, 404)[1], 'l', weiss)
    sp.lampe(0, 'licht', *R(0, 334, 53, 381))
    return sp


def bmw_m5_kombi(out):
    return bmw_m8_kombi(out, '5')


def bmw_m5_mitte(out):
    """Mittelbildschirm des M5: die Sportanzeigen aus der Spender-Kabine (Bild 48 der bmw_m5_f90.glb) auf Deutsch.
    Uhr live (24 h), PS und Nm mit Zeigern aus der laufenden Motorleistung. Ausschnitt wie die Original-UVs (v .07 .. .92)."""
    src = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'vorlagen', 'bmw-m5-idrive-sportanzeigen.jpg')).convert('RGB')
    W, H = 1280, 544; k = W / 1600                              # Koordinaten unten in 1600er Ansicht des Bildes (1600 x 800)
    oben = .0701 * 800
    img = src.crop((0, round(.0701 * 512), 1024, round(.0701 * 512) + round(H * 1024 / W))).resize((W, H), Image.LANCZOS).filter(ImageFilter.UnsharpMask(1.2, 60, 2))
    def P(x, y): return (x * k, (y - oben) * k)
    d = ImageDraw.Draw(img)
    for x0, y0, x1, y1 in ((110, 104, 366, 162), (1292, 108, 1600, 162), (340, 612, 580, 676), (1045, 620, 1195, 684), (1226, 556, 1312, 604)):
        d.rectangle([*P(x0, y0), *P(x1, y1)], fill=(0, 0, 0))
    weiss = (236, 238, 242)
    def text(x, y, t, px, farbe, anker): d.text(P(x, y), t, font=ImageFont.truetype(FD + 'segoeui.ttf', round(px * k)), fill=farbe, anchor=anker)
    text(120, 150, 'Sportanzeigen', 44, (158, 182, 202), 'ls')
    text(470, 656, 'Leistung', 44, weiss, 'ms'); text(1106, 656, 'Drehmoment', 44, weiss, 'ms')
    text(1304, 598, '880', 42, weiss, 'rs')                     # Teilstriche alle 220 Nm: Skalenende 880 (Vorlage schrieb 830)
    sp = Spec(W, H, .85)
    ku = sp.schrift('uhr', segoe(round(46 * k), 'r'), '0123456789:', out)
    # Die Bildschirmflaeche ist ein leicht schiefes Viereck, der Rahmen deckt links/rechts ~2 % ab: Bild etwas einruecken
    q = .962; ox, oy = (1 - q) * W * .62, (1 - q) * H * .5
    rand = Image.new('RGB', (W, H)); rand.paste(img.resize((round(W * q), round(H * q)), Image.LANCZOS), (round(ox), round(oy))); img = rand
    def P(x, y): return (x * k * q + ox, (y - oben) * k * q + oy)
    img.save(f'{out}-s0.png'); img.save(f'{out}-s0-an.png')
    sp.lines.append(f'seite 0 {os.path.basename(out)}-s0.png {os.path.basename(out)}-s0-an.png')
    ux, uy = P(1576, 152); sp.feld(0, 'uhr', ku, ux, uy, 'r', weiss)
    R = 257 * k * q
    for wert, cx, ende in (('leistung', 470, 720), ('drehmoment', 1106, 880)):
        x, y = P(cx, 477)
        sp.lines.append(f'zeiger 0 {wert} {x:.1f} {y:.1f} {.60 * R:.1f} {.97 * R:.1f} 155.2 234 {ende} {11 * k:.1f} 232 34 26 0')
    return sp


# ================================================================= Porsche 911 GT2 RS (991.2) - Rundinstrumente
# Vorlage: flache Zifferblaetter des echten 991.2 GT2 RS (gaugefaces.com, schwarz, US-Ausfuehrung),
# vorlagen/gt2rs-zifferblaetter-gaugefaces-black-US.jpg (2500x2500). Koordinaten unten in Bildpixeln.
GT2Q = 2500 / 1932                                      # gemessen in der 1932er Ansicht
GT2_TACHO = (1167 * GT2Q, 905 * GT2Q)                   # Nadelachse Drehzahlmesser
_gt2_src = None


def gt2_vorlage():
    global _gt2_src
    if _gt2_src is None:
        im = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'vorlagen', 'gt2rs-zifferblaetter-gaugefaces-black-US.jpg')).convert('RGB')
        # Weisser Hintergrund, Nadelloecher und Fenster -> dunkel (wie das Gehaeuse dahinter)
        for x, y in ((10, 10), (1167, 905), (1167, 1003), (1167, 1160), (706, 1001), (706, 1180), (1557, 1067), (1517, 1177)):
            px = (round(x * GT2Q), round(y * GT2Q))
            if min(im.getpixel(px)) > 200:
                ImageDraw.floodfill(im, px, (8, 8, 9), thresh=70)
        _gt2_src = im
    return _gt2_src


def gt2_ausschnitt(cx, cy, R, N, tacho=False, ohne_tacho=0, fenster=()):
    """Quadrat um (cx, cy) mit Halbmass R (Bildpixel), rund maskiert, auf N x N.
    tacho: graues Druckbild -> schwarz (Tonwertspreizung). ohne_tacho: Radius um die Drehzahlmesserachse, der dunkel
    wird (Nachbar-Zifferblatt ragt hinein). fenster: Ausschnitte (Ansichtskoordinaten), deren helle Raender dunkel werden.
    Schatten des Produktfotos (graue Flaechen ohne Schrift in der Naehe) werden dunkel."""
    x0, y0 = round(cx - R), round(cy - R)
    src = gt2_vorlage().crop((x0, y0, round(cx + R), round(cy + R)))
    w = src.size[0]; px = src.load(); tx, ty = GT2_TACHO[0] - x0, GT2_TACHO[1] - y0
    boxen = [tuple(v * GT2Q - o for v, o in zip(bx, (x0, y0, x0, y0))) for bx in fenster]
    for y in range(w):
        for x in range(w):
            c = px[x, y]
            if tacho: c = tuple(max(0, min(255, round((v - 112) * 255 / 143))) for v in c)
            if ohne_tacho and (x - tx) ** 2 + (y - ty) ** 2 < ohne_tacho ** 2: c = (8, 8, 9)
            if max(c) - min(c) < 40 and max(c) > 100 and any(b0 <= x <= b2 and b1 <= y <= b3 for b0, b1, b2, b3 in boxen): c = (8, 8, 9)
            px[x, y] = c
    # Schrift/Skalen = hell oder farbig; graue Pixel nur in deren Naehe behalten (Kantenglaettung)
    tinte = Image.new('L', src.size, 0); tp = tinte.load()
    for y in range(w):
        for x in range(w):
            c = px[x, y]
            if max(c) > 200 or max(c) - min(c) > 60: tp[x, y] = 255
    tinte = tinte.filter(ImageFilter.MaxFilter(7)); tp = tinte.load()
    for y in range(w):
        for x in range(w):
            c = px[x, y]
            if (x - w / 2) ** 2 + (y - w / 2) ** 2 > (w / 2) ** 2: px[x, y] = (6, 6, 7); continue
            if tp[x, y] == 0 and max(c) - min(c) < 40 and max(c) > 30: px[x, y] = (8, 8, 9)
    return src.resize((N, N), Image.LANCZOS)


def zeiger_malen(img, cx, cy, r0, r1, winkel, breite, farbe, kappe):
    S2 = 4; W, H = img.size
    lay = Image.new('L', (W * S2, H * S2), 0); d = ImageDraw.Draw(lay)
    a = math.radians(winkel); dx, dy = math.cos(a), math.sin(a); nx, ny = -dy, dx
    p0 = (cx + dx * r0, cy + dy * r0); p1 = (cx + dx * r1, cy + dy * r1)
    pts = [(p0[0] + nx * breite / 2, p0[1] + ny * breite / 2), (p1[0] + nx * breite * .18, p1[1] + ny * breite * .18),
           (p1[0] - nx * breite * .18, p1[1] - ny * breite * .18), (p0[0] - nx * breite / 2, p0[1] - ny * breite / 2)]
    d.polygon([(x * S2, y * S2) for x, y in pts], fill=255)
    lay = lay.resize((W, H), Image.LANCZOS)
    img.paste(Image.new('RGB', (W, H), farbe), (0, 0), lay)
    k = Image.new('L', (W * S2, H * S2), 0)
    ImageDraw.Draw(k).ellipse([(cx - kappe) * S2, (cy - kappe) * S2, (cx + kappe) * S2, (cy + kappe) * S2], fill=255)
    img.paste(Image.new('RGB', (W, H), (38, 38, 40)), (0, 0), k.resize((W, H), Image.LANCZOS))


GT2_NADEL = (240, 88, 28)


def gt2_tacho(out):
    N = 320; R = 400; k = N / (2 * R)
    sp = Spec(N, N, .9)
    img = gt2_ausschnitt(*GT2_TACHO, R, N, tacho=True, fenster=((990, 1100, 1345, 1212),))
    def P(x, y): return ((x * GT2Q - GT2_TACHO[0]) * k + N / 2, (y * GT2Q - GT2_TACHO[1]) * k + N / 2)
    d = ImageDraw.Draw(img)
    gx, gy = P(1167, 1003); d.rectangle([gx - 15, gy - 19, gx + 15, gy + 19], fill=(6, 6, 7))      # Gang-Fenster
    img.save(f'{out}-s0.png'); img.save(f'{out}-s0-an.png')
    sp.lines.append(f'seite 0 {os.path.basename(out)}-s0.png {os.path.basename(out)}-s0-an.png')
    kg = sp.schrift('gang', bahn(30, 'SemiBold'), '0123456789NR', out)
    kz = sp.schrift('tempo', bahn(22, 'SemiBold'), '0123456789', out)
    sp.feld(0, 'gang', kg, gx, gy + 11, 'c', (242, 242, 242))
    bx, by = P(1167, 1158)
    sp.feld(0, 'tempo', kz, bx - 4, by + 8, 'r', (242, 242, 242))
    img2 = Image.open(f'{out}-s0.png'); ImageDraw.Draw(img2).text((bx + 2, by + 8), 'km/h', font=ImageFont.truetype(FD + 'bahnschrift.ttf', 11), fill=(170, 170, 170), anchor='ls')
    img2.save(f'{out}-s0.png'); img2.save(f'{out}-s0-an.png')
    # 0 bei 135 Grad, 8000 bei 405 Grad (Bildkoordinaten, im Uhrzeigersinn)
    sp.lines.append(f'zeiger 0 drehzahl {N / 2:.1f} {N / 2:.1f} {-34 * k:.1f} {335 * k:.1f} 135 270 8000 {14 * k:.1f} {GT2_NADEL[0]} {GT2_NADEL[1]} {GT2_NADEL[2]} {40 * k:.1f}')
    return sp


def gt2_speedo(out):
    N = 320; R = 315; c = (706 * GT2Q, 1001 * GT2Q); k = N / (2 * R)
    sp = Spec(N, N, .9)
    img = gt2_ausschnitt(*c, R, N, ohne_tacho=430, fenster=((555, 1135, 860, 1242),))
    img.save(f'{out}-s0.png'); img.save(f'{out}-s0-an.png')
    sp.lines.append(f'seite 0 {os.path.basename(out)}-s0.png {os.path.basename(out)}-s0-an.png')
    # mph-Skala: 0 bei 138 Grad, 250 mph (= 402 km/h) bei 304 Grad
    sp.lines.append(f'zeiger 0 tempo {N / 2:.1f} {N / 2:.1f} {-30 * k:.1f} {270 * k:.1f} 138 166 402 {13 * k:.1f} {GT2_NADEL[0]} {GT2_NADEL[1]} {GT2_NADEL[2]} {36 * k:.1f}')
    return sp


def gt2_rechts(out):
    N = 320; R = 304; c = (1535 * GT2Q, 1105 * GT2Q); k = N / (2 * R)
    sp = Spec(N, N, .9)
    img = gt2_ausschnitt(*c, R, N, ohne_tacho=470)
    # Aussenkante des Zifferblatts (heller Rand + Schatten im Produktfoto) abschneiden: Kreis um die Blattmitte
    m = Image.new('L', (N * 4, N * 4), 0); ImageDraw.Draw(m).ellipse([(155 - 133) * 4, (172 - 133) * 4, (155 + 133) * 4, (172 + 133) * 4], fill=255)
    dunkel = Image.new('RGB', (N, N), (6, 6, 7)); dunkel.paste(img, (0, 0), m.resize((N, N), Image.LANCZOS)); img = dunkel
    q = img.load()                                       # Rest des hellen Randes ganz rechts
    for y in range(N):
        for x in range(int(270 * N / 320), N):
            r_, g_, b_ = q[x, y]
            if max(r_, g_, b_) > 120 and max(r_, g_, b_) - min(r_, g_, b_) < 40: q[x, y] = (8, 8, 9)
    def P(x, y): return ((x * GT2Q - c[0]) * k + N / 2, (y * GT2Q - c[1]) * k + N / 2)
    # feste Nadeln: Kuehlmittel ~ 200 F (oben), Tank 3/4 (unten)
    ox, oy = P(1557, 1067); zeiger_malen(img, ox, oy, -14 * k, 92 * GT2Q * k, 320, 11 * k, GT2_NADEL, 26 * k)
    ux, uy = P(1517, 1177); zeiger_malen(img, ux, uy, -14 * k, 88 * GT2Q * k, 54, 11 * k, GT2_NADEL, 26 * k)
    img.save(f'{out}-s0.png'); img.save(f'{out}-s0-an.png')
    sp.lines.append(f'seite 0 {os.path.basename(out)}-s0.png {os.path.basename(out)}-s0-an.png')
    return sp


# ================================================================= Lamborghini Aventador SVJ - Kombiinstrument (Corsa)
def lamborghini_svj_kombi(out):
    """Hintergrund: das Corsa-Display aus dem Modell selbst (vorlagen/svj-kombi-modell.png = Textur "display" aus
    lamborghini_svj.glb, 2048x1024), es bleibt auf den Original-UVs (modelluv). Live wie beim echten SVJ: die
    Drehzahlsegmente leuchten bis zur aktuellen Drehzahl (0..10.000, ab 8.500 rot), der Gang gross und rot in der
    Mitte, die Geschwindigkeit vor "km/h". Bogen vermessen 27.11.2026: Mitte (1047,672), Segmente r 490..568,
    0 U/min bei -160 Grad, 10.000 bei -20 Grad (14 Grad je 1.000)."""
    src = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'vorlagen', 'svj-kombi-modell.png')).convert('RGB')
    cx, cy, a0, a1, rot = 1047.0, 672.0, -167.0, -13.0, -41.0
    an = src.copy(); pa = an.load(); ps = src.load()
    def gelb(p): return p[0] > 140 and p[1] > 120 and p[2] < 90
    # je Winkel: innere Zickzacklinie und aeussere Linie suchen, Segmente liegen dazwischen (die Linien sind keine
    # Kreise um die Mitte; links unten laeuft die aeussere Linie aus dem Bild -> dort bis zum schwarzen Rand)
    grenzen = {}
    for k in range(int((a1 - a0) * 8) + 1):
        a = a0 + k / 8; ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
        def px_(r):
            x, y = int(cx + r * ca), int(cy + r * sa)
            return ps[x, y] if 0 <= x < 2048 and 0 <= y < 1024 else (0, 0, 0)
        r = 400
        while r < 700 and not gelb(px_(r)): r += 1
        while r < 700 and gelb(px_(r)): r += 1
        ri = r
        while r < ri + 130 and not gelb(px_(r)): r += 1
        if r >= ri + 130: r = ri + 92                                      # keine aeussere Linie (links unten)
        grenzen[k] = (ri + 2, r - 2)
    for y in range(40, 680):
        for x in range(380, 1720):
            dx, dy = x + .5 - cx, y + .5 - cy; r = math.hypot(dx, dy)
            a = math.degrees(math.atan2(dy, dx))
            if a < a0 or a > a1: continue
            ri, ro = grenzen[round((a - a0) * 8)]
            if r < ri or r > ro: continue
            p = ps[x, y]; lum = (p[0] + p[1] + p[2]) / 3
            if gelb(p) or lum < 17: continue                               # Linien und Fugen bleiben
            t = min(1.0, (lum - 17) / 110)
            k = .78 + .3 * t                                               # ganzes Segment hell, Glasverlauf bleibt
            col = (255, 44, 34) if a >= rot else (255, 236, 178)
            pa[x, y] = tuple(min(255, round(c * k)) for c in col)
    W, H = 1024, 512
    aus = src.resize((W, H), Image.LANCZOS); ein = an.resize((W, H), Image.LANCZOS)
    aus.save(f'{out}-s0.png'); ein.save(f'{out}-s0-an.png')
    sp = Spec(W, H, .92)
    sp.lines.append('modelluv')
    kg = sp.schrift('gang', bahn(92, 'Bold'), '0123456789NRPD', out)
    kz = sp.schrift('tempo', bahn(24, 'Bold'), '0123456789', out)
    sp.lines.append(f'seite 0 {os.path.basename(out)}-s0.png {os.path.basename(out)}-s0-an.png')
    h = .5
    sp.bogen(0, cx * h, cy * h, 292, -160, 140, 40, 'drehzahl 10000')
    sp.feld(0, 'gang', kg, 1030 * h, 432 * h, 'c', (235, 31, 54))
    sp.feld(0, 'tempo', kz, 1424 * h, 722 * h, 'r', (238, 238, 238))
    return sp


# ---------------------------------------------------------------- Zusammensetzen (wie in C#)
def zusammensetzen(sp, ordner, seite, werte, lampen, anteil):
    base = {}; on = {}; fonts = {}
    for l in sp.lines:
        t = l.split()
        if t[0] == 'seite':
            base[int(t[1])] = Image.open(os.path.join(ordner, t[2])).convert('RGB')
            on[int(t[1])] = Image.open(os.path.join(ordner, t[3])).convert('RGB')
    img = base[seite].copy(); an = on[seite]
    for l in sp.lines:
        t = l.split()
        if t[0] in ('lampe', 'balken', 'bogen', 'feld') and int(t[1]) not in (seite, -1):
            continue
        if t[0] == 'lampe' and lampen.get(t[2]):
            x, y, w, h = map(int, t[3:7]); img.paste(an.crop((x, y, x + w, y + h)), (x, y))
        elif t[0] == 'balken':
            x, y, w, h, n = map(int, t[2:7]); f = math.floor(anteil * n) / n if n else anteil
            if f > 0: img.paste(an.crop((x, y, x + round(w * f), y + h)), (x, y))
        elif t[0] == 'zeiger':
            cx, cy, r0, r1, a0, sw, mx, br = map(float, t[3:11]); col = tuple(map(int, t[11:14])); kap = float(t[14])
            v = {'leistung': 430, 'drehmoment': 620}.get(t[2]) if t[2] in ('leistung', 'drehmoment') else float(werte['tempo']) if t[2] == 'tempo' else float(werte['drehzahl'].replace('.', ''))
            zeiger_malen(img, cx, cy, r0, r1, a0 + sw * min(1, v / mx), br, col, kap)
        elif t[0] == 'saeule':
            x, y, w, h, n = map(int, t[2:7]); ys = list(map(float, t[7:8 + n]))
            wert = min(1, float(werte[t[8 + n]].replace('.', '')) / float(t[9 + n])) if len(t) > 9 + n else anteil
            for yy in range(max(0, y), min(sp.H, y + h)):
                fy = 2.0
                for i in range(n):
                    if ys[i + 1] <= yy + .5 <= ys[i]: fy = (i + (ys[i] - yy - .5) / (ys[i] - ys[i + 1])) / n
                if yy + .5 > ys[0]: fy = 0
                if fy < wert:
                    for xx in range(max(0, x), min(sp.W, x + w)): img.putpixel((xx, yy), an.getpixel((xx, yy)))
        elif t[0] == 'bogen':
            x, y, w, h = map(int, t[2:6]); cx, cy, a0, sw = map(float, t[6:10]); n = int(t[10])
            wert = min(1, float(werte[t[11]].replace('.', '')) / float(t[12])) if len(t) > 12 else anteil
            f = math.floor(wert * n + 1e-4) / n if n else wert
            for yy in range(y, y + h):
                for xx in range(x, x + w):
                    ang = math.degrees(math.atan2(yy + .5 - cy, xx + .5 - cx))
                    a = (a0 - ang) % 360 / -sw if sw < 0 else (ang - a0) % 360 / sw
                    if a < f and 0 <= xx < sp.W and 0 <= yy < sp.H:
                        img.putpixel((xx, yy), an.getpixel((xx, yy)))
        elif t[0] == 'feld':
            k = int(t[3]); F = sp.fonts[k]; txt = werte[t[2]]
            x, top = int(t[4]), int(t[5]); col = tuple(map(int, t[7:10]))
            adv = [F['adv'][F['chars'].index(ch)] for ch in txt]
            cur = x - (sum(adv) if t[6] == 'r' else sum(adv) / 2 if t[6] == 'c' else 0)
            for ch, a in zip(txt, adv):
                i = F['chars'].index(ch)
                cell = F['img'].crop((i * F['cw'], 0, (i + 1) * F['cw'], F['ch']))
                layer = Image.new('RGB', cell.size, col)
                img.paste(layer, (round(cur) - 1, top), cell)
                cur += a
    return img


def drehzahl_text(rpm):
    return f'{rpm // 1000}.{rpm % 1000:03d}' if rpm >= 1000 else str(rpm)


if __name__ == '__main__':
    ziel = sys.argv[1]; os.makedirs(ziel, exist_ok=True)
    autos = {'bmw_m8_f92': bmw_m8, 'porsche_911_gt3_rs_992': porsche_gt3, 'porsche_911_gt2_rs': porsche_gt2, 'mercedes_s65_w222': mercedes_s65, 'bmw_m8_f92-kombi': bmw_m8_kombi, 'bmw_m5_f90-kombi': bmw_m5_kombi, 'bmw_m5_f90-mitte': bmw_m5_mitte, 'porsche_911_gt2_rs-tacho': gt2_tacho, 'porsche_911_gt2_rs-speedo': gt2_speedo, 'porsche_911_gt2_rs-rechts': gt2_rechts, 'lamborghini_svj-kombi': lamborghini_svj_kombi}
    if len(sys.argv) > 3:
        autos = {k: v for k, v in autos.items() if k in sys.argv[3].split(',')}
    for ident, fn in autos.items():
        out = os.path.join(ziel, ident)
        sp = fn(out)
        for F in sp.fonts:
            F['img'].save(F['file'])
        open(out + '-bildschirm.txt', 'w', encoding='utf-8').write('\n'.join(sp.lines) + '\n')
        if len(sys.argv) > 2:
            vz = sys.argv[2]; os.makedirs(vz, exist_ok=True)
            seiten = sorted({int(l.split()[1]) for l in sp.lines if l.startswith('seite')})
            for s_ in seiten:
                for name, w, lam, f in (('stand', dict(tempo='0', drehzahl=drehzahl_text(800), gang='N', uhr='21:47'), {}, .1),
                                        ('fahrt', dict(tempo='127', drehzahl=drehzahl_text(5400), gang='4', uhr='21:47'), dict(licht=1, bremse=0, fern=0, warn=0), .72)):
                    zusammensetzen(sp, ziel, s_, w, lam, f).save(os.path.join(vz, f'{ident}-s{s_}-{name}.png'))
        print(ident, 'fertig')
