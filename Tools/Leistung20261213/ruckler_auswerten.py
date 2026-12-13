"""Ruckler 13.12.2026: wertet Ruckler.csv + Ruckler-Log.txt eines DayProbe-Laufs (NEON_PROBE=ruckler) aus.
python ruckler_auswerten.py <Ausgabeordner> [Schwelle-Faktor=2.5]"""
import sys, pathlib, collections, statistics
d = pathlib.Path(sys.argv[1]); k = float(sys.argv[2]) if len(sys.argv) > 2 else 2.5
rows = [l.split(';') for l in (d / 'Ruckler.csv').read_text().splitlines()[1:]]
logs = collections.defaultdict(list)
for l in (d / 'Ruckler-Log.txt').read_text(encoding='utf-8', errors='replace').splitlines():
    f, _, rest = l.partition('\t'); logs[int(f)].append(rest)
ms = [float(r[2]) for r in rows]; med = statistics.median(ms)
dist = 0.0
print(f"Bilder {len(ms)}  Median {med:.2f} ms  p99 {sorted(ms)[int(len(ms)*.99)]:.1f}  max {max(ms):.1f}  "
      f">{k}x Median: {sum(m > k*med for m in ms)}  >33 ms: {sum(m > 33 for m in ms)}  >50 ms: {sum(m > 50 for m in ms)}")
print(f"GC gen0 {sum(int(r[6]) for r in rows)}  gen2 {sum(int(r[7]) for r in rows)}  Shader-Programme {sum(int(r[8]) for r in rows)}  "
      f"Alloc/Bild Median {statistics.median(int(r[9]) for r in rows)} KB")
for i, r in enumerate(rows):
    m = float(r[2])
    if m <= max(k * med, 12): continue
    f = int(r[0]); near = [x for g in (f - 1, f) for x in logs.get(g, [])]
    print(f"t={float(r[1]):6.1f}s {m:6.1f} ms gpu={r[3]} main={r[4]} render={r[5]} gc0={r[6]} gc2={r[7]} prog={r[8]} @({r[10]},{r[11]})" + (f" stream={r[12]}ms {r[13]}" if len(r) > 13 and r[12] else "") + (f" fussg={r[14]}" if len(r) > 14 and r[14] else "") + (f" verkehr={r[15]}" if len(r) > 15 and r[15] else "") + (f" umwelt={r[16]}" if len(r) > 16 and r[16] else "")
          + ("".join("\n      " + x[:200] for x in near[:4])))
