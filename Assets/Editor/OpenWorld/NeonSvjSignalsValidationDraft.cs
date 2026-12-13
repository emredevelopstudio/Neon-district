#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch invocation: -executeMethod NeonSvjSignalsValidationDraft.Run (no -quit).
// Exercises the real scene, selection, generated fixtures and audio source through
// their APIs. Does not prove physical key presses, visual placement or audibility.
[InitializeOnLoad]
public static class NeonSvjSignalsValidationDraft
{
    private const string Running = "NeonSvjSignalsValidationDraft.Running";
    static NeonSvjSignalsValidationDraft() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        foreach (Type type in typeof(NeonSvjSignalsValidationDraft).Assembly.GetTypes())
        {
            if (type == typeof(NeonSvjSignalsValidationDraft) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
            foreach (string name in new[] { "Flag", "Running", "RunningKey" })
            {
                FieldInfo f = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null && f.IsLiteral && f.FieldType == typeof(string) && SessionState.GetBool((string)f.GetRawConstantValue(), false))
                { Debug.LogError("SIGNALS NOT RUN: another validation is pending: " + type.Name); EditorApplication.Exit(1); return; }
            }
        }
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
            if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
            Debug.LogError("SIGNALS NOT RUN: unisolated PlayerPrefs use in " + path); EditorApplication.Exit(1); return;
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch
        {
            Cleanup();
            throw;
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP vehicle signals validation").AddComponent<NeonSvjSignalsValidationDraftRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonSvjSignalsValidationDraftRunner : MonoBehaviour
{
    private static readonly string[] Ids = { "lamborghini_svj" };
    private bool done;
    private float started;
    private IEnumerator Start()
    {
        started = Time.realtimeSinceStartup;
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        if (car == null || selection == null || walker == null || transition == null)
        { Finish(false, "scene components unavailable"); yield break; }
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (collection == null) { Finish(false, "vehicle collection unavailable"); yield break; }
        // Explicitly establish test ownership inside the isolated in-memory store.
        // Do this before entering the villa so all IDs receive parking places.
        foreach (string id in Ids)
            if (!collection.TryAddOwnedVehicle(id))
            { Finish(false, id + ": could not add isolated test ownership"); yield break; }
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        var horn = car.GetComponent<NeonVehicleHorn>();
        var drivingSound = car.GetComponent<NeonDrivingSound>();
        if (lights == null || horn == null || drivingSound == null) { Finish(false, "signal or driving audio components unavailable"); yield break; }
        var braking = typeof(PrototypeCarController).GetField("braking", BindingFlags.Instance | BindingFlags.NonPublic);
        var reverse = typeof(PrototypeCarController).GetField("displayReverse", BindingFlags.Instance | BindingFlags.NonPublic);
        if (braking == null || reverse == null) { Finish(false, "controller fields unavailable"); yield break; }
        reverse.SetValue(car, true); lights.RefreshLights();
        if (!lights.ReverseLightsOn) { Finish(false, "reverse lamps did not turn on outside the villa"); yield break; }
        reverse.SetValue(car, false); lights.RefreshLights();
        if (!transition.EnterVilla()) { Finish(false, "villa entry failed"); yield break; }
        yield return null;
        foreach (string id in Ids)
        {
            string resourceId = id == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : id;
            if (Resources.Load<GameObject>("GarageVehicles/" + resourceId) == null)
            { Finish(false, id + ": model resource missing"); yield break; }
            if (id != selection.ActiveVehicleId && !selection.TrySelect(id))
            { Finish(false, id + ": model selection failed"); yield break; }
            // Allow the selected audio profile and fallback source to update.
            yield return null;
            yield return null;
            typeof(NeonDrivingSound).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(drivingSound, null);
            bool hasRecordedEngine = id == "bmw_m4_f82" || id == "bmw_m4_g82" || (id == "lamborghini_svj" && car.GetComponent<SVJFmodEngine>()?.PlaybackReady == true);
            var profileAudio = car.GetComponent<VehicleAudioController>();
            bool hasProfile = profileAudio != null && profileAudio.HasEngineAudio;
            bool suppressFallback = Time.timeScale <= 0f || NeonPauseMenu.IsPaused || hasRecordedEngine ||
                hasProfile || !car.EngineRunning || NeonGameSettings.EngineVolume <= 0f;
            float engineTarget = drivingSound.EngineTarget;
            if (float.IsNaN(engineTarget) || float.IsInfinity(engineTarget) ||
                (suppressFallback ? Mathf.Abs(engineTarget) > .00001f : engineTarget <= 0f))
            { Finish(false, id + ": fallback motor sound state does not match active audio and engine state"); yield break; }
            bool engineWasRunning = car.EngineRunning;
            car.EngineRunning = false;
            yield return null;
            bool stoppedFallback = !float.IsNaN(drivingSound.EngineTarget) &&
                !float.IsInfinity(drivingSound.EngineTarget) && Mathf.Abs(drivingSound.EngineTarget) <= .00001f;
            car.EngineRunning = engineWasRunning;
            yield return null;
            if (!stoppedFallback) { Finish(false, id + ": fallback motor sound remained active with engine stopped"); yield break; }
            Transform visual = car.transform.Find(id == "bmw" ? "Imported BMW (visual)" : "Selected car - " + id);
            if (selection.ActiveVehicleId != id || visual == null || !visual.gameObject.activeInHierarchy || visual.GetComponentsInChildren<Renderer>().Length == 0)
            { Finish(false, id + ": selected model not instantiated and visible"); yield break; }
            var svjVisuals = visual.GetComponent<SVJVisuals>();
            var svjDash = visual.GetComponent<SVJDashboard>();
            var wheelField = typeof(SVJVisuals).GetField("wheels", BindingFlags.NonPublic | BindingFlags.Instance);
            var attachedWheels = wheelField != null && svjVisuals != null ? wheelField.GetValue(svjVisuals) as System.Collections.IList : null;
            if (svjDash == null || !svjDash.Ready || attachedWheels == null || attachedWheels.Count != 4)
            { Finish(false, id + ": selected prefab cockpit or wheels are not bound"); yield break; }
            var sound = car.GetComponent<SVJFmodEngine>();
            car.EngineRunning = true;
            float soundDeadline = Time.realtimeSinceStartup + 15f;
            while (sound != null && !sound.PlaybackReady && Time.realtimeSinceStartup < soundDeadline) yield return null;
            if (sound == null || !sound.PlaybackReady)
            { Finish(false, id + ": selected vehicle sound did not start"); yield break; }
            Debug.Log("SVJ SELECTED PREFAB PASS: four wheels, dynamic cockpit and FMOD playback bound to the real selection");
            lights.RefreshLights();
            if (car.transform.Find("Vehicle lights") == null)
            { Finish(false, id + ": generated lights missing"); yield break; }
            // Align the check/capture with the illuminated half of the blink cycle.
            while (Mathf.Repeat(Time.time, 2f / 3f) >= 1f / 3f) yield return null;
            car.enabled = true;
            lights.SetControls(true, false, false, true, false); lights.RefreshLights();
            if (!lights.LeftIndicatorOn || lights.RightIndicatorOn || !lights.HeadlightsOn)
            { Finish(false, id + ": left indicator or headlights failed"); yield break; }
            Transform rig = car.transform.Find("Vehicle lights");
            // Verify actual source geometry, not only renderer and light states.
            foreach (string side in new[] { "Left ", "Right " })
            foreach (string kind in new[] { "headlamp", "tail", "brake", "reverse", "front indicator", "rear indicator" })
            {
                Transform surface = rig.Find(side + kind);
                var filter = surface != null ? surface.GetComponent<MeshFilter>() : null;
                var renderer = surface != null ? surface.GetComponent<Renderer>() : null;
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (surface == null || !surface.gameObject.activeInHierarchy || renderer == null ||
                    renderer.sharedMaterial == null || mesh == null || mesh.vertexCount < 3 ||
                    mesh.subMeshCount < 1 || mesh.GetIndexCount(0) < 3)
                { Finish(false, id + ": empty or unavailable lamp geometry " + side + kind); yield break; }
                Debug.Log("SIGNALS SURFACE " + id + " " + side + kind + " vertices=" + mesh.vertexCount + " bounds=" + mesh.bounds);
            }
            var leftLens = rig.Find("Left front indicator")?.GetComponent<Renderer>();
            var rightLens = rig.Find("Right front indicator")?.GetComponent<Renderer>();
            var beam = rig.Find("Left headlight beam")?.GetComponent<Light>();
            var rightBeam = rig.Find("Right headlight beam")?.GetComponent<Light>();
            if (leftLens == null || rightLens == null || beam == null || rightBeam == null ||
                !beam.enabled || !rightBeam.enabled || beam.range <= 0f || rightBeam.range <= 0f ||
                beam.cookie == null || rightBeam.cookie == null ||
                leftLens.sharedMaterial.GetColor("_EmissionColor").maxColorComponent < 1f ||
                rightLens.sharedMaterial.GetColor("_EmissionColor").maxColorComponent > .01f)
            { Finish(false, id + ": indicator emission or headlight beam missing"); yield break; }
            float lowRange = beam.range, rightLowRange = rightBeam.range;
            Texture lowCookie = beam.cookie, rightLowCookie = rightBeam.cookie;
            lights.SetControls(false, false, false, false, true); lights.RefreshLights();
            if (!lights.HighBeamOn || !beam.enabled || !rightBeam.enabled ||
                beam.range <= lowRange || rightBeam.range <= rightLowRange ||
                beam.cookie == null || rightBeam.cookie == null)
            { Finish(false, id + ": high beam did not extend on both sides"); yield break; }
            lights.SetControls(false, false, false, false, true); lights.RefreshLights();
            if (lights.HighBeamOn || !lights.HeadlightsOn || !beam.enabled || !rightBeam.enabled ||
                !Mathf.Approximately(beam.range, lowRange) || !Mathf.Approximately(rightBeam.range, rightLowRange) ||
                beam.cookie != lowCookie || rightBeam.cookie != rightLowCookie)
            { Finish(false, id + ": high beam did not switch back on both sides"); yield break; }
            lights.SetControls(false, true, false, false, false); lights.RefreshLights();
            if (lights.LeftIndicatorOn || !lights.RightIndicatorOn)
            { Finish(false, id + ": right indicator failed"); yield break; }
            lights.SetControls(false, false, true, false, false); lights.RefreshLights();
            if (!lights.HazardOn || !lights.LeftIndicatorOn || !lights.RightIndicatorOn)
            { Finish(false, id + ": hazards failed"); yield break; }
            foreach (string side in new[] { "Left ", "Right " })
            {
                var tail = rig.Find(side + "tail")?.GetComponent<Renderer>();
                if (tail == null || !tail.enabled || tail.sharedMaterial.GetColor("_EmissionColor").maxColorComponent <= 0f)
                { Finish(false, id + ": tail light missing before brake on " + side); yield break; }
            }
            braking.SetValue(car, true); reverse.SetValue(car, true); lights.RefreshLights();
            if (!lights.BrakeLightsOn || !lights.ReverseLightsOn)
            { Finish(false, id + ": brake or reverse light failed inside garage"); yield break; }
            if (id == "bmw")
            {
                // A workshop interlock applies the wheel brakes automatically;
                // that must not be mistaken for the driver pressing a pedal.
                var workshop = car.GetComponent<GarageWorkshopInteractions>();
                var tuning = car.GetComponent<VehicleTuning>();
                var liftRef = typeof(PrototypeCarController).GetField("garageLift", BindingFlags.Instance | BindingFlags.NonPublic);
                var liftRaised = typeof(GarageWorkshopInteractions).GetField("liftRaised", BindingFlags.Instance | BindingFlags.NonPublic);
                var shopOpen = typeof(VehicleTuning).GetField("<ShopOpen>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                if (workshop == null || tuning == null || liftRef == null || liftRaised == null || shopOpen == null)
                { Finish(false, "workshop brake test fields unavailable"); yield break; }
                object previousLiftRef = liftRef.GetValue(car);
                bool previousLift = (bool)liftRaised.GetValue(workshop);
                bool previousShop = (bool)shopOpen.GetValue(tuning);
                bool liftShowsBrake, shopShowsBrake;
                try
                {
                    liftRef.SetValue(car, workshop);
                    liftRaised.SetValue(workshop, true);
                    liftShowsBrake = lights.BrakeLightsOn;
                    liftRaised.SetValue(workshop, false);
                    shopOpen.SetValue(tuning, true);
                    shopShowsBrake = lights.BrakeLightsOn;
                }
                finally
                {
                    liftRaised.SetValue(workshop, previousLift);
                    shopOpen.SetValue(tuning, previousShop);
                    liftRef.SetValue(car, previousLiftRef);
                }
                if (liftShowsBrake || shopShowsBrake || !lights.BrakeLightsOn)
                { Finish(false, "automatic workshop brake incorrectly drives brake lamps"); yield break; }
            }
            foreach (string side in new[] { "Left ", "Right " })
            {
                var brakeLens = rig.Find(side + "brake")?.GetComponent<Renderer>();
                var tailLens = rig.Find(side + "tail")?.GetComponent<Renderer>();
                var reverseLens = rig.Find(side + "reverse")?.GetComponent<Renderer>();
                if (brakeLens == null || tailLens == null || reverseLens == null || !brakeLens.enabled || tailLens.enabled || !reverseLens.enabled ||
                    brakeLens.sharedMaterial.GetColor("_EmissionColor").maxColorComponent <=
                        1.5f * tailLens.sharedMaterial.GetColor("_EmissionColor").maxColorComponent ||
                    reverseLens.sharedMaterial.GetColor("_EmissionColor").maxColorComponent < 1f)
                { Finish(false, id + ": brake must be brighter than tail and reverse emission present on " + side); yield break; }
            }
            Capture(car.transform, id, true); Capture(car.transform, id, false);
            braking.SetValue(car, false); reverse.SetValue(car, false); lights.SetControls(false, false, true, true, false); lights.RefreshLights();
            if (lights.BrakeLightsOn || lights.ReverseLightsOn)
            { Finish(false, id + ": brake or reverse lights remained on"); yield break; }
            var audio = horn.HornSource;
            if (audio == null || audio.clip == null || !audio.loop || audio.clip.samples <= 0)
            { Finish(false, id + ": horn source or clip missing"); yield break; }
            horn.SetHornPressed(true); horn.SetHornPressed(false);
            car.enabled = false;
            Debug.Log("SIGNALS CHECKED: " + id);
        }
        Finish(true, "SVJ selected model, signal state transitions, horn source/clip and synthetic motor fallback selection; no physical keys, visual placement or audible playback verified");
    }
    // Off-screen cameras use the real scene and signal rig. The images are for
    // human review; generated screenshots do not assert that placement is correct.
    private static void Capture(Transform vehicle, string id, bool front)
    {
        // Headless physics checks cannot produce meaningful image captures.
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        string directory = Path.Combine("Projektmaterial", "Vorschauen");
        Directory.CreateDirectory(directory);
        GameObject cameraObject = new GameObject("TEMP signal preview camera");
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        float side = front ? 1f : -1f;
        camera.transform.position = vehicle.TransformPoint(new Vector3(0f, 1.15f, side * 6.4f));
        camera.transform.LookAt(vehicle.TransformPoint(new Vector3(0f, .15f, 0f)));
        camera.fieldOfView = 37f;
        var rt = new RenderTexture(1280, 720, 24);
        camera.targetTexture = rt;
        RenderTexture previous = RenderTexture.active;
        camera.Render(); RenderTexture.active = rt;
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
        // Never overwrite a previous human-review capture.
        string stem = "Fahrzeuglichter_" + id + (front ? "_vorne_" : "_hinten_") + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff");
        File.WriteAllBytes(Path.Combine(directory, stem + ".png"), image.EncodeToPNG());
        RenderTexture.active = previous;
        camera.targetTexture = null; rt.Release();
        Destroy(rt); Destroy(image); Destroy(cameraObject);
    }
    private void Update() { if (!done && Time.realtimeSinceStartup - started > 120f) Finish(false, "timed out"); }
    private void Finish(bool success, string detail)
    {
        if (done) return;
        done = true;
        Debug.Log("NEON VEHICLE SIGNALS " + (success ? "PASS: " : "FAIL: ") + detail);
        NeonSvjSignalsValidationDraft.Cleanup();
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
