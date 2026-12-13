"""Render-pass table before -> after. GPU shares come from the per-draw replay timings
(RenderDoc, same GPU); milliseconds are those shares of the measured drive median.

pass_vergleich.py <before folder> <after folder> <before Fahrten.csv> <after Fahrten.csv>
"""
import csv
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).parent))


def stage(row):
    colour, depth, shader = row["colour"], row["depth"], row["shader"]
    low = (colour + " " + shader).lower()
    if colour == "-" and "shadow" in depth.lower():
        if "canopy" in low or shader == "Universal Render Pipeline/Lit":
            return "1a Schatten: Baeume (Lit/Canopy-Caster)"
        if "gltf" in low or "f82" in low or "clearcoat" in low:
            return "1b Schatten: Fahrzeug/glTF-Objekte"
        return "1c Schatten: Boden und Rest"
    if "ssao" in low or "ambientocclusion" in low or "screenspaceambien" in low:
        return "4 SSAO"
    if "_motionvectortexture" in low:
        return "5 Bewegungsvektoren"
    if any(k in low for k in ("bloom", "uberpost", "temporalaa", "taa", "finalpost", "lut", "copydepth", "swapchain", "afterpost", "stp", "blit")):
        return "6 Post, TAA/STP, Ausgabe"
    if "canopy" in low:
        return "2a Laub/Nadeln (Alpha-Clip)"
    if "meadow" in low:
        return "2b Gras (Alpha-Clip)"
    if "gltf" in low or "f82" in low or "clearcoat" in low or "civilian" in low:
        return "3b Fahrzeuge/glTF-Objekte"
    if "landscape" in low or "asphalt" in low:
        return "3a Boden und Strasse"
    if "sky" in low or "panoramic" in low:
        return "3d Himmel"
    if "reflection" in low or "probe" in low:
        return "7 Reflexionsproben"
    return "3c Staemme, Aeste, sonstige Opake"


def shares(path):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    sums = {}
    for r in data["rows"]:
        s = sums.setdefault(stage(r), [0.0, 0, 0])
        s[0] += r["ms"]; s[1] += r["draws"]; s[2] += r["triangles"]
    total = sum(v[0] for v in sums.values())
    return {k: (v[0] / total, v[1], v[2]) for k, v in sums.items()}


def medians(path):
    return {r["drive"]: float(r["medianMs"]) for r in csv.DictReader(open(path, encoding="utf-8"), delimiter=";")}


before, after = Path(sys.argv[1]), Path(sys.argv[2])
mb, ma = medians(sys.argv[3]), medians(sys.argv[4])
for preset in ("Ultra", "Hoch"):
    b = shares(before / f"Waldstrasse-{preset}-Passzeiten.json")
    a = shares(after / f"Waldstrasse-{preset}-Passzeiten.json")
    fb, fa = mb[f"Waldstrasse-{preset}-Tag"], ma[f"Waldstrasse-{preset}-Tag"]
    print(f"== Waldstrasse {preset}: Median {fb:.1f} ms -> {fa:.1f} ms")
    for key in sorted(set(a) | set(b)):
        sb, sa = b.get(key, (0, 0, 0)), a.get(key, (0, 0, 0))
        print("%-42s %5.1f ms (%4.1f %%, %8d Dreiecke) -> %5.1f ms (%4.1f %%, %8d Dreiecke)" %
              (key[3:] if key[2] == " " else key[2:], sb[0] * fb, sb[0] * 100, sb[2], sa[0] * fa, sa[0] * 100, sa[2]))
