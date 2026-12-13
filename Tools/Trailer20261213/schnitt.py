"""Schneidet den Trailer aus den Takes (plan.py): Farblook, Bloom, Vignette, Korn, 2:1-Balken, Titel, Logo.
python schnitt.py <take-ordner> <ton.wav> <aus.mp4> [--vorschau] [--von T --bis T]
Bilder: <take-ordner>/<take>/fNNNNN.jpg (30 fps). Vorschau-Takes (jedes 10. Bild) gehen auch: es nimmt das
naechste vorhandene Bild. Ausgabe H.264 High, yuv420p, AAC 48 kHz (fuer YouTube), Groesse wie die Takes."""
import sys, pathlib, subprocess, functools, random
from multiprocessing import Pool
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import plan

FONT = "C:/Windows/Fonts/bahnschrift.ttf"
args = sys.argv[1:]
ROOT, AUDIO, OUT = pathlib.Path(args[0]), args[1], args[2]
PREVIEW = "--vorschau" in args
T0 = float(args[args.index("--von") + 1]) if "--von" in args else 0.0
T1 = float(args[args.index("--bis") + 1]) if "--bis" in args else plan.LENGTH


@functools.lru_cache(maxsize=None)
def frames(take):
    return sorted(int(f.stem[1:]) for f in (ROOT / take).glob("f*.jpg"))


def load(take, index):
    have = frames(take)
    if not have:
        return None
    k = min(have, key=lambda n: abs(n - index)) if PREVIEW else min(max(index, have[0]), have[-1])
    return np.asarray(Image.open(ROOT / take / f"f{k:05d}.jpg").convert("RGB"), np.float32) / 255.0


def size():
    for s in plan.SHOTS:
        if s[1] and frames(s[1]):
            return Image.open(ROOT / s[1] / f"f{frames(s[1])[0]:05d}.jpg").size
    raise SystemExit("keine Bilder")


W, H = size()
BAR = round(H / 2 - W / 4)   # 2:1
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
VIGNETTE = (1 - .32 * (((xx - W / 2) / (W / 2)) ** 2 + ((yy - H / 2) / (H / 2)) ** 2) ** 1.4).clip(.55, 1)[..., None]
rng = np.random.default_rng(7)
GRAIN = [rng.normal(0, .011, (H, W, 1)).astype(np.float32) for _ in range(6)]


