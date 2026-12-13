#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Native production-collider envelope queries on the newly built route.
// This is a static sampled/swept envelope proof, never an actual vehicle drive.
public static class NeonDriftkaiObstacleEnvelopeAudit
{
    public const string Output="Projektmaterial/Strassenausbau/ExakteKarte/Navigation/Driftkai-Native-Obstacle-Envelope.json";
    [Serializable] public sealed class Hit
    {public string colliderPath,colliderType;public string entityId;public Vector3 queryCentre,colliderBoundsCentre,colliderBoundsSize;}
    [Serializable] public sealed class Report
    {
        public string utc,sourceRevision,networkGeometrySha256;
        public string scope="Actual production static colliders; oriented4.8x2.2x1.8m car-body envelope, native overlaps plus short box casts at<=0.25m, conservative rotational padding. Only explicit audited asphalt floor colliders ignored; triggers ignored. Not an actual vehicle drive or FPS test.";
        public bool passed,actualVehicleDrive=false,actualPhysicsQueries=true;
        public Vector3 nominalEnvelopeMetres=new Vector3(2.2f,1.8f,4.8f),firstBlockedQueryCentre;
        public float bottomClearanceMetres=.15f,maximumStepMetres,maximumRotationalPaddingMetres;
        public int routeMovements,routePoints,envelopePoses,overlapQueries,boxCastQueries,blockedQueries,obstacleHitEvents,uniqueObstacleColliders;
        public string failureReason;
        public List<string> routeMovementIds=new List<string>(),ignoredAsphaltFloorColliderPaths=new List<string>();
        public List<Hit> obstacles=new List<Hit>();
    }
    static string PathOf(Transform t)
    {string result=t.name;for(var p=t.parent;p!=null;p=p.parent)result=p.name+"/"+result;return result;}
    public static Report Validate(NeonEuropeanRoadNetwork.Network network,IReadOnlyList<Collider> actualAsphalt,string sourceRevision,string digest)
    {
        if(network==null||actualAsphalt==null)throw new ArgumentNullException("Fresh actual network and explicit native asphalt colliders required");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),sourceRevision=sourceRevision,networkGeometrySha256=digest};
        var floors=new HashSet<Collider>();foreach(var collider in actualAsphalt)if(collider!=null&&floors.Add(collider))report.ignoredAsphaltFloorColliderPaths.Add(PathOf(collider.transform));
        report.ignoredAsphaltFloorColliderPaths.Sort(StringComparer.Ordinal);
        var seen=new HashSet<Collider>();Physics.SyncTransforms();
        bool Obstacle(Collider collider,Vector3 centre)
        {
            if(collider==null||!collider.enabled||collider.isTrigger||floors.Contains(collider))return false;
            report.obstacleHitEvents++;string id=collider.GetEntityId().ToString();
            if(seen.Add(collider))report.obstacles.Add(new Hit{colliderPath=PathOf(collider.transform),colliderType=collider.GetType().FullName,entityId=id,queryCentre=centre,colliderBoundsCentre=collider.bounds.center,colliderBoundsSize=collider.bounds.size});
            if(report.blockedQueries==0)report.firstBlockedQueryCentre=centre;
            return true;
        }
        void Overlap(Vector3 centre,Vector3 half,Quaternion orientation)
        {
            bool blocked=false;report.overlapQueries++;report.envelopePoses++;
            foreach(var hit in Physics.OverlapBox(centre,half,orientation,Physics.AllLayers,QueryTriggerInteraction.Ignore))blocked|=Obstacle(hit,centre);
            if(blocked)report.blockedQueries++;
        }
        void Cast(Vector3 start,Vector3 end,Vector3 half,Quaternion orientation)
        {
            Vector3 delta=end-start;float length=delta.magnitude;if(length<.000001f)return;
            bool blocked=false;report.boxCastQueries++;
            foreach(var hit in Physics.BoxCastAll(start,half,delta/length,orientation,length,Physics.AllLayers,QueryTriggerInteraction.Ignore))blocked|=Obstacle(hit.collider,start);
            if(blocked)report.blockedQueries++;
        }
        bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsNaN(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.x)&&!float.IsInfinity(p.y)&&!float.IsInfinity(p.z);
        Vector3 FlatDirection(Vector3 d){d.y=0;return d.normalized;}
        foreach(var movement in network.Movements)
        {
            if(movement.From.Road.SourceId!="access:destination:driftkai"||movement.To.Road.SourceId!="access:destination:driftkai"||
                !movement.From.Forward||movement.To.Forward)continue;
            report.routeMovements++;report.routeMovementIds.Add(movement.Id);var points=movement.Points;report.routePoints+=points.Count;
            if(points.Count<2){report.failureReason="Driftkai circulation has no sweepable route";continue;}
            for(int i=1;i<points.Count;i++)
            {
                Vector3 a=points[i-1],end=points[i];
                if(!Finite(a)||!Finite(end)){report.failureReason="Driftkai envelope contains nonfinite positions";continue;}
                Vector3 delta=end-a;float length=delta.magnitude;if(length<.000001f)continue;
                Vector3 before=FlatDirection(i>1?points[i]-points[i-2]:delta);
                Vector3 after=FlatDirection(i+1<points.Count?points[i+1]-points[i-1]:delta);
                Vector3 middle=FlatDirection(before+after);if(!Finite(middle)||middle.sqrMagnitude<.99f){report.failureReason="Driftkai envelope tangent is not finite/unambiguous";continue;}
                Quaternion orientation=Quaternion.LookRotation(middle,Vector3.up);
                float padding=Mathf.Sqrt(2.4f*2.4f+1.1f*1.1f)*Mathf.Sin(Vector3.Angle(before,after)*.5f*Mathf.Deg2Rad);
                report.maximumRotationalPaddingMetres=Mathf.Max(report.maximumRotationalPaddingMetres,padding);
                Vector3 half=new Vector3(1.1f+padding,.9f,2.4f+padding);
                int count=Mathf.Max(1,Mathf.CeilToInt(length/.24f));
                for(int k=0;k<count;k++)
                {
                    Vector3 start=Vector3.Lerp(a,end,k/(float)count)+Vector3.up*(.15f+.9f);
                    Vector3 next=Vector3.Lerp(a,end,(k+1)/(float)count)+Vector3.up*(.15f+.9f);
                    report.maximumStepMetres=Mathf.Max(report.maximumStepMetres,Vector3.Distance(start,next));
                    Overlap(start,half,orientation);Cast(start,next,half,orientation);Overlap(next,half,orientation);
                }
            }
        }
        report.uniqueObstacleColliders=seen.Count;
        if(report.routeMovements!=1)report.failureReason="Expected exactly one physically certified Driftkai forecourt circulation; found"+report.routeMovements;
        else if(report.blockedQueries>0)report.failureReason="Actual native static obstacle intersects the Driftkai car-body envelope";
        report.passed=report.routeMovements==1&&report.routePoints>=2&&report.blockedQueries==0&&string.IsNullOrEmpty(report.failureReason);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Output));File.WriteAllText(Output,JsonUtility.ToJson(report,true));
        Debug.Log("DRIFTKAI NATIVE OBSTACLE ENVELOPE "+(report.passed?"PASS":"FAIL")+" queries="+(report.overlapQueries+report.boxCastQueries)+" obstacles="+report.uniqueObstacleColliders+" actualVehicleDrive=false");
        return report;
    }
}
#endif
