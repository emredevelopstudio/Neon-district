#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Investigation only: controlled temporary scene variants, no asset repair,
// material save, scene save or player build. Keep this separate from gameplay.
[InitializeOnLoad]
public static class NeonWhiteCarVisualInvestigation
{
    const string RunningKey = "NeonWhiteCarVisualInvestigation.Running";
    static NeonWhiteCarVisualInvestigation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(RunningKey);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Settings.v1.Quality", int.Parse(Argument("-neon-visual-quality", "5"), CultureInfo.InvariantCulture));
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Settings.v1.MotionBlur", 0);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1.bmw.10", 0);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1.bmw.11", 0);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1.bmw.12", 0);
            string vehicle = Argument("-neon-visual-vehicle", "bmw");
            int paint = int.Parse(Argument("-neon-visual-paint", "0"), CultureInfo.InvariantCulture);
            NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", vehicle);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + vehicle + ".10", paint);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + vehicle + ".11", 0);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + vehicle + ".12", 0);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            if (SessionState.GetBool(RunningKey, false)) NeonPhase5AIsolatedPrefs.End(RunningKey);
            Debug.LogException(error); if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(RunningKey, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Temporary white E92 visual investigation").AddComponent<NeonWhiteCarVisualInvestigationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(RunningKey);
    }
    public static void Finish(bool passed, string reason)
    {
        Debug.Log("WHITE E92 INVESTIGATION " + (passed ? "COMPLETE " : "FAILED ") + reason);
        NeonPhase5AIsolatedPrefs.Complete(RunningKey, passed);
    }
    public static string Argument(string name, string fallback)
    {
        var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }
}