def grade(x):
    x = x + .2 * (x * x * (3 - 2 * x) - x)                                     # Kontrast-S-Kurve
    luma = x @ np.array([.2126, .7152, .0722], np.float32)
    x = luma[..., None] + (x - luma[..., None]) * 1.16                          # Farbe +16 %
    shadow = np.clip(1 - luma * 2.4, 0, 1)[..., None]
    light = np.clip((luma - .55) * 2.2, 0, 1)[..., None]
    x = x + shadow * np.array([-.014, .006, .026], np.float32) + light * np.array([.03, .012, -.022], np.float32)
    # Bloom: helle Lichter (Neon, Lampen, Scheinwerfer) leuchten weich aus
    small = Image.fromarray((np.clip(x, 0, 1) * 255).astype(np.uint8)).resize((W // 4, H // 4), Image.BILINEAR)
    s = np.asarray(small, np.float32) / 255
    s = np.clip(s - .62, 0, 1) * 1.6
    glow = Image.fromarray((np.clip(s, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(10)).resize((W, H), Image.BILINEAR)
    x = x + np.asarray(glow, np.float32) / 255 * np.array([.55, .5, .6], np.float32)
    return x


def shaken(img, amount, T):
    if not amount:
        return img
    # weiche Zufallsbewegung (Kamera am Auto), 2 % Zoom damit keine Raender sichtbar werden
    k = int(T * 60)
    r = random.Random(k // 2)
    dx = (r.random() - .5) * 2 * amount * W * .006
    dy = (r.random() - .5) * 2 * amount * H * .006
    im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8))
    z = 1.025
    cw, ch = W / z, H / z
    left, top = (W - cw) / 2 + dx, (H - ch) / 2 + dy
    im = im.transform((W, H), Image.EXTENT, (left, top, left + cw, top + ch), Image.BICUBIC)
    return np.asarray(im, np.float32) / 255


def font(px, variant="SemiBold Condensed"):
    f = ImageFont.truetype(FONT, px)
    f.set_variation_by_name(variant)
    return f


def text_layer(text, px, tracking, variant, glow_color, alpha, y_center, rgb_split=0.0, neon=0.0):
    f = font(px, variant)
    widths = [f.getlength(c) for c in text]
    total = sum(widths) + tracking * px * (len(text) - 1)
    layer = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(layer)
    x = (W - total) / 2
    for c, w in zip(text, widths):
        d.text((x, y_center), c, font=f, fill=255, anchor="lm")
        x += w + tracking * px
    core = np.asarray(layer, np.float32) / 255 * alpha
    glow = np.asarray(layer.filter(ImageFilter.GaussianBlur(px * .35)), np.float32) / 255 * alpha
    if neon:   # Leuchtroehre: enger heller Schein plus weiter Hof
        glow = glow * (1 + neon) + np.asarray(layer.filter(ImageFilter.GaussianBlur(px * 1.1)), np.float32) / 255 * alpha * neon
    out = {"core": core, "glow": glow, "color": np.array(glow_color, np.float32) / 255, "split": rgb_split}
    return out


def apply_text(x, t):
    x = x * (1 - t["glow"][..., None] * .35) + t["glow"][..., None] * t["color"] * 1.1
    core = t["core"][..., None]
    if t["split"]:
        sh = max(1, int(t["split"] * W * .006))
        red = np.roll(t["core"], sh, axis=1)[..., None]
        cyan = np.roll(t["core"], -sh, axis=1)[..., None]
        x = x + red * np.array([.9, 0, .2], np.float32) * .8 + cyan * np.array([0, .7, .9], np.float32) * .8
    return x * (1 - core) + core * np.array([1, 1, 1], np.float32)


def titles(x, T):
    for a, b, text, kind in plan.TITLES:
        if not (a <= T < b):
            continue
        u = (T - a) / (b - a)
        if kind == "karte":
            alpha = min(1, (T - a) / .35, (b - T) / .4)
            t = text_layer(text, int(H * .052), .12 + .1 * u, "SemiBold SemiCondensed", (60, 200, 255), alpha, H * .5)
        else:
            alpha = min(1, (T - a) / .08, (b - T) / .25)
            t = text_layer(text, int(H * .11), .06 + .05 * u, "Bold Condensed", (255, 40, 160), alpha, H * .5,
                           rgb_split=max(0, 1 - (T - a) / .3) * 3)
        x = apply_text(x * (1 - .25 * alpha), t)
    return x


@functools.lru_cache(maxsize=2)
def logo_background():
    i = plan.shot_at(plan.LOGO - .01)
    T, take, offset, _ = plan.SHOTS[i]
    img = load(take, round((offset + plan.LOGO - .01 - T) * plan.FPS))
    im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(W * .012))
    return np.asarray(im, np.float32) / 255


def logo(T):
    u = T - plan.LOGO
    bg = logo_background() * max(.12, 1 - u / .6) * .55
    # Neonroehren: an, aus, flackern, dann ruhig (Muster je 1/30 s)
    pattern = [1, 0, 0, 1, 1, 0, 1, 0, 0, 0, 1, 1, 1, 0, 1]
    k = int(u * plan.FPS)
    on = pattern[k] if k < len(pattern) else 1
    buzz = .94 + .06 * np.sin(u * 37) if k >= len(pattern) else 1
    fade = min(1, (plan.LENGTH - T) / 1.2)
    x = bg * fade
    if on:
        a = buzz * fade
        x = apply_text(x, text_layer("NEON", int(H * .2), .08, "Bold Condensed", (255, 30, 170), a, H * .41, neon=1.0))
        x = apply_text(x, text_layer("DISTRICT", int(H * .095), .42, "SemiBold Condensed", (30, 210, 255), a, H * .575, neon=.8))
    if u > 1.4:
        tag = min(1, (u - 1.4) / .6) * fade
        x = apply_text(x, text_layer(plan.TAGLINE, int(H * .028), .22, "SemiLight SemiCondensed", (120, 120, 160), tag * .9, H * .69))
    return x


def flash_amount(T):
    v = 0
    for start, _, _, opt in plan.SHOTS:
        if "flash" in opt and 0 <= T - start < .2:
            v = max(v, opt["flash"] * (1 - (T - start) / .2) ** 2 * .75)
    return v


def render(n):
    T = T0 + n / plan.FPS
    if T >= plan.LOGO:
        x = logo(T)
    else:
        i = plan.shot_at(T)
        start, take, offset, opt = plan.SHOTS[i]
        img = load(take, round((offset + T - start) * plan.FPS))
        if img is None:
            img = np.zeros((H, W, 3), np.float32)
        x = grade(shaken(img, opt.get("shake", 0), T))
        if "fade_in" in opt:
            x = x * min(1, (T - start) / opt["fade_in"])
        x = titles(x, T)
        x = x + flash_amount(T)
    x = x * VIGNETTE + GRAIN[n % len(GRAIN)]
    out = (np.clip(x, 0, 1) * 255 + .5).astype(np.uint8)
    out[:BAR] = 0
    out[H - BAR:] = 0
    return out.tobytes()


if __name__ == "__main__":
    count = int(round((T1 - T0) * plan.FPS))
    crf = "22" if PREVIEW else "16"
    cmd = ["ffmpeg", "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}", "-r", str(plan.FPS), "-i", "-",
           "-ss", str(T0), "-i", AUDIO, "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-preset", "slow", "-crf", crf,
           "-profile:v", "high", "-pix_fmt", "yuv420p", "-bf", "2", "-g", "15", "-c:a", "aac", "-strict", "-2", "-b:a", "320k",
           "-ar", "48000", "-shortest", "-movflags", "+faststart", OUT]
    enc = subprocess.Popen(cmd, stdin=subprocess.PIPE)
    with Pool(8) as pool:
        for k, data in enumerate(pool.imap(render, range(count), chunksize=4)):
            enc.stdin.write(data)
            if k % 150 == 0:
                print(f"{k}/{count}", flush=True)
    enc.stdin.close()
    enc.wait()
    print("fertig", OUT, enc.returncode)
