#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Opt-in manual QA session. The game uses only in-memory PlayerPrefs and a
// unique test save under Projektmaterial, never the player's persistent path.
[InitializeOnLoad]
public static class NeonMapUiIsolation
{
    public const string SessionKey = "NeonDistrict.MapUi.Isolated";
    public const string SavePathKey = "NeonDistrict.MapUi.SavePath";
    static NeonMapUiIsolation()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ui-isolated") < 0) return;
        if (!SessionState.GetBool(SessionKey, false))
        {
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetString(SavePathKey, System.IO.Path.Combine(Application.dataPath, "..", "Projektmaterial", "Status", ".neon-ui-qa-" + Guid.NewGuid().ToString("N") + ".json"));
            SessionState.SetBool(SessionKey, true);
        }
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        EditorApplication.quitting -= Cleanup;
        EditorApplication.quitting += Cleanup;
        Debug.Log("MAP UI QA ISOLATION READY: in-memory PlayerPrefs and separate test save");
        Debug.Log("MAP UI QA SAVE PATH: " + SessionState.GetString(SavePathKey, ""));
    }
    public static void Validate()
    {
        if (!SessionState.GetBool(SessionKey, false) || !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("UI QA PlayerPrefs isolation inactive");
        string path = System.IO.Path.GetFullPath(SessionState.GetString(SavePathKey, ""));
        string root = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Projektmaterial", "Status"));
        if (!path.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || System.IO.File.Exists(path))
            throw new InvalidOperationException("UI QA test save path is unsafe or already exists");
        string key = "NeonDistrict.QA." + Guid.NewGuid().ToString("N");
        NeonEditorTestPlayerPrefs.SetInt(key, 1);
        if (NeonEditorTestPlayerPrefs.GetInt(key, 0) != 1 || UnityEngine.PlayerPrefs.HasKey(key))
            throw new InvalidOperationException("UI QA PlayerPrefs escaped in-memory store");
        var owner = new GameObject("UI QA isolation probe");
        try
        {
            var save = owner.AddComponent<NeonSaveSystem>();
            var primary = typeof(NeonSaveSystem).GetProperty("PrimaryPath", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (primary == null || System.IO.Path.GetFullPath((string)primary.GetValue(save)) != path)
                throw new InvalidOperationException("UI QA save did not use isolated path");
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); NeonEditorTestPlayerPrefs.DeleteKey(key); }
        Debug.Log("MAP UI QA ISOLATION PASS: in-memory PlayerPrefs and unique project test save");
    }
    private static void Cleanup()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        try
        {
            string path = SessionState.GetString(SavePathKey, "");
            string root = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Projektmaterial", "Status"));
            if (!string.IsNullOrEmpty(path))
            {
                string full = System.IO.Path.GetFullPath(path);
                if (full.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    System.IO.Path.GetFileName(full).StartsWith(".neon-ui-qa-", StringComparison.Ordinal) && full.EndsWith(".json", StringComparison.Ordinal))
                {
                    if (System.IO.File.Exists(full)) System.IO.File.Delete(full);
                    if (System.IO.File.Exists(full + ".bak")) System.IO.File.Delete(full + ".bak");
                }
            }
        }
        catch (Exception ex) { Debug.LogWarning("UI QA test file cleanup failed: " + ex.Message); }
        finally
        {
            SessionState.SetString(SavePathKey, "");
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            SessionState.SetBool(SessionKey, false);
        }
    }
}
#endif
