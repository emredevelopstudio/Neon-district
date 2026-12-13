#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// The live driver-eye screenshots and changing instrument values are checked
// in isolated preferences; no player's garage or preferences are written.
[InitializeOnLoad]
public static class NeonM5F90CockpitAudit
{
    const string Key = "NeonM5F90CockpitAudit.active";
    static NeonM5F90CockpitAudit() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonPhase5AIsolatedPrefs.Begin(Key);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            new GameObject("M5 F90 cockpit audit").AddComponent<NeonM5F90CockpitAuditRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Key, false))
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool passed) => NeonPhase5AIsolatedPrefs.Complete(Key, passed);
}

public sealed class NeonM5F90CockpitAuditRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Folder = "Projektmaterial/M5-F90-Cockpit-QA";
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static object Property(object source, string name)
    {
        var p = source.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Require(p != null, "Dashboard property missing: " + name);
        return p.GetValue(source);
    }
    IEnumerator Start()
    {
        var test = Test();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = test.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("M5 F90 COCKPIT AUDIT FAIL " + error); NeonM5F90CockpitAudit.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    IEnumerator Test()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        Require(car != null && follow != null, "Scene vehicle or driving camera missing");
        var selection = car.GetComponent<VillaVehicleSelection>();
        var select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Require(selection != null && select != null && (bool)select.Invoke(selection, new object[]{"bmw_m5_f90",false}), "M5 visual unavailable");
        yield return null;
        var model = car.transform.Find("Selected car - bmw_m5_f90");
        var instruments = model != null ? model.GetComponent<M5F90Instruments>() : null;
        var body = car.GetComponent<Rigidbody>();
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        var rpmField = typeof(PrototypeCarController).GetField("engineRpm", Hidden);
        var gearField = typeof(PrototypeCarController).GetField("displayGear", Hidden);
        var reverseField = typeof(PrototypeCarController).GetField("displayReverse", Hidden);
        var late = typeof(M5F90Instruments).GetMethod("LateUpdate", Hidden);
        Require(instruments != null && body != null && lights != null && rpmField != null && gearField != null && reverseField != null && late != null, "M5 original instrument test dependencies missing");
        Require(instruments.Ready, "M5 original gauge pointers did not initialize");
        Require(instruments.OriginalDialTextureReady, "M5 original gauge texture was not bound");
        Require(model.GetComponent("M5F90DigitalCluster") == null, "Artificial gauge panel still installed");
        var pointer0 = model.Find("M5 F90 instrument pointer 0");
        var pointer1 = model.Find("M5 F90 instrument pointer 1");
        Require(pointer0 != null && pointer1 != null, "M5 original gauge pivots missing");
        var meshes = model.GetComponentsInChildren<MeshFilter>(true);
        bool originalBezel = false, originalNeedles = false, originalDial = false;
        Renderer darkCover = null;
        foreach (var mesh in meshes)
        {
            if (mesh.name.Contains("_079_bright_2_") && mesh.GetComponent<Renderer>() != null && mesh.GetComponent<Renderer>().enabled) originalBezel = true;
            if (mesh.name.Contains("M5 original gauge pointer") && mesh.GetComponent<Renderer>() != null && mesh.GetComponent<Renderer>().enabled) originalNeedles = true;
            if (mesh.name.Contains("_066_20rewrewrwe_") && mesh.GetComponent<Renderer>() != null && mesh.GetComponent<Renderer>().enabled) originalDial = true;
            if (mesh.name.Contains("_067_22__Default_")) darkCover = mesh.GetComponent<Renderer>();
        }
        Require(originalBezel && originalNeedles && originalDial, "Original bezel, textured gauge and needle surfaces must remain visible");
        Directory.CreateDirectory(Folder);
        body.isKinematic = false; body.constraints = RigidbodyConstraints.None;
        body.position = new Vector3(0, 1000, 0); body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(body.position,body.rotation); car.EngineRunning = true;
        late.Invoke(instruments,null);
        Require(darkCover!=null && !darkCover.enabled,"Original cluster cover must uncover dials when the engine is running");
        reverseField.SetValue(car,false); gearField.SetValue(car,1); rpmField.SetValue(car,900f);
        body.linearVelocity = Vector3.zero; late.Invoke(instruments,null);
        Quaternion before0=pointer0.localRotation, before1=pointer1.localRotation;
        gearField.SetValue(car,4); rpmField.SetValue(car,5200f);
        body.linearVelocity = car.transform.forward * (120f / 3.6f); Physics.SyncTransforms();
        lights.ResetForVehicleSelection(); lights.SetControls(false,false,false,true,false); lights.RefreshLights();
        late.Invoke(instruments,null);
        float speedMotion = Quaternion.Angle(before0,pointer0.localRotation), rpmMotion = Quaternion.Angle(before1,pointer1.localRotation);
        Require(speedMotion > 5f, "Original speedometer pointer did not react");
        Require(rpmMotion > 5f, "Original tachometer pointer did not react");
        Debug.Log("M5 F90 ORIGINAL COCKPIT LIVE PASS speed-angle=" + speedMotion + " rpm-angle=" + rpmMotion + " headlights=" + lights.HeadlightsOn);
        var sunObj = new GameObject("M5 cockpit audit sun"); var sun = sunObj.AddComponent<Light>();
        sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(42,-35,0);
        RenderSettings.ambientMode = AmbientMode.Flat;
        sun.intensity=1f;RenderSettings.ambientLight=new Color(.55f,.55f,.55f);
        Capture(car.transform,follow.DriverEyeLocal,3f,"needle-120kmh-5200rpm");
        body.linearVelocity=Vector3.zero;rpmField.SetValue(car,900f);late.Invoke(instruments,null);
        Capture(car.transform,follow.DriverEyeLocal,3f,"needle-0kmh-900rpm");
        foreach(var pair in new[]{new Vector2(0f,1000f),new Vector2(120f,4000f),new Vector2(240f,7000f)})
        {
            body.linearVelocity=car.transform.forward*(pair.x/3.6f);rpmField.SetValue(car,pair.y);late.Invoke(instruments,null);
            Capture(car.transform,follow.DriverEyeLocal,3f,"calibration-"+Mathf.RoundToInt(pair.x)+"kmh-"+Mathf.RoundToInt(pair.y)+"rpm");
        }
        body.linearVelocity=car.transform.forward*(120f/3.6f);rpmField.SetValue(car,5200f);late.Invoke(instruments,null);
        // Diagnose possible occlusion while retaining the actual imported surfaces.
        Renderer originalDialRenderer=null;
        foreach(var filter in meshes) if(filter.name.Contains("_066_20rewrewrwe_")) originalDialRenderer=filter.GetComponent<Renderer>();
        if(originalDialRenderer!=null)
        {
            var mat=originalDialRenderer.sharedMaterial;
            Debug.Log("M5 ORIGINAL DIAL DIAGNOSTIC bounds="+originalDialRenderer.bounds+" shader="+(mat!=null?mat.shader.name:"none")+
                " base="+(mat!=null&&mat.HasProperty("baseColorTexture")?mat.GetTexture("baseColorTexture"):null)+
                " emissiveTex="+(mat!=null&&mat.HasProperty("emissiveTexture")?mat.GetTexture("emissiveTexture"):null)+
                " emissiveFactor="+(mat!=null&&mat.HasProperty("emissiveFactor")?mat.GetColor("emissiveFactor"):Color.black));
            var f=originalDialRenderer.GetComponent<MeshFilter>();
            var mesh=f!=null?f.sharedMesh:null;
            if(mesh!=null && mesh.isReadable)
            {
                var verts=mesh.vertices;var triangles=mesh.triangles;
                var matrix=model.worldToLocalMatrix*f.transform.localToWorldMatrix;
                Vector3 normal=Vector3.zero;
                for(int i=0;i+2<triangles.Length;i+=3)
                {
                    var a=matrix.MultiplyPoint3x4(verts[triangles[i]]);var b=matrix.MultiplyPoint3x4(verts[triangles[i+1]]);var c=matrix.MultiplyPoint3x4(verts[triangles[i+2]]);
                    normal+=Vector3.Cross(b-a,c-a);
                }
                Debug.Log("M5 ORIGINAL CLUSTER NORMAL="+normal.normalized.ToString("F5")+" needle0="+pointer0.localPosition.ToString("F5")+" needle1="+pointer1.localPosition.ToString("F5"));
            }
        }
        sun.intensity=1f;RenderSettings.ambientLight=new Color(.55f,.55f,.55f);
        foreach(string marker in new[]{"_065_an4_","_067_22__Default_","_093_BMW_M5CompetitionReward_2019InteriorA_Material_"})
        {
            var hidden=new System.Collections.Generic.List<Renderer>();
            foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
                if(renderer.enabled&&renderer.name.Contains(marker)){renderer.enabled=false;hidden.Add(renderer);}
            Debug.Log("M5 OCCLUSION DIAGNOSTIC "+marker+" hidden="+hidden.Count);
            Capture(car.transform,follow.DriverEyeLocal,3f,"without"+marker);
            foreach(var renderer in hidden)renderer.enabled=true;
        }
        float[] heights = {.40f,.46f,.50f,.54f}, pitches = {3f,5f}, distances = {-.115f,-.17f};
        foreach (var daylight in new[]{true,false})
        {
            sun.intensity = daylight ? 1.0f : 0f;
            RenderSettings.ambientLight = daylight ? new Color(.55f,.55f,.55f) : new Color(.025f,.025f,.035f);
            foreach (float y in heights) foreach (float pitch in pitches) foreach (float z in distances)
                Capture(car.transform,new Vector3(follow.DriverEyeLocal.x,y,z),pitch,(daylight?"day":"night")+"-y"+Mathf.RoundToInt(y*100)+"-pitch"+Mathf.RoundToInt(pitch)+"-z"+Mathf.RoundToInt(-z*1000));
        }
        car.EngineRunning=false; late.Invoke(instruments,null);
        Require(darkCover!=null && darkCover.enabled,"Original cluster cover must return when engine stops");
        Capture(car.transform,follow.DriverEyeLocal,3f,"engine-off");
        Debug.Log("M5 F90 ORIGINAL COCKPIT AUDIT PASS: original geometry, live needles, engine-off, headlights and day/night views");
        NeonM5F90CockpitAudit.Finish(true);
    }
    static void Capture(Transform vehicle,Vector3 eye,float pitch,string name)
    {
        var obj = new GameObject("M5 cockpit audit camera");var camera = obj.AddComponent<Camera>();
        camera.enabled=false;camera.allowHDR=false;camera.fieldOfView=PrototypeFollowCamera.CockpitFieldOfView;camera.nearClipPlane=.025f;
        camera.transform.position=vehicle.TransformPoint(eye);camera.transform.rotation=vehicle.rotation*Quaternion.Euler(pitch,0,0);
        var rt=new RenderTexture(1280,720,24);var texture=new Texture2D(1280,720,TextureFormat.RGB24,false);
        camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,1280,720),0,0);texture.Apply();
        File.WriteAllBytes(Path.Combine(Folder,name+".png"),texture.EncodeToPNG());
        RenderTexture.active=null;camera.targetTexture=null;Destroy(texture);Destroy(rt);Destroy(obj);
    }
}
#endif
