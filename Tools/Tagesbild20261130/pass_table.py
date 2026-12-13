"""Summarise *-Passzeiten.json: pass_table.py <folder> [--raw]"""
import json
from pathlib import Path
import sys

folder = Path(sys.argv[1])
raw = "--raw" in sys.argv


def stage(row):
    colour, depth, shader = row["colour"], row["depth"], row["shader"]
    if colour == "-" and "Shadow" in depth and "Additional" not in depth:
        return "1 Schatten Hauptlicht"
    if colour == "-" and "Shadow" in depth:
        return "2 Schatten Zusatzlichter"
    if "ShadowMap" in depth or "Shadowmap" in depth:
        return "1 Schatten Hauptlicht"
    if colour == "-":
        return "3 Tiefen-Vorpass"
    low = (colour + " " + shader).lower()
    if "ssao" in low or "occlusion" in low or "ambientocclusion" in low:
        return "5 SSAO"
    if "reflection" in low or "probe" in low or "cube" in low:
        return "6 Reflexionsproben/Spiegel"
    if "bloom" in low or "uber" in low or "taa" in low or "temporal" in low or "stp" in low or "final" in low or "lut" in low or "blit" in low or "copy" in low or "motion" in low or "dof" in low:
        return "7 Post/TAA/Upscaling"
    if "canopy" in low or "needles" in low or "leaves" in low or "meadow" in low or "foliage" in low:
        return "4b Vegetation (Alpha-Clip)"
    if "sky" in low or "panoramic" in low:
        return "4c Himmel"
    return "4a Opak/Transparent sonstige"


for path in sorted(folder.glob("*-Passzeiten.json")):
    data = json.loads(path.read_text(encoding="utf-8"))
    print("==", path.name, "Summe %.2f ms" % data["totalMs"], "Marker:", data["markers"][:6])
    if raw:
        rows = sorted(data["rows"], key=lambda r: -r["ms"])
        for r in rows[:int(sys.argv[sys.argv.index("--raw") + 1]) if sys.argv[-1] != "--raw" else 45]:
            print("  %7.3f ms %5d draws %9d tris | %s | %s | %s | %s" % (r["ms"], r["draws"], r["triangles"], r["colour"][:60], r["depth"][:50], r["shader"][:50], r["marker"][:40]))
    sums = {}
    for r in data["rows"]:
        s = sums.setdefault(stage(r), [0.0, 0, 0])
        s[0] += r["ms"]; s[1] += r["draws"]; s[2] += r["triangles"]
    for k in sorted(sums):
        print("  %-30s %7.2f ms  %5.1f %%  %5d draws %9d tris" % (k, sums[k][0], 100 * sums[k][0] / data["totalMs"], sums[k][1], sums[k][2]))
