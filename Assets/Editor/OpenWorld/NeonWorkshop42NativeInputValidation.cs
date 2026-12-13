#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Only launched by an explicit QA command-line flag. Native key input is not injected here.
[InitializeOnLoad]
public static class NeonWorkshop42NativeInputValidation
{
    const string Running="NeonWorkshop42NativeInput.Running",Once="NeonWorkshop42NativeInput.Once";
    static NeonWorkshop42NativeInputValidation()
    {
        EditorApplication.playModeStateChanged+=Changed;
        EditorApplication.quitting+=Cleanup;
        if(Environment.GetCommandLineArgs().Contains("-neon-workshop-key-test") && !SessionState.GetBool(Once,false)) {
            SessionState.SetBool(Once,true); EditorApplication.delayCall+=Run;
        }
    }
    [MenuItem("Neon District/QA/Werkstatt W Eingabepruefung")]
    public static void RunFromMenu() { if(!EditorApplication.isPlaying) Run(); }
    static void Run()
    {
        if(SessionState.GetBool(Running,false)) Cleanup();
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) { Debug.LogError("Other isolated test active"); return; }
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SessionState.SetBool(Running,true);
        typeof(NeonWorkshop40Validation).GetMethod("SetGameViewResolution",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath);
        EditorApplication.isPlaying=true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if(SessionState.GetBool(Running,false) && state==PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop native W validation").AddComponent<NeonWorkshop42NativeInputRunner>();
    }
    public static void Cleanup()
    {
        if(!SessionState.GetBool(Running,false)) return;
        typeof(NeonWorkshop40Validation).GetMethod("RestoreGameViewResolution",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        SessionState.SetBool(Running,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();
    }
}
[DefaultExecutionOrder(32700)]
public sealed class NeonWorkshop42NativeInputRunner : MonoBehaviour
{
    bool done;
    IEnumerator Start()
    {
        Application.runInBackground=true;
        var gameType=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        var nativeView=(EditorWindow)ScriptableObject.CreateInstance(gameType);
        nativeView.titleContent=new GUIContent("Neon Werkstatt W-Test");
        nativeView.position=new Rect(100,70,1280,760);
        nativeView.ShowUtility(); nativeView.Focus();
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindAnyObjectByType<PrototypeCarController>();var body=car.GetComponent<Rigidbody>();var shop=car.GetComponent<VehicleTuning>();
        var selection=car.GetComponent<VillaVehicleSelection>();var swap=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",BindingFlags.NonPublic|BindingFlags.Instance);
        string[] ids={"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82"};
        foreach(string id in ids) {
            swap.Invoke(selection,new object[]{id,false});yield return null;yield return null;yield return new WaitForFixedUpdate();
            body.isKinematic=true;body.position=NeonTuningWorkshop.BayCenter+Vector3.up*.75f;body.rotation=Quaternion.identity;
            body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
            if(!shop.TryOpenShop()) { Finish(false,"open failed "+id);yield break; }
            float deadline=Time.realtimeSinceStartup+20f;
            while(shop.WorkshopTransitioning && Time.realtimeSinceStartup<deadline) yield return null;
            shop.PreviewWorkshopCategory(1);
            deadline=Time.realtimeSinceStartup+20f;
            while(shop.WorkshopTransitioning && Time.realtimeSinceStartup<deadline) yield return null;
            if(shop.WorkshopTransitioning) { Finish(false,"transition timeout");yield break; }
            shop.StartDynoRun();
            nativeView.Focus();
            Transform rolling=null;
            foreach(var t in car.GetComponentsInChildren<Transform>(true))
                if(t.gameObject.activeInHierarchy && t.name.EndsWith("rolling pivot 3")) { rolling=t;break; }
            if(rolling==null) { Finish(false,"rear rolling pivot missing");yield break; }
            Quaternion before=rolling.localRotation;
            Debug.Log("WORKSHOP42 NATIVE READY FOR W "+id);
            bool nativeKey=false,moved=false;float maximumPower=0f,maximumSpeed=0f;
            float keySeen=-1f;deadline=Time.realtimeSinceStartup+180f;
            while(Time.realtimeSinceStartup<deadline) {
                if(Input.GetKey(KeyCode.W)) { nativeKey=true;if(keySeen<0f) keySeen=Time.realtimeSinceStartup; }
                moved|=Quaternion.Angle(before,rolling.localRotation)>.1f;
                maximumPower=Mathf.Max(maximumPower,shop.Dyno.EnginePowerPS);maximumSpeed=Mathf.Max(maximumSpeed,shop.WorkshopDynoSpeed);
                if(nativeKey && moved && maximumPower>.5f && maximumSpeed>.01f) break;
                yield return null;
            }
            if(!nativeKey || !moved || maximumPower<=.5f || maximumSpeed<=.01f) { Finish(false,id+": nativeKey="+nativeKey+" wheel="+moved+" PS="+maximumPower+" speed="+maximumSpeed);yield break; }
            Debug.Log("WORKSHOP42 NATIVE PASS "+id+" actual W observed; wheel motion; peakPS="+maximumPower+" speed="+maximumSpeed);
            shop.StopDynoRun(true);shop.RequestWorkshopClose(false);
            deadline=Time.realtimeSinceStartup+25f;while(shop.ShopOpen && Time.realtimeSinceStartup<deadline)yield return null;
            if(shop.ShopOpen) { Finish(false,"close timeout");yield break; }
        }
        Finish(true,"native W input, motor curve and rear wheel rotation for all four vehicles");
    }
    void Finish(bool pass,string reason)
    {
        if(done)return;done=true;Debug.Log("WORKSHOP42 NATIVE "+(pass?"PASS: ":"FAIL: ")+reason);
        NeonWorkshop42NativeInputValidation.Cleanup();EditorApplication.Exit(pass?0:1);
    }
}
#endif
