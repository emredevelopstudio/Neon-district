#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Compares revised mountain banks against the former 45–70 m transition.</summary>
public static class NeonPhase5A3MountainTerrainValidation
{
    private static readonly List<string> errors=new List<string>();
    private static void Check(bool ok,string msg){if(!ok&&errors.Count<40)errors.Add(msg);}
    private static float ReferenceBase(float x,float z)
    {
        float cityDistance=Mathf.Sqrt(x*x+z*z);
        float cityFactor=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(750f,2400f,cityDistance));
        float hills=Mathf.PerlinNoise((x+10861f)*.00063f,(z+7342f)*.00063f)*48f;
        float mountainDistance=Vector2.Distance(new Vector2(x,z),new Vector2(3600f,3500f));
        float mountain=Mathf.Pow(Mathf.Clamp01(1f-mountainDistance/2800f),1.7f)*220f;
        float feature=(hills+mountain)*cityFactor;
        float cityEdge=Mathf.Max(Mathf.Abs(x),Mathf.Abs(z));
        feature*=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1000f,1160f,cityEdge));
        float dx=Mathf.Abs(x-Mathf.Round(x/1000f)*1000f),dz=Mathf.Abs(z-Mathf.Round(z/1000f)*1000f);
        float blend=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(25f,160f,Mathf.Min(dx,dz)));
        float curve=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(40f,160f,NeonOpenWorldRoads.ConnectorDistance(x,z)));
        blend=Mathf.Min(blend,curve);
        blend=Mathf.Min(blend,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(40f,160f,NeonPhase5A2RegionalRoads.Distance(x,z))));
        blend=Mathf.Min(blend,NeonPhase5AIntegration.GroundBlend(x,z));
        blend=Mathf.Min(blend,NeonPhase5A3Highway.GroundBlend(x,z));
        blend=Mathf.Min(blend,NeonPhase5A3ResidentialRoads.GroundBlend(x,z));
        return feature*blend-.20f;
    }
    private static void Closest(float x,float z,out float distance,out float h)
    {
        var p=NeonPhase5A3MountainRoad.Centerline;Vector2 q=new Vector2(x,z);float best=float.PositiveInfinity;h=0f;
        for(int i=1;i<p.Count;i++)
        {
            Vector2 a=new Vector2(p[i-1].x,p[i-1].z),b=new Vector2(p[i].x,p[i].z),d=b-a;
            float t=Mathf.Clamp01(Vector2.Dot(q-a,d)/d.sqrMagnitude);float d2=(q-(a+t*d)).sqrMagnitude;
            if(d2<best){best=d2;h=Mathf.Lerp(p[i-1].y,p[i].y,t)-NeonPhase5A3MountainRoad.BaseHeight;}
        }
        distance=Mathf.Sqrt(best);
    }
    private static float OldGround(float x,float z,float original)
    {
        Closest(x,z,out float d,out float h);if(d>70f)return original;
        return Mathf.Lerp(h-.20f,original,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(45f,70f,d)));
    }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Refusing to discard dirty scene");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);errors.Clear();
        float oldMax=0f,newMax=0f;int oldSteep=0,newSteep=0,slopePairs=0,near=0,axis=0,legacySurface=0;float maxContinuity=0f,maxLegacyGround=float.NegativeInfinity;
        const int count=51;var previous=new float[count,count];var updated=new float[count,count];var distances=new float[count,count];
        for(int z=0;z<count;z++)for(int x=0;x<count;x++)
        {
            float wx=3000f+x*20f,wz=3000f+z*20f,original=ReferenceBase(wx,wz);
            previous[x,z]=OldGround(wx,wz,original);updated[x,z]=OpenWorldLandscape.GroundHeight(wx,wz);
            distances[x,z]=NeonPhase5A3MountainRoad.Distance(wx,wz);
            if(distances[x,z]<44.5f){near++;Check(Mathf.Abs(previous[x,z]-updated[x,z])<.002f,"Road bed changed at "+wx+","+wz);}
        }
        for(int z=3;z<count-3;z++)for(int x=3;x<count-3;x++)foreach(var delta in new[]{Vector2Int.right,Vector2Int.up})
        {
            int nx=x+delta.x,nz=z+delta.y;
            if(distances[x,z]<=45f||distances[nx,nz]<=45f)continue;
            float oldSlope=Mathf.Abs(previous[nx,nz]-previous[x,z])/20f,newSlope=Mathf.Abs(updated[nx,nz]-updated[x,z])/20f;
            oldMax=Mathf.Max(oldMax,oldSlope);newMax=Mathf.Max(newMax,newSlope);slopePairs++;
            if(oldSlope>1.25f)oldSteep++;if(newSlope>1.25f)newSteep++;
        }
        foreach(float x in new[]{3000f,4000f})foreach(float z in new[]{3200f,3300f,3400f,3500f,3600f,3700f})
        {
            float baseY=ReferenceBase(x,z),actual=OpenWorldLandscape.GroundHeight(x,z);axis++;
            Check(Mathf.Abs(baseY-actual)<.005f,"Legacy axis changed at "+x+","+z+" diff="+Mathf.Abs(baseY-actual));
        }
        // Verify the actual triangulated ground under the full 14 m width of
        // all four surrounding kilometre axes, including both mountain ports.
        foreach(float axisValue in new[]{3000f,4000f})
        for(float along=3001f;along<4000f;along+=20f)
        foreach(float lane in new[]{-6.5f,-3.5f,0f,3.5f,6.5f})
        {
            foreach(bool vertical in new[]{true,false})
            {
                float x=vertical?axisValue+lane:along,z=vertical?along:axisValue+lane;
                float h=OpenWorldLandscape.GroundSurfaceHeight(x,z);legacySurface++;maxLegacyGround=Mathf.Max(maxLegacyGround,h);
                Check(h<NeonOpenWorldRoads.RoadHeight-.04f,"Terrain covers existing road at "+x+","+z+" height="+h);
            }
        }
        // Midpoints between distinct parallel switchbacks, sampled either side.
        foreach(float z in new[]{3170f,3330f,3500f,3680f})foreach(float x in new[]{3300f,3500f,3700f})
        {
            float a=OpenWorldLandscape.GroundHeight(x,z-.1f),b=OpenWorldLandscape.GroundHeight(x,z+.1f);
            maxContinuity=Mathf.Max(maxContinuity,Mathf.Abs(a-b));Check(Mathf.Abs(a-b)<.5f,"Terrain jump between switchbacks at "+x+","+z);
        }
        Check(slopePairs>100&&near>100,"Insufficient terrain samples");
        Check(oldSteep>0&&newSteep<oldSteep,"Steep terrain edges did not decrease: old="+oldSteep+", new="+newSteep);
        Debug.Log($"PHASE5A3 MOUNTAIN TERRAIN {(errors.Count==0?"PASS":"FAIL")}: slopePairs={slopePairs}; steepEdgesOver1.25 old={oldSteep} new={newSteep}; maxSlope old={oldMax:F2} new={newMax:F2}; nearBed={near}; legacyAxis={axis}; legacySurface={legacySurface}; maxLegacyGround={maxLegacyGround:F3}m; maxSeparationJump={maxContinuity:F4}m; errors={errors.Count}; heightfield comparison, not visual approval");
        foreach(string e in errors)Debug.LogError("PHASE5A3 MOUNTAIN TERRAIN: "+e);
        if(errors.Count>0)throw new InvalidOperationException("Mountain terrain validation failed");
    }
}
#endif
