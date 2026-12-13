"""Vorher/Nachher-Auswertung: FPS-Tabelle (Markdown, Median ueber Serien) und Bildpaare.

Aufruf: python -I Auswerten.py <Projektmaterial/GrafikPerformance-20261110>
Liest S<n>-Vorher-<Modus>/Performance-QA.json und S<n>-Nachher-<Modus>/...
(Modus Welt/Fahrt/Nacht). Schreibt Tabelle.md und Vergleich/<Probe>.jpg
(Bildpaar aus der juengsten Serie, identische Kamerapose).
"""
import json, os, re, statistics, sys
from PIL import Image, ImageDraw

root = sys.argv[1]
prefix = sys.argv[2] if len(sys.argv) > 2 else "S"   # Serienpraefix, z. B. R2S
out_dir = os.path.join(root, "Vergleich" if prefix == "S" else "Vergleich-" + prefix)
os.makedirs(out_dir, exist_ok=True)
pattern = re.compile("^" + re.escape(prefix) + r"(\d+)-(Vorher|Nachher)-(Welt|Fahrt|Nacht)$")

runs = {}  # (serie, mode) -> {label: report}
for name in os.listdir(root):
    m = pattern.match(name)
    path = os.path.join(root, name, "Performance-QA.json")
    if not m or not os.path.exists(path):
        continue
    with open(path, encoding="utf-8-sig") as fh:
        runs.setdefault((int(m.group(1)), m.group(3)), {})[m.group(2)] = (json.load(fh), os.path.join(root, name))

def key(p):
    return f"{p['site']} / {p['phase']}"

samples = {}   # (mode, probe) -> list of (serie, a, b, dirA, dirB)
notes = []
for (serie, mode), pair in sorted(runs.items()):
    if "Vorher" not in pair or "Nachher" not in pair:
        continue
    (a, da), (b, db) = pair["Vorher"], pair["Nachher"]
    for r, lab in ((a, "Vorher"), (b, "Nachher")):
        notes.append(f"S{serie} {mode} {lab}: Ultra={r['quality']}, MSAA {r['msaa']}x, Kamera-AA={r.get('antiAliasing')}, "
                     f"Post={r.get('postProcessing')}, Schatten {r['shadowDistance']:.0f} m/{r['shadowCascades']} Kaskaden, "
                     f"Skalierung {r['renderScale']}, Vegetation {r['grassDetail']}, Abschluss={r['passed']}")
    nb = {key(p): p for p in b["probes"]}
    for pa in a["probes"]:
        pb = nb.get(key(pa))
        if pb:
            samples.setdefault((mode, key(pa)), []).append((serie, pa, pb, da, db))

def med(values):
    return statistics.median(values)

def f(v, d=1):
    return f"{v:.{d}f}".replace(".", ",")

order = {"Welt": 0, "Fahrt": 1, "Nacht": 2}
lines = ["| Route | Messpunkt | Serien | Ø FPS vorher → nachher | 1%-Low vorher → nachher | max. Framezeit ms | Frames >33 ms | Frames >50 ms | GPU ms | CPU-Hauptthread ms | Engpass |",
         "|---|---|---|---|---|---|---|---|---|---|---|"]
for (mode, probe), items in sorted(samples.items(), key=lambda kv: (order[kv[0][0]], kv[0][1])):
    A = [x[1] for x in items]; B = [x[2] for x in items]
    g = lambda xs, k: med([x[k] for x in xs])
    limit = "GPU" if g(B, 'gpuMedianMs') > g(B, 'cpuMedianMs') * 1.15 else "CPU"
    lines.append(f"| {mode} | {probe} | {len(items)} | {f(g(A,'averageFps'))} → **{f(g(B,'averageFps'))}** | "
                 f"{f(g(A,'onePercentLowFps'))} → **{f(g(B,'onePercentLowFps'))}** | {f(g(A,'maximumMs'),0)} → {f(g(B,'maximumMs'),0)} | "
                 f"{g(A,'framesOver33Ms'):.0f} → {g(B,'framesOver33Ms'):.0f} | "
                 f"{g(A,'framesOver50Ms'):.0f} → {g(B,'framesOver50Ms'):.0f} | {f(g(A,'gpuMedianMs'))} → {f(g(B,'gpuMedianMs'))} | "
                 f"{f(g(A,'cpuMedianMs'))} → {f(g(B,'cpuMedianMs'))} | {limit} |")
    serie, pa, pb, da, db = max(items, key=lambda x: x[0])
    fa, fb = os.path.join(da, pa.get("file") or "-"), os.path.join(db, pb.get("file") or "-")
    if os.path.exists(fa) and os.path.exists(fb):
        ia, ib = Image.open(fa).convert("RGB"), Image.open(fb).convert("RGB")
        w, h = ia.size
        im = Image.new("RGB", (w * 2 + 8, h), (20, 20, 20))
        im.paste(ia, (0, 0)); im.paste(ib, (w + 8, 0))
        d = ImageDraw.Draw(im)
        for x, t in ((0, "VORHER"), (w + 8, "NACHHER")):
            d.rectangle((x, 0, x + 560, 34), fill=(0, 0, 0))
            d.text((x + 12, 10), f"{t}   {mode}: {probe}", fill=(255, 220, 0))
        name = f"{order[mode]}-{mode}-{pa['site']}-{pa['phase']}".replace("/", "-").replace(" ", "")
        im.resize((w, h // 2), Image.LANCZOS).save(os.path.join(out_dir, name + ".jpg"), quality=90)

with open(os.path.join(root, "Tabelle.md" if prefix == "S" else "Tabelle-" + prefix + ".md"), "w", encoding="utf-8") as fh:
    fh.write("\n".join(lines) + "\n\n" + "\n".join("- " + n for n in notes) + "\n")
print("\n".join(lines)); print(); print("\n".join(notes))
