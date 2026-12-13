"""Summarise STEERLAB CORNER / STEP / BRAKE / DRIFT lines of one or more logs.
usage: python cornerlog.py <log> [<log> ...] [--full]"""
import sys, json, re, collections
full = "--full" in sys.argv
logs = [a for a in sys.argv[1:] if not a.startswith("--")]
short = {"bmw": "E92", "bmw_m4_f82": "F82", "bmw_m4_g82": "G82", "bmw_m5_f90": "M5", "bmw_m8_f92": "M8", "c63_coupe": "C63",
         "nissan_skyline_rb26": "R34", "nissan_gtr_r35_nismo": "GTR", "toyota_supra_a80": "Supra", "porsche_911_turbo_s": "TurboS",
         "porsche_911_gt2_rs": "GT2RS", "porsche_911_gt3_rs_992": "GT3RS", "audi_r8_v10_gt": "R8", "lamborghini_svj": "SVJ",
         "ferrari_laferrari": "LaF", "bugatti_chiron": "Chiron", "mercedes_amg_gt63s": "GT63"}
def rows(path, tag):
    out = []
    for line in open(path, encoding="utf-8", errors="replace"):
        m = re.search(r"STEERLAB " + tag + r" (\{.*\})", line)
        if m: out.append(json.loads(m.group(1)))
    return out
for path in logs:
    print("==", path.replace("\\", "/").split("/")[-1])
    corners = rows(path, "CORNER")
    if corners:
        agg = collections.defaultdict(list)
        for r in corners: agg[(r["mode"], r["kind"])].append(r)
        for key in sorted(agg):
            rs = [r for r in agg[key] if r["completed"]]
            if not rs: continue
            n = len(rs); spun = sum(r["spun"] for r in rs)
            mean = lambda k: sum(r[k] for r in rs) / n
            print("  %-12s %-5s n=%2d spun=%2d  betaMax %.1f (max %.1f)  yawGain %+.0f%%  dV %+.1f  latBefore %.2fg  recover %.2fs  esp %d tcs %d" % (
                key[0], key[1], n, spun, mean("betaMaxDeg"), max(r["betaMaxDeg"] for r in rs), mean("yawGainPct"), mean("speedGainKmh"),
                mean("latBeforeG"), sum(max(0, r["recoverS"]) for r in rs) / n, mean("espSamples"), mean("tcsSamples")))
        if full:
            for r in corners:
                if not r["completed"]: print("   ", short.get(r["id"], r["id"]), r["mode"], r["kind"], r["targetKmh"], r["note"]); continue
                print("    %-6s %-12s %-4s %3.0f %s beta %4.1f>%5.1f(max %5.1f) yaw %5.1f>%5.1f(pk %5.1f, %+4.0f%%) lat %.2f>%.2f dV %+5.1f rSlip %.1f rec %5.2f esp %3d tcs %3d" % (
                    short.get(r["id"], r["id"]), r["mode"], r["kind"], r["targetKmh"], "SPUN" if r["spun"] else "    ",
                    r["betaBeforeDeg"], r["betaAfterDeg"], r["betaMaxDeg"], r["yawBeforeDegS"], r["yawAfterDegS"], r["yawPeakDegS"], r["yawGainPct"],
                    r["latBeforeG"], r["latAfterG"], r["speedGainKmh"], r["peakRearSlip"], r["recoverS"], r["espSamples"], r["tcsSamples"]))
    steps = rows(path, "STEP")
    if steps:
        agg = collections.defaultdict(list)
        for r in steps: agg[(r["mode"], r["targetKmh"])].append(r)
        for key in sorted(agg):
            rs = [r for r in agg[key] if r["completed"]]
            if not rs: continue
            n = len(rs); mean = lambda k: sum(r[k] for r in rs) / n
            print("  step %-12s %3.0f n=%2d spun=%2d lat %.2fg beta %.1f yaw90 %.2fs settle %.2fs overshoot %.0f%%" % (
                key[0], key[1], n, sum(r["spun"] for r in rs), mean("latSteadyG"), mean("betaMaxDeg"), mean("yaw90S"),
                sum(max(0, r["releaseSettleS"]) for r in rs) / n, mean("yawOvershootPct")))
    brakes = rows(path, "BRAKE") + rows(path, "BRAKETURN")
    if brakes:
        agg = collections.defaultdict(list)
        for r in brakes: agg[(r["mode"], r["targetKmh"])].append(r)
        for key in sorted(agg):
            rs = sorted(r["normalizedDistanceM"] for r in agg[key] if r["completed"])
            if not rs: continue
            bs = [r["maxAbsBetaDeg"] for r in agg[key] if r["completed"]]
            print("  brake %-18s %3.0f n=%2d median %.1f m (%.1f..%.1f) betaMax %.1f" % (key[0], key[1], len(rs), rs[len(rs) // 2], rs[0], rs[-1], max(bs)))
            if full:
                for r in agg[key]: print("      %-6s %.1f m beta %.1f %s" % (short.get(r["id"], r["id"]), r["normalizedDistanceM"], r["maxAbsBetaDeg"], r["note"]))
    drifts = rows(path, "DRIFT")
    if drifts:
        agg = collections.defaultdict(list)
        for r in drifts: agg[(r["mode"], r["kind"], r["targetKmh"])].append(r)
        for key in sorted(agg):
            rs = [r for r in agg[key] if r["completed"]]
            if not rs: continue
            n = len(rs); mean = lambda k: sum(r[k] for r in rs) / n
            print("  drift %-12s %-10s %3.0f n=%2d spun=%2d init=%2d window %.2fs angle %.1f" % (
                key[0], key[1], key[2], n, sum(r["spun"] for r in rs), sum(r["initiatedAtS"] >= 0 for r in rs), mean("driftWindowS"), mean("meanHoldAngleDeg")))
