using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Light in the air from dusk on: a soft cone of light under every street lantern near the
// camera, faint in clear air and clearly visible in rain (the drops scatter it). (Headlamp
// beams were tried and dropped: seen from the chase camera they read as thin lines.) Camera-facing additive quads with a generated
// cone profile, drawn with a copy of the lamp-glare particle material (same shader and
// keywords: no new GPU program), no real lights. Off: -neon-no-lightcones.
internal static class NeonNightAtmosphere
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-lightcones") < 0;
    internal static float ConeLevel = .075f, EveningScale = .7f, RainGain = 2.6f, Range = 130f, ConeRadius = 2.6f;
    public static int Cones { get; private set; }

    static bool installed;
    static Mesh mesh; static Material material;
    static NeonMapStreetLampBank lampBank; static bool lampBankSearched;
    static readonly List<NeonMapStreetFurniturePlan.Fixture> fixtures = new List<NeonMapStreetFurniturePlan.Fixture>(128);
    static readonly List<Vector3> v = new List<Vector3>(1024); static readonly List<Color> c = new List<Color>(1024);
    static readonly List<Vector2> u = new List<Vector2>(1024); static readonly List<int> i = new List<int>(1536);

    // Night haze: the outdoor night fog (exponential squared) is a little denser, so lit towers
    // and the far city sink into a soft glow. Interiors keep their fog off.
    internal static float NightHaze = .0028f, EveningHaze = .0022f;
    internal static void Tick()
    {
        if (!Enabled) return;
        if (!installed) { installed = true; RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw; }
        if (NeonCityLighting.NightActive && RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared && RenderSettings.fogDensity > 0f)
        {
            float haze = NeonCityLighting.EveningActive ? EveningHaze : NightHaze;
            if (RenderSettings.fogDensity < haze) RenderSettings.fogDensity = haze;
        }
    }

    static bool Material()
    {
        if (material != null) return true;
        var soft = NeonLampGlare.SharedSoftMaterial;
        if (soft == null) return false;
        material = new Material(soft) { name = "Light cones", hideFlags = HideFlags.DontUnloadUnusedAsset };
        material.SetFloat("_Cull", 0f);
        const int w = 64, h = 128;
        var t = new Texture2D(w, h, TextureFormat.RGBAHalf, true, true) { name = "Light cone profile", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float down = 1f - (y + .5f) / h;                 // 0 at the lamp (top), 1 on the ground
                float half = .07f + .93f * down;                   // the cone widens towards the ground
                float across = Mathf.Abs((x + .5f) / w - .5f) * 2f / half;
                float edge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1f, across));
                float fall = Mathf.Pow(1f - down, 1.15f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .06f, down)) + .12f * (1f - down);
                float core = Mathf.Exp(-across * across * 2.2f);
                float a = edge * fall * (.55f + .45f * core);
                px[y * w + x] = new Color(a, a, a, a);
            }
        t.SetPixels(px); t.Apply(true, true);
        material.SetTexture("_BaseMap", t);
        return true;
    }

    static void Quad(Vector3 top, Vector3 bottom, Vector3 side, float topHalf, float bottomHalf, Color colour)
    {
        int k = v.Count;
        // The texture holds the cone shape, so the quad is a plain trapezoid wide enough for it.
        v.Add(bottom - side * bottomHalf); v.Add(top - side * topHalf); v.Add(top + side * topHalf); v.Add(bottom + side * bottomHalf);
        u.Add(new Vector2(0f, 0f)); u.Add(new Vector2(0f, 1f)); u.Add(new Vector2(1f, 1f)); u.Add(new Vector2(1f, 0f));
        c.Add(colour); c.Add(colour); c.Add(colour); c.Add(colour);
        i.Add(k); i.Add(k + 1); i.Add(k + 2); i.Add(k); i.Add(k + 2); i.Add(k + 3);
    }

    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
        Cones = 0;
        if (!Enabled || !NeonCityLighting.NightActive || NeonWorldLoading.SuppressCameraRendering(camera) || !NeonMapRebuildMode.Enabled) return;
        if (!Material()) return;
        float rain = Mathf.Clamp01(NeonWeatherSystem.Instance != null ? NeonWeatherSystem.Instance.CurrentRain : 0f);
        float level = (NeonCityLighting.EveningActive ? EveningScale : 1f) * (1f + RainGain * rain);
        v.Clear(); c.Clear(); u.Clear(); i.Clear();
        Vector3 eye = camera.transform.position;
        // Street lanterns.
        if (!lampBankSearched) { lampBankSearched = true; lampBank = Resources.Load<NeonMapStreetLampBank>(NeonMapStreetLampBank.ResourcePath); }
        if (lampBank != null && NeonMapStreetFurniturePlan.Ready)
        {
            fixtures.Clear(); NeonMapStreetFurniturePlan.Query(new Vector2(eye.x, eye.z), Range, fixtures);
            var warm = new Color(1f, .8f, .58f);
            foreach (var f in fixtures)
            {
                Vector3 bulb = Matrix4x4.TRS(f.Foot - Vector3.up * (lampBank.rootBounds.min.y * f.Scale), Quaternion.Euler(0f, f.Yaw, 0f), Vector3.one * f.Scale).MultiplyPoint3x4(lampBank.bulbInRoot);
                float distance = Vector3.Distance(eye, bulb);
                if (distance < 3f || distance > Range) continue;
                Vector3 ground = new Vector3(bulb.x, f.Foot.y, bulb.z);
                Vector3 toEye = eye - (bulb + ground) * .5f; toEye.y = 0f;
                if (toEye.sqrMagnitude < .01f) continue;
                Vector3 side = Vector3.Cross(Vector3.up, toEye.normalized);
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Range * .65f, Range, distance));
                float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 9f, distance));   // no wall of light in the face
                var colour = warm * (ConeLevel * level * fade * near); colour.a = 1f;
                Quad(bulb + Vector3.down * .15f, ground, side, ConeRadius * f.Scale, ConeRadius * f.Scale, colour);
                Cones++;
            }
        }
        if (i.Count == 0) return;
        if (mesh == null) { mesh = new Mesh { name = "Light cones", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontUnloadUnusedAsset }; mesh.MarkDynamic(); }
        mesh.Clear(); mesh.SetVertices(v); mesh.SetColors(c); mesh.SetUVs(0, u); mesh.SetTriangles(i, 0, false);
        mesh.bounds = new Bounds(eye, Vector3.one * (Range * 2f + 50f));
        var rp = new RenderParams(material) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = mesh.bounds, layer = 0,
            lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off };
        Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
    }
}
