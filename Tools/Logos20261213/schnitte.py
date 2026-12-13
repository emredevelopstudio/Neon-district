# schnitte.py <inseln.txt> <id> [<id> ...] : C# rows for NeonNoBadges.CutRows ("renderer|tris|lo|hi", glTF mesh space)
import re, sys
rows = {}
for line in open(sys.argv[1], encoding="utf-8"):
    m = re.match(r"\s*(\d+) tris=\s*(\d+) .*?mesh_lo=\(([^)]*)\) mesh_hi=\(([^)]*)\) \| (.*?) \| prim", line)
    if m: rows[int(m[1])] = (m[5], int(m[2]), m[3], m[4])
for a in sys.argv[2:]:
    node, tris, lo, hi = rows[int(a)]
    print(f'        "{node}|{tris}|{lo},{hi}",')