public sealed class NeonWhiteCarVisualInvestigationRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class Result
    {
        public bool completed, prefsIsolated, saveProtected, authoredPipelineUnchanged;
        public string reason, gpu, api, colourSpace, quality, method = "Editor playmode, isolated in-memory preferences, real production E92 and world. Baseline uses user-reported Ultra, paint0/finish0/glass0. Each A/B starts from the same restored snapshot. Production gameplay camera renders a fixed 1920x1200 target with its existing URP camera data. Only named reversible scene-state experiments; variant08 uses private aquarium glass clones with URP specular/environment keywords disabled. Three final E92 shots use explicitly diagnostic private black paint clones; this is not a claim about the user's saved paint. These are diagnostic captures, not a player performance test or approved visual repair.";
        public int msaa, batchEndFramePumps; public float renderScale;
        public bool baselineRepeatExact; public int baselineRepeatMaximumByteDifference;
        public List<Shot> shots = new List<Shot>();
    }
    [Serializable] sealed class Shot
    {
        public string file, variant, pose; public Vector3 position, euler;
        public string pixelSha256; public int baselineMaximumByteDifference = -1;
        public float fov; public bool fog, postProcessing, hdr; public float reflectionIntensity;
    }
    readonly Result result = new Result();
    readonly List<ReflectionProbe> probes = new List<ReflectionProbe>();
    readonly List<bool> probeEnabled = new List<bool>();
    readonly List<Renderer> cyanSources = new List<Renderer>();
    readonly List<bool> cyanEnabled = new List<bool>();
    readonly Dictionary<Renderer, Material[]> glassOriginals = new Dictionary<Renderer, Material[]>();
    readonly List<Material> glassClones = new List<Material>();
    readonly Dictionary<Renderer, Material[]> paintOriginals = new Dictionary<Renderer, Material[]>();
    readonly List<Material> paintClones = new List<Material>();
    Light aquariumLight; bool aquariumLightEnabled;
    NeonCityLighting frozenLighting; bool lightingWasEnabled;
    readonly Dictionary<string, byte[]> baselinePixels = new Dictionary<string, byte[]>();
    int reflectionOwner = -1; bool probesNeedRecapture;
    string folder; Camera camera; UniversalAdditionalCameraData cameraData;
    bool snapshot, fog, hdr, post; float reflectionIntensity;
    Texture reflection; DefaultReflectionMode reflectionMode;
    Cubemap black; RenderTexture oldTarget;
    RenderPipelineAsset oldPipeline; UniversalRenderPipelineAsset sourcePipeline;
    string pipelineJson; int oldQuality;

    IEnumerator Start()
    {
        string[] args = Environment.GetCommandLineArgs(); int output = Array.IndexOf(args, "-neon-visual-output");
        folder = output >= 0 && output + 1 < args.Length ? Path.GetFullPath(args[output + 1])
            : Path.GetFullPath("Projektmaterial/Grafik-Diagnose-20261104/Weisser-E92");
        Directory.CreateDirectory(folder);
        var stack = new Stack<IEnumerator>(); stack.Push(Investigate()); string failure = null;
        try
        {
            while (stack.Count > 0)
            {
                bool more = false; object next = null;
                try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; }
                catch (Exception error) { failure = error.ToString(); }
                if (failure != null) break;
                if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (next is IEnumerator nested) stack.Push(nested);
                else if (Application.isBatchMode && next is WaitForEndOfFrame)
                {
                    // Editor batchmode does not resume WaitForEndOfFrame. Pump
                    // a real production-camera render instead, preserving the
                    // loading gate's endCameraRendering checks and its own
                    // timeout/coverage checks on the following normal frame.
                    try { PumpBatchEndOfFrame(); }
                    catch (Exception error) { failure = error.ToString(); break; }
                    yield return null;
                }
                else yield return next;
            }
        }
        finally
        {
            while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            Restore();
            if (oldPipeline != null || sourcePipeline != null)
            { QualitySettings.SetQualityLevel(oldQuality, true); QualitySettings.renderPipeline = oldPipeline; }
            result.authoredPipelineUnchanged = sourcePipeline == null || EditorJsonUtility.ToJson(sourcePipeline) == pipelineJson;
            if (black != null) Destroy(black);
        }
        result.completed = failure == null && result.authoredPipelineUnchanged;
        result.reason = failure ?? "Variants captured and temporary state restored; independent visual review required before any production change.";
        File.WriteAllText(Path.Combine(folder, "Investigation.json"), JsonUtility.ToJson(result, true));
        NeonWhiteCarVisualInvestigation.Finish(result.completed, result.reason);
    }
    void PumpBatchEndOfFrame()
    {
        var view = Camera.main; Require(view != null && view.isActiveAndEnabled, "Gameplay camera unavailable for batch rendering");
        var previous = view.targetTexture;
        var target = RenderTexture.GetTemporary(1920, 1200, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        try { view.targetTexture = target; view.Render(); result.batchEndFramePumps++; }
        finally { view.targetTexture = previous; RenderTexture.ReleaseTemporary(target); }
    }
    IEnumerator Investigate()
    {
        result.prefsIsolated = SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        result.saveProtected = NeonSaveSystem.IsDiagnosticRun;
        Require(result.prefsIsolated && result.saveProtected && NeonAudioOutput.TestMuted, "Isolation or mute absent");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Use a real GPU, not -nographics");
        for (int frame = 0; frame < 5; frame++) yield return null;
        var car = FindAnyObjectByType<PrototypeCarController>(); Require(car != null, "Production car absent");
        var selection = car.GetComponent<VillaVehicleSelection>(); Require(selection != null, "Vehicle selection absent");
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Hidden).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Cannot leave villa");
        if (villa != null) villa.enabled = false;
        string vehicleId = NeonWhiteCarVisualInvestigation.Argument("-neon-visual-vehicle", "bmw");
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selection, new object[] { vehicleId, false }), "Vehicle selection failed: " + vehicleId);
        car.ClearDriverInput(); car.enabled = false;
        var body = car.GetComponent<Rigidbody>(); Require(body != null, "Body absent");
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        var point = new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 100f);
        body.position = point; body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(point, Quaternion.identity); Physics.SyncTransforms();
        var streamer = FindAnyObjectByType<NeonWorldStreamer>(); Require(streamer != null, "Streamer absent"); streamer.player = car.transform;
        var follow = FindAnyObjectByType<PrototypeFollowCamera>(); Require(follow != null, "Camera absent");
        follow.target = car.transform; follow.SetShowroomActive(false); follow.SetForceChaseView(true);
        var lighting = FindAnyObjectByType<NeonCityLighting>(); Require(lighting != null, "Daylight absent"); lighting.SetNight(NeonWhiteCarVisualInvestigation.Argument("-neon-visual-night", "0") == "1");
        oldQuality = QualitySettings.GetQualityLevel(); oldPipeline = QualitySettings.renderPipeline;
        sourcePipeline = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        Require(sourcePipeline != null, "Authored URP absent"); pipelineJson = EditorJsonUtility.ToJson(sourcePipeline);
        int requestedQuality = int.Parse(NeonWhiteCarVisualInvestigation.Argument("-neon-visual-quality", "5"), CultureInfo.InvariantCulture);
        QualitySettings.SetQualityLevel(requestedQuality, true); NeonGraphicsQuality.Apply(requestedQuality);
        yield return NeonWorldLoading.Prepare(point); Require(NeonWorldLoading.Succeeded, "World preparation failed");
        double deadline = Time.realtimeSinceStartupAsDouble + 35;
        while ((!lighting.SkyReflectionReady || !NeonCity50.ProbeReady) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        Require(lighting.SkyReflectionReady && NeonCity50.ProbeReady, "Environment reflection preparation incomplete");
        follow.enabled = false; camera = follow.GetComponent<Camera>(); Require(camera != null, "Camera component absent");
        cameraData = camera.GetUniversalAdditionalCameraData(); camera.enabled = false;
        oldTarget = camera.targetTexture; hdr = camera.allowHDR; post = cameraData.renderPostProcessing;
        fog = RenderSettings.fog; reflectionIntensity = RenderSettings.reflectionIntensity;
        reflection = RenderSettings.customReflectionTexture; reflectionMode = RenderSettings.defaultReflectionMode;
        foreach (var probe in FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        { if (probe.texture == reflection) reflectionOwner = probes.Count; probes.Add(probe); probeEnabled.Add(probe.enabled); }
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (Vector3.Distance(renderer.bounds.center, point) < 240 && renderer.bounds.size.magnitude < 10 && HasCyanMaterial(renderer))
            { cyanSources.Add(renderer); cyanEnabled.Add(renderer.enabled); }
        foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (light.name == "Aquarium underwater lighting") { aquariumLight = light; aquariumLightEnabled = light.enabled; break; }
        snapshot = true;
        black = new Cubemap(16, TextureFormat.RGBA32, false) { name = "Temporary black reflection diagnostic", hideFlags = HideFlags.HideAndDontSave };
        var blackPixels = new Color[16 * 16]; for (int i = 0; i < blackPixels.Length; i++) blackPixels[i] = Color.black;
        for (int face = 0; face < 6; face++) black.SetPixels(blackPixels, (CubemapFace)face); black.Apply();
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        result.gpu = SystemInfo.graphicsDeviceName; result.api = SystemInfo.graphicsDeviceType.ToString();
        result.colourSpace = QualitySettings.activeColorSpace.ToString(); result.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        result.msaa = pipeline.msaaSampleCount; result.renderScale = pipeline.renderScale;
        File.WriteAllText(Path.Combine(folder, "Scene-Audit.txt"), Audit(car.transform, point, lighting, pipeline));
        // Freeze changes in time during the comparison; synchronous renders and
        // per-variant restore prevent normal controller polling between pairs.
        float oldTimeScale = Time.timeScale; Time.timeScale = 0;
        frozenLighting = lighting; lightingWasEnabled = lighting.enabled; lighting.enabled = false;
        try
        {
            if (vehicleId != "bmw")
            {
                result.method = "Isolated Editor playmode reproduction for " + vehicleId + ", paint=" + NeonWhiteCarVisualInvestigation.Argument("-neon-visual-paint", "0") + ". Production NeonTuningProfile preview compares saved silver, source colour and black, then removes environment reflections only after all original-environment paint controls. No profile commit, asset save or player build.";
                yield return InvestigatePaintProfile(car, point);
                yield break;
            }
            // Capture critical light/paint controls before the first probe is
            // disabled, so a lost native realtime cubemap cannot contaminate them.
            string[] variants = { "00-Baseline", "01-Fog-off", "07-Aquarium-light-off", "08-Aquarium-glass-specular-off", "08B-Aquarium-glass-and-deep-water-specular-off" };
            foreach (string variant in variants)
            {
                Restore();
                if (variant.StartsWith("01")) RenderSettings.fog = false;
                if (variant.StartsWith("07") && aquariumLight != null) aquariumLight.enabled = false;
                if (variant.StartsWith("08")) DisableAquariumGlassSpecular(variant.StartsWith("08B"));
                yield return null; yield return null;
                CaptureAll(variant, point);
            }
            // Original baseline above is untouched. These three shots reproduce
            // a known black palette using private materials only; they do not
            // infer a saved user colour from the orange/black source discrepancy.
            Restore(); SetDiagnosticBlackPaint(car.transform, null);
            yield return null; yield return null;
            Capture("09-E92-diagnostic-black", "E92-left-front", point + new Vector3(-6, 2.5f, 6), point + Vector3.up * .9f, 48);
            Restore(); SetDiagnosticBlackPaint(car.transform, .35f);
            yield return null; yield return null;
            Capture("11-E92-diagnostic-black-roughness035", "E92-left-front", point + new Vector3(-6, 2.5f, 6), point + Vector3.up * .9f, 48);
            foreach (string variant in new[] { "02-Local-probes-off", "03-Reflection-intensity-zero", "04-All-environment-reflections-off" })
            {
                Restore(); yield return RestoreProbeResources();
                if (variant.StartsWith("02") || variant.StartsWith("04"))
                { foreach (var probe in probes) if (probe != null) probe.enabled = false; probesNeedRecapture = true; }
                if (variant.StartsWith("03") || variant.StartsWith("04")) RenderSettings.reflectionIntensity = 0;
                if (variant.StartsWith("04")) { RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = black; }
                yield return null; yield return null;
                CaptureAll(variant, point);
            }
            Restore(); yield return RestoreProbeResources(); yield return null; yield return null;
            CaptureAll("12-Baseline-restored-repeat", point);
            Restore(); SetDiagnosticBlackPaint(car.transform, null);
            foreach (var probe in probes) if (probe != null) probe.enabled = false;
            probesNeedRecapture = true;
            RenderSettings.reflectionIntensity = 0; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = black;
            yield return null; yield return null;
            Capture("10-E92-diagnostic-black-environment-off", "E92-left-front", point + new Vector3(-6, 2.5f, 6), point + Vector3.up * .9f, 48);
        }
        finally { Restore(); if (frozenLighting != null) frozenLighting.enabled = lightingWasEnabled; Time.timeScale = oldTimeScale; }
    }
    IEnumerator InvestigatePaintProfile(PrototypeCarController car, Vector3 point)
    {
        var profile = car.GetComponent<NeonTuningProfile>();
        Require(profile != null && profile.Available(10), "Production paint profile unavailable");
        profile.BeginPreview(); profile.SetHighlight(-1);
        try
        {
            foreach (int paint in new[] { 4, 0, 3 })
            {
                profile.SetPreviewLevel(10, paint);
                yield return null; yield return null;
                string name = paint == 4 ? "00-Saved-silver" : paint == 0 ? "01-Source-colour" : "02-Black-paint";
                CapturePaintViews(name, point);
            }
            foreach (var probe in probes) if (probe != null) probe.enabled = false;
            probesNeedRecapture = true;
            RenderSettings.reflectionIntensity = 0; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = black;
            foreach (int paint in new[] { 4, 3 })
            {
                profile.SetPreviewLevel(10, paint);
                yield return null; yield return null;
                CapturePaintViews(paint == 4 ? "03-Silver-environment-off" : "04-Black-environment-off", point);
            }
        }
        finally { profile.Cancel(); }
    }
    void CapturePaintViews(string variant, Vector3 point)
    {
        // Imported models can retain a source-space origin different from the
        // chassis. Frame the actual visible painted body, not an assumed pivot.
        var controller = FindAnyObjectByType<PrototypeCarController>();
        Bounds paintedBounds = default; bool found = false;
        foreach (var renderer in controller.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.gameObject.activeInHierarchy || !renderer.enabled) continue;
            bool paint = false;
            foreach (var material in renderer.sharedMaterials)
                if (material != null && material.name.StartsWith("Carpaint", StringComparison.OrdinalIgnoreCase)) paint = true;
            if (!paint) continue;
            if (!found) { paintedBounds = renderer.bounds; found = true; } else paintedBounds.Encapsulate(renderer.bounds);
        }
        Require(found && paintedBounds.size.magnitude < 20, "Painted body bounds unavailable");
        Vector3 centre = paintedBounds.center;
        File.AppendAllText(Path.Combine(folder, "Paint-Controls.txt"), variant + "; bodyBounds=" + paintedBounds + "; chassis=" + controller.transform.position + "\n");
        Capture(variant, "Front", centre + new Vector3(0, 1.3f, 6), centre + Vector3.up * .15f, 38);
        Capture(variant, "Left-front", centre + new Vector3(-5, 1.8f, 5), centre + Vector3.up * .15f, 44);
    }
    IEnumerator RestoreProbeResources()
    {
        if (!probesNeedRecapture) yield break;
        yield return null; yield return null;
        var captures = new List<KeyValuePair<ReflectionProbe, int>>();
        foreach (var probe in probes)
            if (probe != null && probe.isActiveAndEnabled && probe.mode == ReflectionProbeMode.Realtime)
                captures.Add(new KeyValuePair<ReflectionProbe, int>(probe, probe.RenderProbe()));
        double deadline = Time.realtimeSinceStartupAsDouble + 35;
        foreach (var capture in captures) while (capture.Key != null && !capture.Key.IsFinishedRendering(capture.Value))
        { Require(Time.realtimeSinceStartupAsDouble < deadline, "Restored realtime reflection capture timed out"); yield return null; }
        if (reflectionOwner >= 0 && probes[reflectionOwner] != null)
        { reflection = probes[reflectionOwner].texture; RenderSettings.customReflectionTexture = reflection; }
        probesNeedRecapture = false;
    }
    void CaptureAll(string variant, Vector3 point)
    {
        Capture(variant, "E92-left-front", point + new Vector3(-6, 2.5f, 6), point + Vector3.up * .9f, 48);
        Capture(variant, "Street-north", new Vector3(3.5f, 3, 85), new Vector3(3.5f, 1.5f, 230), 65);
        Capture(variant, "House-wide", new Vector3(3.5f, 3.4f, 100), new Vector3(145, 7, 70), 60);
        Capture(variant, "Aquarium-close", new Vector3(80, 9, 70), new Vector3(158.1f, 8, 70), 40);
    }
    void Restore()
    {
        if (!snapshot) return;
        RenderSettings.fog = fog; RenderSettings.reflectionIntensity = reflectionIntensity;
        RenderSettings.defaultReflectionMode = reflectionMode; RenderSettings.customReflectionTexture = reflection;
        if (camera != null) { camera.allowHDR = hdr; camera.targetTexture = oldTarget; }
        if (cameraData != null) cameraData.renderPostProcessing = post;
        for (int i = 0; i < probes.Count; i++) if (probes[i] != null) probes[i].enabled = probeEnabled[i];
        for (int i = 0; i < cyanSources.Count; i++) if (cyanSources[i] != null) cyanSources[i].enabled = cyanEnabled[i];
        if (aquariumLight != null) aquariumLight.enabled = aquariumLightEnabled;
        foreach (var entry in glassOriginals) if (entry.Key != null) entry.Key.sharedMaterials = entry.Value;
        glassOriginals.Clear(); foreach (var clone in glassClones) if (clone != null) DestroyImmediate(clone); glassClones.Clear();
        foreach (var entry in paintOriginals) if (entry.Key != null) entry.Key.sharedMaterials = entry.Value;
        paintOriginals.Clear(); foreach (var clone in paintClones) if (clone != null) DestroyImmediate(clone); paintClones.Clear();
    }
    void SetDiagnosticBlackPaint(Transform car, float? roughness)
    {
        var replacementsByMaterial = new Dictionary<Material, Material>(); var audit = new StringBuilder();
        audit.AppendLine("Explicit diagnostic black palette only, not a saved-user-colour claim. Private material clones; original baseline captured first.");
        foreach (var renderer in car.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.gameObject.activeInHierarchy) continue;
            var originals = renderer.sharedMaterials; Material[] replacements = null;
            for (int i = 0; i < originals.Length; i++)
            {
                var source = originals[i];
                if (source == null || source.name.IndexOf("carPaint", StringComparison.OrdinalIgnoreCase) < 0 || !source.HasProperty("baseColorFactor")) continue;
                if (replacements == null) replacements = (Material[])originals.Clone();
                if (!replacementsByMaterial.TryGetValue(source, out var clone))
                {
                    clone = new Material(source) { name = "Diagnostic private E92 black paint", hideFlags = HideFlags.HideAndDontSave };
                    clone.SetColor("baseColorFactor", new Color(.04f, .045f, .055f, 1));
                    if (roughness.HasValue && clone.HasProperty("roughnessFactor")) clone.SetFloat("roughnessFactor", roughness.Value);
                    replacementsByMaterial.Add(source, clone); paintClones.Add(clone);
                    audit.AppendLine($"source={source.name}; shader={source.shader.name}; asset={AssetDatabase.GetAssetPath(source)}; originalBase={source.GetColor("baseColorFactor")}; diagnosticBase={clone.GetColor("baseColorFactor")}; originalRoughness={(source.HasProperty("roughnessFactor") ? source.GetFloat("roughnessFactor").ToString("R", CultureInfo.InvariantCulture) : "absent")}; diagnosticRoughness={(clone.HasProperty("roughnessFactor") ? clone.GetFloat("roughnessFactor").ToString("R", CultureInfo.InvariantCulture) : "absent")}");
                }
                replacements[i] = clone;
            }
            if (replacements != null) { paintOriginals.Add(renderer, originals); renderer.sharedMaterials = replacements; }
        }
        Require(paintClones.Count > 0, "No active E92 carPaint/baseColorFactor material available for explicit black diagnostic");
        File.WriteAllText(Path.Combine(folder, roughness.HasValue ? "Diagnostic-Black-Roughness035.txt" : "Diagnostic-Black-Paint.txt"), audit.ToString());
    }
    void DisableAquariumGlassSpecular(bool includeDeepWater)
    {
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!renderer.name.StartsWith("Aquarium", StringComparison.Ordinal) || !(renderer.name.Contains("glazing") || includeDeepWater && renderer.name == "Aquarium deep water")) continue;
            var originals = renderer.sharedMaterials; var replacements = (Material[])originals.Clone(); glassOriginals.Add(renderer, originals);
            for (int i = 0; i < replacements.Length; i++) if (replacements[i] != null)
            {
                var clone = new Material(replacements[i]) { name = "Diagnostic private glass no specular", hideFlags = HideFlags.HideAndDontSave };
                if (clone.HasProperty("_SpecularHighlights")) clone.SetFloat("_SpecularHighlights", 0);
                if (clone.HasProperty("_EnvironmentReflections")) clone.SetFloat("_EnvironmentReflections", 0);
                clone.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); clone.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                glassClones.Add(clone); replacements[i] = clone;
            }
            renderer.sharedMaterials = replacements;
        }
    }
    void Capture(string variant, string pose, Vector3 eye, Vector3 look, float fov)
    {
        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye)); camera.fieldOfView = fov;
        var target = new RenderTexture(1920, 1200, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Temporary diagnostic framebuffer" };
        var pixels = new Texture2D(1920, 1200, TextureFormat.RGB24, false); var active = RenderTexture.active; var previous = camera.targetTexture;
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 1920, 1200), 0, 0); pixels.Apply();
            byte[] raw = pixels.GetRawTextureData(); string pixelHash;
            using (var hash = SHA256.Create()) pixelHash = BitConverter.ToString(hash.ComputeHash(raw)).Replace("-", "");
            int maximumDifference = -1;
            if (variant == "00-Baseline") baselinePixels[pose] = raw;
            else if (variant == "12-Baseline-restored-repeat" && baselinePixels.TryGetValue(pose, out var baseline))
            {
                maximumDifference = 0; for (int i = 0; i < raw.Length; i++) maximumDifference = Math.Max(maximumDifference, Math.Abs(raw[i] - baseline[i]));
                result.baselineRepeatMaximumByteDifference = Math.Max(result.baselineRepeatMaximumByteDifference, maximumDifference);
                result.baselineRepeatExact = result.baselineRepeatMaximumByteDifference == 0;
            }
            string file = variant + "-" + pose + ".png"; File.WriteAllBytes(Path.Combine(folder, file), pixels.EncodeToPNG());
            result.shots.Add(new Shot { file = file, variant = variant, pose = pose, position = eye, euler = camera.transform.eulerAngles, fov = fov, pixelSha256 = pixelHash, baselineMaximumByteDifference = maximumDifference,
                fog = RenderSettings.fog, reflectionIntensity = RenderSettings.reflectionIntensity, postProcessing = cameraData.renderPostProcessing, hdr = camera.allowHDR });
        }
        finally { camera.targetTexture = previous; RenderTexture.active = active; DestroyImmediate(pixels); target.Release(); DestroyImmediate(target); }
    }
    string Audit(Transform car, Vector3 point, NeonCityLighting lighting, UniversalRenderPipelineAsset pipeline)
    {
        var text = new StringBuilder();
        text.AppendLine("Diagnostic only. World units metres. All material property values are the original runtime state.");
        text.AppendLine($"GPU={result.gpu}; API={result.api}; colour={result.colourSpace}; quality={result.quality}; scale={pipeline.renderScale}; MSAA={pipeline.msaaSampleCount}; HDR={pipeline.supportsHDR}; cameraHDR={camera.allowHDR}; post={cameraData.renderPostProcessing}; far={camera.farClipPlane}");
        text.AppendLine($"Fog={fog}; mode={RenderSettings.fogMode}; colour={RenderSettings.fogColor}; start={RenderSettings.fogStartDistance}; end={RenderSettings.fogEndDistance}; density={RenderSettings.fogDensity}; ambient={RenderSettings.ambientMode}; ambientIntensity={RenderSettings.ambientIntensity}; sky={RenderSettings.ambientSkyColor}; equator={RenderSettings.ambientEquatorColor}; ground={RenderSettings.ambientGroundColor}");
        text.AppendLine($"Reflections={reflectionMode}; intensity={reflectionIntensity}; custom={TextureInfo(reflection)}; skyReady={lighting.SkyReflectionReady}; cityReady={NeonCity50.ProbeReady}; skybox={RenderSettings.skybox?.name}");
        foreach (var probe in probes) text.AppendLine($"PROBE {PathOf(probe.transform)} enabled={probe.enabled} active={probe.gameObject.activeInHierarchy} pos={probe.transform.position} bounds={probe.bounds} mode={probe.mode} refresh={probe.refreshMode} slicing={probe.timeSlicingMode} intensity={probe.intensity} HDR={probe.hdr} box={probe.boxProjection} blend={probe.blendDistance} importance={probe.importance} cullingMask={probe.cullingMask} texture={TextureInfo(probe.texture)}");
        foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            text.AppendLine($"LIGHT {PathOf(light.transform)} enabled={light.enabled} active={light.gameObject.activeInHierarchy} type={light.type} pos={light.transform.position} colour={light.color} intensity={light.intensity} range={light.range} shadows={light.shadows}");
        var seen = new HashSet<Material>();
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string path = PathOf(renderer.transform); string lower = path.ToLowerInvariant();
            bool selectedCar = renderer.transform.IsChildOf(car);
            bool building = lower.Contains("window") || lower.Contains("glass") || lower.Contains("facade") || lower.Contains("house") || lower.Contains("gallery") || lower.Contains("villa") || lower.Contains("showcase");
            if (!selectedCar && !(building && Vector3.Distance(renderer.bounds.center, point) < 280) && !cyanSources.Contains(renderer)) continue;
            text.AppendLine($"RENDERER {path} enabled={renderer.enabled} active={renderer.gameObject.activeInHierarchy} pos={renderer.transform.position} bounds={renderer.bounds} layer={renderer.gameObject.layer} reflectionUsage={renderer.reflectionProbeUsage} propertyBlock={renderer.HasPropertyBlock()} cyanCandidate={cyanSources.Contains(renderer)}");
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                text.AppendLine("  MATERIAL " + material.name + " asset=" + AssetDatabase.GetAssetPath(material));
                if (!seen.Add(material)) continue;
                text.AppendLine("    shader=" + material.shader.name + "; queue=" + material.renderQueue + "; keywords=" + string.Join(" ", material.shaderKeywords));
                for (int p = 0; p < material.shader.GetPropertyCount(); p++)
                {
                    string name = material.shader.GetPropertyName(p); var type = material.shader.GetPropertyType(p); string value;
                    if (type == ShaderPropertyType.Texture) value = TextureInfo(material.GetTexture(name)) + " scale=" + material.GetTextureScale(name) + " offset=" + material.GetTextureOffset(name);
                    else if (type == ShaderPropertyType.Color) value = material.GetColor(name).ToString("F5");
                    else if (type == ShaderPropertyType.Vector) value = material.GetVector(name).ToString("F5");
                    else if (type == ShaderPropertyType.Int) value = material.GetInteger(name).ToString(CultureInfo.InvariantCulture);
                    else value = material.GetFloat(name).ToString("R", CultureInfo.InvariantCulture);
                    text.AppendLine("    " + name + "=" + value);
                }
            }
        }
        text.AppendLine("CYAN CANDIDATES inventory only (small bounds, cyan material, distance<240m); variant07 disables only Aquarium underwater lighting:");
        foreach (var source in cyanSources) text.AppendLine(PathOf(source.transform) + " bounds=" + source.bounds);
        return text.ToString();
    }
    static bool HasCyanMaterial(Renderer renderer)
    {
        foreach (var material in renderer.sharedMaterials) if (material != null)
            foreach (string property in new[] { "_BaseColor", "_Color", "baseColorFactor", "_EmissionColor", "emissiveFactor" }) if (material.HasProperty(property))
            { Color c = material.GetColor(property); if (c.g > .45f && c.b > .45f && c.r < Mathf.Min(c.g, c.b) * .6f) return true; }
        return false;
    }
    static string TextureInfo(Texture texture) => texture == null ? "null" : $"{texture.name} {texture.width}x{texture.height} {texture.graphicsFormat} asset={AssetDatabase.GetAssetPath(texture)}";
    static string PathOf(Transform value) { string path = value.name; while (value.parent != null) { value = value.parent; path = value.name + "/" + path; } return path; }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
#endif
