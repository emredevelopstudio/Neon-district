#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class NeonE92RearBuild
{
    public static void Run()
    {
        try
        {
            var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-neon-rear-build-output");
            if(index<0 || index+1>=args.Length)throw new Exception("Missing staging output");
            string output = Path.GetFullPath(args[index+1]); Directory.CreateDirectory(Path.GetDirectoryName(output));
            var lens=Resources.Load<Material>("E92GtsLampLens");
            if(lens==null || !lens.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") || !lens.IsKeywordEnabled("_SPECULAR_SETUP"))throw new Exception("Lamp variant missing");
            if(Mathf.Abs(NeonRoadSurface.Shared.GetFloat("_AlbedoGain")-.65f)>.0001f)throw new Exception("Asphalt adjustment missing");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if(report.summary.result!=BuildResult.Succeeded || report.summary.totalErrors!=0)throw new Exception("Build failed: "+report.summary.result);
            Debug.Log("E92 REAR MAIN WINDOWS BUILD PASS "+output); EditorApplication.Exit(0);
        }
        catch(Exception e){ Debug.LogError("E92 REAR MAIN WINDOWS BUILD FAIL "+e); EditorApplication.Exit(1); }
    }
}
#endif
