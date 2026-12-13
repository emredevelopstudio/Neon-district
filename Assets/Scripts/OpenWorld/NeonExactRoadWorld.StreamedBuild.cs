using System;
using System.Collections;
using UnityEngine;

public static partial class NeonExactRoadWorld
{
    // Native mesh upload/cooking remains atomic. This is a lifetime maximum,
    // not a claim that an indivisible engine operation fits the slice budget.
    public static double MaximumRoadSurfaceCommitMilliseconds { get; private set; }
    public static double MaximumCanonicalSourceIndexMilliseconds { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStreamedRoadBuildTimings()=>MaximumRoadSurfaceCommitMilliseconds=MaximumCanonicalSourceIndexMilliseconds=0;

    static double RoadBuildElapsed(long start)=>(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;

    // Same canonical polygons, emission order, mesh data and collider settings
    // as Build. Only the scheduling of those operations differs.
    public static IEnumerator BuildStreamed(Transform parent,int x,int z,double budgetMilliseconds=2.0)
    {
        if(parent==null)throw new ArgumentNullException(nameof(parent));
        if(!(budgetMilliseconds>0)||double.IsInfinity(budgetMilliseconds))throw new ArgumentOutOfRangeException(nameof(budgetMilliseconds));
        long sourceStarted=System.Diagnostics.Stopwatch.GetTimestamp();
        var source=Canonical;
        MaximumCanonicalSourceIndexMilliseconds=Math.Max(MaximumCanonicalSourceIndexMilliseconds,RoadBuildElapsed(sourceStarted));
        yield return "Exact canonical source index";
        if(parent==null)yield break;
        ChunkPolygons g=null;
        var prepare=source.ChunkStreamed(x,z,budgetMilliseconds,ready=>g=ready);
        try
        {
            while(prepare.MoveNext())
            {
                if(parent==null)yield break;
                yield return prepare.Current;
            }
        }
        finally{(prepare as IDisposable)?.Dispose();}
        if(parent==null)yield break;
        if(g==null)throw new InvalidOperationException("Native road partition preparation did not commit");
        var origin=new Vector3(-5000f+x*1000f,0,-5000f+z*1000f);
        var root=new GameObject("Exact map roads "+x+","+z);root.transform.SetParent(parent,false);root.transform.position=origin;
        yield return "Exact source road partitions";
        var asphalt=new Batch(origin);var paving=new Batch(origin);var paint=new Batch(origin);var islands=new Batch(origin);int count=0;
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        foreach(var p in g.Asphalt)
        {
            if(root==null||parent==null)yield break;
            EmitTerrain(asphalt,p,0);
            if(++count%24==0||RoadBuildElapsed(started)>=budgetMilliseconds){yield return "Exact asphalt terrain partitions";started=System.Diagnostics.Stopwatch.GetTimestamp();}
        }
        foreach(var p in g.Paving)
        {
            if(root==null||parent==null)yield break;
            EmitTerrain(paving,p,.12f);
            if(++count%24==0||RoadBuildElapsed(started)>=budgetMilliseconds){yield return "Exact open sidewalk partitions";started=System.Diagnostics.Stopwatch.GetTimestamp();}
        }
        foreach(var p in g.Paint)
        {
            if(root==null||parent==null)yield break;
            EmitTerrain(paint,p,.008f);
            if(++count%64==0||RoadBuildElapsed(started)>=budgetMilliseconds){yield return "Exact junction markings";started=System.Diagnostics.Stopwatch.GetTimestamp();}
        }
        foreach(var p in g.Islands)
        {
            if(root==null||parent==null)yield break;
            EmitTerrain(islands,p,.12f);
            if(RoadBuildElapsed(started)>=budgetMilliseconds){yield return "Exact roundabout island partitions";started=System.Diagnostics.Stopwatch.GetTimestamp();}
        }
        if(root==null||parent==null)yield break;
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        AddObject(root.transform,asphalt.Data(),AsphaltName,NeonRoadSurface.Shared,true);
        MaximumRoadSurfaceCommitMilliseconds=Math.Max(MaximumRoadSurfaceCommitMilliseconds,RoadBuildElapsed(started));
        yield return "Exact asphalt upload and collider";
        if(root==null||parent==null)yield break;
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        AddObject(root.transform,paving.Data(),PavementName,NeonLandscapeSurface.Paving,true);
        MaximumRoadSurfaceCommitMilliseconds=Math.Max(MaximumRoadSurfaceCommitMilliseconds,RoadBuildElapsed(started));
        yield return "Exact sidewalk upload and collider";
        if(root==null||parent==null)yield break;
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        AddObject(root.transform,paint.Data(),MarkingsName,NeonRoadSurface.WhitePaint,false);
        MaximumRoadSurfaceCommitMilliseconds=Math.Max(MaximumRoadSurfaceCommitMilliseconds,RoadBuildElapsed(started));
        yield return "Exact marking upload";
        if(root==null||parent==null)yield break;
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        AddObject(root.transform,islands.Data(),IslandsName,NeonLandscapeSurface.Paving,true);
        MaximumRoadSurfaceCommitMilliseconds=Math.Max(MaximumRoadSurfaceCommitMilliseconds,RoadBuildElapsed(started));
        yield return "Exact island upload and collider";
        if(root==null||parent==null)yield break;
        var reconciliation=OpenLegacySurfacesIncremental(parent,budgetMilliseconds);
        try{while(reconciliation.MoveNext())yield return reconciliation.Current;}
        finally{(reconciliation as IDisposable)?.Dispose();}
        if(root!=null&&Application.isPlaying&&NeonMapRebuildMode.Enabled)NeonExactRoadEdgeOwner.Register(root.transform,x,z);
    }
}
