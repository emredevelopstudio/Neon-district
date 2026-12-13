#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch EditMode geometry test only: -executeMethod NeonPhase4GroundValidation.Run -quit.
// It checks the collider height and continuity of the short parking entrance;
// it is not a vehicle driving or visual-quality test.
public static class NeonPhase4GroundValidation
{
    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var streamer=UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.roadMaterial == null || streamer.markingMaterial == null)
            throw new InvalidOperationException("PHASE4 GROUND: road materials missing");
        var temp=new GameObject("TEMP phase 4 ground validation roads");
        NeonOpenWorldRoads.BuildChunk(temp.transform,4,5,streamer.roadMaterial,streamer.markingMaterial);
        NeonOpenWorldRoads.BuildChunk(temp.transform,5,5,streamer.roadMaterial,streamer.markingMaterial);
        var install=typeof(NeonPhase4GroundUpgrade).GetMethod("Install",BindingFlags.Static|BindingFlags.NonPublic);
        if(install == null) throw new InvalidOperationException("PHASE4 GROUND: installer unavailable");
        install.Invoke(null,null);
        Physics.SyncTransforms();
        var root=GameObject.Find("Phase 4 workshop block surfaces");
        if(root == null) throw new InvalidOperationException("PHASE4 GROUND: surfaces missing");
        int probes=0;
        for(float x=-31f;x<=-1f;x+=.5f)
        {
            bool found=false;
            foreach(var hit in Physics.RaycastAll(new Vector3(x,10f,72f),Vector3.down,20f))
            {
                if(hit.collider == null || hit.collider.isTrigger) continue;
                if((hit.collider.name=="Workshop block parking surface" || hit.collider.name.StartsWith("Roads ",StringComparison.Ordinal)) &&
                    hit.point.y >= .009f && hit.point.y <= .03f) found=true;
                if(hit.point.y > .08f)
                    throw new InvalidOperationException($"PHASE4 GROUND: entrance obstruction {hit.collider.name} at x={x:F2}, y={hit.point.y:F2}");
            }
            if(!found) throw new InvalidOperationException($"PHASE4 GROUND: gap in parking entrance at x={x:F2}, z=72");
            probes++;
        }
        foreach(float z in new[]{18f,38f,58f,73f,80f})
        {
            bool found=false;
            foreach(var hit in Physics.RaycastAll(new Vector3(10.3f,10f,z),Vector3.down,20f))
                if(hit.collider != null && hit.collider.name=="Workshop block pavement" && Mathf.Abs(hit.point.y-.077f)<.003f) found=true;
            if(!found) throw new InvalidOperationException($"PHASE4 GROUND: pavement collider missing at z={z:F2}");
            probes++;
        }
        Debug.Log($"PHASE4 GROUND PASS: {probes} driveway and frontage collider probes; no driving or appearance claim");
        UnityEngine.Object.DestroyImmediate(root);
        UnityEngine.Object.DestroyImmediate(temp);
    }
}
#endif
