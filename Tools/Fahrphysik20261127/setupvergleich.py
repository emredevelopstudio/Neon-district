"""Compare the workshop setups (Serie / Grip / Drift) from lab logs.
usage: python setupvergleich.py <lab Messungen dir>"""
import sys, os, json, re, collections
D = sys.argv[1]
short = {"bmw": "E92", "bmw_m4_f82": "F82", "porsche_911_gt3_rs_992": "GT3RS", "audi_r8_v10_gt": "R8",
         "ferrari_laferrari": "LaF", "bmw_m5_f90": "M5(AWD)"}
def rows(name, tag):
    p = os.path.join(D, name + ".log")
    out = []
    if not os.path.exists(p): return out
    for line in open(p, encoding="utf-8", errors="replace"):
        m = re.search(r"STEERLAB " + tag + r" (\{.*\})", line)
        if m: out.append(json.loads(m.group(1)))
    return out
setups = [("2", "Serie"), ("4", "Grip"), ("0", "Drift")]
print("Fahrverhalten normal (Arcade, Fahrhilfen an)")
for s, label in setups:
    st = [r for r in rows("setup" + s, "STEP") if r["completed"]]
    br = [r for r in rows("setup" + s, "BRAKE") if r["completed"]]
    co = [r for r in rows("setup" + s, "CORNER") if r["completed"]]
    if not st: print("  %-6s (noch keine Daten)" % label); continue
    by = collections.defaultdict(list)
    for r in st: by[r["targetKmh"]].append(r)
    parts = []
    for v in sorted(by):
        rs = by[v]; n = len(rs)
        parts.append("%3.0f km/h: %.2fg yaw90 %.2fs beta %.1f" % (v, sum(r["latSteadyG"] for r in rs) / n, sum(r["yaw90S"] for r in rs) / n, sum(r["betaMaxDeg"] for r in rs) / n))
    ex = [r for r in co if r["kind"] == "exit"]
    print("  %-6s %s | Bremsweg100 %.1f m | Kurvenausgang Vollgas: Dreher %d/%d, max Winkel %.1f" % (
        label, " | ".join(parts), sorted(r["normalizedDistanceM"] for r in br)[len(br) // 2] if br else 0,
        sum(r["spun"] for r in ex), len(ex), max([r["betaMaxDeg"] for r in ex] or [0])))
print("Driften (Arcade, ESP/TCS aus)")
for s, label in setups + [("0", "Drift+ESP an")]:
    name = "setupdrift" + s if label != "Drift+ESP an" else "setupdriftEsp0"
    dr = [r for r in rows(name, "DRIFT") if r["completed"]]
    if not dr: print("  %-12s (noch keine Daten)" % label); continue
    for kind in ("power", "pad", "transition"):
        rs = [r for r in dr if r["kind"] == kind]
        if not rs: continue
        ok = [r for r in rs if r["initiatedAtS"] >= 0]
        print("  %-12s %-10s Einleiten %2d/%2d  Dreher %d  gehalten %.2fs  Winkel %.1f° (max %.1f°)" % (
            label, kind, len(ok), len(rs), sum(r["spun"] for r in rs),
            sum(r["driftWindowS"] for r in ok) / max(1, len(ok)), sum(r["meanHoldAngleDeg"] for r in ok) / max(1, len(ok)),
            max(r["maxAngleDeg"] for r in rs)))
