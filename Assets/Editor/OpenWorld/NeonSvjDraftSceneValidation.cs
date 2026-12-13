#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GLTFast;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// DRAFT ONLY: copy this editor file and SVJVisuals.cs into the project
// only when authorized; run -executeMethod NeonSvjDraftSceneValidation.Run
// with -batchmode -muteaudio -neon-mute-audio (without -quit).
// Loads the preview GLB from Projektmaterial into the actual open-world scene;
// no production resource/vehicle-selection entry or saved player prefs changed.
// It injects steering inputs and applies physics torque, not a manual drive.
[InitializeOnLoad]
public static class NeonSvjDraftSceneValidation
{
    private const string Flag = "NeonSvjDraftSceneValidation.Running";
    static NeonSvjDraftSceneValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("SVJ draft scene validation").AddComponent<NeonSvjDraftSceneValidationRunner>();
    }
    public static void Finish(bool success, string message)
    {
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        Debug.Log("SVJ DRAFT SCENE " + (success ? "PASS: " : "FAIL: ") + message);
        EditorApplication.Exit(success ? 0 : 1);
    }
}

public sealed class NeonSvjDraftSceneValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private PrototypeCarController car;
    private SVJVisuals visual;
    private SVJDashboard dashboard;
    private Rigidbody body;
    private Transform[] steer = new Transform[4], roll = new Transform[4];
    private WheelCollider[] colliders = new WheelCollider[4];
    private Transform cockpit;
    private Transform rpmNeedle;
    private Camera view;
    private string folder;
    private GltfImport importer;

    private IEnumerator Start()
    {
        var test = RunChecks();
        while (true)
        {
            object current = null; bool more;
            try { more = test.MoveNext(); if (more) current = test.Current; }
            catch (Exception ex) { NeonSvjDraftSceneValidation.Finish(false, ex.ToString()); yield break; }
            if (!more) yield break;
            yield return current;
        }
    }
    private IEnumerator RunChecks()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        Require(car != null, "actual scene vehicle missing");
        body = car.GetComponent<Rigidbody>();
        Require(body != null && car.wheels != null && car.wheels.Length == 4, "chassis or wheel colliders missing");
        car.enabled = false;
        foreach (var r in car.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        body.isKinematic = false; body.useGravity = false; body.constraints = RigidbodyConstraints.FreezeAll;
        body.position = new Vector3(0, 25, 0); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        car.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();

        string path = Path.GetFullPath("Projektmaterial/SVJ-KN5-Technik/preview/svj-kn5.glb");
        Require(File.Exists(path), "preview GLB missing");
        importer = new GltfImport(deferAgent: new UninterruptedDeferAgent());
        var load = importer.Load(File.ReadAllBytes(path), new Uri(path));
        while (!load.IsCompleted) yield return null;
        Require(!load.IsFaulted && load.Result, "preview GLB load failed: " + load.Exception);
        var holder = new GameObject("SVJ selected visual draft"); holder.transform.SetParent(car.transform, false);
        var instance = new GameObject("SVJ GLB instance"); instance.transform.SetParent(holder.transform, false);
        var instantiate = importer.InstantiateMainSceneAsync(instance.transform);
        while (!instantiate.IsCompleted) yield return null;
        Require(!instantiate.IsFaulted && instantiate.Result, "preview GLB instantiate failed: " + instantiate.Exception);
        instance.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        var renderers = instance.GetComponentsInChildren<Renderer>(true);
        Require(renderers.Length >= 100, "incomplete SVJ renderers");
        Bounds b = Combined(renderers);
        Require(b.size.z > 4f && b.size.z < 6f, "unexpected model dimensions: " + b);
        instance.transform.localScale *= 4.94f / b.size.z;
        b = Combined(renderers);
        instance.transform.localPosition += new Vector3(car.transform.position.x - b.center.x,
            car.transform.position.y - .7f - b.min.y, car.transform.position.z - b.center.z);
        Physics.SyncTransforms();
        visual = holder.AddComponent<SVJVisuals>(); visual.Configure(car);

        var list = typeof(SVJVisuals).GetField("wheels", Private)?.GetValue(visual) as IList;
        Require(list != null && list.Count == 4, "not all four wheel groups attached");
        for (int i = 0; i < 4; i++)
        {
            var obj = list[i]; Type t = obj.GetType();
            steer[i] = (Transform)t.GetField("steering").GetValue(obj);
            roll[i] = (Transform)t.GetField("rolling").GetValue(obj);
            colliders[i] = (WheelCollider)t.GetField("collider").GetValue(obj);
            Require(steer[i] != null && roll[i] != null && colliders[i] != null, "missing wheel binding " + i);
            Require(roll[i].childCount >= 2, "wheel/rotor not both attached " + i);
        }
        cockpit = (Transform)typeof(SVJVisuals).GetField("cockpitWheel", Private)?.GetValue(visual);
        Require(cockpit != null && cockpit.name == "STEER_HR", "steering wheel not bound");
        rpmNeedle = (Transform)typeof(SVJVisuals).GetField("rpmNeedle", Private)?.GetValue(visual);
        Require(rpmNeedle != null && rpmNeedle.name == "ARROW_RPM", "RPM needle not bound");
        var mirrorCopies = new List<Material>();
        int glassSeen = 0, alphaGlassSeen = 0, interiorSeen = 0;
        foreach (var renderer in renderers) foreach (var mat in renderer.sharedMaterials)
        {
            if (mat == null) continue;
            if (mat.name.StartsWith("Mirror", StringComparison.Ordinal)) mirrorCopies.Add(mat);
            if (mat.name == "Glass" || mat.name == "Glass_int" || mat.name == "INTER_GLASS")
            {
                glassSeen++;
                if (renderer.enabled && (mat.renderQueue >= 2500 || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") > .5f))) alphaGlassSeen++;
            }
            if ((mat.name.StartsWith("leather", StringComparison.Ordinal) || mat.name.StartsWith("clotch_int", StringComparison.Ordinal)) && mat.HasProperty("baseColorFactor"))
            {
                interiorSeen++;
                Require(mat.GetColor("baseColorFactor").grayscale < .2f, "interior leather/cloth remains overbright");
            }
        }
        Require(glassSeen > 0 && alphaGlassSeen > 0, "transparent window materials missing or disabled");
        Require(interiorSeen > 0, "interior leather/cloth materials not identified");
        Require(mirrorCopies.Count > 0, "mirror materials missing");
        foreach (var mat in mirrorCopies)
        {
            Require(!mat.HasProperty("baseColorTexture") || mat.GetTexture("baseColorTexture") == null, "debug mirror image remains");
            Require(!mat.HasProperty("_BaseMap") || mat.GetTexture("_BaseMap") == null, "debug mirror image remains");
            Require(!mat.HasProperty("_MainTex") || mat.GetTexture("_MainTex") == null, "debug mirror image remains");
        }
        Debug.Log("SVJ DRAFT groups / rotors / glass / interior / mirror material PASS; rendering still needs visual review");

        view = new GameObject("SVJ test camera").AddComponent<Camera>();
        view.nearClipPlane = .03f; view.fieldOfView = 42f;
        folder = Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Draft-Szene"); Directory.CreateDirectory(folder);
        yield return null;
        Save("aussen.png", new Vector3(-4f, 1.8f, 5.6f), new Vector3(0, -.1f, 0), 40f);
        Save("cockpit.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        Save("heck.png", new Vector3(4f, 1.8f, -5.6f), new Vector3(0, -.1f, 0), 40f);

        dashboard = holder.AddComponent<SVJDashboard>(); dashboard.Configure(car);
        Require(dashboard.Ready, "dynamic SVJ speed/gear overlays could not bind to the measured display UVs");
        var speedTex = (Texture2D)typeof(SVJDashboard).GetField("speedTexture", Private)?.GetValue(dashboard);
        var gearTex = (Texture2D)typeof(SVJDashboard).GetField("gearTexture", Private)?.GetValue(dashboard);
        Require(speedTex != null && gearTex != null, "dashboard overlay textures missing");
        dashboard.UpdateReadings(0f, "N");
        var speedZero = speedTex.GetPixels32(); var gearNeutral = gearTex.GetPixels32();
        Save("cockpit-digital-0-N.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        dashboard.UpdateReadings(120f, "3");
        Require(dashboard.DisplayedSpeed == 120 && dashboard.DisplayedGear == "3", "speed/gear values incorrect");
        Require(Different(speedZero, speedTex.GetPixels32()) && Different(gearNeutral, gearTex.GetPixels32()), "speed/gear pixels did not update");
        Save("cockpit-digital-120-3.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        dashboard.UpdateReadings(300f, "R");
        Require(dashboard.DisplayedSpeed == 300 && dashboard.DisplayedGear == "R", "high speed/reverse value incorrect");
        Save("cockpit-digital-300-R.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        // Exercise the normal update path, not only the explicit test method.
        var gearField = typeof(PrototypeCarController).GetField("displayGear", Private);
        var reverseField = typeof(PrototypeCarController).GetField("displayReverse", Private);
        var refreshField = typeof(SVJDashboard).GetField("nextRefresh", Private);
        var dashboardUpdate = typeof(SVJDashboard).GetMethod("LateUpdate", Private);
        Require(gearField != null && reverseField != null && refreshField != null && dashboardUpdate != null, "dashboard telemetry hooks missing");
        gearField.SetValue(car, 3); reverseField.SetValue(car, false);
        body.constraints = RigidbodyConstraints.None;
        body.linearVelocity = new Vector3(0, 0, 120f / 3.6f);
        refreshField.SetValue(dashboard, 0f); dashboardUpdate.Invoke(dashboard, null);
        Require(Mathf.Abs(dashboard.DisplayedSpeed - 120) <= 1 && dashboard.DisplayedGear == "3", "normal dashboard telemetry path did not read speed/gear");
        reverseField.SetValue(car, true); refreshField.SetValue(dashboard, 0f); dashboardUpdate.Invoke(dashboard, null);
        Require(dashboard.DisplayedGear == "R", "normal dashboard telemetry path did not read reverse");
        body.linearVelocity = Vector3.zero; body.constraints = RigidbodyConstraints.FreezeAll; reverseField.SetValue(car, false);
        Debug.Log("SVJ DRAFT speed / gear overlays: 0 N / 120 3 / 300 R, texture changes and controller telemetry PASS; inspect camera visibility and font");

        var angleField = typeof(PrototypeCarController).GetField("currentSteeringAngle", Private);
        Require(angleField != null, "steering input hook missing");
        var cockpitNeutral = cockpit.localRotation;
        var measuredShaftAxis = new Vector3(-.00032f, .0624f, -.99805f).normalized;
        var shaftWorldBefore = cockpit.TransformDirection(measuredShaftAxis).normalized;
        SetSteer(angleField, 20f); yield return new WaitForSecondsRealtime(.45f);
        var cockpitPositive = cockpit.localRotation;
        Require(Vector3.Dot(shaftWorldBefore, cockpit.TransformDirection(measuredShaftAxis).normalized) > .999f,
            "steering rotated around a different axis than the measured wheel shaft");
        var positive = new Quaternion[4];
        for (int i = 0; i < 4; i++) positive[i] = steer[i].localRotation;
        Save("lenkung-plus.png", new Vector3(-4f, 1.4f, 5.1f), new Vector3(0, -.15f, .6f), 40f);
        Save("cockpit-plus.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        SetSteer(angleField, -20f); yield return new WaitForSecondsRealtime(.45f);
        int steered = 0;
        for (int i = 0; i < 4; i++)
        {
            bool isSteered = car.wheels[i].steering;
            float diff = Quaternion.Angle(positive[i], steer[i].localRotation);
            if (isSteered) { Require(diff > 30f, "front wheel did not steer both ways " + i); steered++; }
            else Require(diff < 1f, "rear wheel steered unexpectedly " + i);
        }
        Require(steered == 2, "expected two steering wheels, got " + steered);
        Require(Quaternion.Angle(cockpitNeutral, cockpitPositive) > 10f &&
                Quaternion.Angle(cockpitPositive, cockpit.localRotation) > 20f, "cockpit steering wheel did not move in both directions");
        Save("lenkung-minus.png", new Vector3(-4f, 1.4f, 5.1f), new Vector3(0, -.15f, .6f), 40f);
        Save("cockpit-minus.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        SetSteer(angleField, 0); yield return new WaitForSecondsRealtime(.6f);
        Require(Quaternion.Angle(cockpitNeutral, cockpit.localRotation) < 2f, "cockpit wheel did not return to center");
        for (int i = 0; i < 4; i++) Require(Quaternion.Angle(Quaternion.identity, steer[i].localRotation) < 1f, "wheel did not return to center " + i);
        Debug.Log("SVJ DRAFT steering: +20 / -20 / center and cockpit response PASS (injected controller state)");

        var rpmField = typeof(PrototypeCarController).GetField("engineRpm", Private);
        Require(rpmField != null, "RPM input hook missing");
        car.EngineRunning = true;
        rpmField.SetValue(car, 1000f); yield return null; yield return null;
        var rpm1000 = rpmNeedle.localRotation;
        Save("cockpit-1000rpm.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        rpmField.SetValue(car, 6000f); yield return null; yield return null;
        float needleDifference = Quaternion.Angle(rpm1000, rpmNeedle.localRotation);
        Require(Mathf.Abs(needleDifference - 60.5f) < 1f, "RPM needle failed STEP=0.0121°/rpm: " + needleDifference);
        Save("cockpit-6000rpm.png", new Vector3(-.40f, .31f, .02f), new Vector3(-.40f, .24f, 1.2f), 60f);
        car.EngineRunning = false; yield return null; yield return null;
        var needleRest = (Quaternion)typeof(SVJVisuals).GetField("rpmNeedleRest", Private).GetValue(visual);
        Require(Quaternion.Angle(needleRest, rpmNeedle.localRotation) < .5f, "RPM needle did not return to zero when engine stopped");
        Debug.Log("SVJ DRAFT RPM needle: 1000 / 6000 / off responds PASS; inspect direction and zero visually");

        var previous = new Quaternion[4]; var traveled = new float[4]; var sawRpm = new bool[4];
        for (int i = 0; i < 4; i++) { previous[i] = roll[i].localRotation; colliders[i].brakeTorque = 0; colliders[i].motorTorque = 1000f; }
        for (int step = 0; step < 35; step++)
        {
            yield return new WaitForFixedUpdate();
            for (int i = 0; i < 4; i++)
            {
                traveled[i] += Quaternion.Angle(previous[i], roll[i].localRotation);
                previous[i] = roll[i].localRotation;
                sawRpm[i] |= Mathf.Abs(colliders[i].rpm) > 1f;
            }
        }
        for (int i = 0; i < 4; i++)
        {
            Require(sawRpm[i], "wheel collider did not spin " + i);
            Require(traveled[i] > 2f, "wheel visual did not rotate " + i);
            colliders[i].motorTorque = 0;
        }
        Save("raeder-rotation.png", new Vector3(-4f, 1.4f, 5.1f), new Vector3(0, -.15f, .6f), 40f);
        NeonSvjDraftSceneValidation.Finish(true, "four wheel groups and rotors, steering +/−/center, real wheel RPM, cockpit steering, RPM needle, mirror and glass; inspect screenshots, no manual driving");
    }
    private void SetSteer(FieldInfo field, float value)
    {
        field.SetValue(car, value);
        for (int i = 0; i < 4; i++) colliders[i].steerAngle = car.wheels[i].steering ? value : 0f;
    }
    private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    private static bool Different(Color32[] a, Color32[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return true;
        for (int i = 0; i < a.Length; i++)
            if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b || a[i].a != b[i].a) return true;
        return false;
    }
    private static Bounds Combined(Renderer[] values)
    {
        var b = values[0].bounds; foreach (var r in values) b.Encapsulate(r.bounds); return b;
    }
    private void Save(string name, Vector3 localPosition, Vector3 localTarget, float fov)
    {
        var pos = car.transform.TransformPoint(localPosition); var target = car.transform.TransformPoint(localTarget);
        view.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos)); view.fieldOfView = fov;
        var rt = new RenderTexture(1280, 720, 24); var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try { view.targetTexture = rt; view.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); File.WriteAllBytes(Path.Combine(folder, name), tex.EncodeToPNG()); }
        finally { view.targetTexture = null; RenderTexture.active = null; Destroy(tex); Destroy(rt); }
    }
}
#endif
