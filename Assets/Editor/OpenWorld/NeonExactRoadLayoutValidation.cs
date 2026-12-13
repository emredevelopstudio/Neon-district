#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only validation of source identity, unchanged XZ and footprint
/// geometry. Does not start play mode, build roads, or certify real colliders.</summary>
public static class NeonExactRoadLayoutValidation
{
    [MenuItem("Neon District/Test/Exact native road layout")]
    public static void Run()
    {
        try
        {
            Validate();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else throw;
        }
    }

    public static void Validate()
    {
        var plan = NeonMasterPlan.Load(); Require(plan != null, "Native master plan loads");
        var asset = Resources.Load<TextAsset>(NeonExactRoadLayout.BindingResource); Require(asset != null, "Reviewed native bindings exist");
        var document = JsonUtility.FromJson<NeonExactRoadLayout.BindingDocument>(asset.text);
        string parserPath = Path.Combine(Application.dataPath, "Scripts/OpenWorld/NeonMasterPlan.cs");
        using (var sha = SHA256.Create())
            Require(document.parserSha256 == BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(parserPath))).Replace("-", "").ToLowerInvariant(), "Current parser source pin matches native export");
        var layout = NeonExactRoadLayout.Create(plan, asset.text);
        Require(layout.SourceComponentCount == document.lines.Length, "Complete native component multiset");
        var identities = new HashSet<string>(StringComparer.Ordinal);
        int nativePoints = 0, segments = 0;
        double length = 0;
        foreach (var line in layout.Lines)
        {
            Require(identities.Add(line.Id), "Stable unique line ID");
            if(line.SourceKind=="clover")Require(line.Class==NeonMasterPlan.RoadClass.Minor&&line.IsClosed&&line.PointCount==25,"Original clover circle geometry retained");
            Require(line.SourcePlanIndex >= 0,"Every street belongs to the unchanged source map; no independent additions");
            var original = plan.Lines[line.SourcePlanIndex];
            Require(original.cls == line.Class && original.points.Length == line.PointCount, "Native class and sample count retained");
            for (int i = 0; i < line.PointCount; i++)
            {
                EqualBits(original.points[i], line.PointsXZ[i], "Original native centerline point");
                EqualBits(original.normals[i], line.NormalsXZ[i], "Original native miter normal");
                nativePoints++;
            }
            Require(line.StationAtPoint(0) == 0 && line.LengthMetres > 0, "Planar station range");
            length += line.LengthMetres;
        }
        int clovers = 0;
        foreach (var binding in document.lines) if (binding.sourceKind == "clover") clovers++;
        Require(layout.ExcludedCloverComponentCount == 0 && layout.NativeLineCount == document.lines.Length, "Every original parsed component retained, including all twenty clover circles");
        foreach (var segment in layout.Segments)
        {
            Require(segment.Index == segments++, "Deterministic global segment index");
            EqualBits(segment.A, segment.Line.PointsXZ[segment.SourceSegmentIndex], "Segment retains native A");
            EqualBits(segment.B, segment.Line.PointsXZ[segment.SourceSegmentIndex + 1], "Segment retains native B");
            EqualBits(segment.NativeNormalA, segment.Line.NormalsXZ[segment.SourceSegmentIndex], "Segment retains native normal A");
            Require(segment.StationEnd > segment.StationStart && segment.HalfCorridorWidth >= segment.HalfWidth, "Valid segment station/corridor");
            Vector2 midpoint = new Vector2((float)(((double)segment.A.x + segment.B.x) * .5), (float)(((double)segment.A.y + segment.B.y) * .5));
            Require(!layout.CorridorClear(midpoint, new Vector2(1f, 1f), 37f, 0f, out var hit), "Road center conflicts with an oriented footprint");
            Require(hit.ClearanceMetres <= 0 && hit.PenetrationMetres >= 0 && hit.Footpoint.Line != null, "Conflict reports road footpoint");
        }
        if(NeonReferenceWorldRevision.Enabled)
        {
            int authoredClovers=0;foreach(var binding in document.lines)if(binding.sourceKind=="clover")authoredClovers++;
            Require(plan.Lines.Count>0&&layout.NativeLineCount==plan.Lines.Count&&layout.Lines.Count==document.lines.Length&&layout.AdditionLineCount==0&&clovers==authoredClovers,"Every current authored component and clover is independently bound at exact point bits");
        }
        else Require(layout.NativeLineCount == 275 && layout.AdditionLineCount == 0 && layout.Lines.Count == 275 && clovers == 20, "Pinned source contains all 275 original parsed road lines, including twenty clover circles");
        foreach (var pair in new[] {
            (NeonMasterPlan.RoadClass.Main,11f), (NeonMasterPlan.RoadClass.Minor,9f),
            (NeonMasterPlan.RoadClass.Residential,7f), (NeonMasterPlan.RoadClass.Service,7f),
            (NeonMasterPlan.RoadClass.Motorway,24f), (NeonMasterPlan.RoadClass.Track,14f) })
            Require(NeonExactRoadLayout.Width(pair.Item1) == pair.Item2, "Approved physical road width");
        ValidateFootprintGeometry();
        ValidateSpatialQueries(layout);
        ValidateRejection(plan, document);
        // MasterPlan exposes mutable arrays; canonical layout must own a copy.
        NeonExactRoadLayout.Line retained = null; foreach(var line in layout.Lines)if(line.SourcePlanIndex>=0){retained=line;break;} Require(retained!=null,"Native component available"); var mutable = plan.Lines[retained.SourcePlanIndex];
        Vector2 before = mutable.points[0];
        try { mutable.points[0] = before + Vector2.one; EqualBits(before, retained.PointsXZ[0], "Canonical copy is immutable from source consumer"); }
        finally { mutable.points[0] = before; }
        Debug.Log("EXACT ROAD LAYOUT PASS nativeComponents=" + layout.SourceComponentCount + " lines=" + layout.Lines.Count +
                  " cloverCirclesRetained=" + clovers + " nativePoints=" + nativePoints + " segments=" + segments + " planarMetres=" + length.ToString("R", System.Globalization.CultureInfo.InvariantCulture) +
                  "; unchanged native XZ/normals, oriented footprint geometry, spatial-query/brute-force agreement and invalid-bindings rejection. Physical meshes/colliders/navigation not certified by this test.");
    }

    static void ValidateFootprintGeometry()
    {
        CheckDistance(new Vector2(-10,0),new Vector2(10,0),Vector2.zero,new Vector2(2,2),0,0);
        CheckDistance(new Vector2(-10,3),new Vector2(10,3),Vector2.zero,new Vector2(2,2),0,2);
        CheckDistance(new Vector2(2,2),new Vector2(2,2),Vector2.zero,new Vector2(2,2),0,Math.Sqrt(2));
        CheckDistance(new Vector2(-10,2),new Vector2(10,2),Vector2.zero,new Vector2(2,2),45,2-Math.Sqrt(2));
        // Rotated narrow facade, kept as an OBB: its large world AABB must not
        // become the actual building reservation.
        CheckDistance(new Vector2(-10,5),new Vector2(10,5),Vector2.zero,new Vector2(8,2),90,1);
        CheckDistance(new Vector2(-10,5.000001f),new Vector2(10,5.000001f),Vector2.zero,new Vector2(8,2),90,1.0000009536743164);
    }

    static void ValidateSpatialQueries(NeonExactRoadLayout layout)
    {
        // Deterministic probes include negative cells and extension coordinates.
        for (int i=0;i<192;i++)
        {
            Vector2 center = new Vector2(-2300f + (i*719%10600), -5200f+(i*433%8500));
            Vector2 size = new Vector2(2+i%37,3+i%29); float yaw=i*47%360,margin=i%4;
            bool indexed = layout.CorridorClear(center,size,yaw,margin,out var indexedHit);
            float clearance = layout.Distance(center,size,yaw,out var globalHit);
            Require(indexed == (clearance > margin), "Unbounded indexed corridor result matches global geometry");
            if (!indexed) Require(Math.Abs(indexedHit.ClearanceMetres-(clearance-margin))<.002, "Indexed deepest conflict matches global clearance");
            Require(layout.TryNearest(center,out var footpoint) && footpoint.Line!=null && footpoint.SegmentT>=0 && footpoint.SegmentT<=1, "Global nearest road footpoint found");
        }
        Require(layout.CorridorClear(new Vector2(-30000,-30000),new Vector2(10,10),83,2,out _), "Outside-world query has no fixed-array failure");
    }

    static void ValidateRejection(NeonMasterPlan plan, NeonExactRoadLayout.BindingDocument original)
    {
        var changed=JsonUtility.FromJson<NeonExactRoadLayout.BindingDocument>(JsonUtility.ToJson(original));
        changed.lines[0].worldPointBits[0].xBits^=1;
        Reject(()=>NeonExactRoadLayout.Create(plan,JsonUtility.ToJson(changed)),"One changed native bit rejected");
        changed=JsonUtility.FromJson<NeonExactRoadLayout.BindingDocument>(JsonUtility.ToJson(original));
        changed.lines[1].id=changed.lines[0].id;
        Reject(()=>NeonExactRoadLayout.Create(plan,JsonUtility.ToJson(changed)),"Duplicate native ID rejected");
        changed=JsonUtility.FromJson<NeonExactRoadLayout.BindingDocument>(JsonUtility.ToJson(original));
        changed.mapSha256=new string('0',64);
        Reject(()=>NeonExactRoadLayout.Create(plan,JsonUtility.ToJson(changed)),"Stale map pin rejected");
    }

    static void CheckDistance(Vector2 a,Vector2 b,Vector2 center,Vector2 size,float yaw,double expected)
    {
        double actual=NeonExactRoadLayout.SegmentBoxDistance(a,b,center,size,yaw,out double t);
        Require(Math.Abs(actual-expected)<.000001 && t>=0 && t<=1,"Analytic segment/oriented-box distance expected="+expected+" actual="+actual);
    }
    static void EqualBits(Vector2 a,Vector2 b,string message)
    {
        Require(NeonExactRoadLayout.Bits(a.x)==NeonExactRoadLayout.Bits(b.x)&&NeonExactRoadLayout.Bits(a.y)==NeonExactRoadLayout.Bits(b.y),message);
    }
    static void Reject(Action action,string message)
    {
        bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Require(rejected,message);
    }
    static void Require(bool condition,string message)
    {
        if(!condition)throw new InvalidOperationException("EXACT ROAD LAYOUT FAIL: "+message);
    }
}
#endif
