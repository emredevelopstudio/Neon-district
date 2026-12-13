#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonWorkshopPowerPreviewValidation
{
    const string Running="NeonWorkshopPowerPreviewValidation.Running";
    static NeonWorkshopPowerPreviewValidation(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.quitting+=Cleanup;}
    public static void Run(){
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("Another isolated test is active");
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SessionState.SetBool(Running,true);
        try{EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}catch{Cleanup();throw;}
    }
    static void Changed(PlayModeStateChange state){if(!SessionState.GetBool(Running,false))return;if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Power preview validation").AddComponent<NeonWorkshopPowerPreviewRunner>();else if(state==PlayModeStateChange.EnteredEditMode)Cleanup();}
    public static void Cleanup(){if(!SessionState.GetBool(Running,false))return;SessionState.SetBool(Running,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}
public sealed class NeonWorkshopPowerPreviewRunner:MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    VehicleTuning shop;PrototypeCarController car;NeonTuningProfile profile;Rigidbody body;bool done,timeout;
    MethodInfo preview,compare,swap,change,selectMenu;FieldInfo saved;
    PowertrainMetrics Live()=>(PowertrainMetrics)preview.Invoke(shop,null);
    static bool Close(float a,float b)=>Mathf.Abs(a-b)<.05f;
    IEnumerator Wait(){timeout=false;float end=Time.realtimeSinceStartup+20f;yield return null;while(shop.WorkshopTransitioning&&Time.realtimeSinceStartup<end)yield return null;timeout=shop.WorkshopTransitioning;}
    IEnumerator Start(){
        DontDestroyOnLoad(gameObject);StartCoroutine(Watchdog());yield return null;yield return null;yield return new WaitForFixedUpdate();
        car=FindAnyObjectByType<PrototypeCarController>();shop=car!=null?car.GetComponent<VehicleTuning>():null;profile=car!=null?car.GetComponent<NeonTuningProfile>():null;body=car!=null?car.GetComponent<Rigidbody>():null;
        var select=car!=null?car.GetComponent<VillaVehicleSelection>():null;swap=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);preview=typeof(VehicleTuning).GetMethod("LiveWorkshopPowertrain",Hidden);compare=typeof(VehicleTuning).GetMethod("SetComparison",Hidden);saved=typeof(VehicleTuning).GetField("savedPartsMetrics",Hidden);change=typeof(VehicleTuning).GetMethod("ChangeLevel",Hidden);selectMenu=typeof(VehicleTuning).GetMethod("SelectMenuItem",Hidden);
        if(car==null||shop==null||profile==null||body==null||select==null||swap==null||preview==null||compare==null||saved==null||change==null||selectMenu==null){Finish(false,"missing dependencies");yield break;}
        foreach(string id in new[]{"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82","bugatti_chiron"}){
            if(!(bool)swap.Invoke(select,new object[]{id,false})){Finish(false,id+" swap");yield break;}
            yield return null;yield return null;yield return new WaitForFixedUpdate();body.isKinematic=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.position=NeonTuningWorkshop.BayCenter+Vector3.up*.75f;body.rotation=Quaternion.identity;body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
            if(!shop.TryOpenShop()){Finish(false,id+" open");yield break;}yield return Wait();shop.PreviewWorkshopCategory(1);yield return Wait();if(timeout){Finish(false,id+" transition");yield break;}
            selectMenu.Invoke(shop,new object[]{16});float original=Live().PeakPowerPS;float previous=original;
            for(int level=1;level<=4;level++){
                change.Invoke(shop,new object[]{1});yield return null;
                var got=Live();var expected=car.PreviewPowertrain(profile.BuildPowertrainSetup(false));
                if(got.PeakPowerPS<=previous+.05f || !Close(got.PeakPowerPS,expected.PeakPowerPS)||!Close(got.PeakTorqueNm,expected.PeakTorqueNm)||!Close(((PowertrainMetrics)saved.GetValue(shop)).PeakPowerPS,original)||profile.GetSavedLevel(16)!=0){Finish(false,id+" preview differs from physics or saved state at "+level);yield break;}
                Debug.Log("POWER PREVIEW LEVEL "+id+" "+level+" "+got.PeakPowerPS.ToString("F2")+" PS, previous "+previous.ToString("F2")+", effective "+got.EffectiveEngineStage.ToString("F2")+", requested "+got.RequestedEngineStage.ToString("F2"));previous=got.PeakPowerPS;
            }
            compare.Invoke(shop,new object[]{true});yield return null;if(!Close(Live().PeakPowerPS,original)){Finish(false,id+" before comparison");yield break;}
            compare.Invoke(shop,new object[]{false});yield return null;if(!Close(Live().PeakPowerPS,previous)){Finish(false,id+" after comparison");yield break;}
            shop.CancelWorkshopPreview();yield return Wait();yield return new WaitForFixedUpdate();if(profile.GetLevel(16)!=0||!Close(Live().PeakPowerPS,original)){Finish(false,id+" cancel");yield break;}
            for(int step=0;step<4;step++){change.Invoke(shop,new object[]{1});yield return null;}float wanted=Live().PeakPowerPS;shop.ApplyWorkshopPreview();yield return Wait();float end=Time.realtimeSinceStartup+8f;while(car.PowertrainChangePending&&Time.realtimeSinceStartup<end)yield return new WaitForFixedUpdate();
            if(profile.GetSavedLevel(16)!=4||car.PowertrainChangePending||!Close(car.AppliedPowertrain.PeakPowerPS,wanted)||!Close(Live().PeakPowerPS,wanted)){Finish(false,id+" commit/applied physics: expected "+wanted+" actual "+car.AppliedPowertrain.PeakPowerPS);yield break;}
            shop.StartDynoRun();yield return Wait();if(timeout||!shop.Dyno.IsActive){Finish(false,id+" dyno start");yield break;}shop.StopDynoRun(true);yield return Wait();if(timeout||shop.Dyno.IsActive){Finish(false,id+" dyno return");yield break;}
            shop.RequestWorkshopClose(true);end=Time.realtimeSinceStartup+20f;while(shop.ShopOpen&&Time.realtimeSinceStartup<end)yield return null;if(shop.ShopOpen){Finish(false,id+" exit");yield break;}
            Debug.Log("POWER PREVIEW PASS "+id+" comparison, cancellation, confirm, actual physics and dyno");
        }Finish(true,"five vehicles: live model, before/after, cancel, confirmed physics and dyno; isolated preferences");
    }
    IEnumerator Watchdog(){yield return new WaitForSecondsRealtime(600f);if(!done)Finish(false,"timeout");}
    void Finish(bool ok,string reason){if(done)return;done=true;Debug.Log("POWER PREVIEW "+(ok?"PASS: ":"FAIL: ")+reason);NeonWorkshopPowerPreviewValidation.Cleanup();EditorApplication.Exit(ok?0:1);}
}
#endif