#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Deterministic front and rear views for each independent lamp function. The
// audit uses isolated preferences and does not alter the player's garage save.
[InitializeOnLoad]
public static class NeonM5SkylineLightingAudit
{
    const string Key = "NeonM5SkylineLightingAudit.active";
    static NeonM5SkylineLightingAudit() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonPhase5AIsolatedPrefs.Begin(Key);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange s)
    {
        if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            new GameObject("M5 R34 lights audit").AddComponent<NeonM5SkylineLightingAuditRunner>();
        else if (s == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Key, false))
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool ok) => NeonPhase5AIsolatedPrefs.Complete(Key, ok);
}

public sealed class NeonM5SkylineLightingAuditRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Require(bool value,string msg) { if (!value) throw new InvalidOperationException(msg); }
    IEnumerator Start()
    {
        var run = Test();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = run.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("TWO CAR LIGHT AUDIT FAIL " + error); NeonM5SkylineLightingAudit.Finish(false); yield break; }
            if (!more) yield break;
            yield return run.Current;
        }
    }
    IEnumerator Test()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        Require(car != null,"car missing");
        var selector = car.GetComponent<VillaVehicleSelection>();
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        var body = car.GetComponent<Rigidbody>();
        var choose = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        var braking = typeof(PrototypeCarController).GetField("braking",Hidden);
        var reverse = typeof(PrototypeCarController).GetField("displayReverse",Hidden);
        Require(selector != null && lights != null && body != null && choose != null && braking != null && reverse != null,"audit dependencies missing");
        var sunObj = new GameObject("Lights audit directional");
        var sun = sunObj.AddComponent<Light>(); sun.type=LightType.Directional; sun.intensity=1.1f; sun.transform.rotation=Quaternion.Euler(42,-35,0);
        body.position = new Vector3(0,1000,0); body.rotation = Quaternion.identity;
        body.isKinematic = true; body.transform.SetPositionAndRotation(body.position,body.rotation); Physics.SyncTransforms();
        while (Mathf.Repeat(Time.time, 2f/3f) >= 1f/3f) yield return null;
        Time.timeScale = 0f; // freeze a lit indicator pulse for unambiguous images
        bool skylineOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-light-audit-skyline-only") >= 0;
        string[] ids = skylineOnly ? new[]{"nissan_skyline_rb26"} : new[]{"bmw_m5_f90","nissan_skyline_rb26"};
        foreach (string id in ids)
        {
            Require((bool)choose.Invoke(selector,new object[]{id,false}),"model failed to load: "+id);
            var model = car.transform.Find("Selected car - "+id);
            Require(model != null,"visual missing: "+id);
            var special = model.GetComponent<M5F90Lighting>();
            var rig = car.transform.Find("Vehicle lights");
            if (rig != null)
                foreach (var part in new[]{"Center brake","Left headlamp","Right headlamp","Left low beam projector","Right low beam projector"})
                {
                    var child = rig.Find(part); var filter = child != null ? child.GetComponent<MeshFilter>() : null;
                    Debug.Log("TWO CAR LIGHT GEOMETRY " + id + " " + part + " vertices=" + (filter != null && filter.sharedMesh != null ? filter.sharedMesh.vertexCount : 0));
                }
            foreach(string mode in new[]{"off","low","high","brake","left","right","hazard","reverse"})
            {
                lights.ResetForVehicleSelection();
                braking.SetValue(car,mode=="brake"); reverse.SetValue(car,mode=="reverse");
                lights.SetControls(mode=="left",mode=="right",mode=="hazard",mode=="low"||mode=="brake"||mode=="reverse",mode=="high");
                lights.RefreshLights();
                if(special!=null)typeof(M5F90Lighting).GetMethod("LateUpdate",Hidden)?.Invoke(special,null);
                if(mode=="low")Require(lights.HeadlightsOn&&!lights.HighBeamOn,"low beam state");
                if(mode=="high")Require(lights.HighBeamOn,"high beam state");
                if(mode=="brake")Require(lights.BrakeLightsOn,"brake state");
                if(mode=="left")Require(lights.LeftIndicatorOn&&!lights.RightIndicatorOn,"left state");
                if(mode=="right")Require(lights.RightIndicatorOn&&!lights.LeftIndicatorOn,"right state");
                if(mode=="hazard")Require(lights.LeftIndicatorOn&&lights.RightIndicatorOn,"hazard state");
                if(mode=="reverse")Require(lights.ReverseLightsOn,"reverse state");
                Capture(car.transform,id,mode,"front",new Vector3(0,.48f,6.1f),new Vector3(0,-.13f,1.8f));
                Capture(car.transform,id,mode,"rear",new Vector3(0,.42f,-6.1f),new Vector3(0,-.10f,-1.8f));
                Debug.Log("TWO CAR LIGHT AUDIT "+id+" "+mode+" front/rear screenshots saved");
            }
        }
        Time.timeScale=1f; Destroy(sunObj);
        Debug.Log("TWO CAR LIGHT AUDIT PASS: independent functional states and visual captures");
        NeonM5SkylineLightingAudit.Finish(true);
    }
    static void Capture(Transform target,string id,string mode,string end,Vector3 eye,Vector3 aim)
    {
        string dir="Projektmaterial/M5-Skyline-Lichtpruefung"; Directory.CreateDirectory(dir);
        var obj=new GameObject("Lighting audit camera");var cam=obj.AddComponent<Camera>();cam.enabled=false;cam.allowHDR=false;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.05f,.08f,.10f);cam.fieldOfView=31;
        cam.transform.position=target.TransformPoint(eye);cam.transform.LookAt(target.TransformPoint(aim));
        var rt=new RenderTexture(1280,720,24);var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);
        cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();
        File.WriteAllBytes(Path.Combine(dir,id+"-"+mode+"-"+end+".png"),tex.EncodeToPNG());
        RenderTexture.active=null;cam.targetTexture=null;Destroy(tex);Destroy(rt);Destroy(obj);
    }
}
#endif
