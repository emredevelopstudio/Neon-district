#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class NeonLinearReviewBuild
{
 public static void Run()
 {
  var previous=PlayerSettings.colorSpace;int exit=1;
  try{
   PlayerSettings.colorSpace=ColorSpace.Linear;
   const string target="C:/Users/Student/Desktop/NeonDistrict-Arbeitsbereiche/grafik/Builds/Graphics12LinearWindows/NeonDistrictGraphics12Linear.exe";
   Directory.CreateDirectory(Path.GetDirectoryName(target));
   var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=target,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
   File.WriteAllText("Projektmaterial/Grafik12/LinearBuild.txt",$"{report.summary.result}; errors={report.summary.totalErrors}; bytes={report.summary.totalSize}; time={report.summary.totalTime}; Linear candidate only; project restores {previous}\n");
   exit=report.summary.result==BuildResult.Succeeded&&report.summary.totalErrors==0?0:1;
  }catch(Exception e){Debug.LogException(e);}
  finally{PlayerSettings.colorSpace=previous;AssetDatabase.SaveAssets();}
  EditorApplication.Exit(exit);
 }
}
#endif
