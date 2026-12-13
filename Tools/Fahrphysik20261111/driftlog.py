import sys, json, collections

# usage: driftlog.py tag=report.json ... [--mode=Arcade] [--kind=power] [--rows]
mode = kind = None; rows = False; files = []
for a in sys.argv[1:]:
    if a.startswith("--mode="): mode = a[7:]
    elif a.startswith("--kind="): kind = a[7:]
    elif a == "--rows": rows = True
    else: files.append(a.split("=", 1))
R = []
for tag, p in files:
    for j in json.load(open(p, encoding="utf-8-sig"))["drifts"]:
        if not j.get("completed"): continue
        j["tag"] = tag; j["kind"] = j.get("kind") or "drift"; R.append(j)
R = [j for j in R if (not mode or j["mode"].startswith(mode)) and (not kind or j["kind"] == kind)]
if rows:
    for j in sorted(R, key=lambda j: (j["kind"], j["id"], j["mode"], j["targetKmh"], j["tag"])):
        extra = "" if j["kind"] != "transition" else " | trans %5.2f s oppWin %.2f oppMean %4.1f oppMax %4.1f" % (
            j["transitionS"], j["oppositeWindowS"], j["oppositeMeanAngleDeg"], j["oppositeMaxAngleDeg"])
        print("%-8s %-10s %-22s %-10s %3.0f init %5.2f max %4.1f hold %4.1f win %4.2f long %4.2f slip %4.1f end %3.0f rec %5.2f %s%s%s" % (
            j["tag"], j["kind"], j["id"], j["mode"], j["targetKmh"], j["initiatedAtS"], j["maxAngleDeg"], j["meanHoldAngleDeg"],
            j["driftWindowS"], j["longestWindowS"], j.get("peakRearSlip", 0), j["holdEndKmh"], j["recoverS"],
            "S" if j["spun"] else " ", "H" if j["handbrakeUsed"] else " ", extra))
agg = collections.defaultdict(list)
for j in R: agg[(j["kind"], j["mode"], j["targetKmh"], j["tag"])].append(j)
print("kind       mode       speed tag      n | init%  window longest hold  spins | transS oppWin oppMean")
for k in sorted(agg):
    v = agg[k]; n = len(v); m = lambda key: sum(x[key] for x in v) / n
    init = 100.0 * sum(1 for x in v if x["initiatedAtS"] >= 0 and not (x["kind"] == "power" and x["initiatedAtS"] > 2.5)) / n
    tr = [x["transitionS"] for x in v if x.get("transitionS", -1) >= 0]
    print("%-10s %-10s %3.0f   %-8s %2d | %4.0f   %.2f   %.2f    %4.1f  %d    | %s %.2f  %4.1f" % (
        k[0], k[1], k[2], k[3], n, init, m("driftWindowS"), m("longestWindowS"), m("meanHoldAngleDeg"), sum(x["spun"] for x in v),
        ("%.2f(%d)" % (sum(tr) / len(tr), len(tr))) if tr else "  -   ", m("oppositeWindowS") if "oppositeWindowS" in v[0] else 0,
        m("oppositeMeanAngleDeg") if "oppositeMeanAngleDeg" in v[0] else 0))
