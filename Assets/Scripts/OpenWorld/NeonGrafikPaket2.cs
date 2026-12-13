using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Grafik-Paket 2 (03.12.2026): photographed CC0 skies for evening and night, night haze, a second lawn scan.
// Concept and asset list: Projektmaterial/Grafik20261203/Konzept-NFS-Forza.md.
//  - The asset bundle StreamingAssets/NeonStreet/neonpaket2 (built in a separate bundle project, see
//    Buildkopien/Grafik-20261203/BundleProjekt) holds the sky shader "NeonDistrict/Paket2 Sky", the Poly Haven
//    skies kloppenheim_07 (overcast night), kloppenheim_02 (clear night, stars only) and kloppenheim_06
//    (evening) as BC6H, and the ambientCG lawn Grass005. It is loaded asynchronously; until it is ready the
//    old gradient skies stay.
//  - Night: the overcast sky, stars in the darkest cloud gaps (not while it rains) and a warm city light dome
//    that lights the cloud bases (NFS). Evening: the photographed sky after sunset, its sun softly clamped.
//  - Haze at evening and night: the player has only the linear fog variants (exponential fog is stripped), so
//    the night fog never rendered. Now linear, ending well behind the view distance, so the skyline stays.
//  - Lawn: the "Native map Land/Park" ground can get the Grass005 scan instead of Grass004 (LawnOn, off: no visible gain).
//  - Teil B: the jacaranda street tree (NeonGrafikJacaranda, own bundle neonjacaranda), ticked from here.
//  - Grafik-Paket 3 (NeonGrafikPaket3, own bundle neonpaket3: patched lit shaders), ticked from here.
// Always on together with Grafik-Paket 1 (no key switch). Off from the start, for diagnostics: -neon-paket2-aus.
// Tunables are internal static fields for the DayProbe photo harness (bools as 0/1).
internal static class NeonGrafikPaket2
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-paket2-aus") < 0;
    // LawnOn: Grass004 -> Grass005 changed almost nothing visible (the ground shader's meadow treatment rules), off.
    internal static bool SkiesOn = true, HazeOn = true, WeatherFogLinearOn = true, LawnOn = false;

    // Night sky (raw panorama units: the overcast night has a median of about .30).
    // Photo sweep 03.12.2026 (Paket2-B): first try .52 looked like twilight, stars 1 like the countryside.
    internal static float NightExposure = .30f, NightSaturation = .75f, NightClamp = 1.0f, NightHorizonEnd = .16f;
    internal static Color NightTint = new Color(.74f, .86f, 1.18f);
    internal static Color GlowColor = new Color(1f, .62f, .34f);
    internal static float GlowStrength = .09f, GlowHeight = .24f, GlowCloud = .70f, GlowCloudLow = .22f, GlowRain = 1f;
    internal static float Stars = .25f, StarGapLow = .19f, StarGapHigh = .25f, StarClamp = 1.2f;
    // Evening sky (median about .8; sun 4.7 degrees above the photographed horizon, turned to the day sun bearing).
    // First try .42 looked like day; .15 with a cool tint is the blue hour under the lamps.
    internal static float EveningExposure = .15f, EveningSaturation = 1f, EveningClamp = 2f, EveningHorizonEnd = .12f;
    internal static float EveningGlow = .025f, EveningRotation = .018f;
    internal static Color EveningTint = new Color(.80f, .86f, 1.12f);
    // Evening/night haze: start in metres, end as a share of the far clip (35 % haze at the view distance).
    internal static float NightHazeStart = 120f, NightHazeClipShare = 2.4f;

    internal static bool On => Enabled && NeonGrafikPaket1.On;
    internal static bool Ready => nightSky != null;
    internal static bool NightHaze => On && HazeOn;
    internal static bool LinearWeatherFog => On && WeatherFogLinearOn;

    static AssetBundleCreateRequest bundleRequest;
    static AssetBundleRequest assetsRequest;
    static AssetBundle bundle;
    static bool started, failed, skyChanged;
    static Material nightSky, eveningSky;
    static Texture2D lawnColor, lawnNormal;
    static float lastRain = -1f, nextRainCheck, nextLawnScan;
    static readonly int ExposureId = Shader.PropertyToID("_Exposure"), SkyExposureId = Shader.PropertyToID("_SkyExposure"),
        TintId = Shader.PropertyToID("_SkyTint"), SaturationId = Shader.PropertyToID("_Saturation"), RotationId = Shader.PropertyToID("_RotationU"),
        ClampId = Shader.PropertyToID("_SunClamp"), HorizonId = Shader.PropertyToID("_HorizonColor"), BandId = Shader.PropertyToID("_HorizonBand"),
        GlowColorId = Shader.PropertyToID("_GlowColor"), GlowId = Shader.PropertyToID("_GlowParams"), StarsId = Shader.PropertyToID("_StarParams");

    // Ticked by NeonGrafikPaket1.Tick (once per frame).
    internal static void Tick()
    {
        if (!Enabled) return;
        NeonGrafikJacaranda.Tick();
        NeonGrafikPaket3.Tick();
        if (!Ready && !failed) Load();
        if (!Ready) return;
        UpdateLawn();
        float now = Time.unscaledTime;
        if (now < nextRainCheck) return;
        nextRainCheck = now + .5f;
        float rain = NeonWeatherSystem.Instance != null ? NeonWeatherSystem.Instance.CurrentRain : 0f;
        if (Mathf.Abs(rain - lastRain) < .02f) return;
        var current = RenderSettings.skybox;
        if (current == nightSky) Configure(nightSky, false);
        else if (current == eveningSky) Configure(eveningSky, true);
    }

    // The visible sky for the time of day, or null for the old one (called from NeonCityLighting.SkyFor,
    // after the fog colour of the time of day is set).
    internal static Material SkyFor(bool night, bool evening)
    {
        if (!night || !On || !SkiesOn || !Ready) return null;
        var sky = evening ? eveningSky : nightSky;
        Configure(sky, evening);
        return sky;
    }

    // The sky material changed (bundle ready): NeonCityLighting.ApplyTime captures the sky reflection again.
    internal static void MarkSkyChanged() => skyChanged = true;
    internal static bool ConsumeSkyChanged() { bool changed = skyChanged; skyChanged = false; return changed; }

    internal static string State => !Enabled ? "aus" : failed ? "fehlt" : !Ready ? "laedt" : !On ? "alt" : "paket2";

    static void Configure(Material sky, bool evening)
    {
        float rain = NeonWeatherSystem.Instance != null ? NeonWeatherSystem.Instance.CurrentRain : 0f;
        lastRain = rain;
        sky.SetFloat(ExposureId, 1f);
        sky.SetColor(HorizonId, RenderSettings.fogColor);
        if (evening)
        {
            sky.SetFloat(SkyExposureId, EveningExposure);
            sky.SetColor(TintId, EveningTint);
            sky.SetFloat(SaturationId, EveningSaturation);
            sky.SetFloat(RotationId, EveningRotation);
            sky.SetFloat(ClampId, EveningClamp);
            sky.SetVector(BandId, new Vector4(0f, EveningHorizonEnd, 0f, 0f));
            sky.SetColor(GlowColorId, GlowColor);
            sky.SetVector(GlowId, new Vector4(EveningGlow, GlowHeight, 0f, GlowCloudLow));
            sky.SetVector(StarsId, Vector4.zero);
            return;
        }
        float wet = Mathf.Clamp01(rain * 4f);
        sky.SetFloat(SkyExposureId, NightExposure);
        sky.SetColor(TintId, NightTint);
        sky.SetFloat(SaturationId, NightSaturation);
        sky.SetFloat(RotationId, 0f);
        sky.SetFloat(ClampId, NightClamp);
        sky.SetVector(BandId, new Vector4(0f, NightHorizonEnd, 0f, 0f));
        sky.SetColor(GlowColorId, GlowColor);
        sky.SetVector(GlowId, new Vector4(GlowStrength * (1f + GlowRain * wet), GlowHeight, GlowCloud, GlowCloudLow));
        sky.SetVector(StarsId, new Vector4(Stars * (1f - wet), StarGapLow, StarGapHigh, StarClamp));
    }

    static void Load()
    {
        if (!started)
        {
            started = true;
            string path = Path.Combine(Application.streamingAssetsPath, "NeonStreet", "neonpaket2");
            if (!File.Exists(path)) { failed = true; Debug.LogWarning("GRAFIK-PAKET2: bundle missing " + path); return; }
            bundleRequest = AssetBundle.LoadFromFileAsync(path);
            return;
        }
        if (bundleRequest != null)
        {
            if (!bundleRequest.isDone) return;
            bundle = bundleRequest.assetBundle;
            bundleRequest = null;
            if (bundle == null) { failed = true; Debug.LogWarning("GRAFIK-PAKET2: bundle could not be opened"); return; }
            assetsRequest = bundle.LoadAllAssetsAsync();
            return;
        }
        if (assetsRequest == null || !assetsRequest.isDone) return;
        Shader shader = null;
        var textures = new Dictionary<string, Texture2D>();
        foreach (var asset in assetsRequest.allAssets)
        {
            if (asset is Shader s) shader = s;
            else if (asset is Texture2D t) textures[t.name] = t;
        }
        assetsRequest = null;
        textures.TryGetValue("NightClouds", out var clouds);
        textures.TryGetValue("NightClear", out var clear);
        textures.TryGetValue("Evening", out var evening);
        textures.TryGetValue("LawnColor", out lawnColor);
        textures.TryGetValue("LawnNormal", out lawnNormal);
        if (shader == null || !shader.isSupported || clouds == null || evening == null)
        {
            failed = true;
            Debug.LogWarning("GRAFIK-PAKET2: sky incomplete (shader " + (shader == null ? "missing" : shader.isSupported ? "ok" : "not supported") +
                ", night " + (clouds != null) + ", evening " + (evening != null) + ")");
            return;
        }
        nightSky = new Material(shader) { name = "Paket 2 night sky", hideFlags = HideFlags.DontSave };
        nightSky.SetTexture("_SkyTex", clouds);
        if (clear != null) nightSky.SetTexture("_StarTex", clear);
        eveningSky = new Material(shader) { name = "Paket 2 evening sky", hideFlags = HideFlags.DontSave };
        eveningSky.SetTexture("_SkyTex", evening);
        Debug.Log("GRAFIK-PAKET2: ready, skies " + clouds.width + "/" + evening.width + ", stars " + (clear != null) + ", lawn " + (lawnColor != null && lawnNormal != null));
        skyChanged = true;
        // A night that is already on screen switches to the new sky now (re-applies the time of day).
        if (On && NeonCityLighting.NightActive)
            NeonGraphicsPresentation.SetProfile(NeonGraphicsPresentation.ActiveLook, NeonGraphicsPresentation.ProfileAntialiasing);
    }

    // ---------- lawn ----------
    sealed class LawnSlot { public Material material; public Texture baseMap, normalMap; }
    static readonly List<LawnSlot> lawns = new List<LawnSlot>();
    static bool lawnApplied;

    static void UpdateLawn()
    {
        if (lawnColor == null || lawnNormal == null) return;
        // The streamed map ground creates one material per cover; find Land and Park once they exist.
        if (lawns.Count < 2 && Time.unscaledTime >= nextLawnScan)
        {
            nextLawnScan = Time.unscaledTime + 3f;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || (m.name != "Native map Land" && m.name != "Native map Park") || !m.HasProperty("_BaseMap")) continue;
                if (lawns.Exists(s => s.material == m)) continue;
                lawns.Add(new LawnSlot { material = m, baseMap = m.GetTexture("_BaseMap"), normalMap = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null });
                if (lawnApplied) Apply(lawns[lawns.Count - 1], true);
            }
        }
        bool want = On && LawnOn;
        if (want == lawnApplied) return;
        lawnApplied = want;
        foreach (var slot in lawns) Apply(slot, want);
    }

    static void Apply(LawnSlot slot, bool paket2)
    {
        if (slot.material == null) return;
        slot.material.SetTexture("_BaseMap", paket2 ? lawnColor : slot.baseMap);
        if (slot.material.HasProperty("_BumpMap")) slot.material.SetTexture("_BumpMap", paket2 ? lawnNormal : slot.normalMap);
    }
}
