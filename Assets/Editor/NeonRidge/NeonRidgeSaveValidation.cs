#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class NeonRidgeSaveValidation
{
    public static void Run()
    {
        bool previous = SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        try
        {
            if (previous) throw new InvalidOperationException("another isolated test is active");
            NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            var payload = typeof(NeonSaveStorageValidation).GetMethod("Payload", flags);
            var validate = typeof(NeonSaveSystem).GetMethod("Validate", flags);
            var apply = typeof(NeonSaveSystem).GetMethod("ApplySnapshot", flags);
            var snapshotType = typeof(NeonSaveSystem).GetNestedType("Snapshot", BindingFlags.NonPublic);
            if (payload == null || validate == null || apply == null || snapshotType == null) throw new Exception("save internals missing");
            string legacy = (string)payload.Invoke(null, new object[] { false, true });
            var oldSnapshot = JsonUtility.FromJson(legacy, snapshotType);
            if (!(bool)validate.Invoke(null, new[] { oldSnapshot })) throw new Exception("older snapshot rejected");
            string key = NeonRidgeSession.RecordPrefix + "bmw.lap";
            string record = legacy.Replace("],\"hasWaypoint\"", ", {\"key\":\"" + key + "\",\"exists\":true,\"value\":123456}],\"hasWaypoint\"");
            var snapshot = JsonUtility.FromJson(record, snapshotType);
            if (!(bool)validate.Invoke(null, new[] { snapshot })) throw new Exception("valid record rejected");
            object[] args = { snapshot, false, null };
            if (!(bool)apply.Invoke(null, args) || NeonEditorTestPlayerPrefs.GetInt(key, 0) != 123456) throw new Exception("record not restored");
            var oldArgs = new object[] { oldSnapshot, false, null };
            if (!(bool)apply.Invoke(null, oldArgs) || NeonEditorTestPlayerPrefs.GetInt(key, 0) != 123456) throw new Exception("legacy erased record");
            string invalid = record.Replace("123456", "86400001");
            if ((bool)validate.Invoke(null, new[] { JsonUtility.FromJson(invalid, snapshotType) })) throw new Exception("invalid record accepted");
            Debug.Log("NEON RIDGE SAVE PASS record restore, range and legacy compatibility");
        }
        catch (Exception e) { Debug.LogError("NEON RIDGE SAVE FAIL " + e); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, previous); NeonEditorTestPlayerPrefs.ClearMemory(); EditorApplication.Exit(1); return; }
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, previous); NeonEditorTestPlayerPrefs.ClearMemory(); EditorApplication.Exit(0);
    }
}
#endif
