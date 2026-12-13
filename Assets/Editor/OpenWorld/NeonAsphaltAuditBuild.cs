#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class NeonAsphaltAuditBuild
{
 public const string Output="C:/Users/Student/Desktop/NeonDistrict-Arbeitsbereiche/grafik/Projektmaterial/AsphaltRendererAudit";
 const string R="Assets/Resources/NeonAsphaltAudit/";
 public static void Run()
 {
  ColorSpace previous=PlayerSettings.colorSpace;int exit=1;
  try{
   Directory.CreateDirectory(Output);Directory.CreateDirectory(R);AssetDatabase.Refresh();
   var common=NeonRoadSurface.Shared;
   if(!File.Exists(R+"Before.mat")){
    var frozen=new Material(common);frozen.shader=AssetDatabase.LoadAssetAtPath<Shader>(R+"Before.shader");AssetDatabase.CreateAsset(frozen,R+"Before.mat");
   }
   var report=new StringBuilder();report.AppendLine("Actual TextureImporter and imported Texture2D, no assumptions from obsolete YAML fields.");
   foreach(string slot in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap","_AggregateMap","_AggregateNormal","_WearMap"}){
    var t=common.GetTexture(slot) as Texture2D;string path=AssetDatabase.GetAssetPath(t);var importer=AssetImporter.GetAtPath(path) as TextureImporter;var platform=importer.GetPlatformTextureSettings("Standalone");
    report.AppendLine($"{slot}: {path}; imported={t.width}x{t.height}; format={t.format}; mipCount={t.mipmapCount}; type={importer.textureType}; sRGB={importer.sRGBTexture}; max={importer.maxTextureSize}; compression={importer.textureCompression}; mipFilter={importer.mipmapFilter}; filter={t.filterMode}; aniso={t.anisoLevel}; bias={t.mipMapBias}; streaming={importer.streamingMipmaps}; windowsOverride={platform.overridden}; windowsMax={platform.maxTextureSize}; windowsFormat={platform.format}");
   }
   File.WriteAllText(Output+"/Import-Audit.txt",report.ToString());
   var lit=new Material(Shader.Find("Universal Render Pipeline/Lit"));lit.SetTexture("_BaseMap",common.GetTexture("_BaseMap"));lit.SetTexture("_BumpMap",common.GetTexture("_BumpMap"));lit.SetTexture("_MetallicGlossMap",common.GetTexture("_MetallicGlossMap"));lit.SetTexture("_OcclusionMap",common.GetTexture("_MetallicGlossMap"));lit.SetColor("_BaseColor",Color.white);lit.SetFloat("_BumpScale",1);lit.SetFloat("_Smoothness",1);lit.SetFloat("_OcclusionStrength",1);lit.SetFloat("_Metallic",0);lit.EnableKeyword("_NORMALMAP");lit.EnableKeyword("_METALLICSPECGLOSSMAP");lit.EnableKeyword("_OCCLUSIONMAP");Save("OriginalLit",lit);
   var unlit=new Material(Shader.Find("Universal Render Pipeline/Unlit"));unlit.SetTexture("_BaseMap",common.GetTexture("_BaseMap"));unlit.SetColor("_BaseColor",Color.white);Save("OriginalUnlit",unlit);
   var probe=new Material(common);probe.shader=AssetDatabase.LoadAssetAtPath<Shader>(R+"Probe.shader");probe.SetColor("_BaseColor",Color.white);probe.SetFloat("_BumpScale",1);probe.SetFloat("_Smoothness",1);probe.SetFloat("_AggregateStrength",0);probe.SetFloat("_WearStrength",0);Save("Probe",probe);
   AssetDatabase.SaveAssets();
   if(File.Exists("Assets/NeonNatureSources/asphalt_pit_lane/road_UnityMask.png"))NeonAsphaltCandidateAssets.Prepare();
   var args=Environment.GetCommandLineArgs();ColorSpace mode=args.Contains("-neon-linear-build")?ColorSpace.Linear:ColorSpace.Gamma;
   PlayerSettings.colorSpace=mode;string dir=Output+"/Build"+mode;Directory.CreateDirectory(dir);
   var build=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=dir+"/AsphaltAudit.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
   File.WriteAllText(Output+"/Build"+mode+".txt",$"{build.summary.result}; errors={build.summary.totalErrors}; seconds={build.summary.totalTime.TotalSeconds}; bytes={build.summary.totalSize}; colorSpace={mode}; project restored to {previous}\n");
   exit=build.summary.result==BuildResult.Succeeded&&build.summary.totalErrors==0?0:1;
  }catch(Exception e){Debug.LogException(e);File.WriteAllText(Output+"/BuildError.txt",e.ToString());}
  finally{PlayerSettings.colorSpace=previous;AssetDatabase.SaveAssets();}EditorApplication.Exit(exit);
 }
 static void Save(string name,Material m){string p=R+name+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(p);if(old==null)AssetDatabase.CreateAsset(m,p);else{EditorUtility.CopySerialized(m,old);UnityEngine.Object.DestroyImmediate(m);}}
}
#endif
