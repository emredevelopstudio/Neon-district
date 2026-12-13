#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug=UnityEngine.Debug;

/// <summary>Bit-exact regression and timed comparison to the pre-optimization terrain query.</summary>
public static class NeonPhase5A3MountainPerformanceValidation
{
    private struct Sample
    {
        public float x,z,original;
        public Sample(float x,float z,float original){this.x=x;this.z=z;this.original=original;}
    }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Refusing to discard dirty scene");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        MethodInfo baseMethod=typeof(NeonPhase5A3MountainTerrainValidation).GetMethod("ReferenceBase",BindingFlags.NonPublic|BindingFlags.Static);
        if(baseMethod==null)throw new InvalidOperationException("Base terrain reference missing");
        var samples=new List<Sample>();
        Action<float,float> add=(x,z)=>samples.Add(new Sample(x,z,(float)baseMethod.Invoke(null,new object[]{x,z})));
        // The same 20 m vertices used by each actual 1 km landscape chunk.
        foreach(var chunk in new[]{new Vector2Int(8,8),new Vector2Int(7,8),new Vector2Int(8,7),new Vector2Int(9,8),new Vector2Int(8,9)})
        for(int z=0;z<=50;z++)for(int x=0;x<=50;x++)add(-5000f+chunk.x*1000f+x*20f,-5000f+chunk.y*1000f+z*20f);
        // Unaligned points, precise axis thresholds, and neighbourhood of the switchbacks.
        var random=new System.Random(531231);
        for(int i=0;i<8000;i++)add(2600f+(float)random.NextDouble()*1800f,2700f+(float)random.NextDouble()*1600f);
        foreach(float axis in new[]{3000f,4000f})foreach(float offset in new[]{-60.001f,-60f,-59.999f,-45.001f,-45f,-44.999f,0f,44.999f,45f,45.001f,59.999f,60f,60.001f})
        for(int along=2800;along<=4200;along+=20){add(axis+offset,along);add(along,axis+offset);}
        int errors=0,bed=0,axisCount=0;float worst=0f;
        foreach(Sample p in samples)
        {
            float expected=NeonPhase5A3MountainRoad.AdaptGroundReferenceForValidation(p.x,p.z,p.original);
            float actual=NeonPhase5A3MountainRoad.AdaptGround(p.x,p.z,p.original);
            if(BitConverter.SingleToInt32Bits(expected)!=BitConverter.SingleToInt32Bits(actual))
            {
                errors++;worst=Mathf.Max(worst,Mathf.Abs(expected-actual));
                if(errors<=12)Debug.LogError($"Terrain optimization mismatch at ({p.x:R},{p.z:R}) reference={expected:R}, actual={actual:R}");
            }
            if(NeonPhase5A3MountainRoad.Distance(p.x,p.z)<=45f)bed++;
            float a=Mathf.Min(Mathf.Abs(p.x-Mathf.Round(p.x/1000f)*1000f),Mathf.Abs(p.z-Mathf.Round(p.z/1000f)*1000f));
            if(a<=45f)axisCount++;
        }
        // Warm both methods before measurements; the timing only covers the 20 m grids.
        int gridCount=5*51*51;float checksum=0f;
        for(int i=0;i<gridCount;i++){Sample p=samples[i];checksum+=NeonPhase5A3MountainRoad.AdaptGround(p.x,p.z,p.original);checksum+=NeonPhase5A3MountainRoad.AdaptGroundReferenceForValidation(p.x,p.z,p.original);}
        long before=GC.GetAllocatedBytesForCurrentThread();var timer=Stopwatch.StartNew();
        for(int repeat=0;repeat<3;repeat++)for(int i=0;i<gridCount;i++){Sample p=samples[i];checksum+=NeonPhase5A3MountainRoad.AdaptGroundReferenceForValidation(p.x,p.z,p.original);}
        timer.Stop();double referenceMs=timer.Elapsed.TotalMilliseconds/3.0;long referenceBytes=GC.GetAllocatedBytesForCurrentThread()-before;
        before=GC.GetAllocatedBytesForCurrentThread();timer.Restart();
        for(int repeat=0;repeat<3;repeat++)for(int i=0;i<gridCount;i++){Sample p=samples[i];checksum+=NeonPhase5A3MountainRoad.AdaptGround(p.x,p.z,p.original);}
        timer.Stop();double optimizedMs=timer.Elapsed.TotalMilliseconds/3.0;long optimizedBytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Debug.Log($"PHASE5A3 MOUNTAIN OPTIMIZATION {(errors==0?"PASS":"FAIL")}: samples={samples.Count}; gridPoints={gridCount}; roadBed={bed}; axisBand={axisCount}; bitMismatches={errors}; maxDifference={worst:R}; referenceFiveChunksMs={referenceMs:F2}; optimizedFiveChunksMs={optimizedMs:F2}; referenceBytes={referenceBytes}; optimizedBytes={optimizedBytes}; checksum={checksum:R}; editor microbenchmark, not drive performance");
        if(errors>0)throw new InvalidOperationException("Optimized terrain differs from reference");
    }
}
#endif
