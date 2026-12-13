#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Headless EditMode geometry test, no saved scene or driving claim.
// -executeMethod NeonWorkshopIntersectionValidation.Run -quit
public static class NeonWorkshopIntersectionValidation
{
    private static readonly List<string> errors = new List<string>();
    private static int probes, cornerProbes, curbProbes;

    public static void Run()
    {
        errors.Clear(); probes = cornerProbes = curbProbes = 0;
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.roadMaterial == null) throw new InvalidOperationException("Workshop intersection: streamer or road material missing");
        var temp = new GameObject("TEMP workshop crossing collision validation");
        NeonOpenWorldRoads.BuildChunk(temp.transform, 4, 5, streamer.roadMaterial, streamer.markingMaterial);
        NeonOpenWorldRoads.BuildChunk(temp.transform, 5, 5, streamer.roadMaterial, streamer.markingMaterial);
        Physics.SyncTransforms();

        // Sample all four approaches at full width including both sides of the
        // x=0 chunk boundary. No decorative collider may be higher than the road.
        for (float t = -30f; t <= 30f; t += 1f)
            foreach (float offset in new[] {-6.5f,-3f,-.1f,.1f,3f,6.5f})
            {
                Road(offset, 100f+t, false);
                Road(t, 100f+offset, false);
            }
        // Dense quarter-circle samples on the new road area, including the
        // straight-road seam; points slightly outside the curved curb are not
        // expected to be roadway and are deliberately excluded.
        foreach (int sx in new[] {-1,1}) foreach (int sz in new[] {-1,1})
            for(float u=.1f;u<6f;u+=.4f) for(float v=.1f;v<6f;v+=.4f)
            {
                float d = Mathf.Sqrt((6f-u)*(6f-u)+(6f-v)*(6f-v));
                if (d < 6.15f) continue;
                Road(sx*(7f+u),100f+sz*(7f+v),true);
            }
        // Curved sidewalk has a separate actual MeshCollider on both chunks.
        foreach (int sx in new[] {-1,1}) foreach (int sz in new[] {-1,1})
            for (int i=1;i<16;i++)
            {
                float a=i*Mathf.PI*.5f/16f;
                float x=sx*(13f-5f*Mathf.Cos(a)), z=100f+sz*(13f-5f*Mathf.Sin(a));
                bool found=false;
                foreach(var hit in Physics.RaycastAll(new Vector3(x,20,z),Vector3.down,40))
                    if(hit.collider != null && hit.collider.name=="Workshop crossing sidewalks" && Mathf.Abs(hit.point.y-.09f)<.005f) found=true;
                curbProbes++;
                if(!found) Error($"curved sidewalk collider missing x={x:F2} z={z:F2}");
            }
        Debug.Log($"WORKSHOP INTERSECTION {(errors.Count == 0 ? "PASS" : "FAIL")}: {probes} drive-lane samples, {cornerProbes} added-corner road samples, {curbProbes} curved sidewalk collider samples; errors={errors.Count}; no driving claim");
        foreach(string error in errors) Debug.LogError("WORKSHOP INTERSECTION: " + error);
        if(errors.Count>0) throw new InvalidOperationException("Workshop intersection collision test failed");
    }

    private static void Road(float x,float z,bool corner)
    {
        bool found=false, extra=false;
        foreach(var hit in Physics.RaycastAll(new Vector3(x,20f,z),Vector3.down,40f))
        {
            if(hit.collider==null || hit.collider.isTrigger) continue;
            if(hit.collider.name.StartsWith("Roads ",StringComparison.Ordinal) && Mathf.Abs(hit.point.y-NeonOpenWorldRoads.RoadHeight)<.004f)
            {
                found=true;
                if(hit.collider.name=="Roads workshop rounded corners") extra=true;
            }
            else if(hit.point.y > NeonOpenWorldRoads.RoadHeight+.035f)
                Error($"obstruction {hit.collider.name} x={x:F2} z={z:F2} y={hit.point.y:F2}");
        }
        if(corner) { cornerProbes++; if(!extra) Error($"added corner collider missing x={x:F2} z={z:F2}"); }
        else { probes++; if(!found) Error($"road collider missing x={x:F2} z={z:F2}"); }
    }
    private static void Error(string error) { if(errors.Count<60) errors.Add(error); }
}
#endif
