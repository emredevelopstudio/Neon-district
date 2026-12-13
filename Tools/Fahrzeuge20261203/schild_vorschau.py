"""Vorschau des NEONDISTRICT-Kennzeichens (gleiche Rechnung wie NeonPlates.cs, nur in Python zum schnellen Abstimmen).
py -3.12 schild_vorschau.py <out.png>"""
import math, sys
import numpy as np
from PIL import Image

W, H = 1024, 216            # 520 x 110 mm
MM = W / 520.0
TEXT = "NDU"
CAP = 75.0                  # Schrifthoehe mm (wie ein echtes Kennzeichen)
STROKE = .13                # Strichstaerke / Schrifthoehe
GAP = .22                   # Buchstabenabstand / Schrifthoehe
WID = {"N": .56, "D": .58, "U": .56, "E": .50, "O": .60, "I": 0.0, "S": .56, "T": .58, "R": .58, "C": .56}


def arc(cx, cy, rx, ry, a0, a1, n=20):
    return [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


def glyph(c, w):
    """Mittellinien im Feld x 0..w, y 0..1 (y nach oben)."""
    r = min(w * .5, .5)
    if c == "N": return [[(0, 0), (0, 1), (w, 0), (w, 1)]]
    if c == "E": return [[(w, 1), (0, 1), (0, 0), (w, 0)], [(0, .52), (w * .86, .52)]]
    if c == "I": return [[(0, 0), (0, 1)]]
    if c == "U": return [[(0, 1), (0, r)] + arc(w * .5, r, w * .5, r, 180, 360) + [(w, 1)]]
    if c == "T": return [[(0, 1), (w, 1)], [(w * .5, 1), (w * .5, 0)]]
    if c == "O": return [arc(w * .5, 1 - r, w * .5, r, 0, 180) + arc(w * .5, r, w * .5, r, 180, 360) + [(w, 1 - r)]]
    if c == "C": return [arc(w * .5, 1 - r, w * .5, r, 28, 180) + arc(w * .5, r, w * .5, r, 180, 332)]
    if c == "D":
        k = w * .48
        return [[(0, 0), (0, 1), (w - k, 1)] + arc(w - k, 1 - k * 1.05, k, k * 1.05, 90, 0) + arc(w - k, k * 1.05, k, k * 1.05, 0, -90) + [(0, 0)]]
    if c == "R":
        k = .26
        return [[(0, 0), (0, 1), (w * .55, 1)] + arc(w * .55, 1 - k, w * .45, k, 90, -90) + [(0, 1 - 2 * k)], [(w * .42, 1 - 2 * k), (w, 0)]]
    if c == "S":
        ry = .25
        top = arc(w * .5, 1 - ry, w * .5, ry, 22, 270, 28)
        bot = arc(w * .5, ry, w * .5, ry, 90, -158, 28)
        # gemeinsamer Mittelpunkt (w/2, .5): die Schraege der Mitte entsteht aus beiden Boegen
        return [top + bot[1:]]
    raise KeyError(c)


def segments():
    cap = CAP * MM; t = STROKE * cap
    total = sum(WID[c] * cap for c in TEXT) + GAP * cap * (len(TEXT) - 1) + t * len(TEXT)
    x = (W - total) * .5 + t * .5
    y0 = (H - cap) * .5 + t * .5; hh = cap - t
    segs = []
    for c in TEXT:
        w = WID[c] * cap
        for line in glyph(c, WID[c]):
            pts = [(x + px * cap, y0 + py * hh) for px, py in line]
            segs += [(pts[i], pts[i + 1]) for i in range(len(pts) - 1)]
        x += w + t + GAP * cap
    return segs, t


def main():
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32) + .5
    segs, t = segments()
    d = np.full((H, W), 1e9, np.float32)
    for (ax, ay), (bx, by) in segs:
        dx, dy = bx - ax, by - ay; ll = dx * dx + dy * dy or 1e-9
        h = np.clip(((xx - ax) * dx + (yy - ay) * dy) / ll, 0, 1)
        d = np.minimum(d, np.hypot(xx - ax - h * dx, yy - ay - h * dy))
    ink = np.clip(t * .5 - d + .5, 0, 1)
    # Schildrand: abgerundetes Rechteck (Alpha), schwarze Randlinie 3 mm innen
    def rrect(inset, rad):
        hx, hy = W * .5 - inset, H * .5 - inset
        qx = np.abs(xx - W * .5) - (hx - rad); qy = np.abs(yy - H * .5) - (hy - rad)
        return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - rad
    edge = rrect(0, 9 * MM)
    alpha = np.clip(.5 - edge, 0, 1)
    frame = rrect(4.2 * MM, 6 * MM)
    rim = np.clip(1.7 * MM - np.abs(frame) + .5, 0, 1)
    ink = np.maximum(ink, rim)
    white, black = .90, .04
    v = white + (black - white) * ink
    rgb = np.stack([v, v * .995, v * .985], -1)
    img = np.concatenate([rgb, alpha[..., None]], -1)
    Image.fromarray((img * 255 + .5).astype(np.uint8)[::-1], "RGBA").save(sys.argv[1])


main()
