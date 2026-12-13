"""Print size (x,y,z in m, after the importer's x-mirror), triangle count and part names of every downloaded model."""
import sys, json
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "Ortsgestaltung"))
from WohnhofAssets import Asset
Q = Path(__file__).resolve().parent / "Quellen"
out = {}
for f in sorted(list(Q.glob("3dassets/*/model.glb")) + list(Q.glob("polyhaven/*/*.gltf"))):
    a = Asset(f)
    pts = [p for _, _, pos, _, _ in a.parts for p in pos]
    tris = sum(len(faces) // 3 for _, _, _, _, faces in a.parts)
    lo = [min(p[i] for p in pts) for i in range(3)]; hi = [max(p[i] for p in pts) for i in range(3)]
    key = f.parent.name
    names = sorted({n.split("/")[1] if n.count("/") > 1 else n for n, *_ in a.parts})
    out[key] = dict(size=[round(hi[i] - lo[i], 3) for i in range(3)], tris=tris, parts=len(a.parts), names=names[:12])
    print("%-28s %6.2f %6.2f %6.2f  tris %6d parts %3d  %s" % (key, *out[key]["size"], tris, len(a.parts), ", ".join(names[:6])[:80]))
json.dump(out, open(Path(__file__).resolve().parent / "masse.json", "w"), indent=1)
