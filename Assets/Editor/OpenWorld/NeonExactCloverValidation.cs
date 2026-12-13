#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Actual geometry/topology inventory only. Ports and levels are observations,
// never an automatic motorway/interchange permission.
public static class NeonExactCloverValidation
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Navigation";
    [Serializable] sealed class Check{public string name,detail;public bool passed;}
    [Serializable] sealed class Port
    {
        public string aRoad,aSource,bRoad,bSource,aKind,bKind;
        public int aPartSegment,bPartSegment;
        public Vector3 aPoint,bPoint;
        public float heightDelta;public bool existingSharedNode;
        public bool interchangePermissionGranted=false;
        public List<float> actualRoadColliderHeights=new List<float>();
    }
    [Serializable] sealed class Loop
    {public string id;public int originalPoints,roadParts,sameDirectionSeams,actualBandRays,actualBandFailures;public float width;public bool piecePointBitsEqual;}
    [Serializable] sealed class Report
    {
        public string utc,mapSha256;
        public bool originalCloverCoordinatesUnchanged,allTwentyLiteralBandsVerified,allCurrentLiteralBandsVerified,allClosedContinuationsSupported;
        public bool priorSymbolExclusionWasOurInterpretation=true,newRampCurvesCreated=false,interchangeAccepted=false,physicalVehicleDrive=false;
        public int nativeComponents,excludedComponents,additionComponents,centerlinePortCandidates,closedContinuations,supportRays,supportFailures;
        public int literalBandSupportRays,literalBandSupportFailures;
        public string scope="Original twenty Minor circle bands, exact source point bits and same-directed-lane continuity on actual collider support. Centerline intersection/height inventory does not certify motorway merges, authored levels, cross-traffic rules or a vehicle drive.";
        public List<Check> checks=new List<Check>();public List<Loop> loops=new List<Loop>();public List<Port> ports=new List<Port>();
    }
    sealed class Segment
    {public NeonEuropeanRoadNetwork.Road Road;public int Index;public Vector3 A,B;}
    public static void Export(NeonEuropeanRoadNetwork.Network network,Transform actualRoadRoot)
    {
        if(network==null||actualRoadRoot==null||!NeonExactRoadWorld.Enabled)throw new InvalidOperationException("Actual exact network and constructed road collider root required");
        var layout=NeonExactRoadLayout.Shared;
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),mapSha256=layout.SourceMapSha256,nativeComponents=layout.NativeLineCount,excludedComponents=layout.ExcludedCloverComponentCount,additionComponents=layout.AdditionLineCount};
        void Check(string name,bool passed,string detail)=>report.checks.Add(new Check{name=name,passed=passed,detail=detail});
        int expectedNative=NeonReferenceWorldRevision.Enabled?NeonMasterPlan.Load().Lines.Count:275,expectedClovers=20;
        if(NeonReferenceWorldRevision.Enabled){expectedClovers=0;foreach(var line in layout.Lines)if(line.SourceKind=="clover")expectedClovers++;}
        Check("Literal authored inventory",expectedNative>0&&layout.NativeLineCount==expectedNative&&layout.Lines.Count==expectedNative&&layout.ExcludedCloverComponentCount==0&&layout.AdditionLineCount==0,"All current authored components; no symbol-only exclusion or independent road addition");
        var circleIds=new HashSet<string>(StringComparer.Ordinal);var pieces=NeonExactRoadWorld.Pieces();
        foreach(var line in layout.Lines)if(line.SourceKind=="clover")
        {
            circleIds.Add(line.Id);NeonExactRoadWorld.Piece piece=null;foreach(var p in pieces)if(p.Id==line.Id){piece=p;break;}
            bool bits=piece!=null&&piece.Points.Length==line.PointCount&&piece.Normals.Length==line.PointCount;
            if(bits)for(int i=0;i<line.PointCount;i++)bits&=Same(piece.Points[i],line.PointsXZ[i])&&Same(piece.Normals[i],line.NormalsXZ[i]);
            var record=new Loop{id=line.Id,originalPoints=line.PointCount,width=line.Width,piecePointBitsEqual=bits};
            foreach(var road in network.Roads)if(road.SourceId==line.Id)record.roadParts++;
            foreach(var movement in network.Movements)if(movement.From.Road.SourceId==line.Id&&ReferenceEquals(movement.From,movement.To))record.sameDirectionSeams++;
            report.loops.Add(record);Check(line.Id+" literal band",bits&&line.PointCount==25&&line.IsClosed&&line.Class==NeonMasterPlan.RoadClass.Minor&&line.Width==9&&record.roadParts>0,"actual original points/normals copied into physical source, closed Minor 9m band");
        }
        Check("All authored clover circles present",circleIds.Count==expectedClovers,"Complete current parser/binding source-kind inventory");
        var roadColliders=new List<Collider>();foreach(var c in actualRoadRoot.GetComponentsInChildren<Collider>())if(c.enabled&&!c.isTrigger&&c.attachedRigidbody==null&&NeonRoadFastTravel.IsRoadSurface(c))roadColliders.Add(c);
        Physics.SyncTransforms();
        foreach(var line in layout.Lines)if(circleIds.Contains(line.Id))
        {
            var record=report.loops.Find(r=>r.id==line.Id);
            for(int i=1;i<line.PointCount;i++)
            {
                Vector2 a=line.PointsXZ[i-1],b=line.PointsXZ[i];int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)/3));
                for(int k=0;k<=steps;k++)foreach(float laneSide in new[]{-1f,1f})foreach(float wheel in new[]{-.8f,.8f})
                {
                    float t=k/(float)steps;var normal=Vector2.LerpUnclamped(line.NormalsXZ[i-1],line.NormalsXZ[i],t);
                    Vector2 q=Vector2.Lerp(a,b,t)+normal*(laneSide*line.Width*.25f+wheel);Vector3 p=NeonExactRoadWorld.Point(q);
                    report.literalBandSupportRays++;record.actualBandRays++;bool found=false;RaycastHit nearest=default;
                    foreach(var hit in Physics.RaycastAll(p+Vector3.up*2,Vector3.down,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        if(hit.collider!=null&&hit.collider.transform.IsChildOf(actualRoadRoot)&&hit.collider.attachedRigidbody==null&&(!found||hit.distance<nearest.distance)){found=true;nearest=hit;}
                    if(!found||!NeonRoadFastTravel.IsRoadSurface(nearest.collider)||Mathf.Abs(nearest.point.y-p.y)>.03f){report.literalBandSupportFailures++;record.actualBandFailures++;}
                }
            }
            Check(line.Id+" actual complete band",record.actualBandRays>0&&record.actualBandFailures==0,"both lanes / lateral wheel rows, rays="+record.actualBandRays+", failed="+record.actualBandFailures);
        }
        foreach(var lane in network.Lanes)if(NeonEuropeanRoadNetwork.ExactClosedLaneContinuation(lane,lane))
        {
            NeonEuropeanRoadNetwork.Movement seam=null;
            foreach(var m in network.Movements)if(ReferenceEquals(m.From,lane)&&ReferenceEquals(m.To,lane)){seam=m;break;}
            Check(lane.Id+" same-direction closure",seam!=null,"the same Lane object continues; opposing direction remains forbidden");
            if(seam==null)continue;report.closedContinuations++;
            bool endpoints=Vector3.Distance(seam.Points[0],lane.Points[lane.Points.Count-1])<.001f&&Vector3.Distance(seam.Points[seam.Points.Count-1],lane.Points[0])<.001f;
            Check(lane.Id+" exact seam endpoints",endpoints,"no movement teleport or alternate lane");
            for(int i=1;i<seam.Points.Count;i++)
            {
                Vector3 a=seam.Points[i-1],b=seam.Points[i],forward=(b-a).normalized,right=NeonEuropeanRoadNetwork.Right(forward);int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)));
                for(int k=0;k<=steps;k++)foreach(float x in new[]{-.8f,.8f})foreach(float z in new[]{-1.4f,1.4f})
                {
                    Vector3 p=Vector3.Lerp(a,b,k/(float)steps)+right*x+new Vector3(forward.x,0,forward.z).normalized*z;
                    p.y=NeonExactRoadWorld.Height(new Vector2(p.x,p.z));report.supportRays++;
                    bool found=false;RaycastHit nearest=default;
                    foreach(var hit in Physics.RaycastAll(p+Vector3.up*2,Vector3.down,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))if(hit.collider!=null&&hit.collider.transform.IsChildOf(actualRoadRoot)&&hit.collider.attachedRigidbody==null&&(!found||hit.distance<nearest.distance)){found=true;nearest=hit;}
                    if(!found||!NeonRoadFastTravel.IsRoadSurface(nearest.collider)||Mathf.Abs(nearest.point.y-p.y)>.03f)report.supportFailures++;
                }
            }
        }
        Check("Actual closed-seam four-wheel support",report.supportFailures==0,"rays="+report.supportRays+", failures="+report.supportFailures+"; no inverse gear or U-turn movement");
        InventoryPorts(network,circleIds,roadColliders,report);
        bool pass=true;foreach(var check in report.checks)pass&=check.passed;
        report.originalCloverCoordinatesUnchanged=circleIds.Count==expectedClovers;foreach(var loop in report.loops)report.originalCloverCoordinatesUnchanged&=loop.piecePointBitsEqual;
        report.allCurrentLiteralBandsVerified=pass&&report.originalCloverCoordinatesUnchanged;
        report.allTwentyLiteralBandsVerified=circleIds.Count==20&&report.allCurrentLiteralBandsVerified;
        report.allClosedContinuationsSupported=report.supportFailures==0;foreach(var check in report.checks)if(check.name.Contains("closure")||check.name.Contains("seam endpoints"))report.allClosedContinuationsSupported&=check.passed;
        Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Original-Clover-Literal-Mesh-Topologie.json",JsonUtility.ToJson(report,true));
        Debug.Log("EXACT ORIGINAL CLOVER "+(pass?"LITERAL/SUPPORT PASS":"FAIL")+" circles="+circleIds.Count+" closures="+report.closedContinuations+" supportFailures="+report.supportFailures+" observedCenterlinePorts="+report.centerlinePortCandidates+"; no interchange acceptance");
    }
    static bool Same(Vector2 a,Vector2 b)=>BitConverter.SingleToInt32Bits(a.x)==BitConverter.SingleToInt32Bits(b.x)&&BitConverter.SingleToInt32Bits(a.y)==BitConverter.SingleToInt32Bits(b.y);
    static void InventoryPorts(NeonEuropeanRoadNetwork.Network network,HashSet<string> circles,List<Collider> colliders,Report report)
    {
        const float cell=64;var segments=new List<Segment>();var index=new Dictionary<Vector2Int,List<int>>();
        foreach(var road in network.Roads)for(int i=1;i<road.Points.Count;i++)
        {
            var s=new Segment{Road=road,Index=i-1,A=road.Points[i-1],B=road.Points[i]};int n=segments.Count;segments.Add(s);
            for(int z=Mathf.FloorToInt(Mathf.Min(s.A.z,s.B.z)/cell);z<=Mathf.FloorToInt(Mathf.Max(s.A.z,s.B.z)/cell);z++)for(int x=Mathf.FloorToInt(Mathf.Min(s.A.x,s.B.x)/cell);x<=Mathf.FloorToInt(Mathf.Max(s.A.x,s.B.x)/cell);x++)
            {var key=new Vector2Int(x,z);if(!index.TryGetValue(key,out var list))index.Add(key,list=new List<int>());list.Add(n);}
        }
        var pairs=new HashSet<ulong>();var witnesses=new HashSet<string>(StringComparer.Ordinal);
        for(int n=0;n<segments.Count;n++)
        {
            var a=segments[n];if(!circles.Contains(a.Road.SourceId))continue;
            for(int z=Mathf.FloorToInt(Mathf.Min(a.A.z,a.B.z)/cell);z<=Mathf.FloorToInt(Mathf.Max(a.A.z,a.B.z)/cell);z++)for(int x=Mathf.FloorToInt(Mathf.Min(a.A.x,a.B.x)/cell);x<=Mathf.FloorToInt(Mathf.Max(a.A.x,a.B.x)/cell);x++)
                if(index.TryGetValue(new Vector2Int(x,z),out var nearby))foreach(int j in nearby)
                {
                    int lo=Math.Min(n,j),hi=Math.Max(n,j);if(!pairs.Add(((ulong)(uint)lo<<32)|(uint)hi))continue;var b=segments[j];if(a.Road.SourceId==b.Road.SourceId)continue;
                    Vector3 d=a.B-a.A,e=b.B-b.A;double cross=(double)d.x*e.z-(double)d.z*e.x;if(Math.Abs(cross)<1e-10)continue;
                    double bx=(double)b.A.x-a.A.x,bz=(double)b.A.z-a.A.z,t=(bx*e.z-bz*e.x)/cross,u=(bx*d.z-bz*d.x)/cross;if(t<0||t>1||u<0||u>1)continue;
                    Vector3 p=Vector3.LerpUnclamped(a.A,a.B,(float)t),q=Vector3.LerpUnclamped(b.A,b.B,(float)u);
                    string first=StringComparer.Ordinal.Compare(a.Road.SourceId,b.Road.SourceId)<0?a.Road.SourceId:b.Road.SourceId,second=first==a.Road.SourceId?b.Road.SourceId:a.Road.SourceId;
                    string identity=first+"|"+second+"|"+Mathf.RoundToInt(p.x*1000)+"|"+Mathf.RoundToInt(p.z*1000);if(!witnesses.Add(identity))continue;
                    var record=new Port{aRoad=a.Road.Id,aSource=a.Road.SourceId,bRoad=b.Road.Id,bSource=b.Road.SourceId,aKind=a.Road.Kind.ToString(),bKind=b.Road.Kind.ToString(),aPartSegment=a.Index,bPartSegment=b.Index,aPoint=p,bPoint=q,heightDelta=p.y-q.y,
                        existingSharedNode=a.Road.Start==b.Road.Start||a.Road.Start==b.Road.End||a.Road.End==b.Road.Start||a.Road.End==b.Road.End};
                    var ray=new Ray(new Vector3(p.x,Mathf.Max(p.y,q.y)+10,p.z),Vector3.down);
                    foreach(var c in colliders)if(c.Raycast(ray,out var hit,40))record.actualRoadColliderHeights.Add(hit.point.y);record.actualRoadColliderHeights.Sort();
                    report.ports.Add(record);report.centerlinePortCandidates++;
                }
        }
    }
}
#endif
