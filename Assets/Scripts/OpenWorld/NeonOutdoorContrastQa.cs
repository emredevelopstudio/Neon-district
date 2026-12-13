using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Opt-in check of the actual release framebuffer; absent in normal sessions.
public sealed class NeonOutdoorContrastQa : MonoBehaviour
{
    const string Flag = "-neon-outdoor-contrast-qa";
    string output;
    [Serializable] sealed class Report
    {
        public bool passed, diagnostic, muted;
        public string reason, buildGuid, gpu, graphicsApi, quality;
        public float skyReflection, sunIntensity, paintHighlight, meanFrameMs, p95FrameMs;
        public int paintMaterials, frames, width, height;
    }
    readonly Report report = new Report();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, Flag);
        if (index < 0 || index + 1 >= args.Length) return;
        new GameObject("Opt-in outdoor contrast smoke check").AddComponent<NeonOutdoorContrastQa>().output = Path.GetFullPath(args[index + 1]);
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        var work = new Stack<IEnumerator>(); work.Push(Run());
        string failure = null;
        while (work.Count > 0 && failure == null)
        {
            bool more = false; object next = null;
            try { more = work.Peek().MoveNext(); if (more) next = work.Peek().Current; }
            catch (Exception error) { failure = error.ToString(); }
            if (failure != null) break;
            if (!more) { (work.Pop() as IDisposable)?.Dispose(); continue; }
            if (next is IEnumerator nested) work.Push(nested); else yield return next;
        }
        while (work.Count > 0) (work.Pop() as IDisposable)?.Dispose();
        report.passed = failure == null;
        report.reason = failure ?? "Actual Windows framebuffer captured; colour preview cancelled. Stationary frame sample, not a driving benchmark.";
        File.WriteAllText(Path.Combine(output, "Windows-QA.json"), JsonUtility.ToJson(report, true));
        Debug.Log("OUTDOOR CONTRAST WINDOWS QA " + (report.passed ? "PASS" : "FAIL") + " " + report.reason);
        Application.Quit(report.passed ? 0 : 1);
    }
    IEnumerator Run()
    {
        Application.runInBackground = true;
        Screen.SetResolution(1920, 1200, FullScreenMode.Windowed);
        for (int i = 0; i < 45; i++) yield return null;
        report.diagnostic = NeonSaveSystem.IsDiagnosticRun; report.muted = NeonAudioOutput.TestMuted;
        Require(report.diagnostic && report.muted, "Diagnostic save protection and mute required");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "A real GPU is required");
        var car = FindAnyObjectByType<PrototypeCarController>(); Require(car != null, "Production car missing");
        var privateMethods = BindingFlags.Instance | BindingFlags.NonPublic;
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", privateMethods).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Could not leave interior");
        if (villa != null) villa.enabled = false;
        var selection = car.GetComponent<VillaVehicleSelection>(); Require(selection != null, "Selection missing");
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", privateMethods).Invoke(selection, new object[] { "bmw_m4_f82", false }), "F82 missing");
        car.ClearDriverInput(); car.enabled = false;
        var body = car.GetComponent<Rigidbody>(); body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        Vector3 point = new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 100);
        body.position = point; body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(point, Quaternion.identity); Physics.SyncTransforms();
        QualitySettings.SetQualityLevel(5, true); NeonGraphicsQuality.Apply(5);
        var lighting = FindAnyObjectByType<NeonCityLighting>(); Require(lighting != null, "Lighting missing"); lighting.SetNight(false);
        yield return NeonWorldLoading.Prepare(point); Require(NeonWorldLoading.Succeeded, "World preparation failed");
        yield return new WaitForSecondsRealtime(1);
        var profile = car.GetComponent<NeonTuningProfile>(); Require(profile != null && profile.Available(10), "Paint profile missing");
        profile.BeginPreview(); profile.SetHighlight(-1); profile.SetPreviewLevel(10, 4);
        try
        {
            var follow = FindAnyObjectByType<PrototypeFollowCamera>(); Require(follow != null, "Production camera missing"); follow.enabled = false;
            var camera = follow.GetComponent<Camera>(); camera.enabled = true; camera.targetTexture = null;
            var hud = car.GetComponent<PrototypeDrivingHUD>(); if (hud != null) hud.enabled = false;
            Time.timeScale = 0;
            yield return null; yield return null;
            Bounds bounds = default; bool found = false;
            foreach (var renderer in car.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null || material.shader.name != "NeonDistrict/Controlled Vehicle Paint") continue;
                    Require(material.shader.isSupported && material.FindPass("ShadowCaster") >= 0 && material.FindPass("DepthOnly") >= 0, "Paint shader or depth/shadow pass unavailable");
                    Require(Mathf.Abs(material.GetFloat("_HighlightStrength") - .4f) < .001f, "Paint highlight not restored by production profile");
                    report.paintHighlight = material.GetFloat("_HighlightStrength"); report.paintMaterials++;
                    if (!found) { bounds = renderer.bounds; found = true; } else bounds.Encapsulate(renderer.bounds);
                }
            }
            Require(found && bounds.size.magnitude < 20, "Visible controlled paint missing");
            camera.transform.SetPositionAndRotation(bounds.center + new Vector3(0,1.3f,6), Quaternion.LookRotation(new Vector3(0,-1.15f,-6))); camera.fieldOfView = 38;
            for (int i = 0; i < 35; i++) yield return null;
            report.skyReflection = RenderSettings.reflectionIntensity; report.sunIntensity = RenderSettings.sun.intensity;
            Require(Mathf.Abs(report.skyReflection - .12f) < .001f && Mathf.Abs(report.sunIntensity - 1.2f) < .001f, "Outdoor appearance values do not match release");
            var intervals = new List<float>();
            for (int i = 0; i < 120; i++) { yield return null; intervals.Add(Time.unscaledDeltaTime * 1000); }
            float total = 0; foreach (float frame in intervals) total += frame;
            intervals.Sort(); report.frames = intervals.Count; report.meanFrameMs = total / intervals.Count; report.p95FrameMs = intervals[Mathf.CeilToInt(intervals.Count * .95f) - 1];
            yield return new WaitForEndOfFrame();
            var pixels = ScreenCapture.CaptureScreenshotAsTexture(); Require(pixels != null && pixels.width == 1920 && pixels.height == 1200, "Release framebuffer missing or wrong size");
            report.width = pixels.width; report.height = pixels.height;
            File.WriteAllBytes(Path.Combine(output, "Silber-Windows.png"), pixels.EncodeToPNG()); Destroy(pixels);
            report.buildGuid = Application.buildGUID; report.gpu = SystemInfo.graphicsDeviceName; report.graphicsApi = SystemInfo.graphicsDeviceType.ToString(); report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        }
        finally { profile.Cancel(); Time.timeScale = 1; }
    }
    static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
