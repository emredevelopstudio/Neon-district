#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using UnityEngine;

// Preferences are independent of world saves. Diagnostic players use their own keys.
public static class NeonWeatherSettings
{
    public enum WiperMode { Off, Slow, Fast }
    static bool loaded, rain, fog;
    // After real rain the puddles stay under the returning sun and dry over these
    // seconds (level = wetness of the road right after the rain). No rain, no puddles.
    // Day and evening only; purely visual, tyre grip keeps following the rain itself.
    public static float AfterRainLevel = .58f, AfterRainSeconds = 420f;
    /// <summary>Diagnostic switch for acceptance photos: puddles as right after rain. Never saved.</summary>
    public static bool TestAfterRain = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-after-rain") >= 0;
    static int intensity, density;
    static WiperMode wipers;
    public static bool IsWeatherQa => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-weather-qa") >= 0;
    static string Prefix => IsWeatherQa ? "NeonDistrict.Weather.Validation.v1." : "NeonDistrict.Weather.v1.";
    public static bool RainEnabled { get { Load(); return rain; } }
    public static bool FogEnabled { get { Load(); return fog; } }
    public static int RainPercent { get { Load(); return intensity; } }
    public static int FogPercent { get { Load(); return density; } }
    public static WiperMode Wipers { get { Load(); return wipers; } }
    public static float RainAmount => RainEnabled ? RainPercent * .01f : 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { loaded = false; }
    public static void Reload() { loaded = false; Load(); }
    static void Load()
    {
        if (loaded) return;
        loaded = true;
        // Other diagnostics never inherit a player's weather or change their preferences.
        bool isolated = NeonSaveSystem.IsDiagnosticRun && !IsWeatherQa;
        rain = !isolated && PlayerPrefs.GetInt(Prefix + "Rain", 0) != 0;
        fog = !isolated && PlayerPrefs.GetInt(Prefix + "Fog", 0) != 0;
        intensity = isolated ? 65 : Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Intensity", 65), 0, 100);
        density = isolated ? 30 : Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Density", 30), 0, 100);
        wipers = isolated ? WiperMode.Off : (WiperMode)Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Wipers", 0), 0, 2);
    }
    public static void SetRain(bool enabled) { Load(); rain = enabled; Save(); }
    public static void SetFog(bool enabled) { Load(); fog = enabled; Save(); }
    public static void SetRainPercent(int value) { Load(); intensity = Mathf.Clamp(value, 0, 100); Save(); }
    public static void SetFogPercent(int value) { Load(); density = Mathf.Clamp(value, 0, 100); Save(); }
    public static void SetWipers(WiperMode value) { Load(); wipers = (WiperMode)Mathf.Clamp((int)value, 0, 2); Save(); }
    public static void CycleWipers() => SetWipers((WiperMode)(((int)Wipers + 1) % 3));
    public static string WiperLabel => Wipers == WiperMode.Off ? "Aus" : Wipers == WiperMode.Slow ? "Langsam" : "Schnell";
    static void Save()
    {
        if (NeonSaveSystem.IsDiagnosticRun && !IsWeatherQa) return;
        PlayerPrefs.SetInt(Prefix + "Rain", rain ? 1 : 0);
        PlayerPrefs.SetInt(Prefix + "Fog", fog ? 1 : 0);
        PlayerPrefs.SetInt(Prefix + "Intensity", intensity);
        PlayerPrefs.SetInt(Prefix + "Density", density);
        PlayerPrefs.SetInt(Prefix + "Wipers", (int)wipers);
        PlayerPrefs.Save();
    }
    public static void ClearDiagnosticPreferences()
    {
        if (!IsWeatherQa) return;
        foreach (string key in new[] { "Rain", "Fog", "Intensity", "Density", "Wipers" }) PlayerPrefs.DeleteKey(Prefix + key);
        PlayerPrefs.Save(); loaded = false;
    }
}
