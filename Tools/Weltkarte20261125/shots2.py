"""python shots2.py <PlanShots.cs> <out> [reisen]  - alle Kartenorte routen; optional alle Schnellreisen (nur Testkopie)."""
import pathlib, sys
raw = pathlib.Path(sys.argv[1]).read_bytes().decode('utf-8-sig'); crlf = '\r\n' in raw; t = raw.replace('\r\n', '\n')
def sub(old, new):
    global t
    assert t.count(old) == 1, (t.count(old), old[:90]); t = t.replace(old, new)
sub("        RouteToCircuit(NeonRingCircuit.Entrance);\n", """        // Every catalogue place must be reachable by GPS, close to its target.
        foreach (var place in mapPlaces)
        {
            PlanMapPlaceRoute(place, null);
            float gap = routeAvailable ? Vector2.Distance(gps.Points[gps.Points.Count - 1], Waypoint) : float.NaN;
            Report(HasWaypoint && routeAvailable && gap < 13f, "GPS route to place " + place.id + " (" + (routeAvailable ? FormatDistance(gps.Distance) + ", ends " + gap.ToString("F1") + " m away" : "none") + ")");
        }
        int meeting = mapPlaces.FindIndex(p => p.id == "motortreff");
        if (meeting >= 0)
        {
            PlanMapPlaceRoute(mapPlaces[meeting], null);
            View(mapPlaces[meeting].position + new Vector2(0f, 90f), 1500f);
            yield return Shot("6a-Route-Gleis7");
        }
        RouteToCircuit(NeonRingCircuit.Entrance);
""")
if len(sys.argv) > 3:
    sub("        if (!complete) throw new InvalidOperationException(", """        foreach (var stop in NeonFastTravelPoints.All)
        {
            float ready = Time.realtimeSinceStartup + 40f;
            while ((!CanFastTravel || Time.timeScale <= 0f || IsOpen) && Time.realtimeSinceStartup < ready) yield return null;
            bool opened = OpenFastTravel(); yield return null;
            if (opened) StartCoroutine(Travel(new NeonFastTravelPoints.Point("qa-" + stop.Id, stop.Name, stop.Position, stop.Heading, true)));
            yield return null;
            float limit = Time.realtimeSinceStartup + 90f;
            while (traveling && Time.realtimeSinceStartup < limit) yield return null;
            report.Add("REISE " + stop.Id + " opened=" + opened + " angekommen=" + (Vector3.Distance(car.transform.position, stop.Position) < 10f) + " Auto=" + car.transform.position.ToString("F1") + " Blick=" + car.transform.eulerAngles.y.ToString("F0") + " Meldung=" + travelNotice + " Sperre=" + FastTravelBlockedReason);
            if (IsOpen) CloseMap();
            for (int i = 0; i < 60; i++) yield return null;
            if (stop.Id.StartsWith("city_")) yield return Shot("9-Ankunft-" + stop.Id);
        }
        if (!complete) throw new InvalidOperationException(""")
pathlib.Path(sys.argv[2]).write_bytes((t.replace('\n', '\r\n') if crlf else t).encode('utf-8'))
