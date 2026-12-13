#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class NeonPhase5AIsolatedPrefs
{
    internal static void Begin(string flag)
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("An existing Playmode/test session prevents isolation.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("A scene has unsaved changes.");
        foreach (Type type in typeof(NeonPhase5AIsolatedPrefs).Assembly.GetTypes())
        {
            if (!Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
            foreach (string fieldName in new[] { "Flag", "Running", "RunningKey" })
            {
                FieldInfo field = type.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && field.IsLiteral && field.FieldType == typeof(string) && SessionState.GetBool((string)field.GetRawConstantValue(), false))
                    throw new InvalidOperationException("Another Editor validation is pending: " + type.Name);
            }
        }
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
#if !NEON_TUNING_EFFECT_QA
            // This entire fixture is excluded from this editor compilation.
            if (source.TrimStart().StartsWith("#if NEON_TUNING_EFFECT_QA", StringComparison.Ordinal)) continue;
#endif
            if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
            if (!source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || source.Contains("UnityEngine.PlayerPrefs"))
                throw new InvalidOperationException("Runtime PlayerPrefs access is not isolated: " + path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(flag + ".Complete", false);
        SessionState.SetBool(flag, true);
    }
    internal static bool Ready(string marker)
    {
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) ||
            NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Tests.Phase5APrefsBootstrap", "") != marker ||
            NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "") != "bmw" ||
            !NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.OwnedVehicles.v1", "").Contains("c63_coupe")) return false;
        if (marker == "tuning") for (int i = 0; i < 25; i++)
            if (NeonEditorTestPlayerPrefs.HasKey("NeonDistrict.Workshop.Profile.v1.bmw." + i)) return false;
        return true;
    }
    internal static void Complete(string flag, bool pass)
    {
        SessionState.SetBool(flag + ".Passed", pass);
        SessionState.SetBool(flag + ".Complete", true);
        EditorApplication.isPlaying = false; // Keep isolation until Playmode has ended.
    }
    internal static void End(string flag)
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
    }
    internal static void ReturnToEditMode(string flag)
    {
        bool passed = SessionState.GetBool(flag + ".Complete", false) && SessionState.GetBool(flag + ".Passed", false);
        End(flag);
        SessionState.SetBool(flag + ".Complete", false);
        SessionState.SetBool(flag + ".Passed", false);
        if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif