using System;
using System.Collections.Generic;
using UnityEngine;

// An owned, editor-generated snapshot of the actual directed network. It
// preserves every driven point and movement, rather than replanning while
// streaming. Loading this asset is not itself an acceptance certificate.
public sealed class NeonExactNavigationBake : ScriptableObject
{
    public const int Format=4;
    public int version=Format;
    public string mapSha256,bindingSha256,sourceRevision,createdUtc,networkGeometrySha256,originalBuildingStockHash,profileInputsSha256;
    public int poiLayoutRevision;
    public string worldMode,urbanGeometrySha256,urbanPlacementSha256;
    public int urbanPolicyVersion,urbanParcelCount,urbanBuildingCount,urbanPaletteSize;
    public string editorProofSha256,editorProofPath;
    public bool acceptedNavigationAudit;
    public bool candidateTest,qaPending;
    public string buildPurpose,validationLabel,candidateEvidenceResource,candidateEvidenceSha256;
    [Serializable] public sealed class RoadData
    {
        public string id,sourceId,start,end;
        public NeonEuropeanRoadNetwork.RoadKind kind;
        public float width,laneWidth;
        public int laneCount;
        public bool oneWay;
        public Vector3[] points;
    }
    [Serializable] public sealed class LaneData
    {public string id,start,end;public int road,index;public bool forward;public Vector3[] points;}
    [Serializable] public sealed class MovementData
    {public int from,to;public NeonEuropeanRoadNetwork.Turn direction;public NeonEuropeanRoadNetwork.Priority rule;public Vector3[] points;}
    public RoadData[] roads;
    public LaneData[] lanes;
    public MovementData[] movements;
    public static NeonExactNavigationBake Capture(NeonEuropeanRoadNetwork.Network source)
    {
        var result=CreateInstance<NeonExactNavigationBake>();result.name="Exact road navigation bake";
        result.mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256;result.createdUtc=DateTime.UtcNow.ToString("o");
        result.roads=new RoadData[source.Roads.Count];result.lanes=new LaneData[source.Lanes.Count];result.movements=new MovementData[source.Movements.Count];
        var roadIndex=new Dictionary<NeonEuropeanRoadNetwork.Road,int>();var laneIndex=new Dictionary<NeonEuropeanRoadNetwork.Lane,int>();
        for(int i=0;i<result.roads.Length;i++)
        {
            var r=source.Roads[i];roadIndex.Add(r,i);
            result.roads[i]=new RoadData{id=r.Id,sourceId=r.SourceId,start=r.Start,end=r.End,kind=r.Kind,width=r.Width,laneWidth=r.LaneWidth,laneCount=r.LaneCount,oneWay=r.OneWay,points=Copy(r.Points)};
        }
        for(int i=0;i<result.lanes.Length;i++)
        {var l=source.Lanes[i];laneIndex.Add(l,i);result.lanes[i]=new LaneData{id=l.Id,start=l.Start,end=l.End,road=roadIndex[l.Road],index=l.Index,forward=l.Forward,points=Copy(l.Points)};}
        for(int i=0;i<result.movements.Length;i++)
        {var m=source.Movements[i];result.movements[i]=new MovementData{from=laneIndex[m.From],to=laneIndex[m.To],direction=m.Direction,rule=m.Rule,points=Copy(m.Points)};}
        return result;
    }
    static Vector3[] Copy(IReadOnlyList<Vector3> points)
    {var result=new Vector3[points.Count];for(int i=0;i<result.Length;i++)result[i]=points[i];return result;}
}
