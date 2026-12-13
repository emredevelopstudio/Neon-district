#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Reproducible preparation, full world checks and production Windows build.</summary>
public static class NeonReferenceRoadBuild
{
    public const string Output="Projektmaterial/Referenzstrassen";
    public static void Run()
    {
        Directory.CreateDirectory(Output);
        try
        {
            NeonRoadSurfaceAssets.Prepare();
            NeonRaceAsphaltValidation.Run();
            NeonRoadSurfaceValidation.BindingsOnly();
            NeonReferenceRoadMarkingValidation.Run();
            NeonReferencePaintProjectionValidation.Run();
            NeonRoadGroundingValidation.Check();
            NeonSpeedRoadMarkingsValidation.Run();
            CheckTextures();
            AssetDatabase.SaveAssets();
            string player="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            string[] args=Environment.GetCommandLineArgs();
            int outputArg=Array.IndexOf(args,"-neon-road-build-output");
            if(outputArg>=0&&outputArg+1<args.Length)player=Path.GetFullPath(args[outputArg+1]);
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                locationPathName=player,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None
            });
            File.WriteAllText(Output+"/Build.txt",$"{result.summary.result}\nUnity={Application.unityVersion}\nOutput={Path.GetFullPath(player)}\nErrors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\nSeconds={result.summary.totalTime.TotalSeconds}\nBytes={result.summary.totalSize}\n");
            if(result.summary.result!=BuildResult.Succeeded)throw new Exception("Reference road Windows build failed");
            EditorApplication.Exit(0);
        }
        catch(Exception error){File.WriteAllText(Output+"/Build-Failed.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void CheckTextures()
    {
        var road=NeonRoadSurface.Shared;
        string text=$"Shader={road.shader.name}; colourSpace={PlayerSettings.colorSpace}; tile={road.GetFloat("_MetresPerTile")}m\n";
        foreach(var slot in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap"})
        {
            var t=road.GetTexture(slot) as Texture2D;
            if(t==null||t.width!=4096||t.height!=4096||t.mipmapCount<12||t.anisoLevel!=16||t.filterMode!=FilterMode.Trilinear)
                throw new Exception("Incorrect road texture import: "+slot);
            var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t));
            if(importer.sRGBTexture!=(slot=="_BaseMap")||importer.streamingMipmaps)throw new Exception("Road map colour space or residency: "+slot);
            text+=$"{slot}={AssetDatabase.GetAssetPath(t)}; {t.width}x{t.height}; {t.format}; mipCount={t.mipmapCount}; aniso={t.anisoLevel}; filter={t.filterMode}; bias={t.mipMapBias}; sRGB={importer.sRGBTexture}\n";
        }
        foreach(var paint in new[]{NeonRoadSurface.WhitePaint,NeonRoadSurface.YellowPaint})
            if(paint==null||paint.shader!=road.shader||paint.GetFloat("_PaintMode")!=1||paint.GetTexture("_BumpMap")!=road.GetTexture("_BumpMap"))
                throw new Exception("Road paint is not using the coherent scan");
        File.WriteAllText(Output+"/Material-Import.txt",text);
    }
}
#endif
