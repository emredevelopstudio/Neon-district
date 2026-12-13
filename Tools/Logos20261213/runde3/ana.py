# ana.py <img> cx cy : radial profile of angular std (luminance) to find lettering rings
import sys, numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
im = np.asarray(Image.open(sys.argv[1]).convert('RGB')).astype(np.float32).mean(2)
h, w = im.shape; cx, cy = float(sys.argv[2]) * w, float(sys.argv[3]) * h
step = max(1, w // 1024)
im = im[::step, ::step]; h2, w2 = im.shape
yy, xx = np.mgrid[0:h2, 0:w2] * step
r = np.hypot(xx - cx, yy - cy) / w; a = np.degrees(np.arctan2(yy - cy, xx - cx)) % 360
for r0 in np.arange(0.20, 0.52, 0.01):
    m = (r >= r0) & (r < r0 + .01)
    if m.sum() < 50: continue
    v = im[m]; ang = a[m]
    # std per 10-degree sector, show the sectors with lowest deviation
    sec = [v[(ang >= s) & (ang < s + 10)] for s in range(0, 360, 10)]
    sd = [x.std() if len(x) else 0 for x in sec]
    print(f"r {r0:.2f} mean {v.mean():6.1f} std {v.std():5.1f} quiet sectors {np.argsort(sd)[:4]*10}")
