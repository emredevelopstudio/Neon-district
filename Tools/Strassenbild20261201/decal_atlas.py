"""Road/facade decal atlas for NeonRoadDecals (2048 x 2048, 4 x 4 tiles of 512 px, RGBA).

decal_atlas.py <download folder> <out.png>

Tiles (row-major from the top-left; the runtime uses the same numbering):
  0-4  manhole covers / gully grate (ambientCG ManholeCover001, 002, 003, 005, 009)
  5    asphalt repair patch (ambientCG AsphaltDamage001, darkened)
  6-8  lane arrows straight / left+straight / left (ambientCG RoadLines013, 014, 012)
  9    chewing gum spots (ambientCG ChewingGum001)
  10   oil stain, round           (generated)
  11   oil drip trail             (generated)
  12   tyre skid marks, two bands (generated)
  13   crack network              (generated)
  14   wall-base grime band       (ambientCG Leaking004)
  15   wall drip streak           (ambientCG Leaking006)
All ambientCG sources are CC0 1.0 (https://ambientcg.com).
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

src, out = Path(sys.argv[1]), Path(sys.argv[2])
T = 512
atlas = np.zeros((4 * T, 4 * T, 4), np.float32)
rng = np.random.default_rng(20261201)


def acg(asset, tone=1.0):
    base = src / f"acg-{asset}" / "extracted" / f"{asset}_1K-PNG_"
    c = Image.open(str(base) + "Color.png").convert("RGB").resize((T, T), Image.LANCZOS)
    a = Image.open(str(base) + "Opacity.png").convert("L").resize((T, T), Image.LANCZOS)
    rgb = np.asarray(c, np.float32) / 255 * tone
    return np.dstack([rgb, np.asarray(a, np.float32) / 255])


def noise(scale, octaves=4):
    acc = np.zeros((T, T), np.float32); amp = 1.0; total = 0.0
    for o in range(octaves):
        n = max(2, int(scale * 2 ** o))
        small = rng.random((n, n)).astype(np.float32)
        acc += amp * np.asarray(Image.fromarray(small).resize((T, T), Image.BICUBIC), np.float32)
        total += amp; amp *= .5
    return acc / total


yy, xx = np.mgrid[0:T, 0:T].astype(np.float32) / (T - 1) * 2 - 1


def oil_round():
    r = np.sqrt(xx ** 2 + yy ** 2) + (noise(3) - .5) * .55
    a = np.clip((.78 - r) / .25, 0, 1) * (.55 + .45 * noise(10)) * .82
    tint = np.dstack([np.full((T, T), .035), np.full((T, T), .033), np.full((T, T), .04)]) * (.8 + .4 * noise(6))[..., None]
    return np.dstack([tint, a])


def oil_trail():
    w = .20 + .08 * noise(4)
    a = np.clip((w - np.abs(xx + .1 * np.sin(yy * 3))) / .08, 0, 1) * np.clip((.95 - np.abs(yy)) / .2, 0, 1)
    a *= (.5 + .5 * noise(12)) * .7
    for _ in range(5):
        cx, cy, rr = rng.uniform(-.25, .25), rng.uniform(-.8, .8), rng.uniform(.06, .16)
        a = np.maximum(a, np.clip((rr - np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)) / .05, 0, 1) * .65)
    tint = np.dstack([np.full((T, T), .03), np.full((T, T), .03), np.full((T, T), .034)])
    return np.dstack([tint, a])


def skid():
    a = np.zeros((T, T), np.float32)
    for offset in (-.42, .42):
        centre = offset + .12 * yy ** 2           # slight curve through the bend
        d = np.abs(xx - centre)
        band = np.clip((.15 - d) / .05, 0, 1)
        stripes = .65 + .35 * np.asarray(Image.fromarray(rng.random((T // 4, 6)).astype(np.float32)).resize((T, T), Image.BILINEAR), np.float32)
        a = np.maximum(a, band * stripes)
    a *= np.clip((1 - np.abs(yy)) / .35, 0, 1) * (.75 + .25 * noise(8)) * .78
    tint = np.full((T, T, 3), .018, np.float32)
    return np.dstack([tint, a])


def cracks():
    img = Image.new("L", (T, T), 0)
    from PIL import ImageDraw
    d = ImageDraw.Draw(img)
    for _ in range(9):
        x, y = rng.uniform(.1, .9) * T, rng.uniform(.1, .9) * T
        angle = rng.uniform(0, 2 * np.pi)
        width = rng.integers(2, 5)
        for step in range(rng.integers(12, 30)):
            angle += rng.normal(0, .45)
            nx, ny = x + np.cos(angle) * 14, y + np.sin(angle) * 14
            d.line([(x, y), (nx, ny)], fill=255, width=int(width))
            if rng.random() < .12:
                bx, by, ba = nx, ny, angle + rng.choice([-1, 1]) * rng.uniform(.6, 1.3)
                for _ in range(rng.integers(3, 9)):
                    ex, ey = bx + np.cos(ba) * 12, by + np.sin(ba) * 12
                    d.line([(bx, by), (ex, ey)], fill=200, width=max(1, int(width) - 1)); bx, by = ex, ey; ba += rng.normal(0, .5)
            x, y = nx, ny
            width = max(1, width - (1 if rng.random() < .1 else 0))
    a = np.asarray(img.filter(ImageFilter.GaussianBlur(.9)), np.float32) / 255
    halo = np.asarray(img.filter(ImageFilter.GaussianBlur(6)), np.float32) / 255
    a = np.clip(a * .9 + halo * .35, 0, 1) * np.clip((1 - np.sqrt(xx ** 2 + yy ** 2)) / .25, 0, 1)
    tint = np.full((T, T, 3), .02, np.float32)
    return np.dstack([tint, a])


def wall(asset, tone):
    t = acg(asset, tone)
    t[..., 3] *= .85
    return t


tiles = [acg("ManholeCover001", .85), acg("ManholeCover002", .85), acg("ManholeCover003", .85), acg("ManholeCover005", .85), acg("ManholeCover009", .85),
         acg("AsphaltDamage001", .42), acg("RoadLines013", .88), acg("RoadLines014", .88), acg("RoadLines012", .88), acg("ChewingGum001", .9),
         oil_round(), oil_trail(), skid(), cracks(), wall("Leaking004", .8), wall("Leaking006", .8)]
for i, tile in enumerate(tiles):
    r, c = divmod(i, 4)
    # A 4 px transparent border keeps bilinear filtering and mips from bleeding into neighbours.
    tile = tile.copy(); tile[:4, :, 3] = 0; tile[-4:, :, 3] = 0; tile[:, :4, 3] = 0; tile[:, -4:, 3] = 0
    atlas[r * T:(r + 1) * T, c * T:(c + 1) * T] = tile
out.parent.mkdir(parents=True, exist_ok=True)
Image.fromarray(np.clip(atlas * 255 + .5, 0, 255).astype(np.uint8), "RGBA").save(out, optimize=True)
print("atlas", out, out.stat().st_size // 1024, "KB")
