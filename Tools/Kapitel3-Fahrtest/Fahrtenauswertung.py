"""Fasst die unveränderten Windows-Fahrtprotokolle je Mission zusammen."""
import csv
import json
import re
import sys
from pathlib import Path


def summarize(folder):
    with (folder / "Konvoifahrt.csv").open(encoding="utf-8-sig", newline="") as stream:
        all_rows = list(csv.DictReader(stream, delimiter=";"))
    log = (folder / "Player.log").read_text(encoding="utf-8-sig", errors="replace").splitlines()
    events = {mission: [] for mission in (1, 2, 3)}
    leg_evidence = {mission: [] for mission in events}
    mission_ids = {"scene-place": 1, "scene-traces": 2, "scene-respect": 3}
    current = None
    for line in log:
        begin = re.search(r"Beginn von (scene-(?:place|traces|respect))", line)
        resumed = re.search(r"(?:WIEDERAUFNAHME|FORTSETZUNG START) · M([123])", line)
        if begin:
            current = mission_ids[begin[1]]
        elif resumed:
            current = int(resumed[1])
        elif line.startswith("QA WERKSHOF PARKEN"):
            current = 3
        if line.startswith("QA KAROSSERIEKONTAKT") and current is not None:
            events[current].append(line)
        if line.startswith(("CHAPTER3 LEG PASS", "FORTSETZUNG ETAPPE", "CHAPTER3 FORTSETZUNG PASS")) and current is not None:
            leg_evidence[current].append(line)
    result = []
    for mission in sorted({int(row["mission"]) for row in all_rows}):
        rows = [r for r in all_rows if int(r["mission"]) == mission]
        def values(column):
            return [float(r[column]) for r in rows]
        def longest_wait():
            last_metres = float(rows[0]["routeMetres"])
            since = float(rows[0]["realtime"])
            longest = 0.0
            for row in rows:
                now, metres = float(row["realtime"]), float(row["routeMetres"])
                if abs(metres-last_metres) > .5:
                    since, last_metres = now, metres
                else:
                    longest = max(longest, now-since)
            return round(longest, 2)
        speeds = sorted(values("speedKmh"))
        result.append({
            "mission": mission, "samples": len(rows),
            "observedSeconds": round(values("realtime")[-1]-values("realtime")[0], 2),
            "routeLengthMetres": max(values("routeLength")),
            "firstLeadRouteMetres": values("routeMetres")[0],
            "lastLeadRouteMetres": values("routeMetres")[-1],
            "observedPlayerDistanceMetres": max(values("playerMetres")),
            "observedLeaderDistanceMetres": max(values("leaderMetres")),
            "longestObservedLeaderWaitSeconds": longest_wait(),
            "maximumRecordedSpeedKmh": speeds[-1],
            "medianRecordedSpeedKmh": speeds[len(speeds)//2],
            "recordedBodyContacts": events[mission],
            "measuredArrival": leg_evidence[mission],
            "timeScaleRange": [min(values("timeScale")), max(values("timeScale"))]
        })
    baseline = folder / "Fahrgrundlage.json"
    starts = json.loads(baseline.read_text(encoding="utf-8-sig")) if baseline.exists() else None
    return {
        "run": folder.name,
        "result": (folder / "Ergebnis.txt").read_text(encoding="utf-8-sig").splitlines()[0],
        "fixture": starts,
        "finishedAfterReload": any("Alle drei Abschlüsse" in line or "FORTSETZUNG NEUSTART PASS" in line for line in log),
        "reportedBodyContacts": [line for line in log if line.startswith("QA KAROSSERIEKONTAKT")],
        "source": "Konvoifahrt.csv, gemessene Werte des echten Windows-Spielers. Der Originalprüfer meldet seine exakten Segmentabschlüsse im Player.log.",
        "missions": result
    }


if __name__ == "__main__":
    for argument in sys.argv[1:]:
        run = Path(argument)
        (run / "Fahrtenauswertung.json").write_text(
            json.dumps(summarize(run), ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
