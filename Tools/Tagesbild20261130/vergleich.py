"""Side-by-side 1080p comparisons and simple image checks.

vergleich.py pair <before.png> <after.png> <out.jpg> [left label] [right label]
vergleich.py sheet <out.jpg> <img> [<img> ...]          contact sheet, 3 columns
vergleich.py stats <img> [x0 y0 x1 y1]                  dark/bright share and error magenta
"""
from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont


def font(size):
    try:
        return ImageFont.truetype("arial.ttf", size)
    except OSError:
        return ImageFont.load_default()


def label(image, text):
    draw = ImageDraw.Draw(image)
    f = font(34)
    box = draw.textbbox((0, 0), text, font=f)
    draw.rectangle((0, 0, box[2] + 36, box[3] + 30), fill=(0, 0, 0))
    draw.text((18, 12), text, font=f, fill=(255, 235, 120))


def stats(path, region=None):
    a = np.asarray(Image.open(path).convert("RGB")).astype(np.int32)
    if region:
        x0, y0, x1, y1 = region
        a = a[y0:y1, x0:x1]
    luma = (a * np.array([.2126, .7152, .0722])).sum(axis=2)
    magenta = ((a[..., 0] > 240) & (a[..., 1] < 20) & (a[..., 2] > 240)).sum()
    return dict(median=float(np.median(luma)), black=float((a.max(axis=2) == 0).mean() * 100), below8=float((luma < 8).mean() * 100),
                below16=float((luma < 16).mean() * 100), above247=float((luma > 247).mean() * 100), magenta=int(magenta),
                mean=[float(x) for x in a.reshape(-1, 3).mean(axis=0)])


if __name__ == "__main__":
    mode = sys.argv[1]
    if mode == "pair":
        before, after, out = Image.open(sys.argv[2]).convert("RGB"), Image.open(sys.argv[3]).convert("RGB"), Path(sys.argv[4])
        sheet = Image.new("RGB", (before.width + after.width + 12, max(before.height, after.height)), (0, 0, 0))
        label(before, sys.argv[5] if len(sys.argv) > 5 else "Vorher")
        label(after, sys.argv[6] if len(sys.argv) > 6 else "Nachher")
        sheet.paste(before, (0, 0)); sheet.paste(after, (before.width + 12, 0))
        out.parent.mkdir(parents=True, exist_ok=True)
        sheet.save(out, quality=93)
    elif mode == "sheet":
        out = Path(sys.argv[2]); files = sys.argv[3:]
        columns = 3; w, h = 640, 360
        rows = (len(files) + columns - 1) // columns
        sheet = Image.new("RGB", (columns * w, rows * h), (0, 0, 0))
        for i, name in enumerate(files):
            tile = Image.open(name).convert("RGB").resize((w, h), Image.LANCZOS)
            draw = ImageDraw.Draw(tile); f = font(15)
            text = Path(name).stem
            draw.rectangle((0, 0, draw.textlength(text, font=f) + 10, 20), fill=(0, 0, 0)); draw.text((4, 2), text, font=f, fill=(255, 235, 120))
            sheet.paste(tile, ((i % columns) * w, (i // columns) * h))
        sheet.save(out, quality=90)
    else:
        region = [int(x) for x in sys.argv[3:7]] if len(sys.argv) >= 7 else None
        print(sys.argv[2], stats(sys.argv[2], region))
