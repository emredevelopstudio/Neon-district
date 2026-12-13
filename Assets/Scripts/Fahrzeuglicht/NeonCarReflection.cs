using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The lit city in the player car's paint, glass and rims from dusk on. The scene's
// environment reflection is a sky-only probe, so at night the car mirrored a dark blue sky
// and nothing else. Two realtime reflection probes now ride with the car and take turns: one
// is captured (one cube face per frame, from the centre of the car with the car itself
// hidden, without the sun's shadow map and with coarser LODs) while the other, complete one
// lights the car. Street lanterns are instanced for the main camera only, so their bulbs are
// added to the capture as bright sprites; the shop-front neon draws itself into it. The
// active box hugs the body, so nothing else reads it (the road shader ignores probes). By
// day the sky reflection stays (the street made the paint duller, not better). Ultra 256 px,
// High and Very High 128 px; lower levels, interiors and loading screens: off.
internal static class NeonCarReflection
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-carreflection") < 0;
    internal static float FarClip = 120f, LodScale = .5f, EveningGain = 1.8f, NightGain = 2.6f, Margin = .35f, StandingRefresh = 1.5f;
    internal static float LampLevel = 14f, LampSize = .9f, LampRange = 95f;
    internal static bool Daytime;
    internal static int UltraResolution = 256, HighResolution = 128;
    public static int Captures { get; private set; }
    public static int Faces { get; private set; }
    public static bool Active => shown >= 0;

    static readonly ReflectionProbe[] probes = new ReflectionProbe[2];
    static int shown = -1, rendering = -1, renderId = -1;
    static bool stale; static Vector3 startedAt; static float startedTime;
    static PrototypeCarController car; static float nextSearch, nextParts;
    static readonly List<Renderer> parts = new List<Renderer>(256), hidden = new List<Renderer>(256), scan = new List<Renderer>(256);
    static Bounds local; static int partCount = -1;
    static bool hooked, inFace; static Light sun; static LightShadows sunWas; static float lodWas;
    // The box of the probe being captured is parked far below the map.
    static readonly Vector3 Away = new Vector3(0f, -6000f, 0f);

    internal static bool IsOwnCamera(Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.Reflection || renderId < 0 || rendering < 0 || probes[rendering] == null) return false;
        return (camera.transform.position - probes[rendering].transform.position).sqrMagnitude < .04f;
    }

    internal static void Tick()
    {
        int level = QualitySettings.GetQualityLevel();
        bool want = Enabled && level >= 3 && (NeonCityLighting.NightActive || Daytime) && !NeonGraphicsQuality.LegacyProfile &&
            !NeonGraphicsQuality.InteriorShadowsActive && !NeonWorldLoading.IsLoading;
        if (want && car == null && Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 2f;
            car = UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
            partCount = -1;
        }
        want &= car != null && car.isActiveAndEnabled;
        if (!want) { Stop(); return; }
        if (!hooked)
        {
            hooked = true;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }
        if (partCount < 0 || Time.unscaledTime >= nextParts) { nextParts = Time.unscaledTime + 1.5f; Scan(); }
        if (parts.Count == 0) { Stop(); return; }
        int resolution = level >= 5 ? UltraResolution : HighResolution;
        for (int i = 0; i < 2; i++)
        {
            if (probes[i] == null) probes[i] = Create(i);
            var probe = probes[i];
            if (!probe.gameObject.activeSelf) probe.gameObject.SetActive(true);
            if (probe.resolution != resolution) probe.resolution = resolution;
            if (probe.farClipPlane != FarClip) probe.farClipPlane = FarClip;
        }
        // Box around the car in world axes, capture point in its centre.
        var t = car.transform; var e = local.extents;
        Vector3 ax = t.TransformVector(new Vector3(e.x, 0f, 0f)), ay = t.TransformVector(new Vector3(0f, e.y, 0f)), az = t.TransformVector(new Vector3(0f, 0f, e.z));
        var half = new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x), Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y), Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
        Vector3 centre = t.TransformPoint(local.center), size = half * 2f + Vector3.one * (2f * Margin);
        // A capture is never interrupted: a paused probe finishes its faces first. After a
        // pause the car waits for a fresh capture instead of showing an old place.
        if (renderId >= 0 && probes[rendering].IsFinishedRendering(renderId))
        {
            if (!stale) { Captures++; shown = rendering; rendering = 1 - rendering; }
            stale = false; renderId = -1;
        }
        if (renderId < 0)
        {
            if (rendering < 0) rendering = 0;
            // Driving: one capture after the other. Standing: a refresh every StandingRefresh s.
            bool still = shown >= 0 && (centre - startedAt).sqrMagnitude < 1f && Time.unscaledTime - startedTime < StandingRefresh;
            if (!still) { renderId = probes[rendering].RenderProbe(); startedAt = centre; startedTime = Time.unscaledTime; }
        }
        float intensity = RenderSettings.reflectionIntensity * (NeonCityLighting.EveningActive ? EveningGain : NeonCityLighting.NightActive ? NightGain : 1f);
        for (int i = 0; i < 2; i++)
        {
            var probe = probes[i];
            probe.transform.position = centre;
            probe.size = size;
            probe.center = i == shown ? Vector3.zero : Away;
            probe.intensity = intensity;
        }
    }

    static ReflectionProbe Create(int index)
    {
        var go = new GameObject("Player car reflection " + index) { hideFlags = HideFlags.DontSave };
        UnityEngine.Object.DontDestroyOnLoad(go);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.hdr = true; probe.boxProjection = false;
        probe.importance = 100; probe.blendDistance = .3f;
        probe.clearFlags = ReflectionProbeClearFlags.Skybox;
        probe.nearClipPlane = .3f; probe.farClipPlane = FarClip; probe.shadowDistance = 0f;
        probe.cullingMask = ~((1 << 2) | (1 << 5) | (1 << 28));
        probe.center = Away;
        return probe;
    }

    // Nothing reads the probes any more; a capture in progress runs out and is thrown away.
    static void Stop()
    {
        if (shown < 0 && (stale || renderId < 0)) return;
        shown = -1; stale = renderId >= 0;
        foreach (var probe in probes) if (probe != null) probe.center = Away;
    }

    // The car's renderers and their box in car space, again whenever the model changes.
    static void Scan()
    {
        car.GetComponentsInChildren(true, scan);
        if (scan.Count == partCount) { scan.Clear(); return; }
        partCount = scan.Count;
        parts.Clear(); bool any = false; local = default;
        foreach (var r in scan)
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            parts.Add(r);
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            var world = r.bounds;
            if ((world.center - car.transform.position).sqrMagnitude > 16f || world.size.magnitude > 7f) continue;
            Bounds b = world; Transform space = null;
            if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null) { b = filter.sharedMesh.bounds; space = r.transform; }
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = car.transform.InverseTransformPoint(space != null ? space.TransformPoint(corner) : corner);
                if (!any) { local = new Bounds(p, Vector3.zero); any = true; } else local.Encapsulate(p);
            }
        }
        scan.Clear();
        if (!any) parts.Clear();
    }

    static void Begin(ScriptableRenderContext context, Camera camera)
    {
        if (inFace || !IsOwnCamera(camera)) return;
        inFace = true; Faces++;
        sun = RenderSettings.sun;
        if (sun != null) { sunWas = sun.shadows; sun.shadows = LightShadows.None; }
        lodWas = QualitySettings.lodBias; QualitySettings.lodBias = lodWas * LodScale;
        hidden.Clear();
        foreach (var r in parts) if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
        Lamps(camera);
    }

    // ---------- lantern bulbs in the capture ----------
    static NeonMapStreetLampBank lampBank; static bool lampBankSearched;
    static readonly List<NeonMapStreetFurniturePlan.Fixture> fixtures = new List<NeonMapStreetFurniturePlan.Fixture>(128);
    static readonly List<Vector3> lv = new List<Vector3>(512); static readonly List<Color> lc = new List<Color>(512);
    static readonly List<Vector2> lu = new List<Vector2>(512); static readonly List<int> li = new List<int>(768);
    static Mesh lampMesh; static Material lampMaterial;
    static void Lamps(Camera camera)
    {
        if (!NeonCityLighting.NightActive || LampLevel <= 0f || !NeonMapRebuildMode.Enabled || !NeonMapStreetFurniturePlan.Ready) return;
        if (!lampBankSearched) { lampBankSearched = true; lampBank = Resources.Load<NeonMapStreetLampBank>(NeonMapStreetLampBank.ResourcePath); }
        if (lampBank == null) return;
        if (lampMaterial == null)
        {
            var soft = NeonLampGlare.SharedSoftMaterial;
            if (soft == null) return;
            lampMaterial = new Material(soft) { name = "Car reflection lantern bulbs", hideFlags = HideFlags.DontUnloadUnusedAsset };
            lampMaterial.SetFloat("_Cull", 0f);
        }
        Vector3 eye = camera.transform.position;
        fixtures.Clear(); NeonMapStreetFurniturePlan.Query(new Vector2(eye.x, eye.z), LampRange, fixtures);
        lv.Clear(); lc.Clear(); lu.Clear(); li.Clear();
        var warm = new Color(1f, .82f, .6f) * LampLevel; warm.a = 1f;
        foreach (var f in fixtures)
        {
            Vector3 bulb = Matrix4x4.TRS(f.Foot - Vector3.up * (lampBank.rootBounds.min.y * f.Scale), Quaternion.Euler(0f, f.Yaw, 0f), Vector3.one * f.Scale).MultiplyPoint3x4(lampBank.bulbInRoot);
            Vector3 toEye = eye - bulb; float distance = toEye.magnitude;
            if (distance < 1.5f || distance > LampRange) continue;
            toEye /= distance;
            Vector3 right = Vector3.Cross(Vector3.up, toEye); if (right.sqrMagnitude < .001f) right = Vector3.right; right = right.normalized;
            Vector3 up = Vector3.Cross(toEye, right);
            float size = LampSize * f.Scale * Mathf.Max(1f, distance / 30f);
            int v = lv.Count; Vector3 c = bulb + toEye * .3f, rx = right * size * .5f, ry = up * size * .5f;
            lv.Add(c - rx - ry); lv.Add(c - rx + ry); lv.Add(c + rx + ry); lv.Add(c + rx - ry);
            lu.Add(new Vector2(0f, 0f)); lu.Add(new Vector2(0f, 1f)); lu.Add(new Vector2(1f, 1f)); lu.Add(new Vector2(1f, 0f));
            lc.Add(warm); lc.Add(warm); lc.Add(warm); lc.Add(warm);
            li.Add(v); li.Add(v + 1); li.Add(v + 2); li.Add(v); li.Add(v + 2); li.Add(v + 3);
        }
        if (li.Count == 0) return;
        if (lampMesh == null) { lampMesh = new Mesh { name = "Car reflection lantern bulbs", hideFlags = HideFlags.DontUnloadUnusedAsset }; lampMesh.MarkDynamic(); }
        lampMesh.Clear(); lampMesh.SetVertices(lv); lampMesh.SetColors(lc); lampMesh.SetUVs(0, lu); lampMesh.SetTriangles(li, 0, true);
        var rp = new RenderParams(lampMaterial) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, worldBounds = lampMesh.bounds, layer = 0 };
        Graphics.RenderMesh(rp, lampMesh, 0, Matrix4x4.identity);
    }

    static void End(ScriptableRenderContext context, Camera camera)
    {
        if (!inFace) return;
        inFace = false;
        if (sun != null) sun.shadows = sunWas;
        QualitySettings.lodBias = lodWas;
        foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
        hidden.Clear();
    }
}
