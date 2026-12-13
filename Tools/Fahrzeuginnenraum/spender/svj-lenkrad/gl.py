# pure-python glTF reader: world-space meshes (in Sketchfab Z-up frame: x, -z, y of glTF world)
import json, struct, os, math
def mat_mul(a, b):  # column-major 4x4 lists
    return [sum(a[r + 4 * k] * b[k + 4 * c] for k in range(4)) for c in range(4) for r in range(4)]
def trs(n):
    if 'matrix' in n: return list(n['matrix'])
    t = n.get('translation', [0, 0, 0]); r = n.get('rotation', [0, 0, 0, 1]); s = n.get('scale', [1, 1, 1])
    x, y, z, w = r
    R = [1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w), 0,
         2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w), 0,
         2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y), 0, 0, 0, 0, 1]
    M = [R[0] * s[0], R[1] * s[0], R[2] * s[0], 0, R[4] * s[1], R[5] * s[1], R[6] * s[1], 0, R[8] * s[2], R[9] * s[2], R[10] * s[2], 0, t[0], t[1], t[2], 1]
    return M
def xf(M, p): return [M[0] * p[0] + M[4] * p[1] + M[8] * p[2] + M[12], M[1] * p[0] + M[5] * p[1] + M[9] * p[2] + M[13], M[2] * p[0] + M[6] * p[1] + M[10] * p[2] + M[14]]
class G:
    def __init__(self, path):
        self.j = json.load(open(path, encoding='utf-8')); d = os.path.dirname(path)
        self.bin = open(os.path.join(d, self.j['buffers'][0]['uri']), 'rb').read()
        self.world = {}
        def walk(i, P):
            M = mat_mul(P, trs(self.j['nodes'][i])); self.world[i] = M
            for c in self.j['nodes'][i].get('children', []): walk(c, M)
        I = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
        for r in self.j['scenes'][self.j.get('scene', 0)]['nodes']: walk(r, I)
    def acc(self, i):
        a = self.j['accessors'][i]; b = self.j['bufferViews'][a['bufferView']]
        n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]
        fmt, sz = {5126: ('f', 4), 5125: ('I', 4), 5123: ('H', 2), 5121: ('B', 1)}[a['componentType']]
        off = b.get('byteOffset', 0) + a.get('byteOffset', 0); st = b.get('byteStride', 0) or n * sz
        if st == n * sz:
            v = struct.unpack_from('<' + fmt * (n * a['count']), self.bin, off)
            return [v[k * n:(k + 1) * n] for k in range(a['count'])]
        return [struct.unpack_from('<' + fmt * n, self.bin, off + k * st) for k in range(a['count'])]
    def meshes(self):
        for ni, n in enumerate(self.j['nodes']):
            if 'mesh' not in n: continue
            M = self.world[ni]
            for pi, p in enumerate(self.j['meshes'][n['mesh']]['primitives']):
                pos = [xf(M, v) for v in self.acc(p['attributes']['POSITION'])]
                pos = [(v[0], -v[2], v[1]) for v in pos]  # -> Sketchfab Z-up frame
                uv = self.acc(p['attributes']['TEXCOORD_0']) if 'TEXCOORD_0' in p['attributes'] else None
                nrm = None
                if 'NORMAL' in p['attributes']:
                    nrm = []
                    for v in self.acc(p['attributes']['NORMAL']):
                        w = [M[0] * v[0] + M[4] * v[1] + M[8] * v[2], M[1] * v[0] + M[5] * v[1] + M[9] * v[2], M[2] * v[0] + M[6] * v[1] + M[10] * v[2]]
                        l = math.sqrt(sum(x * x for x in w)) or 1; nrm.append((w[0] / l, -w[2] / l, w[1] / l))
                idx = [t[0] for t in self.acc(p['indices'])]
                yield dict(node=ni, name=n.get('name'), prim=pi, mat=self.j['materials'][p['material']]['name'], pos=pos, uv=uv, nrm=nrm, idx=idx)
