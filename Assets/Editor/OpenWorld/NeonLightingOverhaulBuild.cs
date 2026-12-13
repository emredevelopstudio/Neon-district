#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonLightingOverhaulBuild
{
    [Serializable] sealed class BuildInfo
    {
        public string product,unity,defines,target,compression,utc;
        public bool development, scriptsOnly;
    }
    public static void Run()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-neon-lighting-build-output");
            if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Missing build output");
            string path = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string defines=PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone);
            if(Array.IndexOf(args,"-neon-lighting-normal-main")>=0)
            {
                if(PlayerSettings.productName!="NeonDistrictUnity")throw new Exception("Normal Main product required: "+PlayerSettings.productName);
                foreach(string define in defines.Split(';'))
                    if(define.StartsWith("NEON_",StringComparison.Ordinal)&&define.Contains("QA"))throw new Exception("Foreign QA define in normal Main: "+define);
            }
            NeonRankedBuild.ExportAndValidate();
            bool scriptsOnly=Array.IndexOf(args,"-neon-lighting-scripts-only")>=0;
            if(scriptsOnly&&!File.Exists(Path.Combine(Path.GetDirectoryName(path),"NeonDistrictOpenWorld_Data/data.unity3d")))throw new Exception("Scripts-only update requires the successful full Main data export");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = path, target = BuildTarget.StandaloneWindows64, options = BuildOptions.CompressWithLz4 | (scriptsOnly?BuildOptions.BuildScriptsOnly:BuildOptions.None)
            });
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new Exception("Windows build failed: " + report.summary.result);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(path),"LightingBuildInfo.json"),JsonUtility.ToJson(new BuildInfo{
                product=PlayerSettings.productName,unity=Application.unityVersion,defines=defines,target="StandaloneWindows64",compression="LZ4",utc=DateTime.UtcNow.ToString("o"),development=false,scriptsOnly=scriptsOnly},true));
            Debug.Log("LIGHTING OVERHAUL WINDOWS BUILD PASS " + path);
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
#endif
