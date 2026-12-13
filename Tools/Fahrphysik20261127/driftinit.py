"""Throttle-only / analog drift results per variant and car.
usage: python driftinit.py <log or extracted lines> [--kind=power] [--detail]"""
import sys, json, re, collections
kind = "power"; detail = False; files = []
for a in sys.argv[1:]:
    if a.startswith("--kind="): kind = a[7:]
    elif a == "--detail": detail = True
    else: files.append(a)
short = {"bmw": "E92", "bmw_m4_f82": "F82", "bmw_m4_g82": "G82", "c63_coupe": "C63", "toyota_supra_a80": "Supra",
         "porsche_911_gt2_rs": "GT2RS", "porsche_911_gt3_rs_992": "GT3RS", "audi_r8_v10_gt": "R8", "ferrari_laferrari": "LaF",
         "bmw_m3_e46": "E46"}
for path in files:
    R = []
    for line in open(path, encoding="utf-8", errors="replace"):
        m = re.search(r"STEERLAB DRIFT (\{.*\})", line)
        if m:
            r = json.loads(m.group(1))
            if r["kind"] == kind and r["completed"]: R.append(r)
    modes = []
    for r in R:
        if r["mode"] not in modes: modes.append(r["mode"])
    speeds = sorted({r["targetKmh"] for r in R})
    cars = []
    for r in R:
        if r["id"] not in cars: cars.append(r["id"])
    print("==", path.replace("\\", "/").split("/")[-1], kind)
    for mode in modes:
        rs = [r for r in R if r["mode"] == mode]
        ok = [r for r in rs if r["initiatedAtS"] >= 0]
        n = len(rs)
        print("  %-22s init %2d/%2d  spins %d  window %.2fs  angle %.1f  maxAngle %.1f" % (
            mode, len(ok), n, sum(r["spun"] for r in rs), sum(r["driftWindowS"] for r in ok) / max(1, len(ok)),
            sum(r["meanHoldAngleDeg"] for r in ok) / max(1, len(ok)), max([r["maxAngleDeg"] for r in rs] or [0])))
        if detail:
            for car in cars:
                s = "      %-6s" % short.get(car, car)
                for v in speeds:
                    row = [r for r in rs if r["id"] == car and r["targetKmh"] == v]
                    if not row: s += " | %3.0f: -" % v; continue
                    r = row[0]
                    s += " | %3.0f: %s %4.1f° %.1fs g%s lon%.2f slip%.1f%s" % (v, "ja  " if r["initiatedAtS"] >= 0 else "NEIN", r["meanHoldAngleDeg"],
                        r["driftWindowS"], r.get("gear", "?"), r.get("initLonG", 0), r.get("initRearSlip", 0), " SPUN" if r["spun"] else "")
                print(s)
