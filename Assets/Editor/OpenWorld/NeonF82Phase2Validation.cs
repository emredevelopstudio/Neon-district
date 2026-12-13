#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Explicit batch diagnostic. No scene is saved and all preferences are in memory.
[InitializeOnLoad]
public static class NeonF82Phase2Validation
{
    const string Flag = "NeonF82Phase2Validation.Running";
    static NeonF82Phase2Validation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Another isolated validation is active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("F82 graphics isolated verification").AddComponent<NeonF82Phase2ValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    static void Cleanup()
    {
        Time.timeScale = 1;
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
    public static void Finish(bool success, string detail)
    {
        Debug.Log("F82 GRAPHICS VALIDATION " + (success ? "PASS " : "FAIL ") + detail);
        Cleanup();
        EditorApplication.Exit(success ? 0 : 1);
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonF82Phase2ValidationRunner : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    Rigidbody body;
    Camera camera;
    PrototypeFollowCamera follow;
    NeonVehicleLightingSystem lights;
    NeonCityLighting city;
    Transform model;
    NeonF82GraphicsLod lod;
    string folder;
    readonly StringBuilder report = new StringBuilder();
    readonly StringBuilder views = new StringBuilder("image;eyeX;eyeY;eyeZ;targetX;targetY;targetZ;fov\n");
    bool drive;
    int grounded, driveSteps;
    float maxSpeed;
    FieldInfo throttle, steering, brake, handbrake;
    void LateUpdate()
    {
        if (!drive || car == null) return;
        throttle.SetValue(car, car.SpeedKmh < 40 ? 1f : .1f);
        steering.SetValue(car, car.SteeringInputForAngle(Mathf.Clamp((3.5f - body.position.x) * 2 - Mathf.DeltaAngle(0, body.rotation.eulerAngles.y) * .5f, -6, 6)));
        brake.SetValue(car, false); handbrake.SetValue(car, false);
    }
    void FixedUpdate()
    {
        if (!drive || car == null) return;
        driveSteps++;
        maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        foreach (var wheel in car.wheels)
            if (wheel?.collider != null && wheel.collider.GetGroundHit(out _)) { grounded++; break; }
    }
    IEnumerator Start()
    {
        bool before = false; // Both comparison sides use the already validated Phase-1 rig.
        folder = Path.GetFullPath("Projektmaterial/F82-Phase2-20261111/Unity/" + (NeonF82GraphicsLod.Phase1Reference ? "before" : "after"));
        Directory.CreateDirectory(folder);
        var work = new Stack<IEnumerator>(); work.Push(Verify(before));
        while (work.Count > 0)
        {
            object current;
            try
            {
                if (!work.Peek().MoveNext()) { work.Pop(); continue; }
                current = work.Peek().Current;
                if (current is IEnumerator nested) { work.Push(nested); continue; }
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(folder, "result.txt"), report + "\nFAIL\n" + error);
                NeonF82Phase2Validation.Finish(false, error.ToString()); yield break;
            }
            yield return current;
        }
        File.WriteAllText(Path.Combine(folder, "result.txt"), report + "\nPASS\n");
        File.WriteAllText(Path.Combine(folder, "camera-views.csv"), views.ToString());
        NeonF82Phase2Validation.Finish(true, folder);
    }
    IEnumerator Verify(bool before)
    {
        Require(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) && NeonAudioOutput.TestMuted, "Save/audio isolation missing");
        yield return new WaitForSecondsRealtime(2);
        QualitySettings.SetQualityLevel(5, true); NeonGraphicsQuality.Apply(5);
        NeonWeatherSettings.SetRain(false); NeonWeatherSettings.SetFog(false); NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);
        car = FindFirstObjectByType<PrototypeCarController>(); Require(car != null, "Chassis missing");
        body = car.GetComponent<Rigidbody>(); lights = car.GetComponent<NeonVehicleLightingSystem>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        Require(body != null && lights != null && selection != null && apply != null, "Vehicle systems missing");
        Require((bool)apply.Invoke(selection, new object[] { "bmw_m4_f82", false }), "F82 selection failed");
        car.ResetDrivetrainForVehicleSelection(); car.enabled = true; car.EngineRunning = true;
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        Vector3 start = new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 1220);
        body.position = start; body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(start, Quaternion.identity); Physics.SyncTransforms();
        follow = FindFirstObjectByType<PrototypeFollowCamera>(); Require(follow != null, "Driving camera missing");
        follow.enabled = false; camera = follow.GetComponent<Camera>(); Require(camera != null, "Camera missing"); camera.enabled = true;
        city = FindFirstObjectByType<NeonCityLighting>(); Require(city != null, "Existing day/night system missing");
        model = car.transform.Find("Selected car - bmw_m4_f82"); Require(model != null, "Selected visual missing");
        lod = model.GetComponent<NeonF82GraphicsLod>();
        Require(before || lod != null && lod.Ready, "Upgraded LOD library failed validation");
        if (lod != null) lod.ForceForValidation(0);
        var wheels = model.GetComponent<F82VorsteinerVisuals>();
        Require(wheels != null && model.GetComponentsInChildren<Transform>(true).Length > 4 && FindPart("F82 steering wheel pivot") != null, "Wheels or steering disconnected");
        // The production loading overlay awaits WaitForEndOfFrame, which the
        // batch Editor does not execute. Wait for the real streamed road here
        // without changing that gameplay loader or any environment assets.
        var streamer = FindFirstObjectByType<NeonWorldStreamer>(); Require(streamer != null, "World streamer missing");
        streamer.player = car.transform;
        float roadDeadline = Time.realtimeSinceStartup + 120;
        while (!NeonWorldMap.NeighborhoodReady(streamer, start, 80) && Time.realtimeSinceStartup < roadDeadline) yield return null;
        Require(NeonWorldMap.NeighborhoodReady(streamer, start, 80), "Road streaming deadline exceeded");
        Time.timeScale = 1; car.enabled = true; follow.enabled = false;
        // This known unrelated instanced-grass renderer does not support Camera.Render.
        // Remove only the temporary test-session component; no asset/scene changes.
        foreach (var grass in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None)) Destroy(grass);
        yield return null;
        var dashboard = model.GetComponent<F82DashboardVisuals>();
        Require(dashboard != null && dashboard.Ready, "Live dashboard disconnected");
        Require(car.transform.Find("Vehicle lights") != null, "Original lamp rig disconnected");
        var geometry = new Vector4[4];
        for (int i = 0; i < 4; i++)
        {
            var collider = car.wheels[i].collider; Require(collider != null, "WheelCollider missing");
            geometry[i] = new Vector4(collider.center.x, collider.center.y, collider.center.z, collider.radius);
            var pivot = model.Find("F82 steering pivot " + (i + 1)); Require(pivot != null, "Wheel pivot missing");
            var delta = car.transform.InverseTransformPoint(pivot.position) - car.transform.InverseTransformPoint(collider.transform.TransformPoint(collider.center));
            Require(new Vector2(delta.x, delta.z).magnitude < .25f, "Wheel alignment failed");
        }
        report.AppendLine("source=" + (lod != null ? NeonF82GraphicsLod.Resource : VillaVehicleSelection.ResourcePath("bmw_m4_f82")));
        report.AppendLine("Unity=" + Application.unityVersion + "; GPU=" + SystemInfo.graphicsDeviceName + "; API=" + SystemInfo.graphicsDeviceType);
        report.AppendLine("4 WheelColliders aligned; steering, dashboard and lamp materials connected");
        if (lod != null)
        {
            for (int level = 0; level < 3; level++)
            {
                Require(lod.ForceForValidation(level), "LOD swap rejected: " + level);
                Require(lod.ActiveLevel == level, "Wrong active LOD");
                report.AppendLine("LOD" + level + " triangles=" + lod.TriangleCount(level));
                for (int i = 0; i < 4; i++)
                {
                    var c = car.wheels[i].collider;
                    Require(geometry[i] == new Vector4(c.center.x, c.center.y, c.center.z, c.radius), "LOD changed collider geometry");
                }
            }
            Require(lod.TriangleCount(2) < lod.TriangleCount(1) && lod.TriangleCount(1) < lod.TriangleCount(0), "LOD budgets are not decreasing");
            lod.ForceForValidation(0);
        }
        var tuning = car.GetComponent<NeonTuningProfile>(); Require(tuning != null && tuning.VehicleId == "bmw_m4_f82", "Tuning profile missing");
        float tuningDeadline = Time.realtimeSinceStartup + 10;
        while (!tuning.Available(10) && Time.realtimeSinceStartup < tuningDeadline) yield return null;
        Require(tuning.Available(10), "Paint material bindings did not become ready");
        Renderer paint = null; int slot = 0;
        foreach (var r in model.GetComponentsInChildren<Renderer>())
            for (int i = 0; i < r.sharedMaterials.Length; i++)
                if (r.sharedMaterials[i] != null && r.sharedMaterials[i].name.StartsWith("carpaint", StringComparison.OrdinalIgnoreCase) && r.sharedMaterials[i].HasProperty("baseColorFactor")) { paint = r; slot = i; break; }
        Require(paint != null, "Recognizable paint missing");
        Color paintBefore = paint.sharedMaterials[slot].GetColor("baseColorFactor");
        tuning.BeginPreview(); tuning.SetPreviewLevel(10, 1);
        Color preview = paint.sharedMaterials[slot].GetColor("baseColorFactor");
        Require((preview - paintBefore).maxColorComponent > .01f || (paintBefore - preview).maxColorComponent > .01f, "Paint preview failed");
        tuning.Cancel();
        Color restored = paint.sharedMaterials[slot].GetColor("baseColorFactor");
        Require(Mathf.Abs(restored.r - paintBefore.r) < .001f && Mathf.Abs(restored.g - paintBefore.g) < .001f &&
            Mathf.Abs(restored.b - paintBefore.b) < .001f && Mathf.Abs(restored.a - paintBefore.a) < .001f, "Paint cancel failed");
        if (!before) Require(paint.sharedMaterials[slot].HasProperty("clearcoatFactor") && paint.sharedMaterials[slot].GetFloat("clearcoatFactor") > .5f, "Imported paint clearcoat lost after tuning preview");
        report.AppendLine("Paint preview/cancel retained");
        tuning.BeginPreview(); tuning.SetPreviewLevel(11, 2);
        if (!before) Require(paint.sharedMaterials[slot].GetFloat("clearcoatFactor") < .001f, "Matte finish retains a glossy coat");
        tuning.Cancel();
        if (!before) Require(paint.sharedMaterials[slot].GetFloat("clearcoatFactor") > .5f, "Finish cancel lost authored coat");
        tuning.BeginPreview(); tuning.SetPreviewLevel(64, 3); tuning.SetPreviewLevel(65, 3);
        Require(tuning.Available(64) && tuning.Available(65), "Existing TE37 tuning unavailable");
        tuning.Cancel();
        report.AppendLine("Matte finish/cancel and existing TE37 front/rear preview/cancel exercised");
        lights.ResetForVehicleSelection(); lights.RefreshLights();
        city.SetNight(false); yield return WaitForSky();
        // A batch Editor can render fewer than the time-sliced probe's required
        // frames before its production wall-clock deadline under scene load.
        // Same sky-only cubemap and resolution; only this test's scheduling changes.
        var sky = typeof(NeonCityLighting).GetField("skyReflection", Private)?.GetValue(city) as ReflectionProbe;
        Require(sky != null, "Existing sky reflection probe missing");
        sky.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        report.AppendLine("Test-only sky probe scheduling: unsliced; existing sky, lighting and resolution unchanged");
        if (!NeonF82GraphicsLod.Phase1Reference)
        {
            var batch = model.GetComponent<NeonF82Phase2Batch>();
            Require(batch != null && batch.Ready, "Phase2 batch did not prepare");
            report.AppendLine("Phase2 fixed sources=" + batch.SourceCount + "; batches=" + batch.BatchCount + "; released=" + batch.ReleasedCount);
            Require(batch.SourceCount > batch.BatchCount && batch.ReleasedCount == 0, "Phase2 batching failed");
            Require(paint.sharedMaterials[slot].shader.name == "NeonDistrict/F82 Phase2 Metallic Clearcoat", "Phase2 paint shader lost");
        }
        CaptureViews("day");
        if (lod != null)
        {
            for (int level = 0; level < 3; level++) { lod.ForceForValidation(level); View("day-LOD" + level, new Vector3(3, 1.35f, 4.7f), new Vector3(0, .05f, 0), 45); }
            lod.ForceForValidation(-1); follow.SetForceChaseView(true);
            camera.transform.SetPositionAndRotation(car.transform.TransformPoint(new Vector3(0, 4, -100)), Quaternion.LookRotation(car.transform.forward));
            yield return new WaitForSecondsRealtime(.6f);
            Require(lod.ActiveLevel == 2, "Automatic distant LOD did not engage");
            camera.transform.position = car.transform.TransformPoint(new Vector3(0, 1, -5));
            yield return new WaitForSecondsRealtime(.3f);
            Require(lod.ActiveLevel == 0, "Automatic nearby LOD did not restore detail");
            follow.SetVehicleCockpit("bmw_m4_f82");
            report.AppendLine("Automatic distant LOD2 / nearby LOD0 verified");
        }
        city.SetNight(true); lights.SetControls(false, false, false, true, false); lights.RefreshLights();
        yield return WaitForSky(); CaptureViews("night");
        Require(lights.HeadlightsOn, "Low beam failed");
        lights.SetControls(false, false, false, false, true); lights.RefreshLights(); Require(lights.HighBeamOn, "High beam failed");
        View("night-high", new Vector3(-3, 1.35f, 4.7f), new Vector3(0, .05f, 1.3f), 45);
        throttle = typeof(PrototypeCarController).GetField("throttle", Private);
        steering = typeof(PrototypeCarController).GetField("steering", Private);
        brake = typeof(PrototypeCarController).GetField("braking", Private);
        handbrake = typeof(PrototypeCarController).GetField("handbraking", Private);
        Require(throttle != null && steering != null && brake != null && handbrake != null, "Diagnostic inputs missing");
        brake.SetValue(car, true); lights.RefreshLights(); Require(lights.BrakeLightsOn, "Brake state failed");
        View("night-brake", new Vector3(3, 1.35f, -4.7f), new Vector3(0, .05f, -1.3f), 45);
        brake.SetValue(car, false); lights.SetControls(true, false, false, false, false); lights.RefreshLights();
        while (!NeonVehicleLightProfile.BlinkOn) yield return null;
        lights.RefreshLights();
        View("night-indicator-front", new Vector3(-3, 1.35f, 4.7f), new Vector3(0, .05f, 1.3f), 45);
        View("night-indicator-rear", new Vector3(-3, 1.35f, -4.7f), new Vector3(0, .05f, -1.3f), 45);
        Require(lights.LeftIndicatorOn && !lights.RightIndicatorOn, "Independent indicator state failed");
        var reverse = typeof(PrototypeCarController).GetField("displayReverse", Private);
        var gear = typeof(PrototypeCarController).GetField("displayGear", Private);
        reverse.SetValue(car, true); gear.SetValue(car, 1); lights.RefreshLights();
        Require(lights.ReverseLightsOn, "Reverse state failed");
        View("night-reverse", new Vector3(3, 1.35f, -4.7f), new Vector3(0, .05f, -1.3f), 45);
        report.AppendLine("Low/high beam, brake, left independent indicator and reverse states checked; corresponding images captured");
        reverse.SetValue(car, false); gear.SetValue(car, 1); lights.ResetForVehicleSelection();
        if (!lights.HeadlightsOn) lights.SetControls(false, false, false, true, false);
        lights.RefreshLights();
        body.isKinematic = false; car.enabled = true; car.EngineRunning = true;
        typeof(PrototypeCarController).GetField("manualTransmission", Private).SetValue(car, false);
        Time.timeScale = 1; car.ClearDriverInput(); yield return new WaitForSecondsRealtime(1.5f);
        Vector3 driveStart = body.position; drive = true;
        float until = Time.realtimeSinceStartup + 60;
        bool rollingImage = false;
        while (driveSteps < 300 && Time.realtimeSinceStartup < until)
        {
            if (!rollingImage && car.SpeedKmh > 12) { View("night-driving", new Vector3(-2.7f, 1.3f, -6), new Vector3(0, .1f, 0), 48); rollingImage = true; }
            yield return null;
        }
        drive = false; car.ClearDriverInput();
        float distance = Vector3.Distance(body.position, driveStart);
        report.AppendLine(FormattableString.Invariant($"Scripted drive: {distance:F2}m; max {maxSpeed:F2}km/h; grounded fixed steps {grounded}; image {rollingImage}"));
        Require(grounded > 0 && distance > 5 && maxSpeed > 5 && rollingImage, "Scripted road drive failed");
        var finalBatch = model.GetComponent<NeonF82Phase2Batch>();
        if (finalBatch != null) { report.AppendLine("Batch ownership releases after driving=" + finalBatch.ReleasedCount); Require(finalBatch.ReleasedCount == 0, "A fixed batch changed ownership during the road drive"); }
        if (!NeonF82GraphicsLod.Phase1Reference)
        {
            var shader = paint.sharedMaterials[slot].shader;
            var check = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode",BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (check != null)
            {
                int code = (int)check.Invoke(null,new object[] {shader,0});
                var reason = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityIssueReason",BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                string text = "SRP batcher after real rendering: code=" + code + (code != 0 && reason != null ? "; " + reason.Invoke(null,new object[] {shader,0,code}) : "; compatible");
                report.AppendLine(text); File.WriteAllText(Path.GetFullPath("Projektmaterial/F82-Phase2-20261111/shader-live-compatibility.txt"),text);
                Require(!ShaderUtil.ShaderHasError(shader),"Paint shader compilation failed during rendering");
            }
        }
        report.AppendLine("Camera.Render captures at 1920x1080; no manual driving or listening claim; scene not saved");
        File.WriteAllText(Path.Combine(folder, "materials.csv"), MaterialReport());
    }
    IEnumerator WaitForSky()
    {
        float until = Time.realtimeSinceStartup + 30;
        do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartup < until);
        Require(city.SkyReflectionReady, "Existing sky reflection did not finish");
        yield return null;
    }
    void CaptureViews(string prefix)
    {
        View(prefix + "-front", new Vector3(-3, 1.35f, 4.7f), new Vector3(0, .05f, 0), 45);
        View(prefix + "-rear", new Vector3(3, 1.35f, -4.7f), new Vector3(0, .05f, 0), 45);
        View(prefix + "-side", new Vector3(-5.7f, .85f, 0), new Vector3(0, .05f, 0), 45);
        View(prefix + "-headlight-detail", new Vector3(-1.12f, .06f, 2.65f), new Vector3(-.62f, -.12f, 1.96f), 34);
        View(prefix + "-taillight-detail", new Vector3(1.15f, .12f, -2.9f), new Vector3(.6f, -.02f, -2.02f), 35);
        View(prefix + "-interior-detail", new Vector3(-.48f, .52f, -.05f), new Vector3(-.20f, .17f, .46f), 65);
        View(prefix + "-seat-detail", new Vector3(.3f, .7f, .72f), new Vector3(-.35f, -.04f, -.25f), 65);
        View(prefix + "-paint-detail", new Vector3(-.45f, .6f, 1.5f), new Vector3(0, -.02f, 1.4f), 45);
        View(prefix + "-wheel", new Vector3(-2.05f, -.12f, 2.08f), new Vector3(-.86f, -.38f, 1.28f), 40);
        Vector3 eye = follow.DriverEyeLocal;
        View(prefix + "-cockpit", eye, eye + new Vector3(0, -.5f, 8), PrototypeFollowCamera.CockpitFieldOfView);
    }
    void View(string name, Vector3 localEye, Vector3 localTarget, float fov)
    {
        Vector3 eye = car.transform.TransformPoint(localEye), target = car.transform.TransformPoint(localTarget);
        views.AppendLine(FormattableString.Invariant($"{name};{localEye.x};{localEye.y};{localEye.z};{localTarget.x};{localTarget.y};{localTarget.z};{fov}"));
        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye)); camera.fieldOfView = fov;
        RenderTexture oldTarget = camera.targetTexture, oldActive = RenderTexture.active;
        var output = new RenderTexture(1920, 1080, 24);
        var pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = output; camera.Render(); RenderTexture.active = output;
            pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
        }
        finally { camera.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(pixels); Destroy(output); }
    }
    string MaterialReport()
    {
        var output = new StringBuilder("renderer;material;shader;normal;normalSize;coat;coatRoughness;metallic;roughness\n");
        foreach (var r in model.GetComponentsInChildren<Renderer>()) foreach (var m in r.sharedMaterials)
        {
            if (m == null) continue;
            var n = m.HasProperty("normalTexture") ? m.GetTexture("normalTexture") : null;
            output.AppendLine($"{r.name};{m.name};{m.shader.name};{n?.name};{(n == null ? "" : n.width + "x" + n.height)};{Scalar(m, "clearcoatFactor")};{Scalar(m, "clearcoatRoughnessFactor")};{Scalar(m, "metallicFactor")};{Scalar(m, "roughnessFactor")}");
        }
        return output.ToString();
    }
    Transform FindPart(string name) { foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t; return null; }
    static float Scalar(Material material, string property) => material.HasProperty(property) ? material.GetFloat(property) : -1;
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
#endif

