#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonRingWindowsBuild
{
    [Serializable] public sealed class Proof
    {
        public string result,output,assemblySha256,unityVersion,sourceCommit;
        public ulong bytes;
        public double seconds;
        public int errors,warnings;
    }
    private static string Argument(string name)
    {
        string[] args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]==name)return args[i+1];return null;
    }
    private static void ValidateCaches()
    {
        typeof(NeonRingTerrainBake).GetMethod("ValidateCore",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        typeof(NeonRingForestBake).GetMethod("ValidateCore",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        if(Physics.simulationMode!=SimulationMode.FixedUpdate)throw new InvalidOperationException("Unexpected physics mode");
        if(!File.Exists(NeonOpenWorldEditor.ScenePath))throw new FileNotFoundException(NeonOpenWorldEditor.ScenePath);
        var fence=Resources.Load<Material>("NeonRing/FenceTemplate");var ground=Resources.Load<Material>("NeonRing/GroundTemplate");
        // Runtime-created materials alone do not retain shader_feature variants in a player.
        if(fence==null||!fence.IsKeywordEnabled("_ALPHATEST_ON")||ground==null||ground.shader!=Resources.Load<Shader>("NeonRing/GroundBlend")||!ground.IsKeywordEnabled("_METALLICSPECGLOSSMAP")||!ground.IsKeywordEnabled("_NORMALMAP"))
            throw new InvalidOperationException("Serialized Ring shader variant templates missing");
        Debug.Log("NEON RING WINDOWS PREFLIGHT PASS exact caches, source manifests, material variants and scene");
    }
    public static void Validate()
    {
        try{ValidateCaches();EditorApplication.Exit(0);}catch(Exception e){Debug.LogError("NEON RING WINDOWS PREFLIGHT FAIL "+e);EditorApplication.Exit(1);}
    }
    public static void Build()
    {
        try
        {
            ValidateCaches();string destination=Argument("-neon-ring-windows-output");
            if(string.IsNullOrEmpty(destination)||!Path.IsPathRooted(destination))throw new InvalidOperationException("An explicit existing absolute Windows target is required");
            destination=Path.GetFullPath(destination);
            if(Path.GetFileName(destination)!="NeonDistrictOpenWorld.exe"||new DirectoryInfo(Path.GetDirectoryName(destination)).Name!="OpenWorldWindows"||!File.Exists(destination))
                throw new InvalidOperationException("Reuse the existing OpenWorldWindows player");
            string assembly=Path.Combine(Path.GetDirectoryName(destination),"NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll");
            string before=Argument("-neon-ring-before-assembly-sha");
            if(string.IsNullOrEmpty(before)||!string.Equals(before,Hash(assembly),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Target changed since the verified backup; refusing concurrent overwrite");
            BuildReport report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=destination,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            var proof=new Proof{result=report.summary.result.ToString(),output=destination,assemblySha256=Hash(assembly),unityVersion=Application.unityVersion,sourceCommit=Argument("-neon-ring-source-commit"),bytes=report.summary.totalSize,seconds=report.summary.totalTime.TotalSeconds,errors=report.summary.totalErrors,warnings=report.summary.totalWarnings};
            File.WriteAllText("Projektmaterial/NeonRing-Windows-Build.json",JsonUtility.ToJson(proof,true));
            if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Windows build failed: "+report.summary.result);
            Debug.Log("NEON RING WINDOWS BUILD PASS "+JsonUtility.ToJson(proof));EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogError("NEON RING WINDOWS BUILD FAIL "+e);EditorApplication.Exit(1);}
    }
    private static string Hash(string path)
    {
        using(var stream=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
}
#endif