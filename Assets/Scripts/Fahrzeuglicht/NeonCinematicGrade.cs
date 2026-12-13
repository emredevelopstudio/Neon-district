using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The racing-game camera finish: a soft vignette (slightly stronger after dusk) and a colour
// grade per time of day through URP's user colour lookup - day with more punch (S-curve,
// vibrance, warm highlights over slightly cool shadows), evening teal and orange, night in
// the street-racer palette (teal-blue shadows, magenta-warm highlights, deeper blacks). The
// lookup tables are generated here (32^3, 2D strips); URP applies vignette and lookup inside
// the existing uber post pass without a shader keyword, so no new GPU program. One runtime
// global volume; nothing in the scenes or the display calibration changes.
// Off: -neon-no-vignette, -neon-no-grade.
internal static class NeonCinematicGrade
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-vignette") < 0;
    internal static bool GradeEnabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-grade") < 0;
    internal static float DayVignette = .17f, NightVignette = .23f, Smoothness = .42f;
    internal static float DayGrade = .85f, EveningGrade = .9f, NightGrade = .9f;
    // Grafik-Paket 1 (Forza day): softer S-curve, neutral whites, olive instead of neon greens, a touch more sky blue.
    // The 01.12 day table stays as "day-alt" (used with -neon-paket1-aus).
    internal static float DayLutContrast = .14f, DayLutSaturation = 1.06f, DayLutBlack = .003f;
    internal static float DayGreenSaturation = .72f, DayGreenHueShift = -7f, DaySkySaturation = 1.06f;
    static Volume volume; static Vignette vignette; static ColorLookup lookup;
    static Texture2D dayLut, dayAltLut, eveningLut, nightLut;
    static Vector4 dayKey = new Vector4(0f, 0f, 0f, float.MinValue);

    internal static void Tick()
    {
        if (volume == null)
        {
            if (!Enabled && !GradeEnabled) return;
            var go = new GameObject("Neon cinematic vignette (runtime only)") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Neon cinematic vignette";
            vignette = profile.Add<Vignette>();
            vignette.color.Override(Color.black); vignette.center.Override(new Vector2(.5f, .5f)); vignette.rounded.Override(false);
            lookup = profile.Add<ColorLookup>();
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 1150f; volume.sharedProfile = profile;
        }
        float target = !Enabled ? 0f : NeonCityLighting.NightActive ? NightVignette : DayVignette;
        if (vignette.intensity.value != target || !vignette.intensity.overrideState) vignette.intensity.Override(target);
        if (vignette.smoothness.value != Smoothness || !vignette.smoothness.overrideState) vignette.smoothness.Override(Smoothness);
        if (lookup == null) return;
        if (!GradeEnabled) { if (lookup.contribution.value != 0f) lookup.contribution.Override(0f); return; }
        if (dayLut == null) { dayLut = Lut("day"); dayAltLut = Lut("day-alt"); eveningLut = Lut("evening"); nightLut = Lut("night"); }
        // The photo harness may change the day table's parameters at runtime: rebuild it then (CPU only).
        var key = new Vector4(DayLutContrast + DayLutBlack * 10f, DayLutSaturation, DayGreenSaturation + DaySkySaturation * 10f, DayGreenHueShift);
        if (key != dayKey) { if (dayKey.w != float.MinValue) { UnityEngine.Object.Destroy(dayLut); dayLut = Lut("day"); } dayKey = key; }
        bool evening = NeonCityLighting.EveningActive, night = NeonCityLighting.NightActive && !evening;
        var texture = night ? nightLut : evening ? eveningLut : NeonGrafikPaket1.On ? dayLut : dayAltLut;
        float strength = night ? NightGrade : evening ? EveningGrade : DayGrade;
        if (lookup.texture.value != texture || !lookup.texture.overrideState) lookup.texture.Override(texture);
        if (lookup.contribution.value != strength || !lookup.contribution.overrideState) lookup.contribution.Override(strength);
    }

    // ---------- lookup tables (sRGB in, sRGB out) ----------
    const int Size = 32;
    static Texture2D Lut(string look)
    {
        var t = new Texture2D(Size * Size, Size, TextureFormat.RGBAHalf, false, true)
            { name = "Neon grade " + look, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 0, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color[Size * Size * Size];
        for (int g = 0; g < Size; g++)
            for (int b = 0; b < Size; b++)
                for (int r = 0; r < Size; r++)
                {
                    var c = new Color(r / (Size - 1f), g / (Size - 1f), b / (Size - 1f));
                    px[g * Size * Size + b * Size + r] = Grade(c, look);
                }
        t.SetPixels(px); t.Apply(false, true);
        return t;
    }

    static float Luma(Color c) => c.r * .2126f + c.g * .7152f + c.b * .0722f;
    static float Curve(float x, float amount)
    {
        // Filmic S-curve around mid grey; amount 0 = identity.
        float s = x * x * (3f - 2f * x);
        return Mathf.Lerp(x, s, amount);
    }
    static Color Grade(Color c, string look)
    {
        float contrast, saturation, black;
        Color shadowTint, highlightTint;
        switch (look)
        {
            case "night":   // street-racer night
                contrast = .32f; saturation = 1.18f; black = .018f;
                shadowTint = new Color(-.012f, .012f, .04f); highlightTint = new Color(.03f, -.008f, .022f); break;
            case "evening": // teal and orange
                contrast = .26f; saturation = 1.12f; black = .01f;
                shadowTint = new Color(-.016f, .01f, .032f); highlightTint = new Color(.038f, .014f, -.022f); break;
            case "day-alt": // punchy daylight (01.12.2026)
                contrast = .22f; saturation = 1.1f; black = .006f;
                shadowTint = new Color(-.006f, .0f, .014f); highlightTint = new Color(.02f, .008f, -.012f); break;
            default:        // open, high-key daylight (Grafik-Paket 1)
                contrast = DayLutContrast; saturation = DayLutSaturation; black = DayLutBlack;
                shadowTint = new Color(-.006f, .0f, .012f); highlightTint = new Color(.006f, .003f, -.004f); break;
        }
        var o = new Color(Curve(c.r, contrast), Curve(c.g, contrast), Curve(c.b, contrast));
        float l = Luma(o);
        // Vibrance: more saturation for muted colours than for already strong ones.
        float maxc = Mathf.Max(o.r, Mathf.Max(o.g, o.b)), minc = Mathf.Min(o.r, Mathf.Min(o.g, o.b));
        float chroma = maxc - minc, gain = Mathf.Lerp(saturation, 1f + (saturation - 1f) * .35f, Mathf.Clamp01(chroma * 1.6f));
        o = new Color(l + (o.r - l) * gain, l + (o.g - l) * gain, l + (o.b - l) * gain);
        float shadow = (1f - l) * (1f - l), high = l * l;
        o += shadowTint * shadow + highlightTint * high;
        if (look == "day")
        {
            // Hue-selective: lawns and leaves towards olive and less saturated, sky blue a little richer.
            Color.RGBToHSV(new Color(Mathf.Clamp01(o.r), Mathf.Clamp01(o.g), Mathf.Clamp01(o.b)), out float h, out float s, out float v);
            float deg = h * 360f;
            float green = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(55f, 80f, deg)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(150f, 175f, deg)));
            float sky = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(180f, 200f, deg)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(230f, 250f, deg)));
            s = Mathf.Clamp01(s * Mathf.Lerp(1f, DayGreenSaturation, green) * Mathf.Lerp(1f, DaySkySaturation, sky));
            h = Mathf.Repeat((deg + DayGreenHueShift * green) / 360f, 1f);
            o = Color.HSVToRGB(h, s, v);
        }
        o = new Color((o.r - black) / (1f - black), (o.g - black) / (1f - black), (o.b - black) / (1f - black));
        return new Color(Mathf.Clamp01(o.r), Mathf.Clamp01(o.g), Mathf.Clamp01(o.b), 1f);
    }
}
