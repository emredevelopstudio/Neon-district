#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Exercise the input contract independently of FMOD output or a specific device.
public static class SkylineRB26ThrottleMappingValidation
{
    public static void Run()
    {
        try
        {
            var method = typeof(SkylineRB26FmodEngine).GetMethod("CalculateEngineLoad", BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null) throw new InvalidOperationException("Skyline throttle mapping missing");
            Check(method, -.8f, false, false, true, 0f, "automatic direction-change brake");
            Check(method, -.8f, false, false, false, .8f, "automatic acceleration in reverse");
            Check(method, .7f, false, false, false, .7f, "automatic forward acceleration");
            Check(method, .7f, false, true, true, .7f, "manual throttle with brake");
            Check(method, .6f, true, false, true, .6f, "workshop throttle preview");
            Check(method, 2f, true, false, false, 1f, "bounded input");
            Debug.Log("SKYLINE RB26 THROTTLE MAPPING PASS: brake, reverse, manual and workshop");
        }
        catch (Exception error)
        {
            Debug.LogError("SKYLINE RB26 THROTTLE MAPPING FAIL: " + error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }
    static void Check(MethodInfo method, float throttle, bool workshop, bool manual, bool braking, float expected, string label)
    {
        float value = (float)method.Invoke(null, new object[] { throttle, workshop, manual, braking });
        if (Mathf.Abs(value - expected) > .0001f)
            throw new InvalidOperationException(label + ": expected " + expected + ", got " + value);
    }
}
#endif
