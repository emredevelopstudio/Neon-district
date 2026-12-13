using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Read-only observer for an instrumented copy of the Windows player (same loader as
// Tools/Umgebung/LandscapeCapture.cs). NEON_PROBE selects the task:
//   diagnose : daytime photos with single influences removed (who paints black ground?)
//   cost     : frozen forest-road camera, one render feature removed per stage (GPU split)
public sealed class DayProbe : MonoBehaviour
{
    YieldInstruction end;
    Camera view;
    Vector3 eye, aim;
    float fov = 53;
    string output;
    PrototypeCarController car;
    Rigidbody body;
    NeonCityLighting lighting;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Day probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<DayProbe>();
    }
    void LateUpdate()
    {
        if (CarMirror.Used) CarMirror.Tick();
        if (!view) return;
        view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
        view.fieldOfView = fov;
    }
    void Photo(string label)
    {
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        if (image.width != 1920 || image.height != 1080) Debug.Log("PROBE PHOTO size " + image.width + "x" + image.height + " " + label);
        File.WriteAllBytes(Path.Combine(output, label + ".png"), image.EncodeToPNG());
        Destroy(image);
    }
    IEnumerator Settle(int frames) { for (int i = 0; i < frames; i++) yield return end; }
    IEnumerator Prepare(Vector3 anchor)
    {
        if (view)
        {
            var previousFollow = view.GetComponent<PrototypeFollowCamera>();
            if (previousFollow) previousFollow.enabled = true;
            view = null;
        }
        car.enabled = false;
        body.isKinematic = true;
        body.position = anchor;
        car.transform.position = anchor;
        Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(anchor);
        if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover();
        NeonWorldLoading.ClearGarageLaunchCover();
        NeonLaunchCover.Hide();
        body.isKinematic = true;
        body.position = anchor;
        car.transform.position = anchor;
        view = Camera.main;
        var follow = view.GetComponent<PrototypeFollowCamera>();
        if (follow) follow.enabled = false;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.renderMode != RenderMode.WorldSpace) canvas.enabled = false;
    }
    void DrivePose(NeonExactRoadLayout.Footpoint road, float t)
    {
        var line = road.Line;
        double length = Math.Min(56, line.LengthMetres);
        double start = Math.Max(0, Math.Min(road.StationMetres - length * .5, line.LengthMetres - length));
        double station = start + t * length;
        int i = 0;
        while (i < line.PointCount - 2 && line.StationAtPoint(i + 1) < station) i++;
        var a = line.GroundPointAt(i);
        var b = line.GroundPointAt(i + 1);
        var tangent = (b - a).normalized;
        var side = Vector3.Cross(Vector3.up, tangent).normalized;
        float fraction = (float)((station - line.StationAtPoint(i)) / Math.Max(.001, line.StationAtPoint(i + 1) - line.StationAtPoint(i)));
        var p = Vector3.Lerp(a, b, fraction) + Vector3.up * .68f + side * Mathf.Min(1.6f, line.Width * .2f);
        body.position = p; car.transform.SetPositionAndRotation(p, Quaternion.LookRotation(tangent));
        eye = p - tangent * 6.3f + Vector3.up * 2.25f + side * (1.35f * Mathf.Sin(t * Mathf.PI * 2));
        aim = p + tangent * 5.5f + Vector3.up * .78f;
    }

    // ---------- render state helpers ----------
    static UniversalRenderPipelineAsset Pipe => (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
    List<ScriptableRendererFeature> Features()
    {
        var data = view.GetUniversalAdditionalCameraData();
        var renderer = data.scriptableRenderer;
        var p = typeof(ScriptableRenderer).GetProperty("rendererFeatures", Any);
        return (List<ScriptableRendererFeature>)p.GetValue(renderer);
    }
    void LogState(string label)
    {
        var sun = RenderSettings.sun;
        var adjust = VolumeManager.instance.stack.GetComponent<ColorAdjustments>();
        var tone = VolumeManager.instance.stack.GetComponent<Tonemapping>();
        var sky = RenderSettings.skybox;
        string skyProps = "";
        if (sky)
            foreach (string prop in new[] { "_Exposure", "_Tint", "_Rotation", "_SkyTint", "_AtmosphereThickness", "_CloudExposure", "_HorizonExposure" })
                if (sky.HasProperty(prop))
                    skyProps += " " + prop + "=" + (prop == "_Tint" || prop == "_SkyTint" ? sky.GetColor(prop).ToString("F3") : sky.GetFloat(prop).ToString("F3", Inv));
        Debug.Log("PROBE STATE " + label + " exposure=" + adjust.postExposure.value.ToString("F3", Inv) + " contrast=" + adjust.contrast.value.ToString("F1", Inv) +
            " saturation=" + adjust.saturation.value.ToString("F1", Inv) + " tonemap=" + tone.mode.value +
            " sun=" + (sun ? sun.intensity.ToString("F3", Inv) + " " + sun.color.ToString("F3") + " shadow=" + sun.shadowStrength.ToString("F2", Inv) + " rot=" + sun.transform.eulerAngles.ToString("F1") : "-") +
            " ambient=" + RenderSettings.ambientMode + " i=" + RenderSettings.ambientIntensity.ToString("F2", Inv) + " sky=" + RenderSettings.ambientSkyColor.ToString("F3") +
            " equator=" + RenderSettings.ambientEquatorColor.ToString("F3") + " ground=" + RenderSettings.ambientGroundColor.ToString("F3") +
            " fog=" + RenderSettings.fogColor.ToString("F3") + " " + RenderSettings.fogStartDistance + ".." + RenderSettings.fogEndDistance +
            " reflection=" + RenderSettings.reflectionIntensity.ToString("F2", Inv) +
            " skybox=" + (sky ? sky.name + " [" + sky.shader.name + "]" + skyProps : "-"));
        var pipe = Pipe;
        var data = view.GetUniversalAdditionalCameraData();
        Debug.Log("PROBE PIPE " + label + " asset=" + pipe.name + " scale=" + pipe.renderScale.ToString("F2", Inv) + " upscaler=" + pipe.upscalingFilter + " msaa=" + pipe.msaaSampleCount +
            " hdr=" + pipe.supportsHDR + "/" + pipe.hdrColorBufferPrecision + " shadowDistance=" + pipe.shadowDistance + " cascades=" + pipe.shadowCascadeCount +
            " atlas=" + pipe.mainLightShadowmapResolution + " additionalAtlas=" + pipe.additionalLightsShadowmapResolution + " maxLights=" + pipe.maxAdditionalLightsCount +
            " softShadows=" + pipe.supportsSoftShadows + " aa=" + data.antialiasing + "/" + data.antialiasingQuality + " post=" + data.renderPostProcessing +
            " lodBias=" + QualitySettings.lodBias.ToString("F2", Inv) + " far=" + view.farClipPlane + " grading=" + pipe.colorGradingMode + "/" + pipe.colorGradingLutSize +
            " features=" + string.Join(",", Features().Select(f => f ? f.name + (f.isActive ? "" : "(off)") : "null")));
    }
    void LogSurfaces(string label)
    {
        foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (!r.enabled || !r.isVisible || r.bounds.SqrDistance(eye) > 70 * 70) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (!m || !m.shader.name.Contains("Landscape")) continue;
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                Debug.Log("PROBE SURFACE " + label + " renderer=" + r.name + " material=" + m.name + " kind=" + m.GetFloat("_NeonGroundKind") + " meadow=" + m.GetFloat("_MeadowSurface") +
                    " verge=" + m.GetFloat("_VergeBlend") + " dry=" + m.GetFloat("_DryAmount") + " base=" + m.GetColor("_BaseColor").ToString("F2") +
                    " keywords=" + string.Join("+", m.shaderKeywords) + " mesh=" + (mesh ? mesh.name + " v=" + mesh.vertexCount + " normals=" + mesh.HasVertexAttribute(VertexAttribute.Normal) +
                    " colour=" + mesh.HasVertexAttribute(VertexAttribute.Color) : "-") + " bounds=" + r.bounds.center.ToString("F1") + "/" + r.bounds.size.ToString("F1") +
                    " lightmap=" + r.lightmapIndex + " probes=" + r.lightProbeUsage);
            }
        }
    }

    IEnumerator Variant(string label, Action apply, Action restore, int settle = 45)
    {
        apply();
        yield return Settle(settle);
        Photo(label);
        restore();
        yield return Settle(10);
    }

    IEnumerator DiagnoseSite(string site)
    {
        yield return Settle(150);
        LogState(site);
        LogSurfaces(site);
        Photo(site + "-0-Basis");
        var pipe = Pipe;
        var active = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && r.isVisible).ToArray();
        var parcels = active.Where(r => r.sharedMaterials.Any(m => m && m.name.Contains("Tagesboden"))).ToArray();
        var terrain = active.Where(r => r.name == "Map rebuilt terrain").ToArray();
        Debug.Log("PROBE GROUPS " + site + " parcels=" + parcels.Length + " terrain=" + terrain.Length);
        yield return Variant(site + "-1-ohne-Tagesvariante", () => Shader.DisableKeyword("NEON_LOCAL_DAY"), () => Shader.EnableKeyword("NEON_LOCAL_DAY"));
        yield return Variant(site + "-2-ohne-Parzellen", () => { foreach (var r in parcels) r.forceRenderingOff = true; }, () => { foreach (var r in parcels) r.forceRenderingOff = false; }, 15);
        yield return Variant(site + "-3-ohne-Terrain", () => { foreach (var r in terrain) r.forceRenderingOff = true; }, () => { foreach (var r in terrain) r.forceRenderingOff = false; }, 15);
        var ssao = Features().Where(f => f is ScreenSpaceAmbientOcclusion && f.isActive).ToArray();
        yield return Variant(site + "-4-ohne-SSAO", () => { foreach (var f in ssao) f.SetActive(false); }, () => { foreach (var f in ssao) f.SetActive(true); });
        float distance = pipe.shadowDistance;
        yield return Variant(site + "-5-ohne-Schatten", () => pipe.shadowDistance = 0, () => pipe.shadowDistance = distance);
        var sun = RenderSettings.sun; var cookie = sun.cookie;
        yield return Variant(site + "-6-ohne-Wolkenschatten", () => sun.cookie = null, () => sun.cookie = cookie);
        yield return Variant(site + "-7-ohne-Tagesboden", () => Shader.SetGlobalFloat("_NeonLandDay", 0), () => Shader.SetGlobalFloat("_NeonLandDay", 1));
        var grass = typeof(NeonInstancedGrass).GetProperty("DiagnosticHidden", Any);
        yield return Variant(site + "-8-ohne-Gras", () => grass.SetValue(null, true), () => grass.SetValue(null, false), 20);
    }

    IEnumerator Diagnose()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        lighting.SetNight(false);
        var forest = NeonExactRoadLayout.Shared.Nearest(new Vector2(2232, 2187));
        yield return Prepare(forest.Position3D + Vector3.up * .75f);
        var dir = new Vector3(forest.TangentXZ.x, 0, forest.TangentXZ.y).normalized;
        var side = Vector3.Cross(Vector3.up, dir);
        eye = forest.Position3D + dir * 8 - side * (forest.Line.Width * .5f + .75f) + Vector3.up * 2.45f;
        aim = eye + dir * 45 - side * 9 - Vector3.up * 1.7f; fov = 66;
        yield return DiagnoseSite("Waldstrasse");
        int i = 0;
        foreach (var seed in new[] { new Vector2(-1267.797f, 706.67f), new Vector2(-312.61f, 2748.742f) })
        {
            var road = NeonExactRoadLayout.Shared.Nearest(seed);
            var pos = road.Position3D;
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
            var across = Vector3.Cross(Vector3.up, along); var direction = (along + across * .34f).normalized;
            eye = pos + across * 1.5f + Vector3.up * (i == 0 ? 3.6f : 5.2f) + direction * 6;
            aim = eye + direction * 50 - Vector3.up * 4.3f; fov = 67;
            yield return DiagnoseSite(i++ == 0 ? "Wohnviertel" : "Gewerbe");
        }
    }

    // ---------- GPU cost split ----------
    readonly FrameTiming[] timing = new FrameTiming[1];
    IEnumerator Measure(string key, List<string> rows)
    {
        yield return Settle(50);
        const int n = 150;
        var wall = new double[n]; var gpu = new List<double>(n); var cpu = new List<double>(n);
        double previous = Time.realtimeSinceStartupAsDouble;
        for (int i = 0; i < n; i++)
        {
            yield return end;
            double now = Time.realtimeSinceStartupAsDouble;
            wall[i] = (now - previous) * 1000; previous = now;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
            {
                if (timing[0].gpuFrameTime > 0) gpu.Add(timing[0].gpuFrameTime);
                if (timing[0].cpuMainThreadFrameTime > 0) cpu.Add(timing[0].cpuMainThreadFrameTime);
            }
        }
        Array.Sort(wall); gpu.Sort(); cpu.Sort();
        string row = key + ";" + wall[n / 2].ToString("F3", Inv) + ";" + (gpu.Count > 0 ? gpu[gpu.Count / 2].ToString("F3", Inv) : "-1") + ";" +
            (cpu.Count > 0 ? cpu[cpu.Count / 2].ToString("F3", Inv) : "-1") + ";" + wall[(int)(n * .99)].ToString("F3", Inv);
        rows.Add(row);
        Debug.Log("PROBE COST " + row);
    }
    IEnumerator Stage(string key, List<string> rows, Action apply, Action restore)
    {
        apply();
        yield return Measure(key, rows);
        restore();
    }

    IEnumerator Cost()
    {
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(2232, 2187));
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        lighting.SetNight(false);
        var rows = new List<string> { "stage;wallMedianMs;gpuMedianMs;cpuMainMedianMs;wallP99Ms" };
        var grass = typeof(NeonInstancedGrass).GetProperty("DiagnosticHidden", Any);
        string positions = Environment.GetEnvironmentVariable("NEON_PROBE_POSES") ?? "0.15,0.6";
        foreach (int level in new[] { 5, 3 })
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            fov = 58;
            string preset = level == 5 ? "Ultra" : "Hoch";
            foreach (string token in positions.Split(','))
            {
                float t = float.Parse(token, Inv);
                DrivePose(road, t);
                yield return Settle(120);
                var pipe = Pipe;
                string prefix = preset + "-P" + token + "-";
                LogState(prefix);
                if (level == 5 && token == positions.Split(',')[0]) Photo("Kosten-" + prefix + "Basis");
                var data = view.GetUniversalAdditionalCameraData();
                var all = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.enabled).ToArray();
                bool Leaf(Material m) => m && (m.shader.name.Contains("Canopy") || m.name.Contains("needles") || m.name.Contains("leaves"));
                var trees = all.Where(r => r.GetComponentInParent<LODGroup>() && r.GetComponentsInParent<LODGroup>().Any(g =>
                    g.name.Contains("spruce") || g.name.Contains("birch") || g.name.Contains("maple"))).ToArray();
                var treeShadows = trees.ToDictionary(r => r, r => r.shadowCastingMode);
                var others = all.Where(r => !treeShadows.ContainsKey(r) && r.shadowCastingMode != ShadowCastingMode.Off).ToDictionary(r => r, r => r.shadowCastingMode);
                long treeTriangles = 0; int treeVisible = 0;
                foreach (var r in trees)
                    if (r.isVisible) { treeVisible++; var mf = r.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) treeTriangles += (long)mf.sharedMesh.GetIndexCount(0) / 3; }
                Debug.Log("PROBE TREES " + prefix + " renderers=" + trees.Length + " visible=" + treeVisible + " visibleTriangles(sub0)=" + treeTriangles +
                    " shadowCasters=" + trees.Count(r => r.shadowCastingMode != ShadowCastingMode.Off) + " otherCasters=" + others.Count);
                var ssao = Features().Where(f => f is ScreenSpaceAmbientOcclusion && f.isActive).ToArray();
                var otherFeatures = Features().Where(f => f && f.isActive && !(f is ScreenSpaceAmbientOcclusion)).ToArray();
                float distance = pipe.shadowDistance; int atlas = pipe.mainLightShadowmapResolution, cascades = pipe.shadowCascadeCount;
                float scale = pipe.renderScale; var filter = pipe.upscalingFilter;
                var aa = data.antialiasing; bool post = data.renderPostProcessing;
                var probes = FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude).Where(p => p.enabled).ToArray();
                var sun = RenderSettings.sun; var cookie = sun.cookie; var soft = sun.shadows;
                var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.enabled && l.type != LightType.Directional).ToArray();

                yield return Measure(prefix + "00-Basis", rows);
                yield return Stage(prefix + "01-ohne-Schatten", rows, () => pipe.shadowDistance = 0, () => pipe.shadowDistance = distance);
                yield return Stage(prefix + "02-Baeume-ohne-Schattenwurf", rows, () => { foreach (var r in trees) r.shadowCastingMode = ShadowCastingMode.Off; },
                    () => { foreach (var p in treeShadows) if (p.Key) p.Key.shadowCastingMode = p.Value; });
                yield return Stage(prefix + "03-nur-Baeume-werfen-Schatten", rows, () => { foreach (var p in others) if (p.Key) p.Key.shadowCastingMode = ShadowCastingMode.Off; },
                    () => { foreach (var p in others) if (p.Key) p.Key.shadowCastingMode = p.Value; });
                yield return Stage(prefix + "04-Schattenatlas-2048", rows, () => pipe.mainLightShadowmapResolution = 2048, () => pipe.mainLightShadowmapResolution = atlas);
                yield return Stage(prefix + "05-Schattenweite-110", rows, () => pipe.shadowDistance = Mathf.Min(distance, 110), () => pipe.shadowDistance = distance);
                yield return Stage(prefix + "06-Kaskaden-3", rows, () => pipe.shadowCascadeCount = Mathf.Min(cascades, 3), () => pipe.shadowCascadeCount = cascades);
                yield return Stage(prefix + "07-harte-Schatten", rows, () => sun.shadows = LightShadows.Hard, () => sun.shadows = soft);
                yield return Stage(prefix + "08-ohne-SSAO", rows, () => { foreach (var f in ssao) f.SetActive(false); }, () => { foreach (var f in ssao) f.SetActive(true); });
                yield return Stage(prefix + "09-ohne-weitere-Features", rows, () => { foreach (var f in otherFeatures) f.SetActive(false); }, () => { foreach (var f in otherFeatures) f.SetActive(true); });
                yield return Stage(prefix + "10-ohne-Post", rows, () => data.renderPostProcessing = false, () => data.renderPostProcessing = post);
                yield return Stage(prefix + "11-ohne-TAA", rows, () => data.antialiasing = AntialiasingMode.None, () => data.antialiasing = aa);
                yield return Stage(prefix + "12-Baeume-unsichtbar", rows, () => { foreach (var r in trees) r.forceRenderingOff = true; }, () => { foreach (var r in trees) if (r) r.forceRenderingOff = false; });
                yield return Stage(prefix + "13-ohne-Gras-Farne", rows, () => grass.SetValue(null, true), () => grass.SetValue(null, false));
                yield return Stage(prefix + "14-ohne-Reflexionsproben", rows, () => { foreach (var p in probes) p.enabled = false; }, () => { foreach (var p in probes) if (p) p.enabled = true; });
                yield return Stage(prefix + "15-ohne-Wolkencookie", rows, () => sun.cookie = null, () => sun.cookie = cookie);
                yield return Stage(prefix + "16-ohne-Zusatzlichter", rows, () => { foreach (var l in lights) l.enabled = false; }, () => { foreach (var l in lights) if (l) l.enabled = true; });
                yield return Stage(prefix + "17-Skalierung-75", rows, () => { pipe.renderScale = .75f; }, () => { pipe.renderScale = scale; pipe.upscalingFilter = filter; });
                yield return Stage(prefix + "18-LOD-Bias-halb", rows, () => QualitySettings.lodBias *= .5f, () => QualitySettings.lodBias *= 2f);
                yield return Measure(prefix + "19-Basis-Kontrolle", rows);
                File.WriteAllLines(Path.Combine(output, "Kosten.csv"), rows);
            }
        }
    }

    [DllImport("renderdoc.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int RENDERDOC_GetAPI(int version, out IntPtr table);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void CaptureName([MarshalAs(UnmanagedType.LPStr)] string value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Trigger();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Overlay(uint andMask, uint orMask);
    static void FreezeGpuFrame(string name, string folder)
    {
        if (RENDERDOC_GetAPI(10000, out var table) != 1) throw new Exception("RenderDoc API missing");
        T Entry<T>(int slot) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, slot * IntPtr.Size));
        Entry<Overlay>(8)(0, 0);
        Entry<CaptureName>(11)(Path.Combine(folder, name));
        Entry<Trigger>(15)();
    }

    // ---------- tree inventory ----------
    static bool IsTree(LODGroup g) => g.name.Contains("spruce") || g.name.Contains("birch") || g.name.Contains("maple");
    IEnumerator Trees()
    {
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(2232, 2187));
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        lighting.SetNight(false);
        foreach (int level in new[] { 5, 3 })
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
            fov = 58; DrivePose(road, .15f);
            yield return Settle(120);
            string preset = level == 5 ? "Ultra " : "Hoch ";
            var groups = FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude).Where(IsTree).ToArray();
            var seen = new HashSet<string>();
            var perLevel = new SortedDictionary<string, long[]>();
            float half = Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
            foreach (var g in groups)
            {
                var lods = g.GetLODs();
                string kind = g.name.Replace("(Clone)", "").Trim();
                var scale = g.transform.lossyScale;
                float world = g.size * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
                float distance = Vector3.Distance(g.transform.TransformPoint(g.localReferencePoint), eye);
                float height = world / (2 * distance * half) * QualitySettings.lodBias;
                int index = 0; while (index < lods.Length && height < lods[index].screenRelativeTransitionHeight) index++;
                if (seen.Add(kind + "/" + lods.Length + "/" + string.Join("/", lods.Select(l => l.screenRelativeTransitionHeight.ToString("F3", Inv)))))
                {
                    Debug.Log("PROBE TREE " + preset + kind + " size=" + g.size.ToString("F2", Inv) + " world=" + world.ToString("F2", Inv) + " fade=" + g.fadeMode + " lods=" + lods.Length);
                    for (int i = 0; i < lods.Length; i++)
                        foreach (var r in lods[i].renderers)
                        {
                            if (!r) continue;
                            var filter = r.GetComponent<MeshFilter>();
                            var mesh = filter ? filter.sharedMesh : null;
                            string parts = mesh ? string.Join("+", Enumerable.Range(0, mesh.subMeshCount).Select(k => (mesh.GetIndexCount(k) / 3).ToString())) : "-";
                            float limit = lods[i].screenRelativeTransitionHeight;
                            Debug.Log("PROBE TREE   LOD" + i + " height>=" + limit.ToString("F3", Inv) + " until=" + (world / (2 * half * Mathf.Max(.0001f, limit)) * QualitySettings.lodBias).ToString("F0", Inv) +
                                "m mesh=" + (mesh ? mesh.name + " v=" + mesh.vertexCount : "-") + " tris=" + parts + " shadow=" + r.shadowCastingMode +
                                " mats=" + string.Join(",", r.sharedMaterials.Select(m => m ? m.name + "[" + m.shader.name + "]" : "-")));
                        }
                }
                string key = kind + " LOD" + (index >= lods.Length ? "culled" : index.ToString());
                if (!perLevel.TryGetValue(key, out var sum)) perLevel[key] = sum = new long[4];
                sum[0]++;
                if (index < lods.Length)
                    foreach (var r in lods[index].renderers)
                    {
                        if (!r) continue;
                        var filter = r.GetComponent<MeshFilter>();
                        var mesh = filter ? filter.sharedMesh : null; if (!mesh) continue;
                        long tris = 0; for (int k = 0; k < mesh.subMeshCount; k++) tris += mesh.GetIndexCount(k) / 3;
                        if (r.isVisible) sum[1] += tris;
                        if (r.shadowCastingMode != ShadowCastingMode.Off && distance < Pipe.shadowDistance + world) { sum[2] += tris; sum[3]++; }
                    }
            }
            foreach (var p in perLevel)
                Debug.Log("PROBE TREELOD " + preset + p.Key + " groups=" + p.Value[0] + " visibleTriangles=" + p.Value[1] + " shadowTrianglesInRange=" + p.Value[2] + " shadowGroupsInRange=" + p.Value[3]);
        }
    }

    // ---------- RenderDoc frames for the per-pass GPU split ----------
    IEnumerator Frames()
    {
        string archive = Environment.GetEnvironmentVariable("NEON_FRAME_ARCHIVE");
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(2232, 2187));
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        lighting.SetNight(false);
        foreach (int level in new[] { 5, 3 })
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            fov = 58; DrivePose(road, .15f);
            yield return Settle(200);
            string name = "Waldstrasse-" + (level == 5 ? "Ultra" : "Hoch");
            LogState(name);
            Photo(name);
            FreezeGpuFrame(name, archive);
            yield return Settle(12);
        }
    }

    // ---------- candidate optimisations, measured before they are written into the game ----------
    IEnumerator Trial()
    {
        var seeds = new[] { new Vector2(-929.147f, 664.172f), new Vector2(-1267.797f, 706.67f), new Vector2(-312.61f, 2748.742f), new Vector2(2232, 2187) };
        string only = Environment.GetEnvironmentVariable("NEON_PROBE_SITES") ?? "Waldstrasse,Boulevard";
        var rows = new List<string> { "stage;wallMedianMs;gpuMedianMs;cpuMainMedianMs;wallP99Ms" };
        lighting.SetNight(false);
        for (int site = 0; site < seeds.Length; site++)
        {
            if (!only.Contains(Sites[site])) continue;
            var road = NeonExactRoadLayout.Shared.Nearest(seeds[site]);
            yield return Prepare(road.Position3D + Vector3.up * .75f);
            body.detectCollisions = false;
            foreach (int level in new[] { 5, 3 })
            {
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                fov = 58; DrivePose(road, .15f);
                yield return Settle(150);
                var pipe = Pipe;
                string prefix = Sites[site] + "-" + (level == 5 ? "Ultra" : "Hoch") + "-";
                var parts = car.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.shadowCastingMode != ShadowCastingMode.Off).ToArray();
                var modes = parts.ToDictionary(r => r, r => r.shadowCastingMode);
                float Size(Renderer r) { var s = r.bounds.size; return Mathf.Max(s.x, Mathf.Max(s.y, s.z)); }
                long Tris(Renderer r) { var f = r.GetComponent<MeshFilter>(); var m = f ? f.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh; if (!m) return 0; long t = 0; for (int k = 0; k < m.subMeshCount; k++) t += m.GetIndexCount(k) / 3; return t; }
                foreach (float limit in new[] { .15f, .3f, .5f, .8f })
                    Debug.Log("PROBE CARPARTS " + prefix + " below " + limit.ToString("F2", Inv) + "m: renderers=" + parts.Count(r => Size(r) < limit) + "/" + parts.Length +
                        " triangles=" + parts.Where(r => Size(r) < limit).Sum(Tris) + "/" + parts.Sum(Tris));
                var interiors = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && !r.forceRenderingOff && Vector3.Distance(r.bounds.center, eye) > 45 &&
                    (r.transform.root.name.StartsWith("Villa Interior") || r.transform.root.name.StartsWith("Meditation Villa") || r.transform.root.name.StartsWith("Neon tuning workshop") ||
                     r.transform.root.name.StartsWith("Fontanelles"))).ToArray();
                Debug.Log("PROBE INTERIORS " + prefix + " renderers=" + interiors.Length + " visible=" + interiors.Count(r => r.isVisible) + " triangles(visible)=" + interiors.Where(r => r.isVisible).Sum(Tris));
                float distance = pipe.shadowDistance; int cascades = pipe.shadowCascadeCount;
                Action restoreCar = () => { foreach (var p in modes) if (p.Key) p.Key.shadowCastingMode = p.Value; };
                yield return Measure(prefix + "00-Basis", rows);
                yield return Stage(prefix + "01-Auto-Kleinteile-15cm-ohne-Schatten", rows, () => { foreach (var r in parts) if (Size(r) < .15f) r.shadowCastingMode = ShadowCastingMode.Off; }, restoreCar);
                yield return Stage(prefix + "02-Auto-Kleinteile-30cm-ohne-Schatten", rows, () => { foreach (var r in parts) if (Size(r) < .3f) r.shadowCastingMode = ShadowCastingMode.Off; }, restoreCar);
                yield return Stage(prefix + "03-Auto-Kleinteile-50cm-ohne-Schatten", rows, () => { foreach (var r in parts) if (Size(r) < .5f) r.shadowCastingMode = ShadowCastingMode.Off; }, restoreCar);
                yield return Stage(prefix + "04-Auto-ganz-ohne-Schatten", rows, () => { foreach (var r in parts) r.shadowCastingMode = ShadowCastingMode.Off; }, restoreCar);
                yield return Stage(prefix + "05-Auto-unsichtbar", rows, () => { foreach (var r in parts) r.forceRenderingOff = true; }, () => { foreach (var r in parts) if (r) r.forceRenderingOff = false; });
                yield return Stage(prefix + "06-ferne-Innenraeume-aus", rows, () => { foreach (var r in interiors) r.forceRenderingOff = true; }, () => { foreach (var r in interiors) if (r) r.forceRenderingOff = false; });
                yield return Stage(prefix + "07-Schattenweite-130", rows, () => pipe.shadowDistance = Mathf.Min(distance, 130), () => pipe.shadowDistance = distance);
                yield return Stage(prefix + "08-Schattenweite-110", rows, () => pipe.shadowDistance = Mathf.Min(distance, 110), () => pipe.shadowDistance = distance);
                yield return Stage(prefix + "09-Kaskaden-3", rows, () => pipe.shadowCascadeCount = Mathf.Min(cascades, 3), () => pipe.shadowCascadeCount = cascades);
                yield return Stage(prefix + "10-ohne-Schatten", rows, () => pipe.shadowDistance = 0, () => pipe.shadowDistance = distance);
                yield return Measure(prefix + "11-Basis-Kontrolle", rows);
                File.WriteAllLines(Path.Combine(output, "Versuche.csv"), rows);
            }
        }
    }

    // ---------- dry, rain, after the rain ----------
    IEnumerator RainStory()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        lighting.SetNight(false);
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
        var right = Vector3.Cross(Vector3.up, dir);
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        yield return Stand(road.Position3D, Quaternion.LookRotation(dir), "Regenablauf");
        var pos = car.transform.position + Vector3.up * (.58f - (car.transform.position.y - road.Position3D.y));
        eye = pos + right * 5.7f - dir * 3.8f + Vector3.up * 1.72f; aim = pos + Vector3.up * .61f; fov = 46;
        var weather = NeonWeatherSystem.Instance;
        void Report(string step) => Debug.Log("PROBE RAINSTORY " + step + " rain=" + weather.CurrentRain.ToString("F2", Inv) + " visual=" + weather.SurfaceWetness.ToString("F2", Inv) +
            " grip=" + NeonWeatherSystem.Wetness.ToString("F2", Inv) + " t=" + Time.time.ToString("F0", Inv));
        IEnumerator Wait(float seconds) { float until = Time.time + seconds; while (Time.time < until) yield return end; }
        yield return Wait(4); Report("1-vor-dem-Regen"); Photo("Ablauf-1-vor-dem-Regen");
        NeonWeatherSettings.SetRain(true);
        yield return Wait(40); Report("2-im-Regen"); Photo("Ablauf-2-im-Regen");
        NeonWeatherSettings.SetRain(false);
        yield return Wait(12); Report("3-kurz-nach-dem-Regen"); Photo("Ablauf-3-kurz-nach-dem-Regen");
        yield return Wait(110); Report("4-zwei-Minuten-danach"); Photo("Ablauf-4-zwei-Minuten-danach");
        float keep = NeonWeatherSettings.AfterRainSeconds; NeonWeatherSettings.AfterRainSeconds = 30;   // fast-forward the drying
        yield return Wait(34); Report("5-abgetrocknet"); Photo("Ablauf-5-abgetrocknet");
        NeonWeatherSettings.AfterRainSeconds = keep;
    }

    // ---------- tyre spray on the wet road ----------
    IEnumerator Spray()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        lighting.SetNight(false);
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        yield return Stand(road.Position3D, Quaternion.LookRotation(dir), "Gischt");
        var weather = NeonWeatherSystem.Instance;
        var gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
        foreach (float kmh in new[] { 30f, 80f })
        {
            long allocated = 0; int peak = 0;
            for (int i = 0; i < 70; i++)
            {
                var v = car.transform.forward * (kmh / 3.6f); v.y = body.linearVelocity.y;
                body.linearVelocity = v;
                var side = Vector3.Cross(Vector3.up, car.transform.forward);
                eye = car.transform.position - car.transform.forward * 5.2f + side * 2.6f + Vector3.up * 1.5f;
                aim = car.transform.position + Vector3.up * .45f; fov = 55;
                yield return end;
                if (i >= 20) { allocated += gc.LastValue; peak = Mathf.Max(peak, weather.SprayParticles); }
            }
            Photo("Gischt-" + kmh.ToString("F0", Inv) + "-kmh");
            Debug.Log("PROBE SPRAY " + kmh.ToString("F0", Inv) + " km/h speed=" + car.SpeedKmh.ToString("F0", Inv) + " particlesPeak=" + peak + " visualWetness=" + weather.SurfaceWetness.ToString("F2", Inv) +
                " physicalWetness=" + NeonWeatherSystem.Wetness.ToString("F2", Inv) + " gcBytesPerFrame(all scripts)=" + (allocated / 50));
        }
        body.linearVelocity = Vector3.zero;
    }

    // ---------- player car inventory ----------
    IEnumerator CarParts()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        lighting.SetNight(true);   // every caster as authored
        yield return Settle(120);
        var root = car.transform;
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = null;
            if (r is MeshRenderer) { var f = r.GetComponent<MeshFilter>(); mesh = f ? f.sharedMesh : null; }
            else if (r is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
            long tris = 0; if (mesh) for (int k = 0; k < mesh.subMeshCount; k++) tris += mesh.GetIndexCount(k) / 3;
            var size = mesh ? Vector3.Scale(mesh.bounds.size, r.transform.lossyScale) : Vector3.zero;
            string path = r.name; var t = r.transform.parent; int depth = 0;
            while (t && t != root && depth++ < 5) { path = t.name + "/" + path; t = t.parent; }
            var local = root.InverseTransformPoint(r.bounds.center);
            Debug.Log("PROBE CARPART tris=" + tris + " size=" + Mathf.Max(Mathf.Abs(size.x), Mathf.Max(Mathf.Abs(size.y), Mathf.Abs(size.z))).ToString("F2", Inv) +
                " shadow=" + r.shadowCastingMode + " on=" + (r.enabled && r.gameObject.activeInHierarchy) + " type=" + r.GetType().Name + " readable=" + (mesh && mesh.isReadable) +
                " sub=" + (mesh ? mesh.subMeshCount : 0) + " center=" + local.ToString("F2") + " shader=" + (r.sharedMaterial && r.sharedMaterial.shader ? r.sharedMaterial.shader.name : "-") + " | " + path);
        }
        lighting.SetNight(false);
    }

    // ---------- night owners of the daylight optimisations ----------
    IEnumerator NightState()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        foreach (bool night in new[] { false, true, false, true })
        {
            lighting.SetNight(night);
            fov = 58; DrivePose(road, .15f);
            yield return Settle(180);
            LogState(night ? "Nacht" : "Tag");
            var standIns = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(r => r.name == "Tagesschatten").ToArray();
            var parts = car.GetComponentsInChildren<Renderer>();
            var trimmed = typeof(NeonGraphicsQuality).GetProperty("TrimmedChaseShadowRenderers", Any);
            var treeCasters = FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude).Where(IsTree).SelectMany(g => g.GetLODs()).SelectMany(l => l.renderers).Where(r => r).ToArray();
            string ssao = "";
            foreach (var f in Features())
                if (f is ScreenSpaceAmbientOcclusion)
                {
                    var settings = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", Any).GetValue(f);
                    ssao += f.name + ":Downsample=" + settings.GetType().GetField("Downsample", Any).GetValue(settings) + " ";
                }
            Debug.Log("PROBE NIGHTSTATE " + (night ? "Nacht" : "Tag") + " standIns=" + standIns.Length + " enabled=" + standIns.Count(r => r.enabled) +
                " trimmedCarParts=" + (trimmed != null ? trimmed.GetValue(null) : "-") + " carCastersOn=" + parts.Count(r => r.shadowCastingMode == ShadowCastingMode.On) +
                " carCastersOff=" + parts.Count(r => r.shadowCastingMode == ShadowCastingMode.Off) +
                " treeLodRenderers=" + treeCasters.Length + " treeLodCasting=" + treeCasters.Count(r => r.shadowCastingMode != ShadowCastingMode.Off && r.enabled) +
                " standInsInLods=" + treeCasters.Count(r => r.name == "Tagesschatten") + " ssao=" + ssao);
        }
    }

    // ---------- what is drawn at a site ----------
    IEnumerator Inventory()
    {
        var seeds = new[] { new Vector2(-929.147f, 664.172f), new Vector2(-1267.797f, 706.67f), new Vector2(-312.61f, 2748.742f), new Vector2(2232, 2187) };
        string only = Environment.GetEnvironmentVariable("NEON_PROBE_SITES") ?? "Waldstrasse";
        lighting.SetNight(false);
        for (int site = 0; site < seeds.Length; site++)
        {
            if (!only.Contains(Sites[site])) continue;
            var road = NeonExactRoadLayout.Shared.Nearest(seeds[site]);
            yield return Prepare(road.Position3D + Vector3.up * .75f);
            body.detectCollisions = false;
            foreach (int level in new[] { 5, 3 })
            {
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
                fov = 58; DrivePose(road, .15f);
                yield return Settle(150);
                var groups = new Dictionary<string, long[]>();
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                {
                    if (!r.enabled || !r.isVisible) continue;
                    Mesh mesh = null;
                    if (r is MeshRenderer) { var f = r.GetComponent<MeshFilter>(); mesh = f ? f.sharedMesh : null; }
                    else if (r is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
                    if (!mesh) continue;
                    long tris = 0; for (int k = 0; k < mesh.subMeshCount; k++) tris += mesh.GetIndexCount(k) / 3;
                    var material = r.sharedMaterial;
                    var top = r.transform; int depth = 0;
                    while (top.parent && top.parent.parent) { top = top.parent; depth++; }
                    string owner = (top.parent ? top.parent.name + "/" : "") + top.name;
                    if (owner.Length > 70) owner = owner.Substring(0, 70);
                    string key = (material && material.shader ? material.shader.name : "-") + " | " + owner + " | shadow=" + r.shadowCastingMode + " | static=" + r.isPartOfStaticBatch;
                    if (!groups.TryGetValue(key, out var sum)) groups[key] = sum = new long[3];
                    sum[0] += tris; sum[1]++; sum[2] += Vector3.Distance(r.bounds.center, eye) < 60 ? 1 : 0;
                }
                string label = Sites[site] + "-" + (level == 5 ? "Ultra" : "Hoch");
                foreach (var p in groups.OrderByDescending(p => p.Value[0]).Take(34))
                    Debug.Log("PROBE DRAWN " + label + " tris=" + p.Value[0] + " renderers=" + p.Value[1] + " within60m=" + p.Value[2] + " | " + p.Key);
            }
        }
    }

    // ---------- real stance ----------
    IEnumerator Stand(Vector3 road, Quaternion heading, string label)
    {
        var start = road + Vector3.up * .95f;
        body.isKinematic = true;
        body.position = start; body.rotation = heading;
        car.transform.SetPositionAndRotation(start, heading);
        Physics.SyncTransforms();
        body.detectCollisions = true; body.isKinematic = false;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        car.enabled = true;
        yield return Settle(300);
        var hud = car.GetComponent<PrototypeDrivingHUD>(); if (hud) hud.enabled = false;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.renderMode != RenderMode.WorldSpace) canvas.enabled = false;
        string wheels = "";
        foreach (var wheel in car.GetComponentsInChildren<WheelCollider>())
        {
            wheel.GetWorldPose(out var centre, out _);
            bool grounded = wheel.GetGroundHit(out var hit);
            wheels += " " + wheel.name + ":grounded=" + grounded + ",tyreToRoadMm=" + (grounded ? ((centre.y - wheel.radius - hit.point.y) * 1000).ToString("F0", Inv) : "-");
        }
        float lowest = float.PositiveInfinity; string lowestName = "-";
        foreach (var filter in car.GetComponentsInChildren<MeshFilter>())
        {
            bool rolling = false;
            for (var t = filter.transform; t != null && t != car.transform; t = t.parent) if (t.name.Contains("rolling pivot")) { rolling = true; break; }
            var renderer = filter.GetComponent<Renderer>();
            if (!rolling || !renderer || !renderer.enabled || !filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
            foreach (var v in filter.sharedMesh.vertices)
            {
                float y = filter.transform.TransformPoint(v).y;
                if (y < lowest) { lowest = y; lowestName = filter.name; }
            }
        }
        float ground = Physics.Raycast(car.transform.position + Vector3.up, Vector3.down, out var floor, 4f, ~0, QueryTriggerInteraction.Ignore) ? floor.point.y : float.NaN;
        Debug.Log("PROBE STANCE " + label + " " + car.name + " rootAboveRoadMm=" + ((car.transform.position.y - road.y) * 1000).ToString("F0", Inv) + " speedKmh=" + car.SpeedKmh.ToString("F1", Inv) +
            " lowestTyreVertexAboveGroundMm=" + ((lowest - ground) * 1000).ToString("F0", Inv) + " (" + lowestName + ")" + wheels);
    }

    // ---------- parameter sweep ----------
    // NEON_PROBE_SETS names a text file, one set per line:
    //   name; time=day|evening|night; level=5; measure=1; Type.Field=1,2,3; Type.Array[4]=1,2,3
    // NEON_PROBE_VIEWS: comma list of Wald, Wohnviertel, Gewerbe, Lack, Horizont, Boulevard, Fahrt.
    static object Parse(Type type, string text)
    {
        var v = text.Split(',').Select(x => float.Parse(x.Trim(), Inv)).ToArray();
        if (type == typeof(float)) return v[0];
        if (type == typeof(int)) return (int)v[0];
        if (type == typeof(bool)) return v[0] != 0;
        if (type == typeof(Vector2)) return new Vector2(v[0], v[1]);
        if (type == typeof(Vector3)) return new Vector3(v[0], v[1], v[2]);
        if (type == typeof(Vector4)) return new Vector4(v[0], v[1], v[2], v[3]);
        if (type == typeof(Color)) return new Color(v[0], v[1], v[2], v.Length > 3 ? v[3] : 1);
        throw new Exception("Unsupported field type " + type);
    }
    static void Assign(string target, string value)
    {
        var field = Field(target, out int index);
        if (index >= 0) { var array = (Array)field.GetValue(null); array.SetValue(Parse(array.GetType().GetElementType(), value), index); }
        else field.SetValue(null, Parse(field.FieldType, value));
    }
    static System.Reflection.FieldInfo Field(string target, out int index)
    {
        int dot = target.IndexOf('.');
        var type = Type.GetType(target.Substring(0, dot) + ", Assembly-CSharp", true);
        string member = target.Substring(dot + 1); index = -1;
        int bracket = member.IndexOf('[');
        if (bracket >= 0) { index = int.Parse(member.Substring(bracket + 1).TrimEnd(']')); member = member.Substring(0, bracket); }
        return type.GetField(member, Any) ?? throw new Exception("Unknown field " + target);
    }
    // Sweep sets start from the game's own values: every field a set changed is put back before the next set
    // (03.12.2026: TestAfterRain of one set made every later set wet).
    static readonly Dictionary<string, object> sweepOriginals = new Dictionary<string, object>();
    static void Remember(string target)
    {
        if (sweepOriginals.ContainsKey(target)) return;
        var field = Field(target, out int index);
        sweepOriginals[target] = index >= 0 ? ((Array)field.GetValue(null)).GetValue(index) : field.GetValue(null);
    }
    static void RestoreSweepFields()
    {
        foreach (var entry in sweepOriginals)
        {
            var field = Field(entry.Key, out int index);
            if (index >= 0) ((Array)field.GetValue(null)).SetValue(entry.Value, index); else field.SetValue(null, entry.Value);
        }
    }
    IEnumerator SetTime(string time)
    {
        // Leave and re-enter the state: every owner re-reads its parameters and the sky
        // reflection is captured again.
        lighting.SetNight(time == "day");
        yield return Settle(3);
        if (time == "evening") typeof(NeonCityLighting).GetMethod("SetEvening", Any).Invoke(lighting, null);
        else lighting.SetNight(time == "night");
        typeof(NeonDayLandscape).GetMethod("ApplyGroundGrade", Any)?.Invoke(null, null);
        typeof(NeonGraphicsQuality).GetMethod("FrameSunShadows", Any)?.Invoke(null, null);
        double limit = Time.realtimeSinceStartupAsDouble + 25;
        while (!lighting.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < limit) yield return null;
    }
    // Grafik-Paket 2 Teil B: the nearest built roadside item of the wide-crowned tree models (reflection, no game hook).
    // kind 0 = any, 1 = in leaf, 2 = in bloom; trees within 6 m of a road edge come first.
    static bool WideTree(Vector3 near, float reach, int kind, out Vector3 best)
    {
        best = default; var t = Type.GetType("NeonRoadsideDressing, Assembly-CSharp", true);
        var wideField = t.GetField("wideTree", Any); if (wideField == null) return false;
        int wide = (int)wideField.GetValue(null); if (wide < 0) return false;
        var bloomField = t.GetField("bloomTree", Any); int bloom = bloomField != null ? (int)bloomField.GetValue(null) : -1;
        var species = kind == 3 ? t.GetField("streetModels", Any)?.GetValue(null) as int[] : null;
        if (kind == 3 && species == null) return false;
        string only = Environment.GetEnvironmentVariable("NEON_PROBE_ART");
        if (species != null && int.TryParse(only, out int art) && art >= 0 && art < species.Length) species = new[] { species[art] };
        var cells = (System.Collections.IDictionary)t.GetField("cells", Any).GetValue(null);
        float bestD = float.PositiveInfinity; bool any = false;
        foreach (var cell in cells.Values)
        {
            var items = (System.Collections.IList)cell.GetType().GetField("items", Any).GetValue(cell);
            foreach (var item in items)
            {
                var it = item.GetType(); int model = (int)it.GetField("model", Any).GetValue(item);
                if (kind == 3 ? Array.IndexOf(species, model) < 0 : kind == 0 ? model != wide && model != bloom : kind == 1 ? model != wide : model != bloom) continue;
                var p = (Vector3)((Matrix4x4)it.GetField("matrix", Any).GetValue(item)).GetColumn(3);
                float d = (p - near).magnitude; if (d > reach) continue;
                var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(p.x, p.z));
                var flat = road.Position3D - p; flat.y = 0;
                if (flat.magnitude - road.Line.Width * .5f > 6f) d += 1000f;
                if (d < bestD) { bestD = d; best = p; any = true; }
            }
        }
        return any;
    }
    IEnumerator Sweep()
    {
        var sets = File.ReadAllLines(Environment.GetEnvironmentVariable("NEON_PROBE_SETS")).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray();
        var views = (Environment.GetEnvironmentVariable("NEON_PROBE_VIEWS") ?? "Wald,Wohnviertel,Gewerbe,Lack,Horizont").Split(',');
        var rows = new List<string> { "view;set;medianMs;exposure;createdGpuPrograms" };
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        lighting.SetNight(false);
        foreach (string viewName in views)
        {
            NeonExactRoadLayout.Footpoint drive = default; bool driving = false;
            if (viewName == "Wald" || viewName == "Fahrt")
            {
                var forest = NeonExactRoadLayout.Shared.Nearest(new Vector2(2232, 2187));
                yield return Prepare(forest.Position3D + Vector3.up * .75f);
                body.detectCollisions = false;
                var dir = new Vector3(forest.TangentXZ.x, 0, forest.TangentXZ.y).normalized;
                var side = Vector3.Cross(Vector3.up, dir);
                eye = forest.Position3D + dir * 8 - side * (forest.Line.Width * .5f + .75f) + Vector3.up * 2.45f;
                aim = eye + dir * 45 - side * 9 - Vector3.up * 1.7f; fov = 66;
                if (viewName == "Fahrt") { drive = forest; driving = true; fov = 58; DrivePose(drive, .15f); }
            }
            else if (viewName == "Wohnviertel" || viewName == "Gewerbe" || viewName == "Innenstadt")
            {
                var road = NeonExactRoadLayout.Shared.Nearest(viewName == "Wohnviertel" ? new Vector2(-1267.797f, 706.67f) : viewName == "Innenstadt" ? new Vector2(-300f, -200f) : new Vector2(-312.61f, 2748.742f));
                var pos = road.Position3D;
                yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
                var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
                var across = Vector3.Cross(Vector3.up, along); var direction = (along + across * .34f).normalized;
                eye = pos + across * 1.5f + Vector3.up * (viewName == "Wohnviertel" ? 3.6f : 5.2f) + direction * 6;
                aim = eye + direction * 50 - Vector3.up * 4.3f; fov = 67;
            }
            else if (viewName.StartsWith("Baum"))
            {
                // Grafik-Paket 2 Teil B: the nearest wide-crowned roadside tree (jacaranda) of a few city spots,
                // seen from its road. Baum = 16 m along the road, BaumNah = 7 m, BaumFern = 45 m, BaumAuto = chase height;
                // BaumBluete / BaumLaub = the nearest tree in bloom / in leaf (with Nah / Fern: 7 / 45 m). The eye walks along the road until it sees the crown.
                // Grafik 04.12.2026: BaumArt (Nah/Fern) = the nearest street species tree (NeonGrafikStrassenbaeume);
                // NEON_PROBE_ART = index of one species only (0 plane, 1 beech, 2 rowan, 3 aspen, 4 ginkgo).
                int kind = viewName.Contains("Bluete") ? 2 : viewName.Contains("Laub") ? 1 : viewName.Contains("Art") ? 3 : 0;
                Vector3 tree = default; bool found = false; NeonExactRoadLayout.Footpoint road = default;
                foreach (var s in (Environment.GetEnvironmentVariable("NEON_PROBE_TREE_SPOTS") ?? "-929.147:664.172;-300:-200;-850:2080;1200:1950;-1550:1220").Split(';'))
                {
                    var xy = s.Split(':'); var start = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(xy[0], Inv), float.Parse(xy[1], Inv)));
                    yield return Prepare(start.Position3D + Vector3.up * .75f); body.detectCollisions = false;
                    for (int wait = 0; wait < 900 && !found; wait++) { found = WideTree(start.Position3D, 140f, kind, out tree); if (!found) yield return null; }
                    Debug.Log("PROBE TREE spot " + s + " kind " + kind + " found=" + found + " at " + tree);
                    if (found) { road = NeonExactRoadLayout.Shared.Nearest(new Vector2(tree.x, tree.z)); break; }
                }
                if (!found) { Debug.Log("PROBE TREE none"); continue; }
                var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
                var across = tree - road.Position3D; across.y = 0; across.Normalize();
                float back = viewName.Contains("Nah") ? 7f : viewName.Contains("Fern") ? 45f : 16f;
                float height = viewName == "BaumAuto" ? 1.35f : 1.7f;
                var crown = tree + Vector3.up * 4.5f; bool clear = false;
                foreach (float sign in new[] { 1f, -1f })
                {
                    foreach (float factor in new[] { 1f, .8f, 1.25f, .65f, 1.5f })
                    {
                        var foot = NeonExactRoadLayout.Shared.Nearest(new Vector2(road.Position3D.x, road.Position3D.z) - new Vector2(along.x, along.z) * (sign * back * factor));
                        var candidate = foot.Position3D - across * 1.2f + Vector3.up * height;
                        if (!Physics.Linecast(candidate, crown, out var hit, ~0, QueryTriggerInteraction.Ignore) || (hit.point - crown).magnitude < 2.5f) { eye = candidate; clear = true; break; }
                    }
                    if (clear) break;
                }
                if (!clear) eye = road.Position3D - along * back - across * 1.2f + Vector3.up * height;
                var away = eye - tree; away.y = 0; away.Normalize();
                var parkAt = eye + away * 14f; yield return Prepare(NeonExactRoadLayout.Shared.Nearest(new Vector2(parkAt.x, parkAt.z)).Position3D + Vector3.up * .75f); body.detectCollisions = false;
                aim = tree + Vector3.up * (viewName.Contains("Nah") ? 4.8f : 3.6f); fov = viewName.Contains("Fern") ? 50 : 62;
                Debug.Log("PROBE TREE view " + viewName + " tree " + tree + " eye " + eye + " clear " + clear + " distance " + (tree - eye).magnitude.ToString("F1", Inv));
            }
            else if (viewName.StartsWith("Fassade") || viewName.StartsWith("Rasen") || viewName == "Asphalt")
            {
                // Survey 03.12.2026 (whole-game look): a building facade from its street (Fassade, FassadeInnenstadt,
                // FassadeGewerbe), the lawn beside a road from 1.2 m, the asphalt ahead from 1 m.
                var spot = viewName == "FassadeInnenstadt" || viewName.StartsWith("Rasen") ? new Vector2(-300f, -200f) : viewName == "FassadeGewerbe" ? new Vector2(-312.61f, 2748.742f) : new Vector2(-1267.797f, 706.67f);
                var road = NeonExactRoadLayout.Shared.Nearest(spot);
                yield return Prepare(road.Position3D + Vector3.up * .75f); body.detectCollisions = false;
                var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var across = Vector3.Cross(Vector3.up, along);
                if (viewName == "RasenLicht")
                {
                    // The car at the kerb, its headlights on the lawn; the camera behind it (Paket 3: lawn under lamps).
                    var parked = road.Position3D + across * (road.Line.Width * .5f - 1.6f) + Vector3.up * .75f;
                    body.position = parked; car.transform.SetPositionAndRotation(parked, Quaternion.LookRotation(across)); body.rotation = car.transform.rotation;
                    Physics.SyncTransforms();
                    eye = parked - across * 5.5f + along * 1.2f + Vector3.up * 1.6f; aim = parked + across * 14f - Vector3.up * 1.2f; fov = 62;
                }
                else if (viewName == "Rasen") { eye = road.Position3D + across * (road.Line.Width * .5f + 3.5f) + Vector3.up * 1.2f; aim = eye + across * 9f + along * 3f - Vector3.up * 1.4f; fov = 60; }
                else if (viewName == "Asphalt") { eye = road.Position3D + along * 10f - across * (road.Line.Width * .2f) + Vector3.up * 1.0f; aim = eye + along * 9f - Vector3.up * 1.0f; fov = 60; }
                else
                {
                    NeonMapUrbanLayout.Building best = null; float bestD = float.PositiveInfinity; var at = new Vector2(road.Position3D.x, road.Position3D.z);
                    foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
                    {
                        if (!b.Placed) continue; float d = (b.Center - at).sqrMagnitude;
                        if (d < bestD) { bestD = d; best = b; }
                    }
                    var shape = NeonMapBuildingPhysicalEnvelope.For(best);
                    var centre = new Vector3(shape.Center.x, road.Position3D.y, shape.Center.y);
                    var front = new Vector3(shape.Front.x, 0, shape.Front.y).normalized;
                    eye = centre + front * (shape.Size.y * .5f + 13f) + Vector3.up * 1.7f; eye.y = NeonExactMapTerrain.SurfaceHeight(eye.x, eye.z) + 1.7f;
                    aim = centre + front * (shape.Size.y * .5f) + Vector3.up * Mathf.Min(7f, shape.Height * .45f); fov = 64;
                    Debug.Log("PROBE FASSADE " + viewName + " building " + shape.Center + " size " + shape.Size + " height " + shape.Height.ToString("F1", Inv));
                    // Which renderers and shaders draw this front (whole-game review: night windows).
                    var face = centre + front * (shape.Size.y * .5f) + Vector3.up * Mathf.Min(6f, shape.Height * .4f);
                    var probeBox = new Bounds(face, new Vector3(3f, 3f, 3f));
                    int listed = 0;
                    foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    {
                        if (listed >= 12 || !r.enabled || !r.gameObject.activeInHierarchy || !r.bounds.Intersects(probeBox)) continue;
                        var shaders = new System.Text.StringBuilder();
                        foreach (var m in r.sharedMaterials) shaders.Append(m == null ? "null" : m.name + "[" + (m.shader != null ? m.shader.name : "?") + "]").Append(", ");
                        Debug.Log("PROBE FASSADE renderer " + r.name + " (" + r.GetType().Name + ") " + shaders);
                        listed++;
                    }
                }
            }
            else if (viewName == "Lack" || viewName == "Boulevard" || viewName == "AutoFront")
            {
                var refRoad = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
                var dir = new Vector3(refRoad.TangentXZ.x, 0, refRoad.TangentXZ.y).normalized;
                var right = Vector3.Cross(Vector3.up, dir);
                var pos = refRoad.Position3D + Vector3.up * .58f;
                yield return Prepare(pos);
                // The car stands on its own suspension: a frozen pose misrepresents its ride height.
                yield return Stand(refRoad.Position3D, Quaternion.LookRotation(dir), viewName);
                pos = car.transform.position + Vector3.up * (.58f - (car.transform.position.y - refRoad.Position3D.y));
                if (viewName == "Lack") { eye = pos + right * 5.7f - dir * 3.8f + Vector3.up * 1.72f; aim = pos + Vector3.up * .61f; fov = 46; }
                else if (viewName == "AutoFront") { eye = pos + dir * 6.8f + right * 1.6f + Vector3.up * 1.15f; aim = pos + Vector3.up * .55f; fov = 50; }
                else { eye = pos - dir * 5.6f + Vector3.up * 1.65f; aim = eye + Quaternion.LookRotation(dir) * Quaternion.Euler(4, 0, 0) * Vector3.forward * 15; fov = 57; }
            }
            else
            {
                var meadow = NeonExactRoadLayout.Shared.Nearest(new Vector2(1780, 2570));
                yield return Prepare(meadow.Position3D + Vector3.up * .75f);
                var ground = meadow.Position3D + new Vector3(5, 0, 14);
                ground.y = NeonExactMapTerrain.SurfaceHeight(ground.x, ground.z);
                eye = ground + Vector3.up * (5.2f + 7.5f + 18);
                aim = eye + new Vector3(47, -10, 89); fov = 68;
            }
            foreach (string line in sets)
            {
                var parts = line.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
                string time = "day"; int level = 5; bool measure = false; float waitSeconds = 0f; float lodBias = -1f; int forceRenderer = -9;
                RestoreSweepFields();
                foreach (string part in parts.Skip(1))
                {
                    int eq = part.IndexOf('=');
                    string key = part.Substring(0, eq).Trim(), value = part.Substring(eq + 1).Trim();
                    if (key == "time") time = value;
                    else if (key == "level") level = int.Parse(value);
                    else if (key == "measure") measure = value != "0";
                    else if (key == "wait") waitSeconds = float.Parse(value, Inv);
                    else if (key == "lodbias") lodBias = float.Parse(value, Inv);
                    else if (key == "renderer") forceRenderer = int.Parse(value);
                    else if (!key.StartsWith("post:")) { Remember(key); Assign(key, value); }
                }
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
                // Values the preset itself writes are set afterwards.
                foreach (string part in parts.Skip(1))
                    if (part.StartsWith("post:")) { int eq = part.IndexOf('='); Assign(part.Substring(5, eq - 5).Trim(), part.Substring(eq + 1).Trim()); }
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                yield return SetTime(time);
                if (waitSeconds > 0f) { float until = Time.time + waitSeconds; while (Time.time < until) yield return null; }
                // Headlamps as a driver has them: on from dusk, off by day.
                var lampSwitch = car.GetComponentInChildren<NeonVehicleLightingSystem>();
                if (lampSwitch && lampSwitch.FrontLightsOn != (time != "day")) lampSwitch.SetControls(false, false, false, true, false);
                if (lodBias > 0f) QualitySettings.lodBias = lodBias;
                if (forceRenderer > -9) Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().SetRenderer(forceRenderer);
                if (driving) DrivePose(drive, .15f);
                // GPU programs created while this state is on screen (warm-up check).
                var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true;
                long created = 0;
                for (int i = 0; i < 170; i++) { yield return end; created += uploads.sampleBlockCount; }
                // Steadiness with a fixed camera: does the camera or the car move, and how much of the
                // picture changes between two consecutive frames?
                {
                    var lens = Camera.main.transform; Vector3 c0 = lens.position, k0 = car.transform.position; var q0 = lens.rotation;
                    float camMove = 0, camTurn = 0, carMove = 0, fovMove = 0, fov0 = Camera.main.fieldOfView;
                    for (int i = 0; i < 40; i++)
                    {
                        yield return end;
                        camMove = Mathf.Max(camMove, (lens.position - c0).magnitude); camTurn = Mathf.Max(camTurn, Quaternion.Angle(q0, lens.rotation));
                        carMove = Mathf.Max(carMove, (car.transform.position - k0).magnitude); fovMove = Mathf.Max(fovMove, Mathf.Abs(Camera.main.fieldOfView - fov0));
                    }
                    var first = ScreenCapture.CaptureScreenshotAsTexture(); yield return end; var second = ScreenCapture.CaptureScreenshotAsTexture();
                    var pa = first.GetPixels32(); var pb = second.GetPixels32(); long sum = 0; int changed = 0, samples = 0;
                    for (int i = 0; i < pa.Length; i += 7)
                    {
                        int d = Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b);
                        sum += d; samples++; if (d > 24) changed++;
                    }
                    if (Environment.GetEnvironmentVariable("NEON_PROBE_STEADY_SAVE") == "1")
                    {
                        File.WriteAllBytes(Path.Combine(output, "Folge-" + viewName + "-" + parts[0] + "-A.png"), first.EncodeToPNG());
                        File.WriteAllBytes(Path.Combine(output, "Folge-" + viewName + "-" + parts[0] + "-B.png"), second.EncodeToPNG());
                    }
                    Destroy(first); Destroy(second);
                    Debug.Log("PROBE STEADY " + viewName + " " + parts[0] + " cameraMoveMm=" + (camMove * 1000).ToString("F2", Inv) + " cameraTurnDeg=" + camTurn.ToString("F4", Inv) +
                        " fovChange=" + fovMove.ToString("F3", Inv) + " carMoveMm=" + (carMove * 1000).ToString("F2", Inv) + " meanPixelChange=" + (sum / (float)samples).ToString("F2", Inv) +
                        " changedPixelsPercent=" + (changed * 100f / samples).ToString("F2", Inv));
                }
                var adjust = VolumeManager.instance.stack.GetComponent<ColorAdjustments>();
                string median = "";
                if (measure)
                {
                    var wall = new double[150]; double previous = Time.realtimeSinceStartupAsDouble;
                    for (int i = 0; i < wall.Length; i++) { yield return end; double now = Time.realtimeSinceStartupAsDouble; wall[i] = (now - previous) * 1000; previous = now; }
                    Array.Sort(wall); median = wall[75].ToString("F3", Inv);
                    var gpu = new List<double>(); var ft = new FrameTiming[1];
                    for (int i = 0; i < 150; i++) { yield return end; FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) gpu.Add(ft[0].gpuFrameTime); }
                    gpu.Sort(); median += "|gpu=" + (gpu.Count > 0 ? gpu[gpu.Count / 2].ToString("F3", Inv) : "-") + "|lod=" + QualitySettings.lodBias.ToString("F2", Inv);
                }
                Photo(viewName + "-" + parts[0]);
                if (Environment.GetEnvironmentVariable("NEON_PROBE_PICK") == "1") Pick(viewName + "-" + parts[0]);
                if (viewName == views[0]) LogState("Sweep " + parts[0]);
                string row = viewName + ";" + parts[0] + ";" + median + ";" + adjust.postExposure.value.ToString("F3", Inv) + ";" + created;
                rows.Add(row); Debug.Log("PROBE SWEEP " + row);
                File.WriteAllLines(Path.Combine(output, "Sweep.csv"), rows);
            }
        }
        lighting.SetNight(false);
    }

    // Grafik 03.12.2026: which renderers and materials lie under a few screen points (NEON_PROBE_PICK=1).
    void Pick(string label)
    {
        var cam = Camera.main; if (cam == null) return;
        var all = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        foreach (var vp in new[] { new Vector2(.8f, .3f), new Vector2(.9f, .12f), new Vector2(.2f, .3f), new Vector2(.5f, .45f) })
        {
            var ray = cam.ViewportPointToRay(new Vector3(vp.x, vp.y, 0));
            string hit = "-";
            if (Physics.Raycast(ray, out var info, 400f)) hit = info.collider.name + "@" + info.distance.ToString("F1", Inv);
            Vector3 p = ray.origin; bool found = false;
            for (float t = 0; t < 300f; t += .25f)
            {
                p = ray.origin + ray.direction * t;
                if (p.y <= NeonExactMapTerrain.SurfaceHeight(p.x, p.z) + .05f) { found = true; break; }
            }
            var names = new List<string>();
            if (found)
                foreach (var r in all)
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var b = r.bounds; b.Expand(.6f);
                    if (!b.Contains(p)) continue;
                    var m = r.sharedMaterial;
                    names.Add(r.name + "[" + (m ? m.name : "-") + "|" + (m && m.shader ? m.shader.name : "-") + "|" + (m && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name : "-") + "]");
                    if (names.Count > 12) break;
                }
            Debug.Log("PROBE PICK " + label + " vp=" + vp.x.ToString("F2", Inv) + "," + vp.y.ToString("F2", Inv) + " ground=" + (found ? p.ToString("F1") : "-") +
                " ray=" + hit + " renderers=" + string.Join(" ; ", names));
        }
    }

    // ---------- roadside props, evening halos, camera dynamics ----------
    static object Stat(string type, string member)
    {
        var t = Type.GetType(type + ", Assembly-CSharp");
        if (t == null) return "n/a";
        var p = t.GetProperty(member, Any); if (p != null) return p.GetValue(null);
        var g = t.GetMethod("get_" + member, Any, null, Type.EmptyTypes, null); if (g != null) return g.Invoke(null, null);
        var f = t.GetField(member, Any); return f != null ? f.GetValue(null) : "n/a";
    }
    IEnumerator Nfs()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        foreach (string site in new[] { "Gewerbe", "Wohnviertel", "Landstrasse" })
        {
            var road = NeonExactRoadLayout.Shared.Nearest(site == "Wohnviertel" ? new Vector2(-1267.797f, 706.67f) : site == "Gewerbe" ? new Vector2(-312.61f, 2748.742f) : new Vector2(2232, 2187));
            var pos = road.Position3D;
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            yield return SetTime("day");
            var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
            var across = Vector3.Cross(Vector3.up, along); var direction = (along + across * .34f).normalized;
            eye = pos + across * 1.5f + Vector3.up * (site == "Wohnviertel" ? 3.6f : 5.2f) + direction * 6;
            aim = eye + direction * 50 - Vector3.up * 4.3f; fov = 67;
            long created = 0; int waited = 0;
            for (; waited < 600; waited++)
            {
                yield return end; created += uploads.sampleBlockCount;
                if (waited > 150 && !(Stat("NeonRoadsideDressing", "Busy") is bool busy && busy)) break;
            }
            yield return Settle(20);
            Photo("Rand-" + site);
            Debug.Log("PROBE ROADSIDE " + site + " placed=" + Stat("NeonRoadsideDressing", "PlacedItems") + " visible=" + Stat("NeonRoadsideDressing", "VisibleInstances") +
                " draws=" + Stat("NeonRoadsideDressing", "DrawCalls") + " triangles=" + Stat("NeonRoadsideDressing", "SubmittedTriangles") + " cells=" + Stat("NeonRoadsideDressing", "ReadyCells") +
                " waitedFrames=" + waited + " newPrograms=" + created);
            // Along the road at eye height, as it passes the driver.
            eye = pos + Vector3.up * 1.55f - along * 6f; aim = eye + along * 60 - Vector3.up * 1.2f; fov = 62;
            yield return Settle(15); Photo("Rand-" + site + "-Fahrbahn");
            eye = pos + Vector3.up * 1.55f + along * 6f; aim = eye - along * 60 - Vector3.up * 1.2f;
            yield return Settle(15); Photo("Rand-" + site + "-Fahrbahn-zurueck");
            var dressing = Type.GetType("NeonRoadsideDressing, Assembly-CSharp");
            var nearest = dressing?.GetMethod("Nearest", Any);
            if (nearest != null)
            {
                Debug.Log("PROBE CENSUS " + site + " " + dressing.GetMethod("Census", Any).Invoke(null, null));
                string[] kinds = { "Leitplanke", "Parkfahrzeug", "Mast", "Leitpfosten", "Poller" };
                for (int kind = 0; kind < kinds.Length; kind++)
                {
                    var found = new object[] { kind, pos, null, null };
                    if (!(bool)nearest.Invoke(null, found) || ((Vector3)found[2] - pos).magnitude > 150) continue;
                    var at = (Vector3)found[2]; var road2 = NeonExactRoadLayout.Shared.Nearest(new Vector2(at.x, at.z));
                    var toRoad = road2.Position3D - at; toRoad.y = 0; float gap = toRoad.magnitude; toRoad = toRoad.normalized;
                    var along2 = new Vector3(road2.TangentXZ.x, 0, road2.TangentXZ.y).normalized;
                    eye = at + toRoad * Mathf.Min(gap, 6.5f) + along2 * 7f + Vector3.up * 1.7f; aim = at + Vector3.up * (kind == 2 ? 3.5f : .6f); fov = kind == 2 ? 70 : 55;
                    yield return Settle(12); Photo("Nah-" + site + "-" + kinds[kind]);
                    Debug.Log("PROBE NEAR " + site + " " + kinds[kind] + " at=" + at.ToString("F1") + " roadGap=" + gap.ToString("F1", Inv) + " halfCorridor=" + road2.Segment.HalfCorridorWidth.ToString("F1", Inv));
                }
            }
        }
        // Blue hour on the Boulevard: standing car, then wet road, then a run at speed.
        var refRoad = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(refRoad.TangentXZ.x, 0, refRoad.TangentXZ.y).normalized;
        yield return Prepare(refRoad.Position3D + Vector3.up * .58f);
        yield return Stand(refRoad.Position3D, Quaternion.LookRotation(dir), "NFS-Boulevard");
        yield return SetTime("evening");
        var lamps = car.GetComponentInChildren<NeonVehicleLightingSystem>();
        if (lamps && !lamps.FrontLightsOn) lamps.SetControls(false, false, false, true, false);
        var p0 = car.transform.position;
        eye = p0 - dir * 5.9f + Vector3.up * 1.2f; aim = eye + Quaternion.LookRotation(dir) * Quaternion.Euler(4, 0, 0) * Vector3.forward * 15; fov = 57;
        long programs = 0;
        for (int i = 0; i < 120; i++) { yield return end; programs += uploads.sampleBlockCount; }
        Photo("Abend-Boulevard-Stand");
        Debug.Log("PROBE HALOS dry quads=" + Stat("NeonLightHalos", "Quads") + " frontLights=" + (lamps ? lamps.FrontLightsOn.ToString() : "-") + " lampSources=" + NeonLampGlare.ActiveSourceCount + " newPrograms=" + programs);
        Assign("NeonWeatherSettings.TestAfterRain", "1"); programs = 0;
        for (int i = 0; i < 260; i++) { yield return end; programs += uploads.sampleBlockCount; }
        Photo("Abend-Boulevard-Nass");
        Debug.Log("PROBE HALOS wet quads=" + Stat("NeonLightHalos", "Quads") + " wetness=" + NeonWeatherSystem.Instance.SurfaceWetness.ToString("F2", Inv) + " newPrograms=" + programs);
        Assign("NeonWeatherSettings.TestAfterRain", "0");
        yield return Settle(200);
        // The game's own chase camera at 200 km/h: first without, then with the new dynamics.
        var chase = view; var follow = chase.GetComponent<PrototypeFollowCamera>();
        var dynamics = typeof(PrototypeFollowCamera).GetField("Dynamics", Any);
        view = null; follow.enabled = true;
        var halos = Type.GetType("NeonLightHalos, Assembly-CSharp")?.GetField("Enabled", Any);
        var heading = car.transform.rotation;
        foreach (bool on in dynamics != null ? new[] { false, true } : new[] { true })
        {
            // Both runs start at the same spot, so the two photos show the same stretch:
            // first as before this pass (no halos, old lens), then with both.
            if (dynamics != null) dynamics.SetValue(null, on);
            halos?.SetValue(null, on);
            body.position = p0; body.rotation = heading; car.transform.SetPositionAndRotation(p0, heading);
            body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
            float until = Time.time + 1.6f;
            while (Time.time < until)
            {
                var v = car.transform.forward * (200f / 3.6f); v.y = body.linearVelocity.y; body.linearVelocity = v;
                yield return end;
            }
            Debug.Log("PROBE CAMERA dynamics=" + (dynamics != null ? on.ToString() : "n/a") + " kmh=" + car.SpeedKmh.ToString("F0", Inv) + " fov=" + chase.fieldOfView.ToString("F2", Inv) +
                " movedMetres=" + (car.transform.position - p0).magnitude.ToString("F0", Inv));
            Photo(on ? "Abend-Boulevard-Fahrt" : "Abend-Boulevard-Fahrt-ohne");
        }
        body.linearVelocity = Vector3.zero; follow.enabled = false; view = chase;
        yield return Settle(5);
    }

    // ---------- action effects: braking, backfire, wet hiss, enclosure ----------
    // Holds the pedals after the controller has read the keyboard, so the real brake
    // system, tyre marks, smoke and the disc temperature model run as in play.
    [DefaultExecutionOrder(1000)]
    sealed class PedalHold : MonoBehaviour
    {
        public PrototypeCarController car; public bool brake, handbrake;
        static readonly FieldInfo Braking = typeof(PrototypeCarController).GetField("braking", Any), Hand = typeof(PrototypeCarController).GetField("handbraking", Any),
            Scale = typeof(PrototypeCarController).GetField("brakePedalScale", Any), Throttle = typeof(PrototypeCarController).GetField("throttle", Any);
        void Update()
        {
            if (!car || !(brake || handbrake)) return;
            Throttle.SetValue(car, 0f); Braking.SetValue(car, brake); Hand.SetValue(car, handbrake); Scale.SetValue(car, 1f);
        }
    }
    IEnumerator Action()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true;
        var fx = Type.GetType("NeonActionFx, Assembly-CSharp");
        var enabled = fx?.GetField("Enabled", Any);
        var refRoad = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(refRoad.TangentXZ.x, 0, refRoad.TangentXZ.y).normalized;
        yield return Prepare(refRoad.Position3D + Vector3.up * .58f);
        yield return Stand(refRoad.Position3D, Quaternion.LookRotation(dir), "Action");
        yield return SetTime("day");
        var hold = gameObject.AddComponent<PedalHold>(); hold.car = car;
        var tyres = car.GetComponent<NeonTyreEffects>();
        var p0 = car.transform.position; var heading = car.transform.rotation;
        var rows = new List<string> { "run;medianMs;frames;peakDisc;markSegments;smokeParticles;newPrograms" };
        foreach (int level in new[] { 5, 3 })
        foreach (bool on in enabled != null ? new[] { false, true } : new[] { true })
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            enabled?.SetValue(null, on);
            hold.brake = hold.handbrake = false;
            body.position = p0; body.rotation = heading; car.transform.SetPositionAndRotation(p0, heading);
            body.angularVelocity = Vector3.zero; body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
            yield return Settle(40);
            // Run up to 200 km/h, then stand on the brake with the handbrake pulled.
            float until = Time.time + .9f;
            while (Time.time < until)
            {
                var v = car.transform.forward * (200f / 3.6f); v.y = body.linearVelocity.y; body.linearVelocity = v;
                View(level == 5 && on); yield return end;
            }
            hold.brake = hold.handbrake = true;
            var times = new List<double>(); double previous = Time.realtimeSinceStartupAsDouble; long programs = 0; float peak = 0; int shot = 0;
            float started = Time.time;
            while (Time.time < started + 3.2f && (car.SpeedKmh > 6f || Time.time < started + 1f))
            {
                View(level == 5 && on); yield return end;
                double now = Time.realtimeSinceStartupAsDouble; times.Add((now - previous) * 1000); previous = now; programs += uploads.sampleBlockCount;
                peak = Mathf.Max(peak, Convert.ToSingle(Stat("NeonActionFx", "PeakDisc") is float f ? f : 0f));
                if (level == 5 && on && shot < 3 && Time.time > started + 1.5f + shot * .5f)
                { Photo("Bremsung-" + (++shot)); Debug.Log("PROBE BRAKE SHOT " + shot + " kmh=" + car.SpeedKmh.ToString("F0", Inv) + " disc=" + Stat("NeonActionFx", "PeakDisc")); }
            }
            times.Sort();
            string row = (level == 5 ? "Ultra" : "Hoch") + (on ? "-mit" : "-ohne") + ";" + times[times.Count / 2].ToString("F2", Inv) + ";" + times.Count + ";" + peak.ToString("F2", Inv) + ";" +
                (tyres ? tyres.ActiveMarkSegments : -1) + ";" + (tyres ? tyres.LiveParticles : -1) + ";" + programs;
            rows.Add(row); Debug.Log("PROBE ACTION " + row);
            hold.brake = hold.handbrake = false;
        }
        File.WriteAllLines(Path.Combine(output, "Action.csv"), rows);
        enabled?.SetValue(null, true);
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        // Cooling in the air stream, then the wet-road hiss and the enclosure reading.
        body.position = p0; body.rotation = heading; car.transform.SetPositionAndRotation(p0, heading); Physics.SyncTransforms();
        Assign("NeonWeatherSettings.TestAfterRain", "1");
        float coolFrom = Convert.ToSingle(Stat("NeonActionFx", "PeakDisc") is float c0 ? c0 : 0f); float t0 = Time.time, hissPeak = 0, enclosurePeak = 0;
        while (Time.time < t0 + 3f)
        {
            var v = car.transform.forward * (120f / 3.6f); v.y = body.linearVelocity.y; body.linearVelocity = v;
            View(false); yield return end;
            hissPeak = Mathf.Max(hissPeak, Convert.ToSingle(Stat("NeonActionFx", "WetHiss") is float h ? h : 0f));
            enclosurePeak = Mathf.Max(enclosurePeak, Convert.ToSingle(Stat("NeonActionFx", "Enclosure") is float e ? e : 0f));
        }
        var tunnel = FindAnyObjectByType<NeonAutobahnEnvironment>();
        Debug.Log("PROBE ACTION disc after 3 s at 120 km/h: " + coolFrom.ToString("F2", Inv) + " -> " + Stat("NeonActionFx", "PeakDisc") + " wetHissPeak=" + hissPeak.ToString("F3", Inv) +
            " enclosurePeak=" + enclosurePeak.ToString("F2", Inv) + " reverbOwners=" + Stat("NeonActionFx", "ReverbOwners") + " spray=" + NeonWeatherSystem.Instance.SprayParticles);
        Assign("NeonWeatherSettings.TestAfterRain", "0");
        body.linearVelocity = Vector3.zero;
        // Backfire in the blue hour, seen from behind.
        body.position = p0; body.rotation = heading; car.transform.SetPositionAndRotation(p0, heading); Physics.SyncTransforms();
        yield return SetTime("evening");
        yield return Settle(120);
        var pops = car.GetComponent<M4ExhaustBubbles>();
        var emit = typeof(M4ExhaustBubbles).GetMethod("EmitFlame", Any); var strength = typeof(M4ExhaustBubbles).GetField("flameStrength", Any);
        var glow = typeof(M4ExhaustBubbles).GetField("flameLight", Any);
        var back = car.transform.position;
        // The car root sits about 0.9 m above the road: a low view on bumper and tailpipes.
        eye = back - dir * 5.3f - Vector3.up * .32f + Vector3.Cross(Vector3.up, dir) * 1.0f; aim = back - dir * 2.35f - Vector3.up * .58f; fov = 34;
        yield return Settle(10);
        for (int i = 1; i <= 3 && pops && emit != null; i++)
        {
            strength?.SetValue(pops, 1f); long programs = 0;
            // The game builds the flame emitters on the first pop; do the same here.
            if (typeof(M4ExhaustBubbles).GetField("flames", Any).GetValue(pops) == null)
            {
                var selection = car.GetComponent<VillaVehicleSelection>();
                typeof(M4ExhaustBubbles).GetMethod("CreateFlames", Any).Invoke(pops, new object[] { selection != null ? selection.ActiveVehicleId : "bmw" });
            }
            emit.Invoke(pops, null);
            yield return end; programs += uploads.sampleBlockCount;
            var lamp = glow?.GetValue(pops) as Light;
            Photo("Backfire-" + i);
            Debug.Log("PROBE BACKFIRE " + i + " lightOn=" + (lamp && lamp.enabled) + " intensity=" + (lamp ? lamp.intensity.ToString("F2", Inv) : "-") + " newPrograms=" + programs);
            float lit = Time.time; int frames = 0;
            while (lamp && lamp.enabled && frames < 30) { yield return end; frames++; }
            Debug.Log("PROBE BACKFIRE " + i + " lightSeconds=" + (Time.time - lit).ToString("F3", Inv) + " frames=" + frames);
            yield return Settle(45);
        }
        Destroy(hold);
    }
    // Low three-quarter view on the braking car: front wheel, discs and the marks behind it.
    void View(bool close)
    {
        // The pose is set before the physics step of the frame it is rendered in: lead by one frame of travel.
        var t = car.transform; var p = t.position + body.linearVelocity * Time.smoothDeltaTime;
        eye = p + t.forward * 6.2f + t.right * 3.1f + Vector3.up * .55f;
        aim = p + t.forward * 1.1f + Vector3.up * .18f; fov = close ? 34 : 44;
    }

    // ---------- city sprint from the start line to the result and back to free driving ----------
    IEnumerator Event()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true; long programs = 0;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        var asm = typeof(PrototypeCarController).Assembly;
        var dataType = asm.GetType("NeonCitySprintData"); var sprintType = asm.GetType("NeonCitySprintController");
        var book = dataType.GetProperty("Current", Any).GetValue(null);
        var routes = (Array)book.GetType().GetField("routes").GetValue(book);
        object route = null; foreach (var r in routes) if ((string)r.GetType().GetField("id").GetValue(r) == (Environment.GetEnvironmentVariable("NEON_PROBE_ROUTE") ?? "ostachsenlauf")) route = r;
        var rt = route.GetType(); var at = rt.GetMethod("At", Any); float length = (float)rt.GetProperty("Length", Any).GetValue(route);
        Vector2 staging = (Vector2)rt.GetProperty("Staging", Any).GetValue(route);
        Vector3 Pose(float s, out Quaternion heading)
        {
            var args = new object[] { s, null }; Vector2 p = (Vector2)at.Invoke(route, args); Vector2 f = (Vector2)args[1];
            heading = Quaternion.LookRotation(new Vector3(f.x, 0, f.y));
            return new Vector3(p.x, NeonExactMapTerrain.RoadReferenceHeight(p.x, p.y) + .62f, p.y);
        }
        var start = Pose(0, out var startHeading); var stage = new Vector3(staging.x, start.y, staging.y);
        yield return Prepare(stage + Vector3.up * .3f);
        yield return SetTime("evening");
        var sprint = car.GetComponent(sprintType) as MonoBehaviour;
        if (!sprint) throw new Exception("Sprint controller missing on the player car");
        string State() => "active=" + sprintType.GetProperty("IsActive", Any).GetValue(sprint) + " hud=" + sprintType.GetProperty("HudLevel", Any).GetValue(sprint) +
            " markers=" + Stat("NeonEventGuide", "StartMarkers") + " guideGates=" + Stat("NeonEventGuide", "GuideGates") + " offersRestart=" + (sprintType.GetProperty("OffersRestart", Any)?.GetValue(sprint) ?? "n/a");
        body.isKinematic = true; car.enabled = true;
        body.position = stage; body.rotation = startHeading; car.transform.SetPositionAndRotation(stage, startHeading); Physics.SyncTransforms();
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (canvas.renderMode != RenderMode.WorldSpace) canvas.enabled = true;
        var hud = car.GetComponent<PrototypeDrivingHUD>(); if (hud) hud.enabled = true;
        // Approach view: the start marker from 45 m away, then the car on the line with the start prompt.
        var dir = startHeading * Vector3.forward;
        eye = stage - dir * 45f + Vector3.up * 2.2f + Vector3.Cross(Vector3.up, dir) * 2.5f; aim = stage + Vector3.up * 3f; fov = 55;
        for (int i = 0; i < 90; i++) { yield return end; programs += uploads.sampleBlockCount; }
        Photo("Event-Startmarker"); Debug.Log("PROBE EVENT approach " + State());
        var chase = view; var follow = chase.GetComponent<PrototypeFollowCamera>(); view = null; follow.enabled = true; follow.PrepareAfterWorldLoad();
        yield return Settle(60);
        Photo("Event-Startlinie"); Debug.Log("PROBE EVENT on the line " + State());
        bool started = (bool)sprintType.GetMethod("StartRoute", Any).Invoke(sprint, new object[] { route, false });
        Debug.Log("PROBE EVENT start accepted=" + started + " " + State());
        // Drive the route at 150 km/h; the controller's own timing reads the body position.
        float s = -14f; int shot = 0; float began = Time.time;
        while (s < length + 25f && Time.time < began + 90f)
        {
            s += 41.7f * Time.deltaTime;
            var p = Pose(Mathf.Clamp(s, 0f, length), out var h); if (s < 0) p = Vector3.Lerp(stage, start, 1f + s / 14f); if (s > length) p += h * Vector3.forward * (s - length);
            body.position = p; body.rotation = h; car.transform.SetPositionAndRotation(p, h);
            yield return end; programs += uploads.sampleBlockCount;
            if (shot == 0 && s > length * .34f) { shot = 1; Photo("Event-Checkpoint"); Debug.Log("PROBE EVENT running s=" + s.ToString("F0", Inv) + " " + State()); }
        }
        Debug.Log("PROBE EVENT after the line " + State() + " seconds=" + (Time.time - began).ToString("F1", Inv));
        yield return Settle(25);
        Photo("Event-Ziel"); Debug.Log("PROBE EVENT result shown " + State());
        // "Nochmal fahren": back to the start through the loading gate and into the next attempt.
        var again = sprintType.GetMethod("Again", Any);
        if (again != null && (bool)sprintType.GetProperty("OffersRestart", Any).GetValue(sprint))
        {
            float asked = Time.realtimeSinceStartup;
            sprint.StartCoroutine((IEnumerator)again.Invoke(sprint, new object[] { route }));
            yield return null;
            while ((bool)sprintType.GetProperty("Restarting", Any).GetValue(sprint) && Time.realtimeSinceStartup < asked + 60f) yield return null;
            yield return Settle(30);
            Debug.Log("PROBE EVENT restart seconds=" + (Time.realtimeSinceStartup - asked).ToString("F1", Inv) + " distanceToStaging=" +
                new Vector2(body.position.x - staging.x, body.position.z - staging.y).magnitude.ToString("F1", Inv) + " loading=" + NeonWorldLoading.IsLoading + " " + State());
            Photo("Event-Neustart");
        }
        // Abort: everything of the event has to be gone.
        sprintType.GetMethod("End", Any).Invoke(sprint, new object[] { false });
        yield return Settle(20);
        var gate = sprintType.GetField("gate", Any).GetValue(sprint) as GameObject;
        Debug.Log("PROBE EVENT aborted gateVisible=" + (gate && gate.activeSelf) + " " + State());
        yield return Settle(330);
        Debug.Log("PROBE EVENT free driving " + State() + " newPrograms=" + programs);
        follow.enabled = false; view = chase;
    }

    // ---------- world map atlas: per district, from the game's own map data ----------
    IEnumerator Atlas()
    {
        var plan = NeonMasterPlan.Load(); var roads = NeonExactRoadLayout.Shared; var mask = NeonMapGrassMask.Prepare();
        var fixtures = NeonMapStreetFurniturePlan.Prepare().Fixtures; var layout = NeonMapUrbanLayout.Shared;
        var reserves = Type.GetType("NeonDestinations, Assembly-CSharp").GetMethod("Reserves", Any);
        var reserveArgs = new object[3];
        bool Reserved(Vector2 q) { reserveArgs[0] = q.x; reserveArgs[1] = q.y; reserveArgs[2] = 1f; return (bool)reserves.Invoke(null, reserveArgs); }
        var bins = new Dictionary<Vector2Int, List<Vector2>>();
        foreach (var f in fixtures) { var k = new Vector2Int(Mathf.FloorToInt(f.Foot.x / 64f), Mathf.FloorToInt(f.Foot.z / 64f)); if (!bins.TryGetValue(k, out var l)) bins.Add(k, l = new List<Vector2>()); l.Add(new Vector2(f.Foot.x, f.Foot.z)); }
        bool Lit(Vector2 p, float reach)
        {
            var k = new Vector2Int(Mathf.FloorToInt(p.x / 64f), Mathf.FloorToInt(p.y / 64f));
            for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++) if (bins.TryGetValue(k + new Vector2Int(x, z), out var l)) foreach (var q in l) if ((q - p).sqrMagnitude < reach * reach) return true;
            return false;
        }
        var rows = new Dictionary<string, double[]>(); // mainKm, otherKm, lamps, darkStations, stations, freeVerge, verge, buildings
        double[] Row(string name) { if (!rows.TryGetValue(name, out var r)) rows.Add(name, r = new double[8]); return r; }
        var longest = new Dictionary<string, float>();
        foreach (var line in roads.Lines)
        {
            if (line.Class == NeonMasterPlan.RoadClass.Motorway || line.Class == NeonMasterPlan.RoadClass.Track) continue;
            bool main = line.Class == NeonMasterPlan.RoadClass.Main || line.Class == NeonMasterPlan.RoadClass.Minor;
            float dark = 0;
            for (int i = 0; i + 1 < line.PointCount; i++)
            {
                Vector2 a = line.PointsXZ[i], b = line.PointsXZ[i + 1]; float len = (b - a).magnitude; if (len < .01f) continue;
                string name = plan.AreaName((a + b) * .5f); var row = Row(name);
                if (main) row[0] += len / 1000.0; else row[1] += len / 1000.0;
                if (!main) continue;
                var dir = (b - a) / len; var normal = new Vector2(-dir.y, dir.x);
                float half = roads.TryNearest((a + b) * .5f, out var fp) ? fp.Segment.HalfCorridorWidth : line.Width * .5f + 2f;
                for (float t = 0; t < len; t += 10f)
                {
                    var p = a + dir * t; row[4]++;
                    if (!Lit(p, 27f)) { row[3]++; dark += 10f; } else { if (dark > 0 && (!longest.TryGetValue(name, out var best) || dark > best)) longest[name] = dark; dark = 0; }
                    foreach (int side in new[] { -1, 1 })
                    {
                        var q = p + normal * side * (half + 2.5f); row[6]++;
                        if (mask.Clear(q, .6f) && !Reserved(q)) row[5]++;
                    }
                }
            }
            if (dark > 0) { string end = plan.AreaName(line.PointsXZ[line.PointCount - 1]); if (!longest.TryGetValue(end, out var e2) || dark > e2) longest[end] = dark; }
            yield return null;
        }
        foreach (var f in fixtures) Row(plan.AreaName(new Vector2(f.Foot.x, f.Foot.z)))[2]++;
        foreach (var b in layout.Buildings) if (b.Placed) Row(plan.AreaName(b.Center))[7]++;
        var lines = new List<string> { "district;profile;mainMinorKm;otherKm;lamps;lampsPerMainKm;darkSharePercent;longestDarkM;freeVergePercent;buildings;buildingsPerKm" };
        foreach (var pair in rows.OrderByDescending(p => p.Value[0] + p.Value[1]))
        {
            var r = pair.Value; if (r[0] + r[1] < .2) continue;
            var profileAt = Type.GetType("NeonRoadsideDressing, Assembly-CSharp")?.GetMethod("ProfileAt", Any);
            string profile;
            Vector2 probe = default; bool found = false;
            foreach (var line in roads.Lines) { if (found) break; foreach (var pt in line.PointsXZ) if (plan.AreaName(pt) == pair.Key && roads.IsUrban(pt)) { probe = pt; found = true; break; } }
            profile = profileAt == null ? "n/a" : found ? profileAt.Invoke(null, new object[] { probe, true }).ToString() : "Outskirts";
            longest.TryGetValue(pair.Key, out float lg);
            lines.Add(string.Join(";", pair.Key, profile, r[0].ToString("F1", Inv), r[1].ToString("F1", Inv), r[2].ToString("F0", Inv), (r[2] / Math.Max(.1, r[0] + r[1])).ToString("F1", Inv),
                (r[3] * 100 / Math.Max(1, r[4])).ToString("F0", Inv), lg.ToString("F0", Inv), (r[5] * 100 / Math.Max(1, r[6])).ToString("F0", Inv), r[7].ToString("F0", Inv), (r[7] / Math.Max(.1, r[0] + r[1])).ToString("F1", Inv)));
        }
        File.WriteAllLines(Path.Combine(output, "Atlas.csv"), lines);
        foreach (var l in lines) Debug.Log("PROBE ATLAS " + l);
    }
    // Ground views and one overview along the axis where the districts changed most.
    IEnumerator City()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true; long programs = 0;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "Innenstadt:-929.147:664.172;Gewerbe:-312.61:2748.742;Wohnviertel:-1267.797:706.67").Split(';');
        foreach (string spot in spots)
        {
            var parts = spot.Split(':'); string name = parts[0];
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            var pos = road.Position3D; var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var across = Vector3.Cross(Vector3.up, along);
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            yield return SetTime("day");
            long created = 0; int waited = 0;
            for (; waited < 700; waited++) { yield return end; created += uploads.sampleBlockCount; if (waited > 200 && !(Stat("NeonRoadsideDressing", "Busy") is bool busy && busy)) break; }
            programs += created;
            eye = pos + Vector3.up * 1.6f - along * 8f + across * 1.5f; aim = eye + along * 60 - Vector3.up * 1.1f; fov = 62;
            yield return Settle(20); Photo("Stadt-" + name + "-Strasse");
            eye = pos + Vector3.up * 38f - along * 70f + across * 18f; aim = pos + along * 90f; fov = 58;
            yield return Settle(30); Photo("Stadt-" + name + "-Uebersicht");
            yield return SetTime("night");
            var nightLamps = car.GetComponentInChildren<NeonVehicleLightingSystem>();
            if (nightLamps && !nightLamps.FrontLightsOn) nightLamps.SetControls(false, false, false, true, false);
            eye = pos + Vector3.up * 1.6f - along * 8f + across * 1.5f; aim = eye + along * 60 - Vector3.up * 1.1f; fov = 62;
            yield return Settle(60); Photo("Stadt-" + name + "-Nacht");
            var audit = Type.GetType("NeonRoadsideDressing, Assembly-CSharp")?.GetMethod("Audit", Any);
            if (audit != null) Debug.Log("PROBE AUDIT " + name + " " + audit.Invoke(null, null));
            Debug.Log("PROBE CITY " + name + " placed=" + Stat("NeonRoadsideDressing", "PlacedItems") + " gapLamps=" + Stat("NeonRoadsideDressing", "GapLamps") + " visible=" + Stat("NeonRoadsideDressing", "VisibleInstances") +
                " triangles=" + Stat("NeonRoadsideDressing", "SubmittedTriangles") + " draws=" + Stat("NeonRoadsideDressing", "DrawCalls") + " newPrograms=" + created);
        }
    }

    // ---------- drives ----------
    static readonly string[] Sites = { "Boulevard", "Wohnviertel", "Gewerbe", "Waldstrasse" };
    IEnumerator Drives()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram");
        uploads.enabled = true;
        var counters = new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Shadow Casters Count" }
            .Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Render, n)).ToArray();
        var seeds = new[] { new Vector2(-929.147f, 664.172f), new Vector2(-1267.797f, 706.67f), new Vector2(-312.61f, 2748.742f), new Vector2(2232, 2187) };
        var rows = new List<string> { "drive;medianMs;p95Ms;gpuMedianMs;cpuMainMedianMs;cpuRenderMedianMs;uploads;drawCalls;batches;setPass;triangles;shadowCasters;exposure;sysMB;gfxMB;totalUsedMB;totalReservedMB;monoMB;scale;adaptStep;rendererLod" };
        var memory = new[] { "System Used Memory", "Gfx Used Memory", "Total Used Memory", "Total Reserved Memory", "GC Used Memory" }
            .Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Memory, n)).ToArray();
        var levels = (Environment.GetEnvironmentVariable("NEON_PROBE_LEVELS") ?? "3").Split(',').Select(int.Parse).ToArray();
        long unexpected = 0;
        string only = Environment.GetEnvironmentVariable("NEON_PROBE_SITES");
        var setEvening = typeof(NeonCityLighting).GetMethod("SetEvening", Any);
        foreach (string time in (Environment.GetEnvironmentVariable("NEON_PROBE_TIMES") ?? "Tag,Abend,Nacht").Split(','))
        for (int site = 0; site < seeds.Length; site++)
        {
            if (time == "Abend" && setEvening == null) continue;
            if (!string.IsNullOrEmpty(only) && !only.Contains(Sites[site])) continue;
            var road = NeonExactRoadLayout.Shared.Nearest(seeds[site]);
            yield return Prepare(road.Position3D + Vector3.up * .75f);
            body.detectCollisions = false;
            if (time == "Abend") setEvening.Invoke(lighting, null); else lighting.SetNight(time == "Nacht");
            foreach (int level in levels)
            {
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                var pipe = Pipe;
                string key = Sites[site] + "-L" + level + "-" + time;
                var times = new double[360]; var gpu = new List<double>(); var cpu = new List<double>(); var render = new List<double>();
                var sums = new double[counters.Length];
                long count = 0; double previous = 0; fov = 58;
                for (int i = -100; i < 360; i++)
                {
                    DrivePose(road, Mathf.Max(i, 0) / 359f);
                    yield return end;
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (i >= 0)
                    {
                        times[i] = (now - previous) * 1000;
                        int programs = uploads.sampleBlockCount; count += programs;
                        if (programs > 0) Debug.Log("PROBE UPLOAD " + key + " frame=" + i + " count=" + programs);
                        FrameTimingManager.CaptureFrameTimings();
                        if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                        {
                            if (timing[0].gpuFrameTime > 0) gpu.Add(timing[0].gpuFrameTime);
                            if (timing[0].cpuMainThreadFrameTime > 0) cpu.Add(timing[0].cpuMainThreadFrameTime);
                            if (timing[0].cpuRenderThreadFrameTime > 0) render.Add(timing[0].cpuRenderThreadFrameTime);
                        }
                        for (int k = 0; k < counters.Length; k++) sums[k] += counters[k].LastValue;
                    }
                    previous = now;
                }
                File.WriteAllLines(Path.Combine(output, key + ".csv"), times.Select(x => x.ToString("F4", Inv)));
                Array.Sort(times); gpu.Sort(); cpu.Sort(); render.Sort();
                string Median(List<double> v) => v.Count > 0 ? v[v.Count / 2].ToString("F3", Inv) : "-1";
                var adjust = VolumeManager.instance.stack.GetComponent<ColorAdjustments>();
                string row = key + ";" + ((times[179] + times[180]) * .5).ToString("F3", Inv) + ";" + times[342].ToString("F3", Inv) + ";" + Median(gpu) + ";" + Median(cpu) + ";" + Median(render) + ";" + count + ";" +
                    string.Join(";", sums.Select(v => (v / 360).ToString("F0", Inv))) + ";" + adjust.postExposure.value.ToString("F3", Inv) +
                    string.Concat(memory.Select(m => ";" + (m.Valid ? (m.LastValue / 1048576.0).ToString("F0", Inv) : "-"))) + ";" + Pipe.renderScale.ToString("F2", Inv) + ";" + typeof(NeonGraphicsPresentation).GetProperty("AdaptiveStep", Any)?.GetValue(null) + ";" + Camera.main.GetUniversalAdditionalCameraData().scriptableRenderer.GetType().Name + "/" + QualitySettings.lodBias.ToString("F2", Inv);
                rows.Add(row);
                if (Environment.GetEnvironmentVariable("NEON_PROBE_PHOTOS") == "1") Photo(key);
                Debug.Log("PROBE DRIVE " + row);
                unexpected += count;
                File.WriteAllLines(Path.Combine(output, "Fahrten.csv"), rows);
            }
        }
        Debug.Log("PROBE DRIVES uploads=" + unexpected);
        lighting.SetNight(false);
    }


    // ---------- Ruckler 13.12.2026: long kinematic drive along the road network, every frame logged ----------
    // NEON_PROBE_SPOTS "x:z" start, NEON_PROBE_LEVEL, NEON_PROBE_SPEED (m/s), NEON_PROBE_SECONDS, NEON_PROBE_TIME day|evening|night,
    // NEON_PROBE_CAP60=1 limits to 60 FPS. Writes Ruckler.csv (per frame) and Ruckler-Log.txt (log lines with frame numbers).
    IEnumerator Ruckler()
    {
        int level = int.Parse(Environment.GetEnvironmentVariable("NEON_PROBE_LEVEL") ?? "3", Inv);
        float speed = float.Parse(Environment.GetEnvironmentVariable("NEON_PROBE_SPEED") ?? "25", Inv);
        double seconds = double.Parse(Environment.GetEnvironmentVariable("NEON_PROBE_SECONDS") ?? "150", Inv);
        var seed = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "-929.147:664.172").Split(':');
        var start = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(seed[0], Inv), float.Parse(seed[1], Inv)));
        yield return Prepare(start.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
        yield return SetTime(Environment.GetEnvironmentVariable("NEON_PROBE_TIME") ?? "day");
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = Environment.GetEnvironmentVariable("NEON_PROBE_CAP60") == "1" ? 60 : -1;
        string slice = Environment.GetEnvironmentVariable("NEON_PROBE_GCSLICE");
        if (!string.IsNullOrEmpty(slice)) UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds = ulong.Parse(slice);
        long allocStart = 0; try { allocStart = GC.GetAllocatedBytesForCurrentThread(); } catch (Exception e) { Debug.Log("PROBE GC no thread alloc " + e.Message); }
        Debug.Log("PROBE GC incremental=" + UnityEngine.Scripting.GarbageCollector.isIncremental + " sliceNs=" + UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds +
            " mode=" + UnityEngine.Scripting.GarbageCollector.GCMode + " heapMB=" + (UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() >> 20) + " usedMB=" + (UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() >> 20));
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true;
        var alloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        var logs = new List<string>();
        Application.LogCallback hook = (msg, st, type) => { if (logs.Count < 20000) logs.Add(Time.frameCount + "\t" + type + "\t" + (msg.Length > 220 ? msg.Substring(0, 220) : msg).Replace('\n', ' ')); };
        Application.logMessageReceived += hook;
        var rows = new List<string> { "frame;t;ms;gpu;cpuMain;cpuRender;gc0;gc2;programs;allocKB;x;z;streamMs;stage;pedMs;vehMs;envMs;heapKB" };
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var tStream = typeof(NeonWorldStreamer);
        var tPed = Type.GetType("NeonDistrict.LivingCity.CityPedestrian, Assembly-CSharp");
        var tVeh = Type.GetType("NeonDistrict.LivingCity.CityVehiclePresentation, Assembly-CSharp");
        var tEnv = Type.GetType("NeonEnvironmentSystem, Assembly-CSharp");
        string Now(Type t, object o, string frameMember, string msMember)
        {
            if (t == null) return "";
            object f = Member(o, t, frameMember);
            return f is int fr && fr == Time.frameCount ? Convert.ToDouble(Member(o, t, msMember)).ToString("F1", Inv) : "";
        }
        var rng = new System.Random(7);
        var line = start.Line; double station = start.StationMetres; int dir = 1, index = 0;
        NeonExactRoadLayout.Line previous = null;
        Vector3 smoothEye = Vector3.zero; bool first = true;
        double t0 = Time.realtimeSinceStartupAsDouble, last = t0;
        int g0 = GC.CollectionCount(0), g2 = GC.CollectionCount(2);
        var ft = new FrameTiming[1];
        for (int frame = 0; ; frame++)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = (float)Math.Min(.05, now - last);
            station += dir * speed * dt;
            if (station < 0 || station > line.LengthMetres)
            {
                station = Math.Max(0, Math.Min(line.LengthMetres, station));
                Vector3 end3 = PointOn(line, station, dir, ref index, out Vector3 fwd);
                var options = new List<NeonExactRoadLayout.Footpoint>();
                foreach (float turn in new[] { 0f, 55f, -55f, 90f, -90f })
                {
                    var probe = Quaternion.Euler(0, turn, 0) * fwd * 12f;
                    var hit = NeonExactRoadLayout.Shared.Nearest(new Vector2(end3.x + probe.x, end3.z + probe.z));
                    if (hit.Line != line && hit.Line != previous && hit.DistanceMetres < 10) options.Add(hit);
                }
                if (options.Count == 0) dir = -dir;
                else
                {
                    var pick = options[rng.Next(options.Count)];
                    previous = line; line = pick.Line; station = pick.StationMetres; index = 0;
                    dir = Vector2.Dot(pick.TangentXZ, new Vector2(fwd.x, fwd.z)) >= 0 ? 1 : -1;
                }
            }
            Vector3 p = PointOn(line, station, dir, ref index, out Vector3 along);
            var side = Vector3.Cross(Vector3.up, along).normalized;
            p += Vector3.up * .68f + side * Mathf.Min(1.6f, line.Width * .2f);
            body.position = p; car.transform.SetPositionAndRotation(p, Quaternion.LookRotation(along));
            Vector3 targetEye = p - along * 6.3f + Vector3.up * 2.25f;
            smoothEye = first ? targetEye : Vector3.Lerp(smoothEye, targetEye, 1f - Mathf.Exp(-dt * 5f)); first = false;
            eye = smoothEye; aim = p + along * 5.5f + Vector3.up * .78f; fov = 60;
            last = now;
            yield return end;
            double after = Time.realtimeSinceStartupAsDouble;
            FrameTimingManager.CaptureFrameTimings();
            double gpu = -1, cpu = -1, render = -1;
            if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { gpu = ft[0].gpuFrameTime; cpu = ft[0].cpuMainThreadFrameTime; render = ft[0].cpuRenderThreadFrameTime; }
            int c0 = GC.CollectionCount(0), c2 = GC.CollectionCount(2);
            rows.Add(Time.frameCount + ";" + (after - t0).ToString("F3", Inv) + ";" + ((after - now) * 1000).ToString("F2", Inv) + ";" + gpu.ToString("F2", Inv) + ";" + cpu.ToString("F2", Inv) + ";" +
                render.ToString("F2", Inv) + ";" + (c0 - g0) + ";" + (c2 - g2) + ";" + uploads.sampleBlockCount + ";" + (alloc.Valid ? alloc.LastValue / 1024 : -1) + ";" + p.x.ToString("F0", Inv) + ";" + p.z.ToString("F0", Inv) + ";" +
                Now(tStream, streamer, "LastBuildFrame", "LastBuildMs") + ";" + (Now(tStream, streamer, "LastBuildFrame", "LastBuildMs") != "" ? Member(streamer, tStream, "LastBuildStage") : "") + ";" +
                Now(tPed, null, "LastCreateFrame", "LastCreateMs") + ";" + Now(tVeh, null, "LastBuildFrame", "LastBuildMs") + ";" +
                Now(tEnv, null, "LastMaintenanceFrame", "LastMaintenanceMs") + ";" + (UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() >> 10));
            g0 = c0; g2 = c2;
            if (after - t0 > seconds) break;
        }
        try { Debug.Log("PROBE GC mainThreadAllocMB=" + ((GC.GetAllocatedBytesForCurrentThread() - allocStart) >> 20)); } catch (Exception) { }
        Application.logMessageReceived -= hook;
        File.WriteAllLines(Path.Combine(output, "Ruckler.csv"), rows);
        File.WriteAllLines(Path.Combine(output, "Ruckler-Log.txt"), logs);
        Photo("Ruckler-Ende");
    }
    static object Member(object target, Type t, string name)
    {
        var p = t.GetProperty(name, Any); if (p != null) return p.GetValue(target);
        return t.GetField(name, Any)?.GetValue(target);
    }
    Vector3 PointOn(NeonExactRoadLayout.Line line, double station, int dir, ref int i, out Vector3 along)
    {
        int n = line.PointCount;
        if (i < 0 || i > n - 2) i = 0;
        while (i > 0 && line.StationAtPoint(i) > station) i--;
        while (i < n - 2 && line.StationAtPoint(i + 1) < station) i++;
        var a = line.GroundPointAt(i); var b = line.GroundPointAt(i + 1);
        double s0 = line.StationAtPoint(i), s1 = line.StationAtPoint(i + 1);
        float f = (float)Math.Max(0, Math.Min(1, (station - s0) / Math.Max(.001, s1 - s0)));
        var flat = b - a; flat.y = 0;
        along = (flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward) * dir;
        return Vector3.Lerp(a, b, f);
    }


    // ---------- Ruckler 13.12.2026: who allocates managed memory every frame? (GC rate per behaviour type) ----------
    IEnumerator AllocRate(double seconds, Action<double> done)
    {
        long previousHeap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(); long grown = 0; int frames = 0;
        double start = Time.realtimeSinceStartupAsDouble;
        while (Time.realtimeSinceStartupAsDouble - start < seconds)
        {
            yield return end; frames++;
            long heap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            if (heap > previousHeap) grown += heap - previousHeap;
            previousHeap = heap;
        }
        done(grown / 1024.0 / Math.Max(1, frames));
    }
    IEnumerator Allocs()
    {
        var seed = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "-929.147:664.172").Split(':');
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(seed[0], Inv), float.Parse(seed[1], Inv)));
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(3);
        yield return SetTime(Environment.GetEnvironmentVariable("NEON_PROBE_TIME") ?? "day");
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        DrivePose(road, .3f);
        yield return Settle(300);
        double baseline = 0; yield return AllocRate(6, v => baseline = v);
        var rows = new List<string> { "type;instances;kbPerFrameOff;savedKbPerFrame" };
        rows.Add("BASELINE;0;" + baseline.ToString("F2", Inv) + ";0");
        Debug.Log("PROBE ALLOC baseline KB/frame=" + baseline.ToString("F2", Inv));
        var groups = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Where(b => b && b.isActiveAndEnabled && !(b is DayProbe))
            .GroupBy(b => b.GetType()).OrderBy(g => g.Key.Name).ToList();
        foreach (var g in groups)
        {
            var list = g.Where(b => b).ToList();
            foreach (var b in list) b.enabled = false;
            yield return Settle(3);
            double off = 0; yield return AllocRate(2.5, v => off = v);
            foreach (var b in list) if (b) b.enabled = true;
            string row = g.Key.FullName + ";" + list.Count + ";" + off.ToString("F2", Inv) + ";" + (baseline - off).ToString("F2", Inv);
            rows.Add(row); Debug.Log("PROBE ALLOC " + row);
            File.WriteAllLines(Path.Combine(output, "Allocs.csv"), rows);
            yield return Settle(30);
        }
    }


    // ---------- Ruckler 13.12.2026: allocation per behaviour type. Every behaviour is disabled and its Update/LateUpdate/
    // FixedUpdate are called by the probe between two heap readings, so the managed garbage lands on its type.
    sealed class AllocEntry { public Type type; public List<Action> update = new List<Action>(), late = new List<Action>(), fixedStep = new List<Action>(); public List<Behaviour> owners = new List<Behaviour>(); public long bytes; public int fails; public double ms; }
    readonly Dictionary<AllocEntry, string> extraNames = new Dictionary<AllocEntry, string>();
    static Action Bind(MonoBehaviour b, string name)
    {
        for (var t = b.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
        {
            var m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (m != null && m.ReturnType == typeof(void)) return (Action)Delegate.CreateDelegate(typeof(Action), b, m);
        }
        return null;
    }
    static void RunMeasured(AllocEntry e, List<Action> calls)
    {
        if (e.fails > 3 || calls.Count == 0) return;
        long h0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(); long c0 = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var call in calls) { try { call(); } catch (Exception) { e.fails++; } }
        long h1 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        e.ms += (System.Diagnostics.Stopwatch.GetTimestamp() - c0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (h1 >= h0) e.bytes += h1 - h0;
    }
    IEnumerator Allocs2()
    {
        var seed = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "-929.147:664.172").Split(':');
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(seed[0], Inv), float.Parse(seed[1], Inv)));
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(3);
        yield return SetTime(Environment.GetEnvironmentVariable("NEON_PROBE_TIME") ?? "day");
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        DrivePose(road, .3f);
        yield return Settle(300);
        // whole-frame garbage before the switch
        long grownBefore = 0, prevHeap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        for (int i = 0; i < 300; i++) { yield return end; long h = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(); if (h > prevHeap) grownBefore += h - prevHeap; prevHeap = h; }
        var entries = new Dictionary<Type, AllocEntry>();
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (!b || !b.isActiveAndEnabled || b is DayProbe) continue;
            Action u = Bind(b, "Update"), l = Bind(b, "LateUpdate"), f = Bind(b, "FixedUpdate");
            if (u == null && l == null && f == null) continue;
            if (!entries.TryGetValue(b.GetType(), out var e)) entries[b.GetType()] = e = new AllocEntry { type = b.GetType() };
            if (u != null) e.update.Add(u); if (l != null) e.late.Add(l); if (f != null) e.fixedStep.Add(f);
            e.owners.Add(b); b.enabled = false;
        }
        // Static per-frame ticks and the presentation's own steps, measured as extra calls (each runs twice per frame).
        var extras = new List<AllocEntry>();
        var presentation = FindFirstObjectByType<NeonGraphicsPresentation>();
        foreach (string spec in ("NeonRoadsideDressing.Tick NeonLightHalos.Tick NeonActionFx.Tick NeonEventGuide.Tick NeonCarReflection.Tick NeonStorefrontNeon.Tick NeonCinematicGrade.Tick " +
                 "NeonRoadDecals.Tick NeonShopfronts.Tick NeonStreetProps.Tick NeonNightAtmosphere.Tick NeonSunShafts.Tick NeonGrafikPaket1.Tick NeonTownhouses.Tick NeonGraphicsQuality.UpdateChaseShadows " +
                 "NeonGraphicsPresentation:UpdateSpeedGrade NeonGraphicsPresentation:UpdateFrameBudget NeonGraphicsPresentation:UpdateAdaptiveHigh NeonGraphicsPresentation:ApplyCamera " +
                 "NeonGraphicsPresentation:ApplyBloom NeonGraphicsPresentation:UpdateSceneExposure").Split(' '))
        {
            bool instance = spec.Contains(":"); var parts = spec.Split('.', ':');
            var t = Type.GetType(parts[0] + ", Assembly-CSharp"); if (t == null) continue;
            var m = t.GetMethod(parts[1], (instance ? BindingFlags.Instance : BindingFlags.Static) | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (m == null || (instance && presentation == null)) { Debug.Log("PROBE ALLOC no " + spec); continue; }
            var e = new AllocEntry { type = t };
            e.late.Add(instance ? (Action)Delegate.CreateDelegate(typeof(Action), presentation, m) : (Action)Delegate.CreateDelegate(typeof(Action), m));
            extraNames[e] = "  extra " + spec;
            extras.Add(e);
        }
        var list = entries.Values.ToList();
        int frames = 600; long grownDuring = 0; prevHeap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        for (int i = 0; i < frames; i++)
        {
            yield return null;
            foreach (var e in list) { RunMeasured(e, e.fixedStep); RunMeasured(e, e.update); }
            // ticks guarded by Time.frameCount do their work on the first call of a frame: measure them before LateUpdate
            foreach (var e in extras) RunMeasured(e, e.late);
            yield return end;
            foreach (var e in list) RunMeasured(e, e.late);
            long h = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(); if (h > prevHeap) grownDuring += h - prevHeap;
            prevHeap = h;
        }
        foreach (var e in list) foreach (var b in e.owners) if (b) b.enabled = true;
        var rows = new List<string> { "type;instances;kbPerFrame;msPerFrame;fails",
            "FRAME-BEFORE;0;" + (grownBefore / 1024.0 / 300).ToString("F2", Inv) + ";0;0", "FRAME-DURING;0;" + (grownDuring / 1024.0 / frames).ToString("F2", Inv) + ";0;0" };
        foreach (var e in list.Concat(extras).OrderByDescending(x => x.bytes))
            rows.Add((extraNames.TryGetValue(e, out var en) ? en : e.type.FullName) + ";" + e.owners.Count + ";" + (e.bytes / 1024.0 / frames).ToString("F2", Inv) + ";" + (e.ms / frames).ToString("F3", Inv) + ";" + e.fails);
        File.WriteAllLines(Path.Combine(output, "Allocs2.csv"), rows);
    }

    // ---------- live car reflection (prototype of the game-side NeonCarReflection) ----------
    // A realtime reflection probe rides with the player car. Its box hugs the car, so only the
    // car (and the road right under it) reads it; during its own faces the car is hidden, the
    // sun casts no shadow map and coarser LODs are used.
    static class CarMirror
    {
        public static bool Used, Enabled; public static int Resolution = 128; public static float FarClip = 120f, LodScale = .5f, Gain = 1f, Margin = .35f;
        public static ReflectionProbeTimeSlicingMode Slicing = ReflectionProbeTimeSlicingMode.IndividualFaces;
        public static int Captures, Faces, Foreign; public static string FirstCameras = "";
        public static Bounds Local; public static bool KeepCar;
        public static Texture Texture => probe ? probe.texture : null;
        public static float Intensity => probe ? probe.intensity : -1f;
        public static Vector3 Position => probe ? probe.transform.position : Vector3.zero;
        static ReflectionProbe probe; static PrototypeCarController owner;
        static readonly List<Renderer> parts = new List<Renderer>(), hidden = new List<Renderer>();
        static int pending = -1; static bool hooked, inFace; static Light sun; static LightShadows sunWas; static float lodWas;
        public static void Attach(PrototypeCarController car)
        {
            owner = car; parts.Clear(); bool any = false; Local = default;
            foreach (var r in car.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                parts.Add(r);
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var wb = r.bounds;
                if ((wb.center - car.transform.position).sqrMagnitude > 16f || wb.size.magnitude > 7f) continue;
                Bounds b; Transform space = null;
                if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh) { b = f.sharedMesh.bounds; space = r.transform; } else b = wb;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = car.transform.InverseTransformPoint(space ? space.TransformPoint(corner) : corner);
                    if (!any) { Local = new Bounds(p, Vector3.zero); any = true; } else Local.Encapsulate(p);
                }
            }
        }
        public static void Tick()
        {
            if (!hooked) { hooked = true; RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += End; }
            if (!probe)
            {
                var go = new GameObject("Car reflection prototype");
                probe = go.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                probe.hdr = true; probe.boxProjection = false; probe.importance = 100; probe.blendDistance = .3f;
                probe.clearFlags = ReflectionProbeClearFlags.Skybox; probe.nearClipPlane = .3f;
                probe.cullingMask = ~((1 << 2) | (1 << 5) | (1 << 28));
            }
            probe.enabled = Enabled && owner;
            if (!probe.enabled) { pending = -1; return; }
            if (probe.resolution != Resolution) probe.resolution = Resolution;
            probe.farClipPlane = FarClip; probe.timeSlicingMode = Slicing;
            var t = owner.transform; var e = Local.extents;
            Vector3 ax = t.TransformVector(new Vector3(e.x, 0, 0)), ay = t.TransformVector(new Vector3(0, e.y, 0)), az = t.TransformVector(new Vector3(0, 0, e.z));
            var half = new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x), Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y), Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            probe.transform.position = t.TransformPoint(Local.center);
            probe.size = half * 2f + Vector3.one * (2f * Margin);
            probe.intensity = RenderSettings.reflectionIntensity * Gain;
            if (pending < 0 || probe.IsFinishedRendering(pending)) { if (pending >= 0) Captures++; pending = probe.RenderProbe(); }
        }
        static void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (!probe || !probe.enabled || camera.cameraType != CameraType.Reflection) return;
            if (FirstCameras.Length < 400) FirstCameras += camera.name + "@" + camera.transform.position.ToString("F2") + "/probe" + probe.transform.position.ToString("F2") + " ";
            if ((camera.transform.position - probe.transform.position).sqrMagnitude > .04f) { Foreign++; return; }
            inFace = true; Faces++;
            sun = RenderSettings.sun; if (sun) { sunWas = sun.shadows; sun.shadows = LightShadows.None; }
            lodWas = QualitySettings.lodBias; QualitySettings.lodBias = lodWas * LodScale;
            hidden.Clear();
            if (!KeepCar) foreach (var r in parts) if (r && !r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
        }
        static void End(ScriptableRenderContext context, Camera camera)
        {
            if (!inFace) return; inFace = false;
            if (sun) sun.shadows = sunWas;
            QualitySettings.lodBias = lodWas;
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            hidden.Clear();
        }
        public static string Materials(PrototypeCarController car)
        {
            string s = "";
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).OrderByDescending(r => r.bounds.size.sqrMagnitude).Take(12))
                foreach (var m in r.sharedMaterials)
                    if (m) s += r.name + "[" + m.name + "|" + m.shader.name + "|sm=" + (m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness").ToString("F2", Inv) : "-") +
                        "|me=" + (m.HasProperty("_Metallic") ? m.GetFloat("_Metallic").ToString("F2", Inv) : "-") + "|kw=" + string.Join("+", m.shaderKeywords) + "|probe=" + r.reflectionProbeUsage + "] ";
            return s;
        }
    }
    IEnumerator Spiegel()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true; long programs = 0;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        CarMirror.Used = true;
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var right = Vector3.Cross(Vector3.up, dir);
        yield return Prepare(road.Position3D + Vector3.up * .58f);
        yield return SetTime("day");
        yield return Stand(road.Position3D, Quaternion.LookRotation(dir), "Spiegel");
        CarMirror.Attach(car);
        Debug.Log("PROBE MIRROR localBox=" + CarMirror.Local.center.ToString("F2") + "/" + CarMirror.Local.size.ToString("F2"));
        Debug.Log("PROBE MATERIALS " + CarMirror.Materials(car));
        var pos = car.transform.position + Vector3.up * (.58f - (car.transform.position.y - road.Position3D.y));
        string[] views = { "Heck", "Seite", "Front" };
        void Look(string v)
        {
            if (v == "Heck") { eye = pos - dir * 6.4f + right * 2.2f + Vector3.up * 1.55f; aim = pos + dir * 1.5f + Vector3.up * .35f; fov = 50; }
            else if (v == "Seite") { eye = pos + right * 5.7f - dir * 3.8f + Vector3.up * 1.72f; aim = pos + Vector3.up * .61f; fov = 46; }
            else { eye = pos + dir * 6.0f - right * 3.0f + Vector3.up * 1.4f; aim = pos + Vector3.up * .5f; fov = 48; }
        }
        IEnumerator Fresh()
        {
            int c0 = CarMirror.Captures;
            for (int i = 0; i < 240 && CarMirror.Captures < c0 + 2; i++) { yield return end; programs += uploads.sampleBlockCount; }
            yield return Settle(4);
        }
        foreach (string time in new[] { "day", "evening", "night" })
        {
            yield return SetTime(time);
            var lamps = car.GetComponentInChildren<NeonVehicleLightingSystem>();
            if (lamps && lamps.FrontLightsOn != (time != "day")) lamps.SetControls(false, false, false, true, false);
            foreach (string v in views)
            {
                Look(v);
                CarMirror.Enabled = false; yield return Settle(40); Photo("Spiegel-" + v + "-" + time + "-ohne");
                CarMirror.Enabled = true; yield return Fresh(); Photo("Spiegel-" + v + "-" + time + "-mit");
            }
            Debug.Log("PROBE MIRROR " + time + " captures=" + CarMirror.Captures + " faces=" + CarMirror.Faces + " foreign=" + CarMirror.Foreign + " newPrograms=" + programs);
        }
        // Cost on Ultra by day, rear chase view: off / on pairs, then 256 px, all faces at once, full LOD.
        yield return SetTime("day");
        Look("Heck");
        var frame = new FrameTiming[1];
        IEnumerator Measure(string label)
        {
            yield return Settle(60);
            var wall = new List<double>(); var gpu = new List<double>(); var render = new List<double>(); double previous = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < 240; i++)
            {
                yield return end; double now = Time.realtimeSinceStartupAsDouble; wall.Add((now - previous) * 1000); previous = now;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, frame) > 0) { if (frame[0].gpuFrameTime > 0) gpu.Add(frame[0].gpuFrameTime); if (frame[0].cpuRenderThreadFrameTime > 0) render.Add(frame[0].cpuRenderThreadFrameTime); }
            }
            wall.Sort(); gpu.Sort(); render.Sort();
            string M(List<double> l, float q) => l.Count > 0 ? l[Mathf.Min(l.Count - 1, (int)(l.Count * q))].ToString("F2", Inv) : "-";
            Debug.Log("PROBE MIRRORCOST " + label + " wallMedian=" + M(wall, .5f) + " wallP95=" + M(wall, .95f) + " wallMax=" + M(wall, .999f) + " gpuMedian=" + M(gpu, .5f) + " renderThreadMedian=" + M(render, .5f) + " faces=" + CarMirror.Faces);
        }
        for (int round = 0; round < 2; round++)
        {
            CarMirror.Enabled = false; yield return Measure("aus-" + round);
            CarMirror.Enabled = true; yield return Measure("an128-" + round);
        }
        CarMirror.Resolution = 256; yield return Fresh(); yield return Measure("an256");
        Look("Seite"); yield return Fresh(); Photo("Spiegel-Seite-day-256"); Look("Heck");
        CarMirror.Resolution = 128; CarMirror.LodScale = 1f; yield return Measure("an128-vollLOD");
        CarMirror.LodScale = .5f; CarMirror.Slicing = ReflectionProbeTimeSlicingMode.AllFacesAtOnce; yield return Measure("an128-alleSeiten");
        CarMirror.Slicing = ReflectionProbeTimeSlicingMode.IndividualFaces;
        CarMirror.Enabled = false; yield return Measure("aus-2");
        Debug.Log("PROBE MIRROR cameras " + CarMirror.FirstCameras);
        Debug.Log("PROBE MIRROR done captures=" + CarMirror.Captures + " faces=" + CarMirror.Faces + " foreign=" + CarMirror.Foreign + " newPrograms=" + programs);
    }

    // ---------- facade census: where can neon go? ----------
    IEnumerator Fassade()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        var plan = NeonMasterPlan.Load();
        var bank = NeonMapFacadeTreatment.ActiveBank;
        var layout = NeonMapUrbanLayout.Shared;
        string Count(IEnumerable<string> keys) => string.Join(" ", keys.GroupBy(k => k).OrderByDescending(g => g.Count()).Select(g => g.Key + "=" + g.Count()));
        if (bank != null) Debug.Log("PROBE SIGNBANK total=" + bank.signs.Length + " " + Count(bank.signs.Select(s => plan.AreaName(new Vector2(s.center.x, s.center.z)))));
        Debug.Log("PROBE BUILDINGS total=" + layout.Buildings.Count + " placed: " + Count(layout.Buildings.Where(b => b.Placed).Select(b => plan.AreaName(b.Center))));
        Debug.Log("PROBE PROFILES " + Count(layout.Buildings.Where(b => b.Placed).Select(b => (b.DistrictProfile ?? "-") + (b.ExternalModel ? "/ext" : "/own"))));
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "Innenstadt:-929.147:664.172;Gewerbe:-312.61:2748.742;Wohnviertel:-1267.797:706.67").Split(';');
        foreach (string spot in spots)
        {
            var parts = spot.Split(':'); string name = parts[0];
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            var pos = road.Position3D; var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var across = Vector3.Cross(Vector3.up, along);
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            yield return SetTime("night");
            yield return Settle(240);
            var at2 = new Vector2(pos.x, pos.z);
            int n = 0, near = 0, rays = 0, hits = 0, facing = 0;
            var depths = new List<float>(); var names = new List<string>(); var widths = new List<float>();
            foreach (var b in layout.Buildings)
            {
                if (!b.Placed || (b.Center - at2).sqrMagnitude > 140f * 140f) continue;
                n++;
                var shape = NeonMapBuildingPhysicalEnvelope.For(b);
                float ground = NeonMapBuildingPhysicalEnvelope.Ground(b, shape, out _);
                Vector2 front = shape.Center + shape.Front * (shape.Size.y * .5f);
                var foot = NeonExactRoadLayout.Shared.Nearest(front + shape.Front * 3f);
                float gap = (new Vector2(foot.Position3D.x, foot.Position3D.z) - front).magnitude;
                if (gap > 28f) continue;
                near++; widths.Add(shape.Size.x);
                var normal = new Vector3(shape.Front.x, 0, shape.Front.y);
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 p = front + shape.Right * (shape.Size.x * .3f * k);
                    var origin = new Vector3(p.x, ground + 3.9f, p.y) + normal * 4f;
                    rays++;
                    if (!Physics.Raycast(origin, -normal, out var hit, 14f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    hits++; depths.Add(hit.distance - 4f);
                    if (Vector3.Dot(hit.normal, normal) > .9f) facing++;
                    var t = hit.collider.transform;
                    names.Add(LayerMask.LayerToName(t.gameObject.layer) + ":" + hit.collider.GetType().Name + ":" + (t.parent ? t.parent.name + "/" : "") + t.name);
                }
            }
            depths.Sort(); widths.Sort();
            string Q(List<float> l, float q) => l.Count > 0 ? l[Mathf.Min(l.Count - 1, (int)(l.Count * q))].ToString("F2", Inv) : "-";
            Debug.Log("PROBE FACADES " + name + " buildings=" + n + " onRoad=" + near + " rays=" + rays + " hits=" + hits + " facing=" + facing +
                " depth10/50/90=" + Q(depths, .1f) + "/" + Q(depths, .5f) + "/" + Q(depths, .9f) + " width10/50/90=" + Q(widths, .1f) + "/" + Q(widths, .5f) + "/" + Q(widths, .9f));
            Debug.Log("PROBE FACADEHITS " + name + " " + Count(names.Select(s => s.Length > 90 ? s.Substring(0, 90) : s).Take(400)));
            if (bank != null)
            {
                var near2 = bank.signs.Where(s => (new Vector2(s.center.x, s.center.z) - at2).sqrMagnitude < 140f * 140f).ToList();
                Debug.Log("PROBE SIGNS " + name + " count=" + near2.Count + " sample=" + string.Join(" ", near2.Take(6).Select(s =>
                    s.id + "@" + s.center.ToString("F1") + " w=" + ((Vector3)s.matrix.GetColumn(0)).magnitude.ToString("F2", Inv) + " h=" + ((Vector3)s.matrix.GetColumn(1)).magnitude.ToString("F2", Inv) +
                    " n=" + ((Vector3)s.matrix.GetColumn(2)).normalized.ToString("F2"))));
            }
            eye = pos + Vector3.up * 1.6f - along * 8f + across * 1.5f; aim = eye + along * 60 - Vector3.up * 1.1f; fov = 62;
            yield return Settle(30); Photo("Fassade-" + name + "-Nacht");
            eye = pos + Vector3.up * 1.7f + across * 2f; aim = eye - across * 20f + along * 6f + Vector3.up * 2.4f; fov = 64;
            yield return Settle(20); Photo("Fassade-" + name + "-Seite");
        }
    }

    // Six cube faces side by side (+X -X +Y -Y +Z -Z), HDR clamped, for checking what a probe holds.
    static void DumpCube(Texture cube, string path, float scale = 1f)
    {
        if (cube == null) { Debug.Log("PROBE CUBE missing " + path); return; }
        int size = cube.width;
        var strip = new Texture2D(size * 6, size, TextureFormat.RGBA32, false);
        var face = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf) { dimension = TextureDimension.Tex2D };
        face.Create();
        var read = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true);
        float sum = 0f; int n = 0;
        for (int f = 0; f < 6; f++)
        {
            Graphics.CopyTexture(cube, f, 0, face, 0, 0);
            var previous = RenderTexture.active; RenderTexture.active = face;
            read.ReadPixels(new Rect(0, 0, size, size), 0, 0, false); read.Apply(false);
            RenderTexture.active = previous;
            var px = read.GetPixels();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i] * scale; sum += (c.r + c.g + c.b) / 3f; n++;
                px[i] = new Color(Mathf.Pow(Mathf.Clamp01(c.r), 1 / 2.2f), Mathf.Pow(Mathf.Clamp01(c.g), 1 / 2.2f), Mathf.Pow(Mathf.Clamp01(c.b), 1 / 2.2f), 1);
            }
            strip.SetPixels(f * size, 0, size, size, px);
        }
        strip.Apply(false);
        File.WriteAllBytes(path, strip.EncodeToPNG());
        Debug.Log("PROBE CUBE " + Path.GetFileName(path) + " size=" + size + " format=" + cube.graphicsFormat + " meanLinear=" + (sum / Mathf.Max(1, n)).ToString("F3", Inv));
        UnityEngine.Object.Destroy(strip); UnityEngine.Object.Destroy(read); face.Release(); UnityEngine.Object.Destroy(face);
    }
    IEnumerator SpiegelDump()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        CarMirror.Used = true;
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var right = Vector3.Cross(Vector3.up, dir);
        yield return Prepare(road.Position3D + Vector3.up * .58f);
        yield return SetTime("day");
        yield return Stand(road.Position3D, Quaternion.LookRotation(dir), "Dump");
        CarMirror.Attach(car);
        var pos = car.transform.position + Vector3.up * (.58f - (car.transform.position.y - road.Position3D.y));
        eye = pos + right * 5.7f - dir * 3.8f + Vector3.up * 1.72f; aim = pos + Vector3.up * .61f; fov = 46;
        CarMirror.Enabled = true;
        int c0 = CarMirror.Captures;
        for (int i = 0; i < 300 && CarMirror.Captures < c0 + 2; i++) yield return end;
        yield return Settle(5);
        DumpCube(CarMirror.Texture, Path.Combine(output, "Wuerfel-Auto-Tag.png"));
        DumpCube(RenderSettings.customReflectionTexture, Path.Combine(output, "Wuerfel-Himmel-Tag.png"));
        Debug.Log("PROBE DUMP intensity=" + CarMirror.Intensity.ToString("F2", Inv) + " reflectionIntensity=" + RenderSettings.reflectionIntensity.ToString("F2", Inv) +
            " probeMode=" + RenderSettings.defaultReflectionMode + " probePos=" + CarMirror.Position.ToString("F2") + " cameras=" + CarMirror.FirstCameras);
        // Same capture with the car visible (is hiding the car what darkens it?) and with sun shadows.
        CarMirror.KeepCar = true; c0 = CarMirror.Captures;
        for (int i = 0; i < 300 && CarMirror.Captures < c0 + 2; i++) yield return end;
        DumpCube(CarMirror.Texture, Path.Combine(output, "Wuerfel-Auto-mitAuto.png"));
        CarMirror.KeepCar = false;
        Photo("Dump-Seite-mit");
        CarMirror.Enabled = false; yield return Settle(30); Photo("Dump-Seite-ohne");
    }

    // ---------- car reflection + shop-front neon (game types NeonCarReflection, NeonStorefrontNeon) ----------
    IEnumerator Nfs3()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true; long programs = 0;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) { yield return end; programs += uploads.sampleBlockCount; } }
        IEnumerator Fresh()
        {
            int c0 = Convert.ToInt32(Stat("NeonCarReflection", "Captures"));
            for (int i = 0; i < 400 && Convert.ToInt32(Stat("NeonCarReflection", "Captures")) < c0 + 2; i++) { yield return end; programs += uploads.sampleBlockCount; }
            yield return Frames(4);
        }
        string only = Environment.GetEnvironmentVariable("NEON_PROBE_PARTS") ?? "car,neon";
        if (only.Contains("car"))
        {
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
            var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var right = Vector3.Cross(Vector3.up, dir);
            yield return Prepare(road.Position3D + Vector3.up * .58f);
            yield return SetTime("day");
            yield return Stand(road.Position3D, Quaternion.LookRotation(dir), "Nfs3");
            var pos = car.transform.position + Vector3.up * (.58f - (car.transform.position.y - road.Position3D.y));
            foreach (string time in new[] { "day", "evening", "night" })
            {
                yield return SetTime(time);
                var lamps = car.GetComponentInChildren<NeonVehicleLightingSystem>();
                if (lamps && lamps.FrontLightsOn != (time != "day")) lamps.SetControls(false, false, false, true, false);
                foreach (string v in new[] { "Heck", "Seite", "Front" })
                {
                    if (v == "Heck") { eye = pos - dir * 6.4f + right * 2.2f + Vector3.up * 1.55f; aim = pos + dir * 1.5f + Vector3.up * .35f; fov = 50; }
                    else if (v == "Seite") { eye = pos + right * 5.7f - dir * 3.8f + Vector3.up * 1.72f; aim = pos + Vector3.up * .61f; fov = 46; }
                    else { eye = pos + dir * 6.0f - right * 3.0f + Vector3.up * 1.4f; aim = pos + Vector3.up * .5f; fov = 48; }
                    Assign("NeonCarReflection.Enabled", "0"); yield return Frames(40); Photo("Lack-" + v + "-" + time + "-ohne");
                    Assign("NeonCarReflection.Enabled", "1"); yield return Fresh(); Photo("Lack-" + v + "-" + time + "-mit");
                }
                Debug.Log("PROBE CARREFLECTION " + time + " captures=" + Stat("NeonCarReflection", "Captures") + " faces=" + Stat("NeonCarReflection", "Faces") + " active=" + Stat("NeonCarReflection", "Active") + " newPrograms=" + programs);
            }
        }
        if (only.Contains("neon"))
        {
            var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_NEON") ?? "NeonWest:-850:2080;NeonOst:1200:1950;Innenstadt:-929.147:664.172;Westend:-1550:1220").Split(';');
            foreach (string spot in spots)
            {
                var parts = spot.Split(':'); string name = parts[0];
                var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
                var pos = road.Position3D; var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var across = Vector3.Cross(Vector3.up, along);
                yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
                yield return SetTime("night");
                int waited = 0;
                for (; waited < 900; waited++) { yield return end; programs += uploads.sampleBlockCount; if (waited > 240 && !(Stat("NeonStorefrontNeon", "Busy") is bool busy && busy)) break; }
                Debug.Log("PROBE NEON " + name + " area=" + NeonMasterPlan.Load().AreaName(new Vector2(pos.x, pos.z)) + " waited=" + waited + " " + Type.GetType("NeonStorefrontNeon, Assembly-CSharp").GetMethod("Census", Any).Invoke(null, null) +
                    " visibleCells=" + Stat("NeonStorefrontNeon", "VisibleCells") + " draws=" + Stat("NeonStorefrontNeon", "DrawCalls") + " newPrograms=" + programs);
                foreach (string time in new[] { "night", "evening" })
                {
                    if (time == "evening") yield return SetTime("evening");
                    eye = pos + Vector3.up * 1.6f - along * 8f + across * 1.5f; aim = eye + along * 60 - Vector3.up * 1.1f; fov = 62;
                    Assign("NeonStorefrontNeon.Enabled", "0"); yield return Frames(30); Photo("Neon-" + name + "-" + time + "-ohne");
                    Assign("NeonStorefrontNeon.Enabled", "1"); yield return Frames(30); Photo("Neon-" + name + "-" + time + "-mit");
                }
                // Close to the nearest sign, from the pavement across the street.
                var near = Type.GetType("NeonStorefrontNeon, Assembly-CSharp").GetMethod("Nearest", Any);
                var found = new object[] { pos, null, null, null, null };
                if ((bool)near.Invoke(null, found))
                {
                    var c = (Vector3)found[1]; var n = (Vector3)found[2];
                    yield return SetTime("night");
                    eye = c + n * 11f + Vector3.Cross(Vector3.up, n) * 4f - Vector3.up * 2.2f; aim = c; fov = 55;
                    yield return Frames(40); Photo("Neon-" + name + "-Schild");
                    Debug.Log("PROBE NEONSIGN " + name + " word=" + found[4] + " width=" + found[3] + " at=" + c.ToString("F1") + " normal=" + n.ToString("F2"));
                }
            }
        }
        Debug.Log("PROBE NFS3 done newPrograms=" + programs);
    }

    // ---------- neon street views at real sign clusters, neon in the car paint ----------
    IEnumerator Nfs4()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true; long programs = 0;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) { yield return end; programs += uploads.sampleBlockCount; } }
        var neon = Type.GetType("NeonStorefrontNeon, Assembly-CSharp");
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_NEON") ?? "NeonWest:-850:2080;NeonOst:1200:1950;Innenstadt:0:100").Split(';');
        bool carDone = false;
        foreach (string spot in spots)
        {
            var parts = spot.Split(':'); string name = parts[0];
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            var pos = road.Position3D;
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            yield return SetTime("night");
            int waited = 0;
            for (; waited < 900; waited++) { yield return end; programs += uploads.sampleBlockCount; if (waited > 240 && !(Stat("NeonStorefrontNeon", "Busy") is bool busy && busy)) break; }
            var found = new object[] { pos, 260f, null, null, null };
            if (!(bool)neon.GetMethod("Cluster", Any).Invoke(null, found)) { Debug.Log("PROBE NEON4 " + name + " no sign"); continue; }
            var c = (Vector3)found[2]; var n = (Vector3)found[3]; var along = Vector3.Cross(Vector3.up, n).normalized;
            var front = NeonExactRoadLayout.Shared.Nearest(new Vector2(c.x + n.x * 8f, c.z + n.z * 8f));
            float groundY = front.Position3D.y;
            Debug.Log("PROBE NEON4 " + name + " cluster=" + c.ToString("F1") + " normal=" + n.ToString("F2") + " neighbours=" + found[4] + " roadGap=" + (new Vector2(front.Position3D.x - c.x, front.Position3D.z - c.z)).magnitude.ToString("F1", Inv) +
                " " + neon.GetMethod("Census", Any).Invoke(null, null));
            // Down the street along the shop fronts, from the far kerb.
            Vector3 kerb = front.Position3D + (front.Position3D - new Vector3(c.x, groundY, c.z)).normalized * 2f;
            foreach (string time in new[] { "night", "evening" })
            {
                if (time == "evening") yield return SetTime("evening");
                eye = kerb - along * 22f + Vector3.up * 1.7f; aim = new Vector3(c.x, groundY + 2.6f, c.z) + along * 10f; fov = 62;
                Assign("NeonStorefrontNeon.Enabled", "0"); yield return Frames(30); Photo("Neon4-" + name + "-" + time + "-ohne");
                Assign("NeonStorefrontNeon.Enabled", "1"); yield return Frames(30); Photo("Neon4-" + name + "-" + time + "-mit");
            }
            yield return SetTime("night");
            eye = kerb + along * 4f + Vector3.up * 1.6f; aim = c; fov = 58;
            Assign("NeonStorefrontNeon.Enabled", "0"); yield return Frames(30); Photo("Neon4-" + name + "-Schild-ohne");
            Assign("NeonStorefrontNeon.Enabled", "1"); yield return Frames(30); Photo("Neon4-" + name + "-Schild");
            if (carDone) continue;
            carDone = true;
            // The car at the kerb in front of the signs; camera between car and shop fronts.
            var lane = NeonExactRoadLayout.Shared.Nearest(new Vector2(c.x + n.x * 6f, c.z + n.z * 6f));
            var heading = Quaternion.LookRotation(new Vector3(lane.TangentXZ.x, 0, lane.TangentXZ.y));
            yield return Stand(lane.Position3D, heading, "Neon4");
            var p = car.transform.position;
            var toWall = new Vector3(c.x - p.x, 0, c.z - p.z).normalized;
            var lamps = car.GetComponentInChildren<NeonVehicleLightingSystem>();
            if (lamps && !lamps.FrontLightsOn) lamps.SetControls(false, false, false, true, false);
            int shot = 0;
            foreach (var view in new[] { (side: 3.2f, back: 5.5f, h: 1.3f), (side: 2.4f, back: -5.2f, h: 1.5f) })
            {
                shot++;
                eye = p + toWall * view.side - car.transform.forward * view.back + Vector3.up * view.h; aim = p + Vector3.up * .55f; fov = 50;
                foreach (string gain in new[] { "0", "1.35", "3" })
                {
                    Assign("NeonCarReflection.Enabled", gain == "0" ? "0" : "1");
                    if (gain != "0") Assign("NeonCarReflection.NightGain", gain);
                    int c0 = Convert.ToInt32(Stat("NeonCarReflection", "Captures"));
                    for (int i = 0; i < 300 && (gain == "0" ? i < 40 : Convert.ToInt32(Stat("NeonCarReflection", "Captures")) < c0 + 2); i++) { yield return end; programs += uploads.sampleBlockCount; }
                    yield return Frames(4);
                    Photo("Neon4-Lack" + shot + "-" + (gain == "0" ? "ohne" : "x" + gain));
                }
            }
            Assign("NeonCarReflection.NightGain", "1.35");
        }
        Debug.Log("PROBE NFS4 done newPrograms=" + programs);
    }

    // ---------- street detail decals (NeonRoadDecals) ----------
    IEnumerator Strasse()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true; long programs = 0;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) { yield return end; programs += uploads.sampleBlockCount; } }
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "Innenstadt:-63:299;Boulevard:-929.147:664.172;Gewerbe:-312.61:2748.742").Split(';');
        foreach (string spotText in spots)
        {
            var parts = spotText.Split(':'); string name = parts[0];
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            var pos = road.Position3D; var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized; var across = Vector3.Cross(Vector3.up, along);
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            car.transform.position = pos + across * 40f + Vector3.up * 30f; body.position = car.transform.position;   // the car out of the picture
            yield return SetTime("day");
            int waited = 0;
            for (; waited < 900; waited++) { yield return end; programs += uploads.sampleBlockCount; if (waited > 200 && !(Stat("NeonRoadDecals", "Busy") is bool busy && busy)) break; }
            Debug.Log("PROBE DECALS " + name + " waited=" + waited + " " + Type.GetType("NeonRoadDecals, Assembly-CSharp").GetMethod("Census", Any).Invoke(null, null) + " newPrograms=" + programs);
            foreach (string time in new[] { "day", "night" })
            {
                if (time == "night") yield return SetTime("night");
                int shot = 0;
                foreach (var view in new[] { (h: 1.55f, back: 9f, dip: 1.3f, f: 60f), (h: 5.5f, back: 4f, dip: 9f, f: 58f) })
                {
                    shot++;
                    eye = pos + Vector3.up * view.h - along * view.back + across * 1.2f; aim = eye + along * 30f - Vector3.up * view.dip * 1.6f; fov = view.f;
                    Assign("NeonRoadDecals.Enabled", "0"); yield return Frames(25); Photo("Strasse-" + name + "-" + time + shot + "-ohne");
                    Assign("NeonRoadDecals.Enabled", "1"); yield return Frames(25); Photo("Strasse-" + name + "-" + time + shot + "-mit");
                    if (shot == 2 && time == "day")
                    {
                        var rootGo = GameObject.Find("Neon road decals");
                        var all = rootGo != null ? rootGo.GetComponentsInChildren<DecalProjector>(true) : new DecalProjector[0];
                        var planes = GeometryUtility.CalculateFrustumPlanes(Camera.main);
                        int on = 0, inView = 0; string sample = "";
                        foreach (var p in all.OrderBy(p => (p.transform.position - eye).sqrMagnitude))
                        {
                            if (!p.enabled || !p.gameObject.activeInHierarchy) continue; on++;
                            bool visible = GeometryUtility.TestPlanesAABB(planes, new Bounds(p.transform.position, p.size));
                            if (visible) inView++;
                            if (sample.Length < 900) sample += " [" + (p.transform.position - eye).magnitude.ToString("F0", Inv) + "m " + p.transform.position.ToString("F1") + " fwd=" + p.transform.forward.ToString("F2") + " size=" + p.size.ToString("F2") +
                                " uv=" + p.uvBias.ToString("F2") + " fade=" + p.fadeFactor.ToString("F2") + " vis=" + visible + " mat=" + (p.material ? p.material.name + "/" + p.material.shader.name : "null") + " valid=" + p.IsValid() + "]";
                        }
                        Debug.Log("PROBE DECALPOOL " + name + " total=" + all.Length + " enabled=" + on + " inView=" + inView + " eye=" + eye.ToString("F1") + sample);
                    }
                }
            }
        }
        Debug.Log("PROBE STRASSE done newPrograms=" + programs);
    }

    // ---------- step 1: shop fronts, adverts, screens and street decals ----------
    IEnumerator Laden()
    {
        var uploads = UnityEngine.Profiling.Recorder.Get("Shader.CreateGPUProgram"); uploads.enabled = true; long programs = 0;
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) { yield return end; programs += uploads.sampleBlockCount; } }
        var neon = Type.GetType("NeonStorefrontNeon, Assembly-CSharp");
        void Step1(bool on) { Assign("NeonShopfronts.Enabled", on ? "1" : "0"); Assign("NeonRoadDecals.Enabled", on ? "1" : "0"); }
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_NEON") ?? "Innenstadt:0:100;Innenstadt2:-300:-200;NeonOst:1137:1931").Split(';');
        foreach (string spotText in spots)
        {
            var parts = spotText.Split(':'); string name = parts[0];
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            var pos = road.Position3D;
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            yield return SetTime("day");
            for (int waited = 0; waited < 1200; waited++)
            {
                yield return end; programs += uploads.sampleBlockCount;
                bool busy = (Stat("NeonStorefrontNeon", "Busy") is bool a && a) || (Stat("NeonShopfronts", "Busy") is bool b && b) || (Stat("NeonRoadDecals", "Busy") is bool c && c);
                if (waited > 300 && !busy) break;
            }
            var found = new object[] { pos, 260f, null, null, null };
            if (!(bool)neon.GetMethod("Cluster", Any).Invoke(null, found)) { Debug.Log("PROBE LADEN " + name + " no sign"); continue; }
            var c0 = (Vector3)found[2]; var n = (Vector3)found[3]; var along = Vector3.Cross(Vector3.up, n).normalized;
            var front = NeonExactRoadLayout.Shared.Nearest(new Vector2(c0.x + n.x * 8f, c0.z + n.z * 8f));
            float groundY = front.Position3D.y;
            Vector3 kerb = front.Position3D + (front.Position3D - new Vector3(c0.x, groundY, c0.z)).normalized * 2f;
            car.transform.position = kerb + Vector3.up * 40f; body.position = car.transform.position;
            Debug.Log("PROBE LADEN " + name + " " + Type.GetType("NeonShopfronts, Assembly-CSharp").GetMethod("Census", Any).Invoke(null, null) + " | " +
                Type.GetType("NeonRoadDecals, Assembly-CSharp").GetMethod("Census", Any).Invoke(null, null) + " | neon " + neon.GetMethod("Census", Any).Invoke(null, null) + " newPrograms=" + programs);
            foreach (string time in new[] { "day", "night" })
            {
                if (time == "night") yield return SetTime("night");
                int shot = 0;
                foreach (var view in new[] { (side: -22f, h: 1.7f, look: 2.4f, f: 62f), (side: -30f, h: 9f, look: 8f, f: 64f) })
                {
                    shot++;
                    eye = kerb + along * view.side + Vector3.up * view.h; aim = new Vector3(c0.x, groundY + view.look, c0.z) + along * 12f; fov = view.f;
                    Step1(false); yield return Frames(30); Photo("Laden-" + name + "-" + time + shot + "-ohne");
                    Step1(true); yield return Frames(40); Photo("Laden-" + name + "-" + time + shot + "-mit");
                }
            }
        }
        Debug.Log("PROBE LADEN done newPrograms=" + programs);
    }

    // ---------- close-ups of step 1 elements ----------
    IEnumerator Nah()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var shop = Type.GetType("NeonShopfronts, Assembly-CSharp");
        void Step1(bool on) { Assign("NeonShopfronts.Enabled", on ? "1" : "0"); Assign("NeonRoadDecals.Enabled", on ? "1" : "0"); }
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-300, -200));
        var pos = road.Position3D;
        yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
        car.transform.position = pos + Vector3.up * 60f; body.position = car.transform.position;
        yield return SetTime("day");
        for (int waited = 0; waited < 1200; waited++) { yield return end; if (waited > 300 && !(Stat("NeonShopfronts", "Busy") is bool b && b)) break; }
        string[] names = { "Markise", "Werbetafel", "LED-Wand" };
        for (int kind = 0; kind < 3; kind++)
        {
            var found = new object[] { kind, pos, null, null };
            if (!(bool)shop.GetMethod("Nearest", Any).Invoke(null, found)) { Debug.Log("PROBE NAH " + names[kind] + " none"); continue; }
            var c = (Vector3)found[2]; var n = (Vector3)found[3]; var side = Vector3.Cross(Vector3.up, n).normalized;
            float back = kind == 0 ? 9f : kind == 1 ? 22f : 26f, lift = kind == 0 ? .2f : kind == 1 ? -4f : -6f;
            eye = c + n * back + side * (back * .3f); eye.y = Mathf.Max(c.y + lift, NeonExactMapTerrain.SurfaceHeight(eye.x, eye.z) + 1.7f); aim = c + Vector3.up * (kind == 0 ? -.4f : 0f); fov = kind == 0 ? 60 : 50;
            foreach (string time in new[] { "day", "night" })
            {
                yield return SetTime(time);
                Step1(false); yield return Settle(30); Photo("Nah-" + names[kind] + "-" + time + "-ohne");
                Step1(true); yield return Settle(40); Photo("Nah-" + names[kind] + "-" + time + "-mit");
            }
            Debug.Log("PROBE NAH " + names[kind] + " at=" + c.ToString("F1") + " normal=" + n.ToString("F2") + " eye=" + eye.ToString("F1"));
            yield return SetTime("day");
        }
        // Decals from above the kerb.
        var along = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
        eye = pos + Vector3.up * 4.5f - along * 3f; aim = pos + along * 14f; fov = 60;
        Step1(false); yield return Settle(30); Photo("Nah-Strasse-day-ohne");
        Step1(true); yield return Settle(40); Photo("Nah-Strasse-day-mit");
    }

    // ---------- step 1 part B: Poly Haven street props ----------
    IEnumerator Props()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var props = Type.GetType("NeonStreetProps, Assembly-CSharp");
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_NEON") ?? "Innenstadt2:-300:-200;Innenstadt:0:100").Split(';');
        string[] names = { "Rolltor", "Rollladen", "Cafe", "Kreidetafel", "Wandleuchte", "Kamera", "Kasten" };
        foreach (string spotText in spots)
        {
            var parts = spotText.Split(':'); string name = parts[0];
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            var pos = road.Position3D;
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            car.transform.position = pos + Vector3.up * 60f; body.position = car.transform.position;
            yield return SetTime("day");
            for (int waited = 0; waited < 1200; waited++) { yield return end; if (waited > 300 && !(Stat("NeonStreetProps", "Busy") is bool b && b)) break; }
            Debug.Log("PROBE PROPS " + name + " " + props.GetMethod("Census", Any).Invoke(null, null));
            foreach (int kind in new[] { 2, 4, 0, 1, 5, 6 })
            {
                var found = new object[] { kind, pos, null, null };
                if (!(bool)props.GetMethod("Nearest", Any).Invoke(null, found)) continue;
                var c = (Vector3)found[2]; var n = (Vector3)found[3]; var side = Vector3.Cross(Vector3.up, n).normalized;
                float back = kind == 2 ? 6.5f : kind == 4 || kind == 5 ? 4.5f : 7f;
                eye = c + n * back + side * 2.2f; eye.y = c.y + (kind == 4 || kind == 5 ? -1.2f : 1.4f);
                eye.y = Mathf.Max(eye.y, NeonExactMapTerrain.SurfaceHeight(eye.x, eye.z) + 1.5f);
                aim = c + Vector3.up * (kind == 0 ? 1.2f : kind == 1 ? .9f : kind == 2 ? .5f : 0f); fov = kind == 4 || kind == 5 ? 40 : 55;
                foreach (string time in new[] { "day", "night" })
                {
                    if (kind != 4 && time == "night") continue;
                    yield return SetTime(time);
                    Assign("NeonStreetProps.Enabled", "0"); yield return Settle(25); Photo("Prop-" + name + "-" + names[kind] + "-" + time + "-ohne");
                    Assign("NeonStreetProps.Enabled", "1"); yield return Settle(30); Photo("Prop-" + name + "-" + names[kind] + "-" + time + "-mit");
                }
                yield return SetTime("day");
            }
        }
    }

    // ---------- step 2: colour grade and light in the air ----------
    IEnumerator Look()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        void Step2(bool on) { Assign("NeonCinematicGrade.GradeEnabled", on ? "1" : "0"); Assign("NeonNightAtmosphere.Enabled", on ? "1" : "0"); }
        var neon = Type.GetType("NeonStorefrontNeon, Assembly-CSharp");
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-300, -200));
        var pos = road.Position3D;
        yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
        yield return SetTime("day");
        for (int waited = 0; waited < 1200; waited++) { yield return end; if (waited > 300 && !(Stat("NeonStorefrontNeon", "Busy") is bool b && b)) break; }
        var found = new object[] { pos, 260f, null, null, null };
        neon.GetMethod("Cluster", Any).Invoke(null, found);
        var c0 = (Vector3)found[2]; var n = (Vector3)found[3]; var along = Vector3.Cross(Vector3.up, n).normalized;
        var front = NeonExactRoadLayout.Shared.Nearest(new Vector2(c0.x + n.x * 8f, c0.z + n.z * 8f));
        var lane = front.Position3D;
        var dir = new Vector3(front.TangentXZ.x, 0, front.TangentXZ.y).normalized;
        yield return Stand(lane, Quaternion.LookRotation(dir), "Look");
        var p = car.transform.position;
        var lamps = car.GetComponentInChildren<NeonVehicleLightingSystem>();
        // Chase-camera view along the street and a wide view of the block.
        (Vector3 e, Vector3 a, float f)[] views = { (p - dir * 6.2f + Vector3.up * 2.1f, p + dir * 14f + Vector3.up * .8f, 58f), (p - dir * 26f + n * 6f + Vector3.up * 7f, p + dir * 30f, 64f) };
        foreach (string time in new[] { "day", "evening", "night", "rain" })
        {
            yield return SetTime(time == "rain" ? "night" : time);
            if (lamps && lamps.FrontLightsOn != (time != "day")) lamps.SetControls(false, false, false, true, false);
            if (time == "rain") { NeonWeatherSettings.SetRain(true); for (int k = 0; k < 900; k++) yield return end; }
            for (int v = 0; v < views.Length; v++)
            {
                eye = views[v].e; aim = views[v].a; fov = views[v].f;
                Step2(false); yield return Settle(30); Photo("Look-" + time + (v + 1) + "-ohne");
                Step2(true); yield return Settle(30); Photo("Look-" + time + (v + 1) + "-mit");
            }
            Debug.Log("PROBE LOOK " + time + " cones=" + Stat("NeonNightAtmosphere", "Cones") + " rain=" + (NeonWeatherSystem.Instance != null ? NeonWeatherSystem.Instance.CurrentRain.ToString("F2", Inv) : "-"));
        }
        NeonWeatherSettings.SetRain(false);
    }

    // ---------- step 2 part B: sun shafts ----------
    IEnumerator Sonne()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(int.Parse(Environment.GetEnvironmentVariable("NEON_PROBE_LEVEL") ?? "5"));
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "Wald:2232:2187;Innenstadt:-300:-200").Split(';');
        foreach (string spot in spots)
        {
            var parts = spot.Split(':'); string name = parts[0];
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            var pos = road.Position3D;
            yield return Prepare(pos + Vector3.up * .75f); body.detectCollisions = false;
            car.transform.position = pos + Vector3.up * 60f; body.position = car.transform.position;
            yield return SetTime("day");
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(int.Parse(Environment.GetEnvironmentVariable("NEON_PROBE_LEVEL") ?? "5"));
            yield return Settle(240);
            var sun = RenderSettings.sun; Vector3 toSun = -sun.transform.forward;
            var flat = new Vector3(toSun.x, 0, toSun.z).normalized;
            foreach (float turn in new[] { 0f, 28f })
            {
                var look = Quaternion.AngleAxis(turn, Vector3.up) * flat;
                eye = pos + Vector3.up * 1.7f - look * 6f; aim = eye + look * 50f + Vector3.up * (50f * Mathf.Tan(Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f))) * .8f); fov = 62;
                Assign("NeonSunShafts.Enabled", "0"); yield return Settle(30); Photo("Sonne-" + name + "-" + turn.ToString("F0", Inv) + "-ohne");
                Assign("NeonSunShafts.Enabled", "1"); yield return Settle(30); Photo("Sonne-" + name + "-" + turn.ToString("F0", Inv) + "-mit");
                Debug.Log("PROBE SONNE " + name + " turn=" + turn + " ready=" + Stat("NeonSunShafts", "Ready") + " visibility=" + Stat("NeonSunShafts", "Visibility") + " sunUp=" + toSun.y.ToString("F2", Inv));
                if (turn == 0f && Environment.GetEnvironmentVariable("NEON_PROBE_MEASURE") == "1")
                {
                    foreach (int level in new[] { 5, 3 })
                    {
                        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                        foreach (string state in new[] { "0", "1", "0", "1" })
                        {
                            Assign("NeonSunShafts.Enabled", state); yield return Settle(60);
                            var wall = new double[150]; double previous = Time.realtimeSinceStartupAsDouble;
                            for (int i = 0; i < wall.Length; i++) { yield return end; double now = Time.realtimeSinceStartupAsDouble; wall[i] = (now - previous) * 1000; previous = now; }
                            Array.Sort(wall);
                            Debug.Log("PROBE SONNEKOSTEN " + name + " level=" + level + " shafts=" + state + " medianMs=" + wall[75].ToString("F3", Inv));
                        }
                    }
                    NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
                }
            }
        }
    }

    // ---------- building palette census: which models, which materials ----------
    IEnumerator Gebaeude()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        var done = new HashSet<string>(); var counts = new Dictionary<string, int>();
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "A:-300:-200;B:0:100;C:1137:1931;D:-312.61:2748.742;E:-1267.797:706.67").Split(';');
        foreach (string spot in spots)
        {
            var parts = spot.Split(':');
            var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv)));
            yield return Prepare(road.Position3D + Vector3.up * .75f); body.detectCollisions = false;
            car.transform.position = road.Position3D + Vector3.up * 200f; body.position = car.transform.position;
            yield return SetTime("day"); yield return Settle(200);
            var fresh = new List<(string id, LODGroup g)>();
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                string n = g.gameObject.name; int k = n.IndexOf(" / ");
                if (k < 0) continue;
                string id = n.Substring(k + 3).Replace("licensed real model ", "");
                counts[id] = (counts.TryGetValue(id, out int c) ? c : 0) + 1;
                if (done.Add(id)) fresh.Add((id, g));
            }
            foreach (var (id, g) in fresh)
            {
                if (!g) continue;
                var lods = g.GetLODs(); var r0 = lods.Length > 0 ? lods[0].renderers : new Renderer[0];
                long tris = 0; var mats = new HashSet<string>();
                foreach (var r in r0)
                {
                    if (r == null) continue;
                    var mf = r.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) for (int si = 0; si < mf.sharedMesh.subMeshCount; si++) tris += mf.sharedMesh.GetIndexCount(si) / 3;
                    foreach (var m in r.sharedMaterials)
                    {
                        if (!m) continue;
                        var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
                        mats.Add(m.name + "{" + m.shader.name + " kw=" + string.Join("+", m.shaderKeywords) + " tex=" + (t ? t.name + " " + t.width + "x" + t.height : "-") +
                            (m.HasProperty("_BaseMap") ? " st=" + m.GetTextureScale("_BaseMap").ToString("F1") : "") + " nrm=" + (m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") ? "y" : "n") + "}");
                    }
                }
                Debug.Log("PROBE BUILDING " + id + " spot=" + parts[0] + " lods=" + lods.Length + " lod0Tris=" + tris + " size=" + g.size.ToString("F1", Inv) + " mats=" + string.Join(" ", mats));
                var b = new Bounds(g.transform.position, Vector3.zero); foreach (var r in g.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                var fwd = g.transform.forward; fwd.y = 0; if (fwd.sqrMagnitude < .01f) fwd = Vector3.forward; fwd.Normalize();
                float dist = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 1.1f + 6f;
                eye = new Vector3(b.center.x, b.min.y + 1.8f, b.center.z) + fwd * dist + Vector3.Cross(Vector3.up, fwd) * dist * .25f; aim = b.center; fov = 55;
                yield return Settle(15); Photo("Gebaeude-" + id.Replace(' ', '_'));
            }
        }
        Debug.Log("PROBE BUILDINGCOUNTS " + string.Join(" ", counts.Select(kv => kv.Key + "=" + kv.Value)));
    }

    // ---------- step 3: townhouses instead of the generated residential blocks ----------
    IEnumerator Stadthaus()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var townhouses = Type.GetType("NeonTownhouses, Assembly-CSharp");
        var wanted = new HashSet<string> { "neo_compact_townhomes", "neo_linear_apartment_homes", "neo_l_corner_apartments", "neo_courtyard_apartments", "neo_stepped_terraces" };
        var spots = (Environment.GetEnvironmentVariable("NEON_PROBE_SPOTS") ?? "A:-300:-200;B:0:100;E:-1267.797:706.67").Split(';');
        int perSpot = int.Parse(Environment.GetEnvironmentVariable("NEON_PROBE_PERSPOT") ?? "2", Inv);
        var used = new HashSet<string>(); var halfWidth = new Dictionary<string, float>(); var halfDepth = new Dictionary<string, float>();
        foreach (string spot in spots)
        {
            var parts = spot.Split(':'); var at = new Vector2(float.Parse(parts[1], Inv), float.Parse(parts[2], Inv));
            var picks = new List<(NeonMapUrbanLayout.Building b, Vector3 front, Vector3 n, float h, float d)>();
            foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
            {
                if (b == null || !b.Placed || used.Contains(b.Id)) continue;
                float d = (b.Center - at).magnitude; if (d > 450f) continue;
                if (!wanted.Contains((string)townhouses.GetMethod("ModelId", Any).Invoke(null, new object[] { b }))) continue;
                var shape = NeonMapBuildingPhysicalEnvelope.For(b);
                if (shape.Height < 5.5f || shape.Height > 27f) continue;
                var F = new Vector3(shape.Front.x, 0, shape.Front.y).normalized;
                var mid = shape.Center + shape.Front.normalized * (shape.Size.y * .5f);
                var foot = NeonExactRoadLayout.Shared.Nearest(mid + shape.Front.normalized * 3f);
                var toRoad = foot.PositionXZ - mid;
                if (toRoad.magnitude > 26f || Vector2.Dot(toRoad, shape.Front.normalized) < 1f) continue;
                float g = NeonMapBuildingPhysicalEnvelope.Ground(b, shape, out _);
                picks.Add((b, new Vector3(mid.x, g, mid.y), F, shape.Height, d)); halfWidth[b.Id] = shape.Size.x * .5f; halfDepth[b.Id] = shape.Size.y * .5f;
            }
            picks.Sort((x, y) => x.d.CompareTo(y.d));
            for (int k = 0; k < Mathf.Min(perSpot, picks.Count); k++)
            {
                var (b, front, n, h, _) = picks[k]; used.Add(b.Id);
                var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(front.x, front.z) + new Vector2(n.x, n.z) * 12f);
                yield return Prepare(road.Position3D + Vector3.up * .75f); body.detectCollisions = false;
                car.transform.position = road.Position3D + Vector3.up * 200f; body.position = car.transform.position;
                yield return SetTime("day");
                for (int waited = 0; waited < 900; waited++) { yield return end; if (waited > 240 && Stat("NeonTownhouses", "Detailed") is int dd && dd > 0) break; }
                Debug.Log("PROBE TOWNHOUSES " + parts[0] + k + " " + b.Id + " h=" + h.ToString("F1", Inv) + " " + townhouses.GetMethod("Census", Any).Invoke(null, null));
                var side = Vector3.Cross(Vector3.up, n).normalized;
                var views = new[] {
                    ("nah", front + n * 15f + side * 6f + Vector3.up * 1.7f, front + Vector3.up * (h * .45f), 62f),
                    ("weit", front + n * 38f - side * 20f + Vector3.up * 6f, front + Vector3.up * (h * .35f), 58f),
                    ("eckeL", front + n * 9f - side * (halfWidth[b.Id] + 11f) + Vector3.up * 1.7f, front - n * halfDepth[b.Id] - side * halfWidth[b.Id] + Vector3.up * (h * .45f), 62f),
                    ("eckeR", front + n * 9f + side * (halfWidth[b.Id] + 11f) + Vector3.up * 1.7f, front - n * halfDepth[b.Id] + side * halfWidth[b.Id] + Vector3.up * (h * .45f), 62f) };
                foreach (var (vn, e, a, fv) in views)
                {
                    eye = e; eye.y = Mathf.Max(eye.y, NeonExactMapTerrain.SurfaceHeight(eye.x, eye.z) + 1.5f); aim = a; fov = fv;
                    foreach (string time in new[] { "day", "night" })
                    {
                        if ((vn == "weit" || vn.StartsWith("ecke")) && time == "night" && k > 0) continue;
                        yield return SetTime(time);
                        Assign("NeonTownhouses.Enabled", "0"); yield return Settle(30); Photo("Stadthaus-" + parts[0] + k + "-" + vn + "-" + time + "-vorher");
                        Assign("NeonTownhouses.Enabled", "1"); yield return Settle(40); Photo("Stadthaus-" + parts[0] + k + "-" + vn + "-" + time + "-nachher");
                    }
                }
                yield return SetTime("day");
            }
        }
    }

    IEnumerator Start()
    {
        end = new WaitForEndOfFrame();
        Application.runInBackground = true;
        output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        for (int i = 0; i < 55; i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        body = car.GetComponent<Rigidbody>();
        lighting = FindFirstObjectByType<NeonCityLighting>();
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        var hud = car.GetComponent<PrototypeDrivingHUD>();
        if (hud) hud.enabled = false;
        Debug.Log("PROBE DEVICE " + SystemInfo.graphicsDeviceName + " api=" + SystemInfo.graphicsDeviceType + " build=" + Application.buildGUID);
        // NEON_PROBE_ASSIGN: static fields set for the whole run, e.g. "NeonWeatherSettings.TestAfterRain=1".
        foreach (string pair in (Environment.GetEnvironmentVariable("NEON_PROBE_ASSIGN") ?? "").Split(';'))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0) Assign(pair.Substring(0, eq).Trim(), pair.Substring(eq + 1).Trim());
        }
        string task = Environment.GetEnvironmentVariable("NEON_PROBE") ?? "diagnose";
        if (task.Contains("diagnose")) yield return Diagnose();
        if (task.Contains("cost")) yield return Cost();
        if (task.Contains("trees")) yield return Trees();
        if (task.Contains("frames")) yield return Frames();
        if (task.Contains("rainstory")) yield return RainStory();
        if (task.Contains("spray")) yield return Spray();
        if (task.Contains("carparts")) yield return CarParts();
        if (task.Contains("nightstate")) yield return NightState();
        if (task.Contains("inventory")) yield return Inventory();
        if (task.Contains("trial")) yield return Trial();
        if (task.Contains("sweep")) yield return Sweep();
        if (task.Contains("nfs") && !task.Contains("nfs3") && !task.Contains("nfs4")) yield return Nfs();
        if (task.Contains("action")) yield return Action();
        if (task.Contains("event")) yield return Event();
        if (task.Contains("atlas")) yield return Atlas();
        if (task.Contains("city")) yield return City();
        if (task.Contains("drives")) yield return Drives();
        if (task.Contains("ruckler")) yield return Ruckler();
        if (task.Contains("allocs2")) yield return Allocs2();
        else if (task.Contains("allocs")) yield return Allocs();
        if (task.Contains("spiegel")) yield return Spiegel();
        if (task.Contains("fassade")) yield return Fassade();
        if (task.Contains("wuerfel")) yield return SpiegelDump();
        if (task.Contains("nfs3")) yield return Nfs3();
        if (task.Contains("nfs4")) yield return Nfs4();
        if (task.Contains("strasse")) yield return Strasse();
        if (task.Contains("laden")) yield return Laden();
        if (task.Contains("nahbild")) yield return Nah();
        if (task.Contains("props")) yield return Props();
        if (task.Contains("look")) yield return Look();
        if (task.Contains("sonne")) yield return Sonne();
        if (task.Contains("gebaeude")) yield return Gebaeude();
        if (task.Contains("stadthaus")) yield return Stadthaus();
        Debug.Log("DayProbe COMPLETE");
        Application.Quit(0);
    }
}
