using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    // A closed original source may continue in its SAME directed lane. This
    // never authorizes a U-turn, a change to the opposing lane, or an A7 port.
    public static bool ExactClosedLaneContinuation(Lane from,Lane to)
    {
        if(!NeonMapRebuildMode.Enabled||from==null||to==null||!ReferenceEquals(from,to)||from.Road.Start!=from.Road.End||from.Road.Kind==RoadKind.Motorway)return false;
        foreach(var line in NeonExactRoadLayout.Shared.Lines)
            if(line.Id==from.Road.SourceId)return line.IsClosed&&line.Class!=NeonMasterPlan.RoadClass.Motorway;
        return false;
    }
    static Vector3[] ExactClosedContinuationPoints(Lane lane)
    {
        NeonExactRoadLayout.Line line=null;foreach(var candidate in NeonExactRoadLayout.Shared.Lines)if(candidate.Id==lane.Road.SourceId){line=candidate;break;}
        if(line==null||!line.IsClosed)throw new InvalidOperationException("Original closed source required");
        float offset=line.SourceKind=="round"?0f:line.Width*.25f+lane.Index*lane.Road.LaneWidth;
        // Same production lane offset, on the complete existing source path.
        // Preserve the tail and head around the authored seam instead of
        // drawing a new Bezier shortcut through a circle's grass interior.
        var path=Offset(Copy(lane.Road.Points),lane.Forward,offset);
        for(int i=0;i<path.Length;i++)path[i].y=NeonExactRoadWorld.Height(new Vector2(path[i].x,path[i].z));
        var stations=new float[path.Length];for(int i=1;i<path.Length;i++)stations[i]=stations[i-1]+Vector3.Distance(path[i-1],path[i]);
        Vector3 start=lane.Points[lane.Points.Count-1],end=lane.Points[0];
        float Project(Vector3 p,out float gap)
        {
            gap=float.PositiveInfinity;float best=0;
            for(int i=1;i<path.Length;i++)
            {
                Vector3 d=path[i]-path[i-1];float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector3.Dot(p-path[i-1],d)/d.sqrMagnitude):0;
                float distance=Vector3.Distance(p,path[i-1]+d*t);if(distance<gap){gap=distance;best=stations[i-1]+t*(stations[i]-stations[i-1]);}
            }
            return best;
        }
        float a=Project(start,out float startGap),b=Project(end,out float endGap),length=stations[stations.Length-1];
        if(startGap>.5f||endGap>.5f||a<length*.5f||b>length*.5f)throw new InvalidOperationException("Closed lane trim cannot be matched to its original seam");
        var result=new List<Vector3>{start};
        void Add(Vector3 p){if(Vector3.Distance(result[result.Count-1],p)>.0001f)result.Add(p);}
        for(int i=0;i<path.Length;i++)if(stations[i]>a+.001f)Add(path[i]);
        // The source seam closes; sampled offset endpoint tangents can differ.
        // Retain both actual offset endpoints, subject to real support checks.
        for(int i=0;i<path.Length;i++)if(stations[i]<b-.001f)Add(path[i]);Add(end);
        if(result.Count<2)throw new InvalidOperationException("Closed source continuation is empty");
        return result.ToArray();
    }
}
