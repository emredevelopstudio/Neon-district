#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Automated production input -> controller -> native WheelCollider test.
// Preferences use the existing fail-closed memory sandbox. No saved scene edits.
[InitializeOnLoad]
public static class NeonVehicleTopSpeedValidation
{
    const string Pending = "NeonVehicleTopSpeedValidation.Pending";
    static NeonVehicleTopSpeedValidation()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("Temporary vehicle speed acceptance").AddComponent<NeonVehicleTopSpeedRunner>();
        };
    }
    public static void Run()
    {
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
}

#endif
