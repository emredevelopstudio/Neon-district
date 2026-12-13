#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[InitializeOnLoad]
public static class NeonWorkshopRapidEntryValidation
{
    const string Running = "NeonWorkshopRapidEntryValidation.Running";
    static NeonWorkshopRapidEntryValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Workshop rapid entry validation").AddComponent<NeonWorkshopRapidEntryValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonWorkshopRapidEntryValidationRunner : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    IEnumerator Start()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();
        var shop=car!=null ? car.GetComponent<VehicleTuning>() : null;
        var body=car!=null ? car.GetComponent<Rigidbody>() : null;
        var walker=car!=null ? car.GetComponent<GarageFirstPerson>() : null;
        var workshop=FindFirstObjectByType<NeonTuningWorkshop>();
        var camera=Camera.main;
        if (car==null || shop==null || body==null || workshop==null || camera==null || (walker!=null && walker.IsOnFoot))
        { Finish(false,"missing scene dependencies or driver is on foot"); yield break; }
        var update=typeof(VehicleTuning).GetMethod("Update",Private);
        var gateUpdate=typeof(NeonTuningWorkshop).GetMethod("Update",Private);
        var valid=typeof(VehicleTuning).GetField("previousWorkshopPositionValid",Private);
        var visit=typeof(VehicleTuning).GetField("workshopVisitUsed",Private);
        if(update==null || gateUpdate==null || valid==null || visit==null) { Finish(false,"entry hooks missing"); yield break; }
        if(!NeonTuningWorkshop.CrossedEntrance(new Vector3(-35f,.85f,-90f),new Vector3(-50f,.85f,-90f)) ||
           NeonTuningWorkshop.CrossedEntrance(new Vector3(-35f,.85f,-75f),new Vector3(-50f,.85f,-75f)))
        { Finish(false,"swept entrance geometry incorrect"); yield break; }
        var cameraData=camera.GetUniversalAdditionalCameraData(); bool originalPost=cameraData.renderPostProcessing;
        car.enabled=false; body.isKinematic=false; body.position=new Vector3(-35f,.85f,-90f); body.rotation=Quaternion.identity;
        body.linearVelocity=Vector3.left*1200f; body.transform.SetPositionAndRotation(body.position,body.rotation); Physics.SyncTransforms(); valid.SetValue(shop,false); visit.SetValue(shop,false);
        gateUpdate.Invoke(workshop,null);
        if(workshop.GateOpenFraction<.999f) { Finish(false,"vehicle gate did not open immediately"); yield break; }
        update.Invoke(shop,null);
        float capturedSpeed=(float)typeof(VehicleTuning).GetField("previousWorkshopSpeed",Private).GetValue(shop);
        body.position=new Vector3(-50f,.85f,-90f); body.linearVelocity=Vector3.zero; body.transform.position=body.position; Physics.SyncTransforms();
        update.Invoke(shop,null);
        if(!shop.ShopOpen || !body.isKinematic || body.linearVelocity.sqrMagnitude>.01f)
        { var v=car.GetComponent<VillaGarageTransition>(); var lift=car.GetComponent<GarageWorkshopInteractions>();
          var can=typeof(VehicleTuning).GetMethod("CanOpenAt",Private);
          Finish(false,"fast crossing: open="+shop.ShopOpen+" kinematic="+body.isKinematic+" velocity="+body.linearVelocity+" paused="+NeonPauseMenu.IsPaused+" villa="+(v!=null && v.InVilla)+" lift="+(lift!=null && lift.LiftRaised)+" can="+can.Invoke(shop,new object[]{true})+" capturedSpeed="+capturedSpeed+" fixedDt="+Time.fixedDeltaTime+" previous="+typeof(VehicleTuning).GetField("previousWorkshopPosition",Private).GetValue(shop)); yield break; }
        var volume=car.transform.Find("Workshop camera exposure");
        var exposure=volume!=null ? volume.GetComponent<Volume>() : null;
        if(exposure==null || exposure.weight<.99f || !cameraData.renderPostProcessing)
        { Finish(false,"workshop exposure was not enabled"); yield break; }
        shop.RequestWorkshopClose(false);
        float deadline=Time.realtimeSinceStartup+20f;
        while(shop.ShopOpen && Time.realtimeSinceStartup<deadline) yield return null;
        if(shop.ShopOpen || exposure.weight>.01f || cameraData.renderPostProcessing!=originalPost)
        { Finish(false,"workshop close did not restore camera settings"); yield break; }
        car.enabled=true;
        Finish(true,"fast bay crossing, immediate gate/entry, stopped vehicle, workshop exposure and restoration; injected positioning");
    }
    static void Finish(bool pass,string reason)
    {
        Debug.Log("WORKSHOP RAPID ENTRY " +(pass ? "PASS: " : "FAIL: ")+reason);
        NeonWorkshopRapidEntryValidation.Cleanup();
        EditorApplication.isPlaying=false;
        EditorApplication.delayCall += () => EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
