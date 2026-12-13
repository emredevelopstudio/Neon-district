# lod_gleich.py <seed-inseln.txt> <all-inseln.txt> <target-node-regex> <id> [<id> ...]
# For each seed island (by id in the first list) print the CutRows of islands in the second list whose node matches the
# regex, with the same material, nearly the same world centre and a similar size: the same emblem in a LOD or twin mesh.
import re, sys
def load(p):
    out = {}
    for line in open(p, encoding="utf-8"):
        m = re.match(r"\s*(\d+) tris=\s*(\d+) size=(\S+) world=\(([^)]*)\) mesh_lo=\(([^)]*)\) mesh_hi=\(([^)]*)\) \| (.*?) \| prim \d+ \| (.*)", line)
        if m: out[int(m[1])] = dict(tris=int(m[2]), size=float(m[3]), w=[float(v) for v in m[4].split(",")], lo=m[5], hi=m[6], node=m[7], mat=m[8].strip())
    return out
seeds, alls = load(sys.argv[1]), load(sys.argv[2])
target = re.compile(sys.argv[3])
for a in sys.argv[4:]:
    s = seeds[int(a)]; hits = []
    for i in alls.values():
        if not target.search(i["node"]) or i["mat"] != s["mat"]: continue
        d = sum((p - q) ** 2 for p, q in zip(i["w"], s["w"])) ** .5
        if d < max(.004, .1 * s["size"]) and .7 < i["size"] / s["size"] < 1.4: hits.append((d, i))
    if not hits: print(f"        // kein Gegenstueck fuer {a} ({s['mat']}, {s['size']})"); continue
    d, i = min(hits, key=lambda h: h[0])
    print(f'        "{i["node"]}|{i["tris"]}|{i["lo"]},{i["hi"]}",')
