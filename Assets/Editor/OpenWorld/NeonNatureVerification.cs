#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class NeonNatureVerification
{
 public static void Run()
 {
  try{
   EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity",OpenSceneMode.Single);
   Directory.CreateDirectory(NeonRoadSurfaceAssets.ReportFolder);
   NeonRoadSurfaceValidation.BindingsOnly();
   foreach(string path in new[]{"Assets/Resources/NeonRoads/RoadAsphaltWorld.shader","Assets/Resources/NeonLandscape/GrassWind.shader"})
    foreach(var m in ShaderUtil.GetShaderMessages(AssetDatabase.LoadAssetAtPath<Shader>(path)))
     if(m.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)throw new InvalidOperationException(path+": "+m.message);
   File.WriteAllText("Projektmaterial/Grafik12/SourceValidation.txt","PASS: existing 100-chunk road factory audit, Asphalt 03 material identity and shader checks. This is not a visual-quality or FPS claim.\n");
   EditorApplication.Exit(0);
  }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
 }
}
#endif
