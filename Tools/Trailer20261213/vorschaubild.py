"""YouTube-Vorschaubild (1280x720) aus einem Trailer-Bild: Farblook, Neon-Schriftzug, "OFFIZIELLER TRAILER".
python vorschaubild.py <bild.jpg> <aus.jpg>"""
import sys, pathlib
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

FONT = "C:/Windows/Fonts/bahnschrift.ttf"
W, H = 1280, 720
img = Image.open(sys.argv[1]).convert("RGB").resize((W, H), Image.LANCZOS)
x = np.asarray(img, np.float32) / 255
x = x + .22 * (x * x * (3 - 2 * x) - x)
luma = x @ np.array([.2126, .7152, .0722], np.float32)
x = luma[..., None] + (x - luma[..., None]) * 1.25
# links dunkler fuer die Schrift
ramp = np.clip(np.linspace(.35, 1.1, W), 0, 1)[None, :, None]
x = np.clip(x * ramp * 1.08, 0, 1)
base = Image.fromarray((x * 255).astype(np.uint8))


def font(px, variant):
    f = ImageFont.truetype(FONT, px)
    f.set_variation_by_name(variant)
    return f


def neon(base, text, px, variant, pos, color, spacing):
    layer = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(layer)
    f = font(px, variant)
    xx = pos[0]
    for c in text:
        d.text((xx, pos[1]), c, font=f, fill=255, anchor="ls")
        xx += f.getlength(c) + spacing * px
    a = np.asarray(layer, np.float32)[..., None] / 255
    g1 = np.asarray(layer.filter(ImageFilter.GaussianBlur(px * .12)), np.float32)[..., None] / 255
    g2 = np.asarray(layer.filter(ImageFilter.GaussianBlur(px * .5)), np.float32)[..., None] / 255
    b = np.asarray(base, np.float32) / 255
    c = np.array(color, np.float32) / 255
    b = b + (g1 * 1.6 + g2 * 1.0) * c
    b = b * (1 - a) + a * (0.85 + .15 * c)
    return Image.fromarray((np.clip(b, 0, 1) * 255).astype(np.uint8))


out = neon(base, "NEON", 190, "Bold Condensed", (60, 300), (255, 30, 170), .04)
out = neon(out, "DISTRICT", 96, "Bold Condensed", (66, 400), (30, 210, 255), .25)
d = ImageDraw.Draw(out)
f = font(40, "SemiBold SemiCondensed")
d.rectangle((66, 440, 66 + f.getlength("OFFIZIELLER TRAILER") + 36, 498), fill=(255, 30, 170))
d.text((84, 482), "OFFIZIELLER TRAILER", font=f, fill=(255, 255, 255), anchor="ls")
out.save(sys.argv[2], quality=92)
print(sys.argv[2])
