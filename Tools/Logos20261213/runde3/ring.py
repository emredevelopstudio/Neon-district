# Reference implementation of the NeonNoBadges ring smear (stored-image coords, y down) + quiet-angle finder.
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
def load(f): return np.asarray(Image.open(f).convert('RGBA')).astype(np.float32) / 255.0
def quiet_angle(img, cu, cv, r0, r1):
    h, w = img.shape[:2]; lum = img[..., :3].mean(2)
    rs = np.linspace(r0, r1, 24); best = None
    profiles = []
    for deg in range(0, 360, 2):
        a = np.radians(deg); xs = np.clip((cu + rs * np.cos(a)) * w, 0, w - 1).astype(int); ys = np.clip((cv * h + rs * w * np.sin(a)), 0, h - 1).astype(int)
        profiles.append(lum[ys, xs])
    P = np.array(profiles); med = np.median(P, 0); dev = np.abs(P - med).mean(1)
    # smooth over neighbours so a single clean ray between letters does not win
    dev = np.convolve(np.r_[dev[-3:], dev, dev[:3]], np.ones(7) / 7, 'valid')
    i = int(np.argmin(dev)); return i * 2, float(dev[i]), float(np.median(dev))
def smear(img, cu, cv, r0, r1, deg, normal=False):
    out = img.copy(); h, w = img.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]; dx = (xx + .5) / w - cu; dy = ((yy + .5) - cv * h) / w
    r = np.hypot(dx, dy); m = (r >= r0) & (r < r1)
    phi = np.arctan2(dy, dx); a = np.radians(deg)
    sx = np.clip(((cu + r * np.cos(a)) * w).astype(int), 0, w - 1); sy = np.clip(((cv * h + r * w * np.sin(a))).astype(int), 0, h - 1)
    src = img[sy, sx]
    if normal:
        ag = img[..., 0].mean() > .95 and img[..., 3].mean() < .95
        x = (src[..., 0] * src[..., 3]) * 2 - 1; y = src[..., 1] * 2 - 1
        # image y runs down, normal y (green) up: rotation in the v-up frame is by -(phi - a)
        d = -(phi - a); c, s = np.cos(d), np.sin(d); x2 = x * c - y * s; y2 = x * s + y * c
        new = src.copy(); new[..., 1] = (y2 + 1) / 2
        if ag: new[..., 3] = (x2 + 1) / 2; new[..., 0] = 1
        else: new[..., 0] = (x2 + 1) / 2
        out[m] = new[m]
    else: out[m] = src[m]
    return out
def save(a, f): Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)).save(f)
