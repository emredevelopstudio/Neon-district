#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NeonMapRouteRangesValidation
{
    [Serializable] sealed class Point{public Vector3 world;}
    [Serializable] sealed class Path{public Point[] points;}
    [Serializable] sealed class Proof{public bool passed;public int routes,queries,segmentsChecked,joinsChecked,joinsBitChecked,mutationsChecked;public string scope="Native Unity math; original captured GPS input and all actual master-plan lines. Every formerly accepted segment/join remains in original order. No GPU pixel or FPS result is inferred.";}
    public static void Run()
    {
        try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        var proof=new Proof();var routes=new List<List<Vector2>>();
        string path="Projektmaterial/Strassenausbau/Stadtverbesserung20261112/Windows/High-Candidate21-R2/DrivePath-GPS-Streaming.json";
        if(!File.Exists(path))throw new InvalidOperationException("Real captured GPS input missing");
        var saved=JsonUtility.FromJson<Path>(File.ReadAllText(path));var actual=new List<Vector2>();foreach(var p in saved.points)actual.Add(new Vector2(p.world.x,p.world.z));routes.Add(actual);
        foreach(var line in NeonMasterPlan.Load().Lines)routes.Add(new List<Vector2>(line.points));
        // Crossings, exact block boundaries, a repeated/replaced same-count
        // route, and a wholly outside segment retain conservative behaviour.
        var edge=new List<Vector2>();for(int i=0;i<97;i++)edge.Add(new Vector2(i<32?-1000:i<64?1000:-1000,i%2==0?-2:2));routes.Add(edge);
        long revision=1;var ranges=new NeonMapRouteRenderRanges();
        foreach(var points in routes)
        {
            ranges.Prepare(points,revision++);proof.routes++;
            for(int v=0;v<19;v++)
            {
                Vector2 center=points.Count>0?points[(v*73)%points.Count]:Vector2.zero;
                float span=v%3==0?220:v%3==1?740:10000;
                var area=Rect.MinMaxRect(center.x-span*.5f,center.y-span*.5f,center.x+span*.5f,center.y+span*.5f);
                float half=v%2==0?2.2f:17.6f;var segments=new List<int>();var joins=new List<int>();
                for(int b=0;b<ranges.BlockCount;b++)if(ranges.Visible(b,half,area))
                {
                    for(int i=Math.Max(1,ranges.First(b));i<ranges.End(b);i++)if(NeonMapDrawSpatialIndex.StrokeOverlaps(points[i-1],points[i],half,area))segments.Add(i);
                    for(int i=ranges.First(b);i<ranges.End(b);i++)if(NeonMapDrawSpatialIndex.JoinOverlaps(points[i],half,area))joins.Add(i);
                }
                int si=0,ji=0;
                for(int i=1;i<points.Count;i++)if(NeonMapDrawSpatialIndex.StrokeOverlaps(points[i-1],points[i],half,area))
                {if(si>=segments.Count||segments[si++]!=i)throw new InvalidOperationException("Route block dropped/reordered an accepted segment");proof.segmentsChecked++;}
                for(int i=0;i<points.Count;i++)if(NeonMapDrawSpatialIndex.JoinOverlaps(points[i],half,area))
                {if(ji>=joins.Count||joins[ji++]!=i)throw new InvalidOperationException("Route block dropped/reordered an accepted join");proof.joinsChecked++;}
                if(si!=segments.Count||ji!=joins.Count)throw new InvalidOperationException("Unexpected duplicate route draw");proof.queries++;
            }
        }
        var mutable=new List<Vector2>{Vector2.zero,Vector2.one};ranges.Prepare(mutable,revision++);
        mutable[0]=new Vector2(5000,5000);mutable[1]=new Vector2(5001,5001);ranges.Prepare(mutable,revision++);
        if(ranges.Visible(0,1,new Rect(-10,-10,20,20)))throw new InvalidOperationException("Same-count replacement retained stale route bounds");proof.mutationsChecked++;
        mutable.Clear();ranges.Prepare(mutable,revision++);if(ranges.BlockCount!=0)throw new InvalidOperationException("Failed route retained visible cached points");proof.mutationsChecked++;
        var cached=typeof(NeonWorldMap).GetField("routeJoinDirections",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).GetValue(null)as Vector2[];
        for(int i=0;i<9;i++)foreach(float half in new[]{.0001f,1f,2.6f,17.6f,300f})
        {float a=i*Mathf.PI*.25f;var old=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*half;var now=cached[i]*half;if(BitConverter.SingleToInt32Bits(old.x)!=BitConverter.SingleToInt32Bits(now.x)||BitConverter.SingleToInt32Bits(old.y)!=BitConverter.SingleToInt32Bits(now.y))throw new InvalidOperationException("Cached join changed float bits");proof.joinsBitChecked++;}
        proof.passed=true;const string folder="Projektmaterial/Strassenausbau/Stadtfortsetzung20261112B/Minimap";Directory.CreateDirectory(folder);File.WriteAllText(folder+"/Native-Route-Ranges-Proof.json",JsonUtility.ToJson(proof,true));Debug.Log("NATIVE ROUTE RANGES PASS queries="+proof.queries+" original accepted segments="+proof.segmentsChecked);
    }
}
#endif
