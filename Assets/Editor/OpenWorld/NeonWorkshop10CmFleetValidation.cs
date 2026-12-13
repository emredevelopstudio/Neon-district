#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class NeonWorkshop10CmFleetValidation
{
    const string Running = "NeonWorkshop10CmFleet.Running";
    static NeonWorkshop10CmFleetValidation() { EditorApplication.playModeStateChanged += Changed; EditorApplication.quitting += Cleanup; }
    public static void Run()
    {
        if (SessionState.GetBool(Running,false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("Another isolated test is active");
        if (SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) throw new InvalidOperationException("A graphics device is required for wheel bounds");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true); SessionState.SetBool(Running,true);
        try { EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single); EditorApplication.isPlaying=true; }
        catch { Cleanup(); throw; }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running,false)) return;
        if(state==PlayModeStateChange.EnteredPlayMode) new GameObject("10cm fleet check").AddComponent<NeonWorkshop10CmFleetRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup() { if(!SessionState.GetBool(Running,false))return; SessionState.SetBool(Running,false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}

[DefaultExecutionOrder(32500)]
public sealed class NeonWorkshop10CmFleetRunner : MonoBehaviour
{
    static readonly string[] Ids={"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82","lamborghini_svj","bugatti_chiron","porsche_911_turbo_s","bmw_m8_f92","porsche_911_gt2_rs","bmw_m5_f90","nissan_skyline_rb26","audi_r8_v10_gt"};
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    PrototypeCarController car; Rigidbody body; VehicleTuning shop; NeonTuningProfile profile; VillaVehicleSelection selection; MethodInfo swap;
    readonly Vector3[] wheelPositions=new Vector3[4]; readonly float[] wheelBottom=new float[4];
    Transform[] watched; bool done, timeout;
    void LateUpdate() {
        if(watched==null || shop==null || !shop.ShopOpen)return;
        for(int w=0;w<4;w++) {
            if(watched[w]==null || watched[w].parent==null){wheelBottom[w]=float.PositiveInfinity;continue;}
            wheelPositions[w]=watched[w].parent.position; float bottom=float.PositiveInfinity;
            foreach(var r in watched[w].GetComponentsInChildren<Renderer>()) if(r.enabled && r.gameObject.activeInHierarchy) bottom=Mathf.Min(bottom,r.bounds.min.y);
            wheelBottom[w]=bottom;
        }
    }
    IEnumerator Wait() { timeout=false; float end=Time.realtimeSinceStartup+20f; yield return null; while(shop.WorkshopTransitioning && Time.realtimeSinceStartup<end) yield return null; timeout=shop.WorkshopTransitioning; }
    IEnumerator Start() {
        DontDestroyOnLoad(gameObject); StartCoroutine(Watchdog()); yield return null; yield return null; yield return new WaitForFixedUpdate();
        car=FindFirstObjectByType<PrototypeCarController>(); body=car!=null?car.GetComponent<Rigidbody>():null; shop=car!=null?car.GetComponent<VehicleTuning>():null;
        profile=car!=null?car.GetComponent<NeonTuningProfile>():null; selection=car!=null?car.GetComponent<VillaVehicleSelection>():null;
        swap=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        if(car==null||body==null||shop==null||profile==null||selection==null||swap==null){Finish(false,"missing workshop dependencies");yield break;}
        var readyField=typeof(VehicleTuning).GetField("ridePreviewReady",Hidden); var rollField=typeof(VehicleTuning).GetField("dynoWheelRoll",Hidden);
        if(readyField==null||rollField==null){Finish(false,"wheel binding fields missing");yield break;}
        string[] args=Environment.GetCommandLineArgs(); int filter=Array.IndexOf(args,"-neon-10cm-vehicles");
        string[] selected=filter>=0 && filter+1<args.Length ? args[filter+1].Split(',') : Ids;
        foreach(string id in selected) {
            watched=null;
            if(!(bool)swap.Invoke(selection,new object[]{id,false})){Finish(false,id+": vehicle could not load");yield break;}
            yield return null;yield return null;yield return new WaitForFixedUpdate();
            body.isKinematic=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
            body.position=NeonTuningWorkshop.BayCenter+Vector3.up*.75f;body.rotation=Quaternion.identity;
            body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
            if(!shop.TryOpenShop()){Finish(false,id+": workshop did not open");yield break;}
            yield return Wait();if(timeout){Finish(false,id+": workshop transition timed out");yield break;}
            shop.PreviewWorkshopCategory(2);yield return Wait();
            if(timeout || !(bool)readyField.GetValue(shop)){Finish(false,id+": visible wheels were not bound");yield break;}
            watched=(Transform[])rollField.GetValue(shop);yield return null;yield return null;
            for(int w=0;w<4;w++) if(watched[w]==null||float.IsInfinity(wheelBottom[w])){Finish(false,id+": rolling wheel "+w+" missing");yield break;}
            float initialY=body.position.y; Vector3[] original=(Vector3[])wheelPositions.Clone();
            profile.SetPreviewLevel(9,4);yield return null;yield return null;float sixY=body.position.y;
            profile.SetPreviewLevel(9,5);yield return null;yield return null;
            if(profile.MaxLevel(9)!=5||profile.OptionName(9)!="−10 cm"||Mathf.Abs(initialY-body.position.y-.10f)>.004f||Mathf.Abs(sixY-body.position.y-.02f)>.004f)
            {Finish(false,id+": 10cm or additional 2cm not applied");yield break;}
            for(int w=0;w<4;w++) {
                float exactBottom=MeshBottom(watched[w]);
                Debug.Log("WORKSHOP10CM WHEEL "+id+" index="+w+" meshBottom="+exactBottom+" boundsBottom="+wheelBottom[w]+" floor="+NeonWorkshopStations.FloorSurfaceForCategory(2));
                if(Vector3.Distance(original[w],wheelPositions[w])>.006f || float.IsInfinity(exactBottom) || Mathf.Abs(exactBottom-NeonWorkshopStations.FloorSurfaceForCategory(2))>.025f)
                {Finish(false,id+": wheel "+w+" moved or left the floor: before="+original[w]+" now="+wheelPositions[w]+" meshBottom="+exactBottom+" boundsBottom="+wheelBottom[w]);yield break;}
                var c=car.wheels[w].collider;float baseline=profile.BaseSuspensionTarget(c);float target=baseline+.10f/c.suspensionDistance;
                if(c.suspensionDistance<=.001f||target>1.0001f||Mathf.Abs(c.suspensionSpring.targetPosition-target)>.001f)
                {Finish(false,id+": physics cannot represent 10cm on wheel "+w+" target="+target+" actual="+c.suspensionSpring.targetPosition);yield break;}
            }
            shop.ApplyWorkshopPreview();yield return Wait();yield return null;
            if(timeout||profile.GetSavedLevel(9)!=5){Finish(false,id+": 10cm could not be confirmed");yield break;}
            shop.PreviewWorkshopCategory(1);yield return Wait();shop.StartDynoRun();yield return Wait();
            if(timeout||shop.WorkshopStationIndex!=1||!shop.Dyno.IsActive){Finish(false,id+": dyno did not start after lowering");yield break;}
            shop.StopDynoRun(true);yield return Wait();
            if(timeout||shop.WorkshopStationIndex!=0||shop.Dyno.IsActive){Finish(false,id+": dyno abort or return failed");yield break;}
            shop.RequestWorkshopClose(true);float until=Time.realtimeSinceStartup+20f;while(shop.ShopOpen&&Time.realtimeSinceStartup<until)yield return null;
            if(shop.ShopOpen){Finish(false,id+": workshop exit failed");yield break;}
            Debug.Log("WORKSHOP10CM FLEET PASS "+id+": 8-to-10 cm, grounded wheels, suspension, save and dyno return");
        }
        foreach(string id in selected) {
            if(!(bool)swap.Invoke(selection,new object[]{id,false})){Finish(false,id+": revisit failed");yield break;}
            yield return null;yield return null;yield return new WaitForFixedUpdate();
            if(profile.VehicleId!=id||profile.GetLevel(9)!=5){Finish(false,id+": saved 10cm lost on switch");yield break;}
        }
        Finish(true,selected.Length+" vehicles, 10cm, grounded wheels, suspension, dyno abort/return and saved levels after switching; isolated test preferences");
    }
    static float MeshBottom(Transform root) {
        float bottom=float.PositiveInfinity;
        foreach(var f in root.GetComponentsInChildren<MeshFilter>()) {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||mesh==null||!mesh.isReadable)continue;
            var matrix=f.transform.localToWorldMatrix;
            var vertices=mesh.vertices; foreach(int i in mesh.triangles) bottom=Mathf.Min(bottom,matrix.MultiplyPoint3x4(vertices[i]).y);
        }
        return bottom;
    }
    IEnumerator Watchdog(){yield return new WaitForSecondsRealtime(900f);if(!done)Finish(false,"fleet validation timeout");}
    void Finish(bool ok,string detail){if(done)return;done=true;Debug.Log("WORKSHOP10CM FLEET "+(ok?"PASS: ":"FAIL: ")+detail);NeonWorkshop10CmFleetValidation.Cleanup();EditorApplication.Exit(ok?0:1);}
}
#endif
