#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Only the explicitly armed batch validation uses this empty in-memory store.
// In every normal Editor session the calls go straight to Unity PlayerPrefs;
// player builds continue to use Unity PlayerPrefs directly via conditional aliases.
public static class NeonEditorTestPlayerPrefs
{
    public const string IsolationKey = "NeonNitroAccelerationValidation.IsolatedPrefs";
    private static readonly Dictionary<string, object> Memory = new Dictionary<string, object>();
    private static bool Isolated => SessionState.GetBool(IsolationKey, false);

    public static int GetInt(string key, int defaultValue = 0)
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) return NeonCityQaPlayerPrefs.GetInt(key, defaultValue);
        key = NeonDeveloperMode.PreferenceKey(key);
        if (!Isolated) return UnityEngine.PlayerPrefs.GetInt(key, defaultValue);
        return Memory.TryGetValue(key, out object value) && value is int result ? result : defaultValue;
    }
    public static float GetFloat(string key, float defaultValue = 0)
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) return NeonCityQaPlayerPrefs.GetFloat(key, defaultValue);
        key = NeonDeveloperMode.PreferenceKey(key);
        if (!Isolated) return UnityEngine.PlayerPrefs.GetFloat(key, defaultValue);
        return Memory.TryGetValue(key, out object value) && value is float result ? result : defaultValue;
    }
    public static void SetFloat(string key, float value)
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) { NeonCityQaPlayerPrefs.SetFloat(key, value); return; }
        key = NeonDeveloperMode.PreferenceKey(key);
        if (Isolated) Memory[key] = value; else UnityEngine.PlayerPrefs.SetFloat(key, value);
    }
    public static void DeleteAll()
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) { NeonCityQaPlayerPrefs.DeleteAll(); return; }
        if (NeonDeveloperMode.Active) return;
        if (Isolated) Memory.Clear(); else UnityEngine.PlayerPrefs.DeleteAll();
    }
    public static string GetString(string key, string defaultValue = "")
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) return NeonCityQaPlayerPrefs.GetString(key, defaultValue);
        key = NeonDeveloperMode.PreferenceKey(key);
        if (!Isolated) return UnityEngine.PlayerPrefs.GetString(key, defaultValue);
        return Memory.TryGetValue(key, out object value) && value is string result ? result : defaultValue;
    }
    public static bool HasKey(string key)
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) return NeonCityQaPlayerPrefs.HasKey(key);
        key = NeonDeveloperMode.PreferenceKey(key);
        return Isolated ? Memory.ContainsKey(key) : UnityEngine.PlayerPrefs.HasKey(key);
    }
    public static void DeleteKey(string key)
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) { NeonCityQaPlayerPrefs.DeleteKey(key); return; }
        key = NeonDeveloperMode.PreferenceKey(key);
        if (Isolated) Memory.Remove(key); else UnityEngine.PlayerPrefs.DeleteKey(key);
    }
    public static void SetInt(string key, int value)
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) { NeonCityQaPlayerPrefs.SetInt(key, value); return; }
        key = NeonDeveloperMode.PreferenceKey(key);
        if (Isolated) Memory[key] = value; else UnityEngine.PlayerPrefs.SetInt(key, value);
    }
    public static void SetString(string key, string value)
    {
        if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) { NeonCityQaPlayerPrefs.SetString(key, value); return; }
        key = NeonDeveloperMode.PreferenceKey(key);
        if (Isolated) Memory[key] = value; else UnityEngine.PlayerPrefs.SetString(key, value);
    }
    public static void Save() { if (NeonCityQaPlayerPrefs.Isolated || NeonCityQaPlayerPrefs.NativeValidationActive) { NeonCityQaPlayerPrefs.Save(); return; } if (!Isolated) UnityEngine.PlayerPrefs.Save(); }
    public static void ClearMemory() { Memory.Clear(); }
}
#endif
