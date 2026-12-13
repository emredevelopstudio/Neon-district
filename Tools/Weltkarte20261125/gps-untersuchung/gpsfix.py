"""Nur Probe in der Testkopie: Ausweichsuche fuer Ziele auf Kreuzungsverbindungen (Codestand des Hauptbuilds)."""
import pathlib, sys
S = pathlib.Path(sys.argv[1]); src = pathlib.Path(sys.argv[2]); out = S / 'stage/gps'; out.mkdir(parents=True, exist_ok=True)
t = src.read_bytes().decode('utf-8-sig').replace('\r\n', '\n')
def sub(old, new):
    global t
    assert t.count(old) == 1, (t.count(old), old[:80]); t = t.replace(old, new)
sub("        if(string.IsNullOrEmpty(nearest.RoadGroup))return new List<Snap>();\n        var byLane",
    "        // Between two lanes a target snaps to a junction movement, which belongs\n        // to no road. Any existing lane or movement beside it may then be used.\n        bool crossing=string.IsNullOrEmpty(nearest.RoadGroup);\n        var byLane")
sub("if(s.RoadGroup!=nearest.RoadGroup||s.LaneId==nearest.LaneId)continue;\n            Vector2 a=XZ(s.Start),d=XZ(s.End)-a;if(d.sqrMagnitude<.000001f)continue;\n            float t=Mathf.Clamp01(Vector2.Dot(destination-a,d)/d.sqrMagnitude);\n            Vector3 point=Vector3.Lerp(s.Start,s.End,t);float distance=Vector2.Distance(XZ(point),destination);\n            if(distance>MaxSnap||Mathf.Abs(point.y-original.Point.y)>3f)continue;\n            if(!byLane.TryGetValue(s.LaneId,out Snap previous)||distance<previous.Distance)\n                byLane[s.LaneId]=",
    "if(crossing?s.Chain==nearest.Chain:s.RoadGroup!=nearest.RoadGroup||s.LaneId==nearest.LaneId)continue;\n            Vector2 a=XZ(s.Start),d=XZ(s.End)-a;if(d.sqrMagnitude<.000001f)continue;\n            float t=Mathf.Clamp01(Vector2.Dot(destination-a,d)/d.sqrMagnitude);\n            Vector3 point=Vector3.Lerp(s.Start,s.End,t);float distance=Vector2.Distance(XZ(point),destination);\n            if(distance>MaxSnap||Mathf.Abs(point.y-original.Point.y)>3f)continue;\n            if(!byLane.TryGetValue(s.LaneId,out Snap previous)||distance<previous.Distance)\n                byLane[s.LaneId]=")
(out / 'NeonGpsRoute.cs').write_bytes(t.replace('\n', '\r\n').encode('utf-8'))
p = (S / 'stage/r13/NeonWorldMap.PlanShots.cs').read_bytes().decode('utf-8').replace('\r\n', '\n')
old = "        RouteToCircuit(NeonRingCircuit.Entrance);\n"
assert p.count(old) == 1
p = p.replace(old, """        int routed = 0; foreach (var place in mapPlaces)
        {
            PlanMapPlaceRoute(place, null);
            var end = routeAvailable ? gps.Points[gps.Points.Count - 1] : Vector2.zero;
            report.Add("ALLE " + (routeAvailable ? "ok " : "FEHLT ") + place.id + " " + (routeAvailable ? FormatDistance(gps.Distance) + " Endabstand " + Vector2.Distance(end, Waypoint).ToString("F1") + " m" : ""));
            if (routeAvailable) routed++;
        }
        report.Add("ALLE " + routed + "/" + mapPlaces.Count);
        PlanMapPlaceRoute(mapPlaces.Find(x => x.id == "motortreff"), null);
        FitWorld(viewport); yield return Shot("6a-Route-Gleis7");
        View(new Vector2(1680f, -1900f), 1500f); yield return Shot("6b-Route-Gleis7-nah");
        FitWorld(viewport);
""" + old)
(out / 'NeonWorldMap.PlanShots.cs').write_bytes(p.replace('\n', '\r\n').encode('utf-8'))
