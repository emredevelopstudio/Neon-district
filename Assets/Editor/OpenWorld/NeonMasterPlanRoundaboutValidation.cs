#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

// Physical acceptance of the authored Suzuka approach roundabout. All ray
// results are restricted to the newly built owners, so an unrelated terrain
// or legacy collider cannot hide a missing annulus or a chunk seam.
public static class NeonMasterPlanRoundaboutValidation
{
    [Serializable] sealed class Result
    {
        public bool passed;
        public string centre="4000,0.025,-2000",error;
        public int roadProbes,terrainProbes,footprints,retainedRoads,chunkPieces,colliders;
        public float largestSurfaceError,maxGroundAboveRoad=-1000f;
    }
    public static void Validate()
    {
        const string output="Projektmaterial/Strassenausbau/Abnahme/Kreisverkehr.json";
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var result=new Result();var owner=new GameObject("TEMP master plan roundabout acceptance");
        try
        {
            Require(NeonMasterPlanRoundabouts.Enabled,"Master plan roundabout is disabled");
            Vector3 centre=NeonMasterPlanRoundabouts.Center;
            for(int z=2;z<=3;z++)for(int x=8;x<=9;x++)
            {
                int before=owner.transform.childCount;
                NeonMasterPlanRoundabouts.BuildChunk(owner.transform,x,z);
                if(owner.transform.childCount>before)result.chunkPieces++;
                foreach(var rect in OpenWorldLandscape.ExistingExpansionFootprints(x,z))
                {
                    result.footprints++;
                    Require(!rect.Overlaps(NeonMasterPlanRoundabouts.AsphaltExclusions[0]),"Roundabout overlaps existing building footprint "+rect);
                }
                foreach(var road in NeonWorldExpansionPlan.ForCell(x,z).roads)
                {
                    result.retainedRoads++;
                    foreach(var point in road.points)
                        Require(!NeonMasterPlanRoundabouts.Reserves(point.x,point.z,road.width*.5f+1f),"Roundabout overlaps infill street "+road.id);
                }
            }
            Require(result.chunkPieces==4,"Roundabout must be independently owned by all four adjacent chunks");
            result.colliders=owner.GetComponentsInChildren<MeshCollider>().Length;
            Physics.SyncTransforms();
            for(int degree=0;degree<360;degree+=2)
            {
                float a=degree*Mathf.Deg2Rad;
                for(float radius=22.5f;radius<=29.51f;radius+=.5f)
                    Check(centre+new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a))*radius);
            }
            for(int arm=0;arm<4;arm++)
            {
                float angle=arm*Mathf.PI*.5f;
                Vector3 outward=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                Vector3 right=new Vector3(-outward.z,0f,outward.x);
                for(float along=26f;along<=36.001f;along+=.5f)
                    foreach(float lateral in new[]{-3.5f,0f,3.5f})Check(centre+outward*along+right*lateral);
            }
            Require(!RoadHit(centre,out _),"The central island must not be tagged as drivable asphalt");
            bool island=false;
            foreach(var hit in Physics.RaycastAll(centre+Vector3.up*5f,Vector3.down,10f,~0,QueryTriggerInteraction.Ignore))
                if(hit.collider.transform.IsChildOf(owner.transform)&&hit.collider.name=="Roundabout central island")island=true;
            Require(island,"Central island collider is missing");
            result.passed=true;

            void Check(Vector3 p)
            {
                Require(RoadHit(p,out var hit),"Roundabout asphalt collider gap at "+p);
                result.roadProbes++;
                float error=Mathf.Abs(hit.point.y-NeonOpenWorldRoads.RoadHeight);
                result.largestSurfaceError=Mathf.Max(result.largestSurfaceError,error);
                Require(error<=.03f,"Roundabout seam/height error at "+p+": "+error);
                float above=OpenWorldLandscape.BaseGroundSurfaceHeight(p.x,p.z)-hit.point.y;
                result.maxGroundAboveRoad=Mathf.Max(result.maxGroundAboveRoad,above);result.terrainProbes++;
                Require(above<=.005f,"Terrain protrudes through roundabout asphalt at "+p+": "+above);
            }
            bool RoadHit(Vector3 p,out RaycastHit found)
            {
                found=default;bool any=false;
                foreach(var hit in Physics.RaycastAll(p+Vector3.up*5f,Vector3.down,10f,~0,QueryTriggerInteraction.Ignore))
                {
                    if(!hit.collider.transform.IsChildOf(owner.transform))continue;
                    var tag=hit.collider.GetComponent<NeonExpansionSurface>();
                    if(tag==null||!tag.PublicRoad)continue;
                    if(!any||hit.point.y>found.point.y){found=hit;any=true;}
                }
                return any;
            }
        }
        catch(Exception e){result.error=e.ToString();throw;}
        finally
        {
            UnityEngine.Object.DestroyImmediate(owner);
            File.WriteAllText(output,JsonUtility.ToJson(result,true));
        }
        Debug.Log("MASTER PLAN ROUNDABOUT PASS probes="+result.roadProbes+" chunks="+result.chunkPieces+" groundAbove="+result.maxGroundAboveRoad);
    }
    static void Require(bool valid,string message){if(!valid)throw new InvalidOperationException(message);}
}
#endif
