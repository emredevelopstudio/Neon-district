"""BMW M3 E46: Innenraum-Textur (Bild 9 der GLB, 512 x 512) auf 2048 x 2048, mit echter Ledernarbung in den
Lederflaechen. Die Narbung wird nicht als Relief aufgelegt (das Modell hat dafuer keine brauchbaren Tangenten),
sondern eingerechnet: in die Farbe und in eine Rauheitskarte (Glanzlichter brechen an der Narbung).
Je Dreieck der Ledermaterialien wird die Narbung in echter Groesse (Kachel 22 cm) ueber die Weltposition gelegt,
dadurch ist sie auf allen Teilen gleich fein, egal wie die UV-Inseln skaliert sind.
Aufruf: python e46_innenraum.py <modell.glb> <Leather_Color.jpg> <zielordner>"""
import sys, os, math, json, struct, io
from array import array
from PIL import Image, ImageFilter

glb, leder, out = sys.argv[1:4]
N = 2048
KACHEL_M = .22
LAENGE_M = 4.492

d = open(glb, 'rb').read(); n = struct.unpack('<I', d[12:16])[0]; j = json.loads(d[20:20 + n]); b = d[20 + n + 8:]
CT = {5120: ('b', 1), 5121: ('B', 1), 5122: ('h', 2), 5123: ('H', 2), 5125: ('I', 4), 5126: ('f', 4)}; NC = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}


def acc(i):
    a = j['accessors'][i]; bv = j['bufferViews'][a['bufferView']]; t, s = CT[a['componentType']]; c = NC[a['type']]
    o = bv.get('byteOffset', 0) + a.get('byteOffset', 0); st = bv.get('byteStride', 0) or s * c
    return [struct.unpack_from('<%d%s' % (c, t), b, o + k * st) for k in range(a['count'])]


par = {}
for k, no in enumerate(j['nodes']):
    for c in no.get('children', []): par[c] = k


def mul(A, B): return [[sum(A[i][k] * B[k][l] for k in range(4)) for l in range(4)] for i in range(4)]


def mat(k):
    no = j['nodes'][k]
    if 'matrix' in no: q = no['matrix']; m = [[q[c * 4 + r] for c in range(4)] for r in range(4)]
    else:
        t = no.get('translation', [0, 0, 0]); x, y, z, w = no.get('rotation', [0, 0, 0, 1]); s = no.get('scale', [1, 1, 1])
        R = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
        m = [[R[r][c] * s[c] for c in range(3)] + [t[r]] for r in range(3)] + [[0, 0, 0, 1]]
    return m if k not in par else mul(mat(par[k]), m)


# Atlas = Bild der Ledermaterialien
im_index = None; teile = []; alle = []
for k, no in enumerate(j['nodes']):
    if 'mesh' not in no: continue
    for p in j['meshes'][no['mesh']]['primitives']:
        m = j['materials'][p['material']]
        M = mat(k); P = [tuple(sum(M[r][c] * v[c] for c in range(3)) + M[r][3] for r in range(3)) for v in acc(p['attributes']['POSITION'])]
        alle += P
        if m['name'] not in ('leather', 'bump_leather'): continue
        im_index = j['textures'][m['pbrMetallicRoughness']['baseColorTexture']['index']]['source']
        I = [x[0] for x in acc(p['indices'])]
        teile.append((m['name'], P, acc(p['attributes']['TEXCOORD_0']), I))
lo = [min(p[i] for p in alle) for i in range(3)]; hi = [max(p[i] for p in alle) for i in range(3)]
meter = LAENGE_M / max(hi[i] - lo[i] for i in range(3))
bv = j['bufferViews'][j['images'][im_index]['bufferView']]; o = bv.get('byteOffset', 0)
atlas = Image.open(io.BytesIO(b[o:o + bv['byteLength']])).convert('RGB')
print('Atlas Bild', im_index, atlas.size, 'Teile', len(teile), 'Massstab', round(meter, 2))

