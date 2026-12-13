#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Checks the actual streamed site without moving existing geometry or state.
[InitializeOnLoad]
public static class NeonVillaPhysicalSiteAudit
{
    private const string Flag = "NeonVillaPhysicalSiteAudit.Running";
    static NeonVillaPhysicalSiteAudit() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Flag); EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true; }
        catch (Exception ex) { Debug.LogError("VILLA SITE SETUP FAIL: " + ex); if (SessionState.GetBool(Flag,false)) NeonPhase5AIsolatedPrefs.End(Flag); if (Application.isBatchMode) EditorApplication.Exit(1); }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag,false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("TEMP villa site audit").AddComponent<NeonVillaPhysicalSiteAuditRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool ok) { NeonPhase5AIsolatedPrefs.Complete(Flag,ok); }
}
public sealed class NeonVillaPhysicalSiteAuditRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false) || !NeonSaveSystem.IsDiagnosticRun) throw new InvalidOperationException("save isolation missing");
            var exterior=FindFirstObjectByType<NeonVillaExterior>(); var stream=FindFirstObjectByType<NeonWorldStreamer>();
            if(exterior==null || stream==null || stream.LoadedCount<1) throw new InvalidOperationException("real exterior or world not loaded");
            Physics.SyncTransforms();
            Query("garage",new Vector3(-26f,2.8f,2f),new Vector3(13.9f,2.65f,15.9f),exterior);
            Query("living elevated",new Vector3(-49f,10f,2f),new Vector3(8.9f,2.65f,11.9f),exterior);
            Query("living support/stairs",new Vector3(-49f,3.5f,2f),new Vector3(8.9f,3.35f,11.9f),exterior);
            Query("balcony",new Vector3(-53f,8.5f,17f),new Vector3(5f,1.1f,2.9f),exterior);
            Query("roof bridge",new Vector3(-32f,8.3f,-4f),new Vector3(8f,.9f,1.5f),exterior);
            Vector3 eye=new Vector3(-53f,8.93f,16f), focus=SaCalaExteriorRoofDetails.CityFocus;
            var hits=Physics.RaycastAll(eye,(focus-eye).normalized,400f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits) { if(hit.collider==null || hit.collider.attachedRigidbody!=null) continue; Debug.Log("VILLA SITE VIEW HIT: "+hit.collider.name+" distance="+hit.distance.ToString("F2")+" at="+hit.point); if(hit.distance>180f) break; }
            Debug.Log("VILLA SITE PASS: static site audit only; actual city="+focus+", proposed eye="+eye+"; no building or player moved.");
            NeonVillaPhysicalSiteAudit.Finish(true);
        }
        catch(Exception ex) { Debug.LogError("VILLA SITE FAIL: "+ex); NeonVillaPhysicalSiteAudit.Finish(false); }
    }
    private static void Query(string label,Vector3 center,Vector3 half,NeonVillaExterior exterior)
    {
        var hits=Physics.OverlapBox(center,half,Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        var seen=new HashSet<string>();int facade=0,other=0;
        foreach(var hit in hits)
        {
            if(hit==null||hit.attachedRigidbody!=null)continue;
            bool owned=hit.transform.IsChildOf(exterior.transform); if(owned)facade++;else other++;
            string key=hit.name+" @ "+hit.bounds.center.ToString("F1")+" "+hit.bounds.size.ToString("F1");
            if(seen.Add(key))Debug.Log("VILLA SITE "+label+" "+(owned?"facade ":"world ")+key);
        }
        Debug.Log("VILLA SITE TOTAL "+label+": facade="+facade+" world="+other);
    }
}
#endif
