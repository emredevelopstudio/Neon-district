# tiny z-buffer rasterizer: render picked triangles with their base-colour textures (pure python)
import sys, os, pickle, math, json
from PIL import Image
def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def norm(a): l = math.sqrt(dot(a, a)) or 1; return (a[0] / l, a[1] / l, a[2] / l)
def render(parts, eye, target, out, W=700, H=700, fov=40, texdir=None, mats=None, colour_by=None, only=None):
    f = norm(sub(target, eye)); r = norm(cross(f, (0, 0, 1))); u = cross(r, f)
    t = 1 / math.tan(math.radians(fov) / 2)
    img = Image.new('RGB', (W, H), (30, 30, 36)); px = img.load(); zb = [1e9] * (W * H)
    texs = {}
    def tex(m):
        if m not in texs:
            texs[m] = None
            if texdir and mats and mats.get(m):
                im = Image.open(os.path.join(texdir, mats[m])).convert('RGB'); texs[m] = (im.load(), im.size)
        return texs[m]
    L = norm((0.3, 0.5, 0.8))
    for pi, p in enumerate(parts):
        if only and not only(p): continue
        P, I, UV = p['pos'], p['idx'], p['uv']; tx = tex(p['mat'])
        base = colour_by(p) if colour_by else (150, 150, 150)
        for ti in p['tris']:
            ids = I[3 * ti:3 * ti + 3]; vs = [P[i] for i in ids]
            n = norm(cross(sub(vs[1], vs[0]), sub(vs[2], vs[0]))); shade = .35 + .65 * abs(dot(n, L))
            sc = []
            for v in vs:
                d = sub(v, eye); z = dot(d, f)
                if z < .02: break
                sc.append((W / 2 + dot(d, r) / z * t * W / 2, H / 2 - dot(d, u) / z * t * W / 2, z))
            if len(sc) < 3: continue
            (x0, y0, z0), (x1, y1, z1), (x2, y2, z2) = sc
            den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
            if abs(den) < 1e-9: continue
            xa, xb = max(0, int(min(x0, x1, x2))), min(W - 1, int(max(x0, x1, x2)) + 1)
            ya, yb = max(0, int(min(y0, y1, y2))), min(H - 1, int(max(y0, y1, y2)) + 1)
            uvs = [UV[i] for i in ids] if (UV and tx) else None
            for y in range(ya, yb + 1):
                for x in range(xa, xb + 1):
                    w0 = ((y1 - y2) * (x - x2) + (x2 - x1) * (y - y2)) / den; w1 = ((y2 - y0) * (x - x2) + (x0 - x2) * (y - y2)) / den; w2 = 1 - w0 - w1
                    if w0 < 0 or w1 < 0 or w2 < 0: continue
                    z = 1 / (w0 / z0 + w1 / z1 + w2 / z2)
                    k = y * W + x
                    if z >= zb[k]: continue
                    zb[k] = z
                    if uvs:
                        a0, a1, a2 = w0 / z0 * z, w1 / z1 * z, w2 / z2 * z
                        uu = uvs[0][0] * a0 + uvs[1][0] * a1 + uvs[2][0] * a2; vv = uvs[0][1] * a0 + uvs[1][1] * a1 + uvs[2][1] * a2
                        pl, (tw, th) = tx; c = pl[int(uu % 1 * tw) % tw, int(vv % 1 * th) % th]
                        px[x, y] = tuple(min(255, int(ch * (.55 + .45 * shade) * 1.6)) for ch in c)
                    else:
                        px[x, y] = tuple(int(ch * shade) for ch in base)
    img.save(out)
if __name__ == '__main__':
    parts = pickle.load(open(sys.argv[1], 'rb')); gl = json.load(open(sys.argv[2], encoding='utf-8')); texdir = os.path.dirname(sys.argv[2])
    mats = {}
    for m in gl['materials']:
        t = m.get('pbrMetallicRoughness', {}).get('baseColorTexture', {}).get('index')
        mats[m['name']] = gl['images'][gl['textures'][t]['source']]['uri'] if t is not None else None
    skip = ('Window_Glass', 'Body', 'Carbon', 'Undercarriage')
    keep = lambda p: p['mat'] not in skip
    eye = (0.36, 0.1, 0.88)
    render(parts, eye, (0.36, -0.8, 0.6), sys.argv[3] + '-gesamt.png', fov=50, texdir=texdir, mats=mats, only=keep)
    render(parts, eye, (0.58, -0.8, 0.6), sys.argv[3] + '-links.png', fov=28, texdir=texdir, mats=mats, only=keep)
    render(parts, eye, (0.14, -0.8, 0.6), sys.argv[3] + '-rechts.png', fov=28, texdir=texdir, mats=mats, only=keep)