# Narbung: Helligkeit der Lederfarbe, hochpassgefiltert, Mittel 1
G = 512
g = Image.open(leder).convert('L').resize((G, G), Image.LANCZOS)
weich = g.filter(ImageFilter.GaussianBlur(24))
gp, wp = g.load(), weich.load()
korn = [[(gp[x, y] + 1) / (wp[x, y] + 1) for x in range(G)] for y in range(G)]
werte = sorted(v for z in korn for v in z); p5, p95 = werte[len(werte) // 20], werte[-len(werte) // 20]
print('Narbung 5%/95%:', round(p5, 3), round(p95, 3))
skala = .5 / max(1e-4, (p95 - p5) / 2)             # auf +-50 % der mittleren Streuung normiert

F = array('f', [1.0]) * (N * N)                     # Narbungsfaktor je Texel (1 = keine Lederflaeche)
maske = bytearray(N * N)
dreiecke = 0
for name, P, U, I in teile:
    for t in range(0, len(I) - 2, 3):
        a, b_, c = I[t], I[t + 1], I[t + 2]
        pa, pb, pc = P[a], P[b_], P[c]
        ua, ub, uc = [(U[q][0] % 1.0 * N, U[q][1] % 1.0 * N) for q in (a, b_, c)]
        # glTF: v = 0 ist die oberste Bildzeile
        den = (ub[1] - uc[1]) * (ua[0] - uc[0]) + (uc[0] - ub[0]) * (ua[1] - uc[1])
        if abs(den) < 1e-9: continue
        e1 = [pb[i] - pa[i] for i in range(3)]; e2 = [pc[i] - pa[i] for i in range(3)]
        nrm = [abs(e1[1] * e2[2] - e1[2] * e2[1]), abs(e1[2] * e2[0] - e1[0] * e2[2]), abs(e1[0] * e2[1] - e1[1] * e2[0])]
        ax = nrm.index(max(nrm)); u_, v_ = [i for i in range(3) if i != ax]
        x0 = max(0, int(min(ua[0], ub[0], uc[0])) - 1); x1 = min(N - 1, int(max(ua[0], ub[0], uc[0])) + 1)
        y0 = max(0, int(min(ua[1], ub[1], uc[1])) - 1); y1 = min(N - 1, int(max(ua[1], ub[1], uc[1])) + 1)
        if (x1 - x0) * (y1 - y0) > 600000: continue
        dreiecke += 1
        k = meter / KACHEL_M * G
        for y in range(y0, y1 + 1):
            row = y * N
            for x in range(x0, x1 + 1):
                l1 = ((ub[1] - uc[1]) * (x + .5 - uc[0]) + (uc[0] - ub[0]) * (y + .5 - uc[1])) / den
                l2 = ((uc[1] - ua[1]) * (x + .5 - uc[0]) + (ua[0] - uc[0]) * (y + .5 - uc[1])) / den
                l3 = 1 - l1 - l2
                if l1 < -.04 or l2 < -.04 or l3 < -.04: continue      # kleiner Rand ueber die Kante: keine Nahtluecken
                gu = int((pa[u_] * l1 + pb[u_] * l2 + pc[u_] * l3) * k) % G; gv = int((pa[v_] * l1 + pb[v_] * l2 + pc[v_] * l3) * k) % G
                F[row + x] = korn[gv][gu]; maske[row + x] = 255
print('Dreiecke', dreiecke, 'Lederanteil', round(sum(1 for v in maske if v) / (N * N), 3))

gross = atlas.resize((N, N), Image.LANCZOS).filter(ImageFilter.UnsharpMask(2.0, 60, 2))
px = gross.load()
rau = Image.new('RGB', (N, N), (255, 255, 0)); rp = rau.load()            # G = Rauheit, B = Metall
STAERKE_FARBE, STAERKE_GLANZ = 1.0, 1.0
for y in range(N):
    row = y * N
    for x in range(N):
        if not maske[row + x]: continue
        f = (F[row + x] - 1.0) * skala                # etwa -.5 .. +.5
        r, g_, bl = px[x, y]; m = 1.0 + .55 * STAERKE_FARBE * f
        px[x, y] = (min(255, int(r * m + 6 * f)), min(255, int(g_ * m + 6 * f)), min(255, int(bl * m + 6 * f)))
        # Narbentaeler rauer und Kuppen glatter: Glanzlicht bricht an der Narbung
        rp[x, y] = (255, max(90, min(255, int(200 - 150 * STAERKE_GLANZ * f))), 0)
os.makedirs(out, exist_ok=True)
gross.save(os.path.join(out, 'bmw_m3_e46-innen.png')); rau.save(os.path.join(out, 'bmw_m3_e46-innen-rauheit.png'))
Image.frombytes('L', (N, N), bytes(maske)).resize((512, 512)).save(os.path.join(out, 'bmw_m3_e46-innen-maske-vorschau.png'))
print('fertig')
