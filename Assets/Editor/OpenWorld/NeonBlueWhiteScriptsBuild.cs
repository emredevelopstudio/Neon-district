#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class NeonBlueWhiteScriptsBuild
{
    public static void Run()
    {
        try
        {
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-script-output");
            if(i<0||i+1>=args.Length)throw new InvalidOperationException("Missing build output");
            string path=Path.GetFullPath(args[i+1]);
            if(!File.Exists(path))throw new InvalidOperationException("A completed base build is required");
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=path,target=BuildTarget.StandaloneWindows64,options=BuildOptions.BuildScriptsOnly });
            if(result.summary.result!=BuildResult.Succeeded||result.summary.totalErrors!=0)throw new InvalidOperationException("Windows build "+result.summary.result);
            Debug.Log("BLUE WHITE SCRIPTS BUILD PASS "+path);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogError("BLUE WHITE SCRIPTS BUILD FAIL "+e);EditorApplication.Exit(1);}
    }
}
#endif
