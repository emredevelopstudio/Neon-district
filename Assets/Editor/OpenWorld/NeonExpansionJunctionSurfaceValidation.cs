#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Build the actual source and destination colliders for every curved mouth.
// Probe the physical seam from BOTH sides, independent of unrelated terrain,
// and sweep the warped lane's complete width through the approach zone.
public static class NeonExpansionJunctionSurfaceValidation
{
    [Serializable] sealed class Worst
    {
        public string road,kind;
        public Vector3 point;
        public float value,sourceY,targetY;
        public float analyticSourceY;
        public Vector3[] triangle;
        public float[] vertexGround;
        public string collider;
    }
    [Serializable] sealed class Result
    {
        public bool passed;
        public int roads,connections,retainedConnections,seamProbes,corridorProbes;
        public int seamGaps,corridorGaps,unsafeNormals,terrainFailures;
        public int approachTriangles,maxRoadTriangles;
        public int unionCoveredSeams;
        public float maxGeometryCorrection;
        public float maxSeamStep,maxSeamHeightError,maxCorridorHeightError,maxGroundAboveRoad;
        public float smallestNormalY=1f;
        public Worst worstSeam=new Worst(),worstCorridor=new Worst(),worstTerrain=new Worst();
        public Worst worstNormal=new Worst();
        public List<string> errors=new List<string>();
        public List<string> seamErrors=new List<string>(),corridorErrors=new List<string>(),terrainErrors=new List<string>();
        public List<Worst> normalTriangles=new List<Worst>(),gapTriangles=new List<Worst>();
        public List<Worst> unionEvidence=new List<Worst>();
    }
    public static void Validate()
    {
        const string output="Projektmaterial/Strassenausbau/Abnahme/Muendungen-Physik.json";
        var result=new Result();
        foreach(var road in NeonWorldExpansionPlan.Roads)
        {
            if(!road.masterPlan)continue;
            var warp=OpenWorldLandscape.CreateExpansionJunctionWarp(road);if(warp.Count==0)continue;
            result.roads++;result.connections+=warp.Count;result.retainedConnections+=warp.RetainedCount;
            var ownRoot=new GameObject("TEMP warped approach "+road.id);
            var targetRoot=new GameObject("TEMP retained junction targets");
            try
            {
                OpenWorldLandscape.BuildExpansionRoadForJunctionValidation(ownRoot.transform,road);
                foreach(var target in warp.TargetRoads)OpenWorldLandscape.BuildExpansionRoadForJunctionValidation(targetRoot.transform,target);
                Physics.SyncTransforms();
                var own=Asphalt(ownRoot);var targets=Asphalt(targetRoot);
                int triangleCount=0;foreach(var collider in own)triangleCount+=collider.sharedMesh.triangles.Length/3;
                result.approachTriangles+=triangleCount;result.maxRoadTriangles=Mathf.Max(result.maxRoadTriangles,triangleCount);
                foreach(var seam in warp.Seams(.25f))
                {
                    bool a=Hit(own,seam.Point+seam.Normal*.025f,out var source);
                    bool b=Hit(targets,seam.Point-seam.Normal*.025f,out var target);
                    // A projected split-mouth corner can be inside the target
                    // asphalt union on BOTH sides. Require actual collider
                    // evidence at the same probe position before changing owner.
                    if(!a&&Hit(targets,seam.Point+seam.Normal*.025f,out var unionSource)&&
                        Mathf.Abs(unionSource.point.y-seam.Point.y)<=.055f&&unionSource.normal.y>=.94f)
                    {a=true;source=unionSource;result.unionCoveredSeams++;result.unionEvidence.Add(TriangleRecord(road.id,"target covers source probe",seam.Point+seam.Normal*.025f,unionSource));}
                    if(!b&&Hit(own,seam.Point-seam.Normal*.025f,out var unionTarget)&&
                        Mathf.Abs(unionTarget.point.y-seam.Point.y)<=.055f&&unionTarget.normal.y>=.94f)
                    {b=true;target=unionTarget;result.unionCoveredSeams++;result.unionEvidence.Add(TriangleRecord(road.id,"source covers target probe",seam.Point-seam.Normal*.025f,unionTarget));}
                    result.seamProbes++;
                    if(!a||!b)
                    {
                        result.seamGaps++;Error(road.id+" seam gap source="+a+" target="+b+" at "+seam.Point);
                        if(!a)result.gapTriangles.Add(ClosestTriangle(road.id,"source gap",own,seam.Point+seam.Normal*.025f));
                        if(!b)result.gapTriangles.Add(ClosestTriangle(road.id,"target gap",targets,seam.Point-seam.Normal*.025f));
                        continue;
                    }
                    float step=Mathf.Abs(source.point.y-target.point.y);
                    float offset=Mathf.Max(Mathf.Abs(source.point.y-seam.Point.y),Mathf.Abs(target.point.y-seam.Point.y));
                    if(step>result.maxSeamStep)result.worstSeam=new Worst{road=road.id,kind="seam",point=seam.Point,value=step,sourceY=source.point.y,targetY=target.point.y,analyticSourceY=warp.Warp(seam.Original+seam.Normal*.025f,0f).y};
                    result.maxSeamStep=Mathf.Max(result.maxSeamStep,step);result.maxSeamHeightError=Mathf.Max(result.maxSeamHeightError,offset);
                    if(step>.055f||offset>.055f)Error(road.id+" seam step="+step+" offset="+offset+" at "+seam.Point);
                    float normalY=Mathf.Min(source.normal.y,target.normal.y);
                    if(normalY<result.smallestNormalY){result.smallestNormalY=normalY;result.worstNormal=new Worst{road=road.id,kind="seam normal",point=seam.Point,value=normalY,sourceY=source.normal.y,targetY=target.normal.y};}
                    if(normalY<.94f)
                    {
                        result.unsafeNormals++;Error(road.id+" unsafe seam normal at "+seam.Point);
                        result.normalTriangles.Add(TriangleRecord(road.id,"seam normal",seam.Point,source.normal.y<target.normal.y?source:target));
                    }
                }
                for(int i=1;i<road.points.Length;i++)
                {
                    Vector3 a=road.points[i-1],b=road.points[i];
                    int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)/1.5f));
                    for(int s=0;s<steps;s++)foreach(float side in new[]{-.44f,-.22f,0f,.22f,.44f})
                    {
                        float t=(s+.5f)/steps;
                        Vector3 Right(int k){var d=road.points[Mathf.Min(k+1,road.points.Length-1)]-road.points[Mathf.Max(k-1,0)];return new Vector3(d.z,0f,-d.x).normalized;}
                        Vector3 original=Vector3.Lerp(a,b,t)+Vector3.Lerp(Right(i-1),Right(i),t)*road.width*side;
                        if(!warp.Affects(original))continue;bool clipped=false;
                        clipped=OpenWorldLandscape.IsExpansionRoadPointClipped(road,i,original,.01f);
                        if(clipped)continue;Vector3 point=warp.Warp(original,0f);result.corridorProbes++;
                        if(!Hit(own,point,out var surface)){result.corridorGaps++;Error(road.id+" approach collider gap at "+point);continue;}
                        float offset=Mathf.Abs(point.y-surface.point.y);
                        if(offset>result.maxCorridorHeightError)result.worstCorridor=new Worst{road=road.id,kind="corridor",point=point,value=offset,sourceY=point.y,targetY=surface.point.y};
                        result.maxCorridorHeightError=Mathf.Max(result.maxCorridorHeightError,offset);
                        if(surface.normal.y<result.smallestNormalY){result.smallestNormalY=surface.normal.y;result.worstNormal=new Worst{road=road.id,kind="corridor normal",point=point,value=surface.normal.y};}
                        if(surface.normal.y<.94f){result.unsafeNormals++;result.normalTriangles.Add(TriangleRecord(road.id,"corridor normal",point,surface));}
                        if(offset>.12f||surface.normal.y<.94f)Error(road.id+" approach height/normal error="+offset+" at "+point);
                        float ground=OpenWorldLandscape.BaseGroundSurfaceHeight(point.x,point.z)-surface.point.y;
                        if(ground>result.maxGroundAboveRoad)result.worstTerrain=new Worst{road=road.id,kind="terrain",point=point,value=ground,sourceY=surface.point.y,targetY=surface.point.y+ground};
                        result.maxGroundAboveRoad=Mathf.Max(result.maxGroundAboveRoad,ground);
                        if(ground>.03f){result.terrainFailures++;Error(road.id+" terrain above warped asphalt="+ground+" at "+point);}
                    }
                }
            }
            catch(Exception e){Error(road.id+" "+e);}
            finally{UnityEngine.Object.DestroyImmediate(ownRoot);UnityEngine.Object.DestroyImmediate(targetRoot);}
        }
        if(result.retainedConnections<102)Error("Expected all102 retained-road mouths, found "+result.retainedConnections);
        result.passed=result.errors.Count==0;
        result.maxGeometryCorrection=OpenWorldLandscape.MaxExpansionCleanupCorrection;
        Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(result,true));
        Debug.Log("EXPANSION JUNCTION COLLIDERS "+(result.passed?"PASS":"FAIL")+" connections="+result.connections+" retained="+result.retainedConnections+" probes="+result.seamProbes+" errors="+result.errors.Count);
        if(!result.passed)throw new InvalidOperationException("Junction collider acceptance: "+result.errors[0]);
        void Error(string error)
        {
            if(result.errors.Count<300)result.errors.Add(error);
            var list=error.Contains("seam")?result.seamErrors:error.Contains("terrain")?result.terrainErrors:result.corridorErrors;
            if(list.Count<60)list.Add(error);
        }
    }
    static MeshCollider[] Asphalt(GameObject owner)
    {
        var result=new List<MeshCollider>();foreach(var collider in owner.GetComponentsInChildren<MeshCollider>())
        {var tag=collider.GetComponent<NeonExpansionSurface>();if(tag!=null&&tag.PublicRoad)result.Add(collider);}
        return result.ToArray();
    }
    static Worst TriangleRecord(string road,string kind,Vector3 point,RaycastHit hit)
    {
        var mesh=(MeshCollider)hit.collider;var vertices=mesh.sharedMesh.vertices;var indices=mesh.sharedMesh.triangles;
        var tri=new Vector3[3];var ground=new float[3];
        for(int i=0;i<3;i++)
        {
            tri[i]=mesh.transform.TransformPoint(vertices[indices[hit.triangleIndex*3+i]]);
            ground[i]=OpenWorldLandscape.BaseGroundSurfaceHeight(tri[i].x,tri[i].z);
        }
        return new Worst{road=road,kind=kind,point=point,value=hit.normal.y,sourceY=hit.point.y,triangle=tri,vertexGround=ground,collider=hit.collider.name};
    }
    static Worst ClosestTriangle(string road,string kind,MeshCollider[] colliders,Vector3 point)
    {
        var result=new Worst{road=road,kind=kind,point=point,value=float.MaxValue};
        foreach(var collider in colliders)
        {
            var vertices=collider.sharedMesh.vertices;var indices=collider.sharedMesh.triangles;
            for(int i=0;i<vertices.Length;i++)vertices[i]=collider.transform.TransformPoint(vertices[i]);
            for(int i=0;i<indices.Length;i+=3)
            {
                Vector3 a=vertices[indices[i]],b=vertices[indices[i+1]],c=vertices[indices[i+2]];
                var tri=new[]{a,b,c};float error=float.PositiveInfinity;Vector3 nearest=default;
                float den=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
                if(Mathf.Abs(den)>.0000001f)
                {
                    float u=((b.z-c.z)*(point.x-c.x)+(c.x-b.x)*(point.z-c.z))/den;
                    float v=((c.z-a.z)*(point.x-c.x)+(a.x-c.x)*(point.z-c.z))/den,w=1f-u-v;
                    if(Mathf.Min(u,Mathf.Min(v,w))>=-.000001f){error=0f;nearest=a*u+b*v+c*w;}
                }
                if(error>0f)for(int edge=0;edge<3;edge++)
                {
                    Vector3 p=tri[edge],d=tri[(edge+1)%3]-p;
                    float t=Mathf.Clamp01(((point.x-p.x)*d.x+(point.z-p.z)*d.z)/Mathf.Max(.0000001f,d.x*d.x+d.z*d.z));
                    Vector3 q=p+d*t;float e=new Vector2(point.x-q.x,point.z-q.z).magnitude;
                    if(e<error){error=e;nearest=q;}
                }
                if(error<result.value||(error==result.value&&Mathf.Abs(nearest.y-point.y)<Mathf.Abs(result.sourceY-point.y)))
                {
                    result.value=error;result.sourceY=nearest.y;result.targetY=Vector3.Cross(b-a,c-a).normalized.y;
                    result.triangle=tri;result.collider=collider.name;
                }
            }
        }
        return result;
    }
    static bool Hit(MeshCollider[] colliders,Vector3 point,out RaycastHit result)
    {
        result=default;bool found=false;
        foreach(var collider in colliders)
            if(collider.Raycast(new Ray(point+Vector3.up*2f,Vector3.down),out var hit,4f))
                if(!found||Mathf.Abs(hit.point.y-point.y)<Mathf.Abs(result.point.y-point.y)){found=true;result=hit;}
        return found;
    }
}
#endif
