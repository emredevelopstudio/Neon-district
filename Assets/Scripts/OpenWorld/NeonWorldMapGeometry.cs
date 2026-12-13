using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Reads exactly the geometry used by the procedural open world. Rectangles
// and triangles are in world X/Z metres, independent of which chunks are live.
// This is surface data only; it makes no claim about navigable routing.
public sealed class NeonWorldMapGeometry
{
    public readonly List<Rect> Rectangles;
    public readonly List<Vector2> Triangles;
    public readonly IReadOnlyList<NeonPhase5A3RoadGraph.Road> AdditionalRoads;
    public readonly Vector2 Garage;
    public readonly Vector2 Workshop;

    private NeonWorldMapGeometry(List<Rect> rectangles, List<Vector2> triangles, IReadOnlyList<NeonPhase5A3RoadGraph.Road> additionalRoads, Vector2 garage, Vector2 workshop)
    {
        Rectangles = rectangles; Triangles = triangles; AdditionalRoads = additionalRoads; Garage = garage; Workshop = workshop;
    }

    public static bool TryCreate(out NeonWorldMapGeometry geometry, out string reason)
    {
        geometry = null;
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity")
        { reason = "Open-world scene is not active"; return false; }
        var streamer = Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || !streamer.isActiveAndEnabled)
        { reason = "The procedural world streamer is not active"; return false; }
        if(NeonMapRebuildMode.Enabled)
        {
            var garageFloor=FindBox("Garage floor");
            if(garageFloor==null){reason="Actual property floor unavailable";return false;}
            var mapTriangles=new List<Vector2>();
            foreach(var surface in NeonMapRoadReferences.VisibleCorridors)
                foreach(var face in NeonExactRoadWorld.ClipLegacyMapFace(surface.PolygonXZ))
                    for(int i=1;i+1<face.Length;i++){mapTriangles.Add(face[0]);mapTriangles.Add(face[i]);mapTriangles.Add(face[i+1]);}
            NeonExactRoadWorld.AppendMapTriangles(mapTriangles);
            NeonExactPrivateAccess.AppendMapTriangles(mapTriangles);
            Vector3 home=garageFloor.bounds.center;
            geometry=new NeonWorldMapGeometry(new List<Rect>(),mapTriangles,System.Array.Empty<NeonPhase5A3RoadGraph.Road>(),
                new Vector2(home.x,home.z),new Vector2(NeonTuningWorkshop.BayCenter.x,NeonTuningWorkshop.BayCenter.z));
            reason=null;return true;
        }
        var road = FindBox("Original workshop road");
        var driveway = FindBox("Garage driveway");
        var garage = FindBox("Garage floor");
        if (road == null || driveway == null || garage == null)
        { reason = "Original road, garage driveway or garage floor collider is unavailable"; return false; }
        var rectangles = NeonOpenWorldRoads.GetMapRoadSurfaces();
        var triangles = NeonOpenWorldRoads.GetMapConnectorTriangles();
        NeonMasterPlanRoundabouts.AppendMapTriangles(triangles);
        triangles.AddRange(NeonWorkshopIntersection.GetMapRoadCornerTriangles());
        NeonAutobahnScenery.AppendMapTriangles(triangles);
        if(NeonMotorsportTurningHead.Enabled)NeonMotorsportTurningHead.AppendMap(triangles);
        if(NeonWorldExpansionPlan.Enabled)foreach(var r in NeonWorldExpansionPlan.Roads)
        {
            if(NeonExactRoadWorld.Enabled&&r.masterPlan)continue;
            for(int i=1;i<r.points.Length;i++)
            {
                var a=r.points[i-1];var b=r.points[i];
                var da=r.points[i]-r.points[Mathf.Max(0,i-2)];
                var db=r.points[Mathf.Min(r.points.Length-1,i+1)]-r.points[i-1];
                var rightA=new Vector3(da.z,0,-da.x).normalized*r.width*.5f;
                var rightB=new Vector3(db.z,0,-db.x).normalized*r.width*.5f;
                Vector2 v= new Vector2(a.x-rightA.x,a.z-rightA.z), w=new Vector2(b.x-rightB.x,b.z-rightB.z),
                    u=new Vector2(b.x+rightB.x,b.z+rightB.z),t=new Vector2(a.x+rightA.x,a.z+rightA.z);
                triangles.Add(v);triangles.Add(w);triangles.Add(u);triangles.Add(v);triangles.Add(u);triangles.Add(t);
            }
        }
        if(NeonExactRoadWorld.Enabled)
        {
            // The exact-mode graph contains the retained real roads and the
            // canonical additions, with obsolete detours/courts excluded.
            // Clip legacy ribbons by the same cuts as their physical meshes;
            // do not draw an old centre-crossing through a new traffic island.
            rectangles.Clear();triangles.Clear();
            foreach(var source in NeonEuropeanRoadNetwork.Shared.Roads)
            {
                if(source.SourceId.StartsWith("map:",System.StringComparison.Ordinal))continue;
                for(int i=1;i<source.Points.Count;i++)
                {
                    var a=source.Points[i-1];var b=source.Points[i];
                    var da=source.Points[i]-source.Points[Mathf.Max(0,i-2)];
                    var db=source.Points[Mathf.Min(source.Points.Count-1,i+1)]-source.Points[i-1];
                    var ra=NeonEuropeanRoadNetwork.Right(da)*source.Width*.5f;var rb=NeonEuropeanRoadNetwork.Right(db)*source.Width*.5f;
                    var polygon=new[]{new Vector2(a.x-ra.x,a.z-ra.z),new Vector2(b.x-rb.x,b.z-rb.z),
                        new Vector2(b.x+rb.x,b.z+rb.z),new Vector2(a.x+ra.x,a.z+ra.z)};
                    foreach(var face in NeonExactRoadWorld.ClipLegacyMapFace(polygon))
                        for(int k=1;k+1<face.Length;k++){triangles.Add(face[0]);triangles.Add(face[k]);triangles.Add(face[k+1]);}
                }
            }
            NeonExactRoadWorld.AppendMapTriangles(triangles);
        }
        AddBoxTop(triangles, road);
        AddBoxTop(triangles, driveway);
        Vector3 garageCenter = garage.bounds.center;
        geometry = new NeonWorldMapGeometry(rectangles, triangles, NeonPhase5A3RoadGraph.Build().Roads,
            new Vector2(garageCenter.x, garageCenter.z),
            new Vector2(NeonTuningWorkshop.BayCenter.x, NeonTuningWorkshop.BayCenter.z));
        reason = null;
        return true;
    }

    private static BoxCollider FindBox(string name)
    {
        GameObject item = GameObject.Find(name);
        BoxCollider box = item != null ? item.GetComponent<BoxCollider>() : null;
        return box != null && box.enabled && !box.isTrigger ? box : null;
    }

    private static void AddBoxTop(List<Vector2> triangles, BoxCollider box)
    {
        Vector3 c = box.center, h = box.size * .5f;
        Vector3 a = box.transform.TransformPoint(c + new Vector3(-h.x, h.y, -h.z));
        Vector3 b = box.transform.TransformPoint(c + new Vector3(-h.x, h.y, h.z));
        Vector3 d = box.transform.TransformPoint(c + new Vector3(h.x, h.y, -h.z));
        Vector3 e = box.transform.TransformPoint(c + new Vector3(h.x, h.y, h.z));
        triangles.Add(new Vector2(a.x, a.z)); triangles.Add(new Vector2(b.x, b.z)); triangles.Add(new Vector2(e.x, e.z));
        triangles.Add(new Vector2(a.x, a.z)); triangles.Add(new Vector2(e.x, e.z)); triangles.Add(new Vector2(d.x, d.z));
    }
}
