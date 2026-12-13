#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
public static class NeonNatureBuild
{
 public static void Run()
 {
  try {
   Directory.CreateDirectory("Projektmaterial/Grafik12");
   const string target="C:/Users/Student/Desktop/NeonDistrict-Arbeitsbereiche/grafik/Builds/Graphics12Windows/NeonDistrictGraphics12.exe";
   Directory.CreateDirectory(Path.GetDirectoryName(target));
   bool oldTiming=PlayerSettings.enableFrameTimingStats;BuildReport r;
   try {PlayerSettings.enableFrameTimingStats=true;r=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=target,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});}
   finally {PlayerSettings.enableFrameTimingStats=oldTiming;AssetDatabase.SaveAssets();}
   File.WriteAllText("Projektmaterial/Grafik12/Build.txt",$"{r.summary.result}; errors={r.summary.totalErrors}; bytes={r.summary.totalSize}; time={r.summary.totalTime}\n");
   EditorApplication.Exit(r.summary.result==BuildResult.Succeeded&&r.summary.totalErrors==0?0:1);
  }catch(Exception e){UnityEngine.Debug.LogException(e);EditorApplication.Exit(1);}
 }
}
#endif
