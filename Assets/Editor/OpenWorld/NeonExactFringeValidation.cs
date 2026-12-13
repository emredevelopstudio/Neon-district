#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Call on the SAME fully generated road root and production Network as the
// navigation geometry audit. Reuses real Ring surfaces; never duplicates them.
public static class NeonExactFringeValidation
{
    [Serializable] sealed class Failure{public string lane,detail;public Vector3 at;}
    [Serializable] sealed class Report
    {
        public string utc;public bool completeFringeGeometryPass,physicalVehicleDrive=false,sourcePointsMoved=false;
        public string scope="Actual fringe/canonical/retained road collider rays at outer-lane wheel rows, exact shared Playable membership, real boundary BoxCollider penetration against a conservative 1.9x1.3x4.6m chassis probe. Uses original fully built road root for retained Ring owners. This is not an F82 drive, multi-point turn or FPS certificate.";
        public int samples,rayFailures,wallPenetrations,playableFailures,eastNativeSamples;
        public List<Failure> failures=new List<Failure>();
    }
    public static void Export(NeonEuropeanRoadNetwork.Network network,Transform actualRoadRoot)
    {
        if(Application.isPlaying||network==null||actualRoadRoot==null||!NeonExactRoadWorld.Enabled)throw new InvalidOperationException("Edit Mode actual exact network and fully constructed original road root required");
        var report=new Report{utc=DateTime.UtcNow.ToString("o")};var fringe=new GameObject("TEMP actual fringe geometry audit");fringe.transform.SetParent(actualRoadRoot,false);
        GameObject probeObject=null;
        try
        {
            // Reuse the actual fringe already built/indexed by the road audit.
            // Rebuilding after ResetGeometryCache would duplicate those colliders.
            NeonExactWorldFringe.BuildAllForAudit(actualRoadRoot);
            var walls=new GameObject("Actual boundary walls");walls.transform.SetParent(fringe.transform,false);NeonWorldBounds.BuildWalls(walls.transform);
            var wallColliders=walls.GetComponentsInChildren<BoxCollider>();
            probeObject=new GameObject("Conservative vehicle clearance probe");var probe=probeObject.AddComponent<BoxCollider>();probe.size=new Vector3(1.9f,1.3f,4.6f);probe.enabled=false;
            Physics.SyncTransforms();
            foreach(var lane in network.Lanes)
            {
                for(int i=1;i<lane.Points.Count;i++)
                {
                    Vector3 a=lane.Points[i-1],b=lane.Points[i],tangent=(b-a).normalized;if(tangent.sqrMagnitude<.001f)continue;
                    int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)/3f));
                    for(int k=0;k<=steps;k++)
                    {
                        Vector3 p=Vector3.Lerp(a,b,k/(float)steps);bool west=p.x<-2000-.001f,north=p.z>3000+.001f,south=p.z<-4000-.001f&&p.x<3985,east=p.x>5000+.001f;
                        if(!west&&!north&&!south&&!east)continue;
                        if(east&&NeonSuzukaSite.Contains(p,200))continue;
                        report.samples++;if(east&&lane.Road.SourceId.StartsWith("map:",StringComparison.Ordinal))report.eastNativeSamples++;
                        if(!NeonWorldBounds.Playable(p)||!NeonExactWorldFringe.ContainsSupportedRoad(new Vector2(p.x,p.z)))
                        {report.playableFailures++;Fail(lane.Id,p,"Actual outer lane is not in shared road support membership");}
                        Vector3 right=NeonEuropeanRoadNetwork.Right(tangent);
                        foreach(float side in new[]{-.8f,0,.8f})
                        {
                            Vector3 q=p+right*side;if(lane.Road.SourceId.StartsWith("map:",StringComparison.Ordinal))q.y=NeonExactRoadWorld.Height(new Vector2(q.x,q.z));RaycastHit best=default;bool found=false;
                            foreach(var hit in Physics.RaycastAll(q+Vector3.up*2,Vector3.down,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                                if(hit.collider!=null&&hit.collider.transform.IsChildOf(actualRoadRoot)&&hit.collider.attachedRigidbody==null&&(!found||hit.distance<best.distance)){best=hit;found=true;}
                            if(!found||!NeonRoadFastTravel.IsRoadSurface(best.collider)||Mathf.Abs(best.point.y-q.y)>.03f)
                            {report.rayFailures++;Fail(lane.Id,q,"Closest actual static wheel support is missing, non-road or >3cm from production lane height");}
                        }
                        Quaternion rotation=Quaternion.LookRotation(tangent,Vector3.up);
                        foreach(var wall in wallColliders)if(Physics.ComputePenetration(probe,p+Vector3.up*.8f,rotation,wall,wall.transform.position,wall.transform.rotation,out var direction,out float distance)&&distance>.001f)
                        {report.wallPenetrations++;Fail(lane.Id,p,"Conservative chassis penetrates actual "+wall.name+" by "+distance+"m");}
                    }
                }
            }
            report.completeFringeGeometryPass=report.samples>0&&report.rayFailures==0&&report.wallPenetrations==0&&report.playableFailures==0;
            Debug.Log("EXACT FRINGE "+(report.completeFringeGeometryPass?"GEOMETRY PASS":"FAIL")+" samples="+report.samples+" eastNative="+report.eastNativeSamples+" missing="+report.rayFailures+" walls="+report.wallPenetrations+"; no vehicle-drive acceptance");
        }
        finally
        {
            if(probeObject!=null)UnityEngine.Object.DestroyImmediate(probeObject);UnityEngine.Object.DestroyImmediate(fringe);
            NeonExactWorldFringe.ResetGeometryCache();Directory.CreateDirectory("Projektmaterial/Strassenausbau/ExakteKarte/Navigation");
            File.WriteAllText("Projektmaterial/Strassenausbau/ExakteKarte/Navigation/Randstrassen-Echte-Mesh-Collider-Pruefung.json",JsonUtility.ToJson(report,true));
        }
        void Fail(string id,Vector3 p,string detail){if(report.failures.Count<1000)report.failures.Add(new Failure{lane=id,at=p,detail=detail});}
    }
}
#endif
