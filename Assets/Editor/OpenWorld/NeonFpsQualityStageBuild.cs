#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class NeonFpsQualityStageBuild
{
    public static void Run()
    {
        try
        {
            NeonGraphicsOptionsValidation.ValidateBeforeBuild();
            NeonOpenWorldEditor.BuildWindowsGraphicsComparison();
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
