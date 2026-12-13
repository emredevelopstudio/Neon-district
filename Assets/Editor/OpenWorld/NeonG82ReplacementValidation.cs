#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonG82ReplacementValidation
{
    private const string Flag = "NeonG82ReplacementValidation.Running";
    static NeonG82ReplacementValidation() => EditorApplication.playModeStateChanged += OnState;
    public static void Run()
    {
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void OnState(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Flag, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("G82 replacement validation").AddComponent<NeonG82ReplacementValidationRunner>();
    }
    public static void Finish(bool ok, string detail)
    {
        SessionState.SetBool(Flag, false);
        Debug.Log("G82 REPLACEMENT VALIDATION " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

public sealed class NeonG82ReplacementValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(2f);
        PrototypeCarController car = null;
        VillaVehicleSelection selection = null;
        Camera camera = null;
        PrototypeFollowCamera follow = null;
        GameObject model = null;
        try
        {
            Require(NeonAudioOutput.TestMuted && NeonSaveSystem.IsDiagnosticRun, "test isolation missing");
            car = FindFirstObjectByType<PrototypeCarController>();
            Require(car != null, "vehicle missing");
            selection = car.GetComponent<VillaVehicleSelection>();
            Require(selection != null, "vehicle selector missing");
            var method = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
            Require(method != null && (bool)method.Invoke(selection, new object[] { "bmw_m4_g82", false }), "G82 selection failed");
            car.enabled = false;
            car.EngineRunning = true;
            model = car.transform.Find("Selected car - bmw_m4_g82")?.gameObject;
            Require(model != null, "selected G82 missing");
            var visuals = model.GetComponent<G82ReplacementVisuals>();
            Require(visuals != null && visuals.ConnectedWheelCount == 4 && visuals.SteeringConnected, "wheel or steering attachment failed");
            for (int i = 0; i < 4; i++)
            {
                Transform pivot = model.transform.Find("G82 replacement steering pivot " + (i + 1));
                WheelCollider collider = car.wheels[i].collider;
                Require(pivot != null && collider != null, "wheel pivot missing: " + i);
                Vector3 delta = car.transform.InverseTransformPoint(pivot.position) -
                    car.transform.InverseTransformPoint(collider.transform.TransformPoint(collider.center));
                float planarError = new Vector2(delta.x, delta.z).magnitude;
                Debug.Log("G82 wheel " + i + " planar offset=" + planarError.ToString("F3") + " m");
                Require(planarError < .25f, "wheel does not align with chassis: " + planarError);
            }
            var dashboard = model.GetComponent<G82ReplacementDashboard>();
            Require(dashboard != null && dashboard.Ready, "new cockpit dashboard not connected");
            var lamps = model.GetComponent<G82ReplacementLightVisuals>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                foreach (var mat in renderer.sharedMaterials)
                    if (mat != null && (mat.name.ToLowerInvariant().Contains("front drl") || mat.name.ToLowerInvariant().Contains("tail light")))
                        Debug.Log("G82 lamp diagnostic: " + renderer.name + " material=" + mat.name + " shader=" + mat.shader.name +
                            " emission=" + mat.HasProperty("_EmissionColor") + " emissiveFactor=" + mat.HasProperty("emissiveFactor"));
            Require(lamps != null && lamps.LampMaterialCount >= 2, "original lamp materials not connected");
            follow = FindFirstObjectByType<PrototypeFollowCamera>();
            camera = follow != null ? follow.GetComponent<Camera>() : null;
            Require(camera != null, "driving camera missing");
            typeof(PrototypeCarController).GetField("engineRpm", Private).SetValue(car, 3500f);
            typeof(PrototypeCarController).GetField("displayGear", Private).SetValue(car, 2);
        }
        catch (Exception exception) { NeonG82ReplacementValidation.Finish(false, exception.ToString()); yield break; }
        // A separate grass renderer throws during Camera.Render in this batch
        // capture. Remove only the test-session component so car screenshots
        // remain usable; no scene or project file is changed.
        foreach (var grass in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None)) Destroy(grass);
        yield return new WaitForSecondsRealtime(.35f);
        try
        {
            var lights = car.GetComponent<NeonVehicleLightingSystem>();
            Require(lights != null, "lighting controller missing");
            lights.SetControls(false, false, false, true, false);
            lights.RefreshLights();
            Require(lights.HeadlightsOn, "headlights did not switch on");
            var beams = (Light[])typeof(NeonVehicleLightingSystem).GetField("beams", Private).GetValue(lights);
            Require(beams.Length == 2 && beams[0].enabled && beams[1].enabled, "dipped beams are not active");
            float dippedRange = beams[0].range;
            lights.SetControls(false, false, false, false, true);
            lights.RefreshLights();
            Require(lights.HighBeamOn && beams[0].range > dippedRange && beams[1].range > dippedRange, "high beams did not switch correctly");
            lights.SetControls(false, false, false, false, true);
            lights.RefreshLights();
            var dashboard = model.GetComponent<G82ReplacementDashboard>();
            Require(dashboard.DisplayRpm == 3500 && dashboard.DisplayGear == "2", "dashboard is not following vehicle telemetry");
            var audio = car.GetComponent<VehicleAudioController>();
            var audioProfile = Resources.Load<VehicleAudioProfile>("VehicleAudio/Profiles/M4G82");
            Require(audio != null && audio.HasEngineAudio && audioProfile != null && audioProfile.idle.clip != null,
                "existing G82 engine audio profile missing");
            var audioSamples = new float[Mathf.Min(audioProfile.idle.clip.samples, 12000)];
            Require(audioProfile.idle.clip.GetData(audioSamples, 0), "G82 audio samples unavailable");
            float signal = 0f;
            foreach (float sample in audioSamples) signal += Mathf.Abs(sample);
            Require(signal > .01f, "existing G82 engine recording is silent");
            var materialKind = typeof(NeonTuningProfile).GetMethod("MaterialKind", BindingFlags.Static | BindingFlags.NonPublic);
            var foundKinds = new bool[5];
            Renderer paintRenderer = null;
            int paintSlot = -1;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    int kind = (int)materialKind.Invoke(null, new object[] { "bmw_m4_g82", materials[i].name });
                    if (kind > 0 && kind < foundKinds.Length) foundKinds[kind] = true;
                    if (kind == 1 && materials[i].HasProperty("baseColorFactor")) { paintRenderer = renderer; paintSlot = i; }
                }
            }
            Require(foundKinds[1] && foundKinds[2] && foundKinds[3] && foundKinds[4], "existing workshop materials are not recognized");
            var profile = car.GetComponent<NeonTuningProfile>();
            Require(profile != null && profile.VehicleId == "bmw_m4_g82" && paintRenderer != null, "G82 tuning profile missing");
            Color initialPaint = paintRenderer.sharedMaterials[paintSlot].GetColor("baseColorFactor");
            profile.BeginPreview();
            profile.SetPreviewLevel(10, 1);
            Color previewPaint = paintRenderer.sharedMaterials[paintSlot].GetColor("baseColorFactor");
            Require((previewPaint - initialPaint).maxColorComponent > .01f || (initialPaint - previewPaint).maxColorComponent > .01f,
                "G82 paint preview did not change the body");
            profile.Cancel();
            Color restoredPaint = paintRenderer.sharedMaterials[paintSlot].GetColor("baseColorFactor");
            Require(Mathf.Abs(restoredPaint.r - initialPaint.r) < .001f && Mathf.Abs(restoredPaint.g - initialPaint.g) < .001f &&
                Mathf.Abs(restoredPaint.b - initialPaint.b) < .001f, "G82 paint cancel did not restore the body");
            var matField = typeof(G82ReplacementDashboard).GetField("material", Private);
            var textureField = typeof(G82ReplacementDashboard).GetField("texture", Private);
            Material liveMaterial = (Material)matField.GetValue(dashboard);
            Texture liveTexture = (Texture)textureField.GetValue(dashboard);
            Require(!liveMaterial.HasProperty("baseColorTexture") || liveMaterial.GetTexture("baseColorTexture") == liveTexture,
                "live display texture not bound to glTF shader");
        }
        catch (Exception exception) { NeonG82ReplacementValidation.Finish(false, exception.ToString()); yield break; }
        yield return null;
        try
        {
            bool litFront = false;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                foreach (var mat in renderer.sharedMaterials)
                    if (mat != null && mat.name.Contains("Front DRL") && mat.HasProperty("emissiveFactor"))
                        litFront |= mat.IsKeywordEnabled("_EMISSIVE") && mat.GetColor("emissiveFactor").maxColorComponent > .5f;
            Require(litFront, "G82 front light did not illuminate");
            string folder = Path.GetFullPath("Projektmaterial/Vorschauen/G82Replacement");
            Directory.CreateDirectory(folder);
            Save(camera, car.transform.TransformPoint(new Vector3(4f, 2.1f, 5.4f)),
                car.transform.TransformPoint(new Vector3(0f, .2f, 0f)), Path.Combine(folder, "aussen.png"), 45f);
            Vector3 eye = car.transform.TransformPoint(follow.DriverEyeLocal);
            Save(camera, eye, eye + car.transform.forward * 10f, Path.Combine(folder, "cockpit.png"), camera.fieldOfView);
            car.GetComponent<NeonVehicleLightingSystem>().SetControls(true, false, false, false, false);
        }
        catch (Exception exception) { NeonG82ReplacementValidation.Finish(false, exception.ToString()); yield break; }
        bool indicatorWorked = false;
        float deadline = Time.realtimeSinceStartup + 2f;
        while (!indicatorWorked && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
            indicatorWorked = IndicatorsCorrect(model, car);
        }
        try
        {
            Require(indicatorWorked, "left indicators or right headlamp did not follow independent states");
            MethodInfo apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
            Require((bool)apply.Invoke(selection, new object[] { "bmw", false }), "vehicle switch away failed");
            Require(!model.activeSelf, "old G82 visual remained active after switch");
            NeonG82ReplacementValidation.Finish(true, "wheel alignment, steering, cockpit telemetry, lighting and indicators, paint preview/cancel, existing audio samples, switching and isolated camera renders; no manual driving or listening test");
        }
        catch (Exception exception) { NeonG82ReplacementValidation.Finish(false, exception.ToString()); }
    }

    private static bool IndicatorsCorrect(GameObject model, PrototypeCarController car)
    {
        bool leftFront = false, leftRear = false, rightFrontWhite = false;
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            bool left = car.transform.InverseTransformPoint(renderer.bounds.center).x < 0f;
            foreach (var mat in renderer.sharedMaterials)
            {
                if (mat == null || !mat.HasProperty("emissiveFactor")) continue;
                Color color = mat.GetColor("emissiveFactor");
                bool amber = color.r > 1f && color.g < color.r * .4f;
                if (renderer.name.StartsWith("NeonG82_DRL"))
                {
                    if (left) leftFront |= amber;
                    else rightFrontWhite |= color.r > 1f && color.g > color.r * .7f;
                }
                if (left && renderer.name.StartsWith("NeonG82_Tail_Main")) leftRear |= amber;
            }
        }
        return leftFront && leftRear && rightFrontWhite;
    }

    private static void Save(Camera camera, Vector3 position, Vector3 target, string path, float fov)
    {
        var oldTarget = camera.targetTexture;
        var oldActive = RenderTexture.active;
        var oldPosition = camera.transform.position;
        var oldRotation = camera.transform.rotation;
        float oldFov = camera.fieldOfView;
        var output = new RenderTexture(1920, 1080, 24);
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        try
        {
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            camera.fieldOfView = fov;
            camera.targetTexture = output;
            camera.Render();
            RenderTexture.active = output;
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            Color32[] pixels = image.GetPixels32();
            bool nonBlack = false;
            for (int i = 0; i < pixels.Length; i += 997)
                if (pixels[i].r > 5 || pixels[i].g > 5 || pixels[i].b > 5) { nonBlack = true; break; }
            if (!nonBlack) throw new InvalidOperationException("camera capture is entirely black");
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = oldTarget;
            camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
            camera.fieldOfView = oldFov;
            RenderTexture.active = oldActive;
            Destroy(image); Destroy(output);
        }
    }
}
#endif
