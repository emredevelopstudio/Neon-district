import sys, numpy as np
from PIL import Image, ImageDraw
Image.MAX_IMAGE_PIXELS = None
sys.path.insert(0, '.')
from rows import R
def paint(img, colour, areas, normal):
    h, w = img.shape[:2]; out = img.copy()
    def col():
        if colour.startswith('@'):
            u, v = map(float, colour[1:].split(',')); return img[min(h-1, int(v*h)), min(w-1, int(u*w))].copy()
        c = [int(x)/255 for x in colour.split(',')]; return np.array(c + [1.0], np.float32)
    if not areas: out[:] = col(); return out
    for a in areas.split(';'):
        if a.startswith('o:'):
            f = list(map(float, a[2:].split(','))); cu, cv, r0, r1 = f[:4]
            yy, xx = np.mgrid[0:h, 0:w]; dx = (xx + .5)/w - cu; dy = ((yy + .5) - cv*h)/w; r = np.hypot(dx, dy); m = (r >= r0) & (r < r1)
            if len(f) == 4: out[m] = col(); continue
            ref = np.arctan2((f[5]-cv)*h/w, f[4]-cu); phi = np.arctan2(dy, dx)
            sx = np.clip(((cu + r*np.cos(ref))*w).astype(int), 0, w-1); sy = np.clip(((cv*h + r*w*np.sin(ref))).astype(int), 0, h-1)
            src = img[sy, sx].copy()
            if normal:
                ag = img[..., 0].mean() > .95 and img[..., 3].mean() < .95
                x = (src[..., 0]*src[..., 3])*2-1; y = src[..., 1]*2-1; d = -(phi - ref); c, s = np.cos(d), np.sin(d)
                x2 = x*c - y*s; y2 = x*s + y*c; src[..., 1] = (y2+1)/2
                if ag: src[..., 3] = (x2+1)/2; src[..., 0] = 1
                else: src[..., 0] = (x2+1)/2; src[..., 3] = 1
            out[m] = src[m]
        elif a.startswith('m:'):
            u0, v0, u1, v1 = map(float, a[2:].split(','))
            x0, x1, y0, y1 = int(u0*w), int(np.ceil(u1*w)), int(v0*h), int(np.ceil(v1*h))
            out[y0:y1, x0:x1] = img[y0:y1, w-x1:w-x0][:, ::-1]
        elif a.startswith('c:'):
            u0, v0, u1, v1, du, dv = map(float, a[2:].split(','))
            x0, x1, y0, y1 = int(u0*w), int(np.ceil(u1*w)), int(v0*h), int(np.ceil(v1*h)); ox, oy = int(round(du*w)), int(round(dv*h))
            out[y0:y1, x0:x1] = img[y0+oy:y1+oy, x0+ox:x1+ox]
        else:
            u0, v0, u1, v1 = map(float, a.split(',')); out[int(v0*h):int(np.ceil(v1*h)), int(u0*w):int(np.ceil(u1*w))] = col()
    return out
files = {}
for s, f in R:
    if f is None: continue
    p = s.split('|'); normal = len(p) > 5 and p[5] == 'n'
    if f not in files:
        im = Image.open(f).convert('RGBA')
        if im.width > 2048: im = im.resize((im.width//2, im.height//2))
        files[f] = [np.asarray(im).astype(np.float32)/255]*2
    files[f][1] = paint(files[f][1], p[3], p[4], normal)
tiles = []
for f, (a, b) in files.items():
    for k, x in enumerate((a, b)):
        bg = np.zeros_like(x); bg[..., 0] = .35; bg[..., 1] = .23; bg[..., 2] = .35; bg[..., 3] = 1
        al = x[..., 3:4]; comp = x[..., :3]*al + bg[..., :3]*(1-al)
        im = Image.fromarray((comp*255).astype(np.uint8)).resize((384, 384)); ImageDraw.Draw(im).text((3, 3), ('vor ' if k == 0 else 'nach ') + f, fill=(255, 255, 0)); tiles.append(im)
    Image.fromarray((np.clip(b, 0, 1)*255+.5).astype(np.uint8)).save('neu-' + f.replace('/', '_'))
cols = 6; s = Image.new('RGB', (384*cols, 384*((len(tiles)+cols-1)//cols)))
for i, t in enumerate(tiles): s.paste(t, ((i % cols)*384, (i // cols)*384))
s.save(sys.argv[1] if len(sys.argv) > 1 else 'vorschau.png'); print(len(files), 'Texturen')
