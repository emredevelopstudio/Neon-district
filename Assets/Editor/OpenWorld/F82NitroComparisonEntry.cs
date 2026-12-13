#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class F82NitroComparisonEntry
{
    public static void Run()
    {
        var method = typeof(NeonNitroAccelerationValidation).GetMethod("BeginPowertrain", BindingFlags.Static | BindingFlags.NonPublic);
        if (method == null) { Debug.LogError("F82 nitro test entry unavailable"); EditorApplication.Exit(1); return; }
        method.Invoke(null, new object[] { "bmw_m4_f82", "Sport" });
    }
}
#endif
