#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Full normal player export: new texture assets must never use BuildScriptsOnly.
public static class NeonCartographyBuild
{
    public static void Run()
    {
        string previousProduct=PlayerSettings.productName;int exit=1;
        const string proof="Projektmaterial/Kartenlandschaft-20261108";
        Directory.CreateDirectory(proof);
        try
        {
            const string root="Assets/Resources/NeonMap/Cartography";
            var manifest=JsonUtility.FromJson<NeonCartographyManifest>(File.ReadAllText(root+"/Manifest.json"));
            if(manifest.version!=1||manifest.worldCells!=100||manifest.tiles.Length!=130)throw new Exception("Incomplete world atlas");
            if(manifest.tiles.Where(t=>t.x<10).Select(t=>t.x+","+t.z).Distinct().Count()!=100)throw new Exception("World coverage incomplete");
            if(manifest.tiles.Any(t=>t.x<10&&t.renderers==0))throw new Exception("Empty real world capture");
            string digest=NeonCartographyBake.Digest(NeonCartographyBake.SourceSnapshot());
            if(digest!=manifest.sourceDigest)throw new Exception("Spatial generators changed after atlas capture. Rebuild atlas before accepting this export.");
            // Probe photographs remain in the evidence folder, not the shipped Resources.
            foreach(string path in Directory.GetFiles(root,"Probe_*.png"))AssetDatabase.DeleteAsset(path.Replace('\\','/'));
            foreach(string path in Directory.GetFiles(root,"*.png"))
            {
                var importer=(TextureImporter)AssetImporter.GetAtPath(path.Replace('\\','/'));
                if(importer.npotScale!=TextureImporterNPOTScale.None){importer.npotScale=TextureImporterNPOTScale.None;importer.SaveAndReimport();}
                var platform=importer.GetPlatformTextureSettings("Standalone");
                if(importer.isReadable||!importer.mipmapEnabled||!platform.overridden||platform.format!=TextureImporterFormat.BC7)
                    throw new Exception("Unbounded/uncompressed cartography texture: "+path);
            }
            string defines=PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone);
            if(defines.Split(';').Any(s=>s.StartsWith("NEON_")&&s.Contains("QA")))throw new Exception("Foreign QA build profile active: "+defines);
            PlayerSettings.productName="NeonDistrictUnity";
            string output=Path.GetFullPath("Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe");
            var args=Environment.GetCommandLineArgs();int arg=Array.IndexOf(args,"-neon-cartography-build-output");
            if(arg>=0&&arg+1<args.Length)output=Path.GetFullPath(args[arg+1]);
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                locationPathName=output,target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4});
            File.WriteAllText(proof+"/Build.txt",$"{result.summary.result}; errors={result.summary.totalErrors}; warnings={result.summary.totalWarnings}; seconds={result.summary.totalTime.TotalSeconds:F1}; bytes={result.summary.totalSize}; sourceDigest={digest}; normal product; full LZ4 build; defines={defines}");
            exit=result.summary.result==BuildResult.Succeeded?0:1;
        }
        catch(Exception e){File.WriteAllText(proof+"/Build-FAILED.txt",e.ToString());Debug.LogException(e);}
        finally{PlayerSettings.productName=previousProduct;}
        EditorApplication.Exit(exit);
    }
}
#endif
