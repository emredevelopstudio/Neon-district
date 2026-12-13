#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class S65WindowsBuild
{
    public static void Run()
    {
        try
        {
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-s65-output");
            if(i<0||i+1>=args.Length)throw new InvalidOperationException("Missing S65 build output");
            string path=Path.GetFullPath(args[i+1]);Directory.CreateDirectory(Path.GetDirectoryName(path));
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=path,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None });
            if(result.summary.result!=BuildResult.Succeeded||result.summary.totalErrors!=0)throw new InvalidOperationException("Windows build "+result.summary.result);
            Debug.Log("S65 WINDOWS BUILD PASS "+path);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogError("S65 WINDOWS BUILD FAIL "+e);EditorApplication.Exit(1);}
    }
}
#endif
