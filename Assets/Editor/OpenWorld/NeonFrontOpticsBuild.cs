#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class NeonFrontOpticsBuild {
 public static void Run(){try{
  var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-front-build-output");
  if(i<0||i+1>=args.Length)throw new Exception("Missing staging output");
  var lens=Resources.Load<Material>("E92GtsLampLens");
  if(lens==null||!lens.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))throw new Exception("Missing lens variant");
  string output=Path.GetFullPath(args[i+1]);Directory.CreateDirectory(Path.GetDirectoryName(output));
  var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=output,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
  if(report.summary.result!=BuildResult.Succeeded||report.summary.totalErrors!=0)throw new Exception("Build failed: "+report.summary.result);
  Debug.Log("FRONT OPTICS MAIN WINDOWS BUILD PASS "+output);EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogError(e);EditorApplication.Exit(1);}}
}
#endif
