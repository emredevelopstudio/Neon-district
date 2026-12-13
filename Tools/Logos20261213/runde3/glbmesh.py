import json, struct, numpy as np
CT = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
NC = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
class Glb:
    def __init__(s, path):
        s.d = open(path, "rb").read(); jl = struct.unpack_from("<I", s.d, 12)[0]; s.j = json.loads(s.d[20:20+jl]); s.bo = 20 + jl + 8
    def acc(s, i):
        ac = s.j["accessors"][i]; bv = s.j["bufferViews"][ac["bufferView"]]
        dt = np.dtype(CT[ac["componentType"]]); n = NC[ac["type"]]
        o = s.bo + bv.get("byteOffset", 0) + ac.get("byteOffset", 0); stride = bv.get("byteStride", 0) or dt.itemsize * n
        raw = np.frombuffer(s.d, dtype=np.uint8, count=stride * (ac["count"] - 1) + dt.itemsize * n, offset=o)
        return np.lib.stride_tricks.as_strided(raw, shape=(ac["count"], dt.itemsize * n), strides=(stride, 1)).copy().view(dt).reshape(ac["count"], n)
    def node(s, name):
        return next(n for n in s.j["nodes"] if n.get("name") == name)
    def prims(s, name):
        m = s.j["meshes"][s.node(name)["mesh"]]
        for p in m["primitives"]:
            pos = s.acc(p["attributes"]["POSITION"]).astype(np.float64)
            idx = s.acc(p["indices"]).reshape(-1) if "indices" in p else np.arange(len(pos))
            yield p, pos, idx.reshape(-1, 3)
