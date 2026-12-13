#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonMapWorldWindowsBuild
{
    // Called after the source-pinned candidate navigation has been exported.
    // It builds the existing game scene, never an isolated replacement scene.
    public static void Run()
    {
        try
        {
            var path="Assets/Resources/NeonMap/ExactRoadAcceptance.json";
            if(!File.Exists(path))throw new InvalidOperationException("Export the measured map-world candidate before building");
            var manifest=JsonUtility.FromJson<NeonExactRoadActivation.Manifest>(File.ReadAllText(path));
            if(manifest==null||manifest.format!=2)throw new InvalidOperationException("Fresh map-world manifest required");
            if(!NeonExactRoadActivation.Enabled)throw new InvalidOperationException("Map world was not activated");
            var network=NeonEuropeanRoadNetwork.Shared;
            if(network.Lanes.Count==0)throw new InvalidOperationException("Pinned production navigation failed to restore");
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-neon-map-build-output");
            string output=index>=0&&index+1<args.Length?Path.GetFullPath(args[index+1]):Path.GetFullPath("Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            bool careerTest=Array.IndexOf(args,"-career-test-build")>=0;
            if(careerTest && (index<0 || index+1>=args.Length)) throw new ArgumentException("A separate career build output is required.");
            PlayerSettings.enableFrameTimingStats=true;
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=output,target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4,extraScriptingDefines=careerTest ? new[]{"NEON_CAREER_QA"} : Array.Empty<string>()});
            var info=new BuildInfo{utc=DateTime.UtcNow.ToString("o"),output=output,result=report.summary.result.ToString(),buildGuid=report.summary.guid.ToString(),errors=report.summary.totalErrors,bytes=report.summary.totalSize,seconds=report.summary.totalTime.TotalSeconds,mapWorld=true,qaPending=manifest.qaPending,sourceRevision=manifest.sourceRevision};
            if(File.Exists(output))info.exeSha256=Hash(output);
            string folder=careerTest ? Path.GetDirectoryName(output) : "Projektmaterial/Strassenausbau/ExakteKarte/Windows-Neubau";Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"Build-Ergebnis.json"),JsonUtility.ToJson(info,true),new UTF8Encoding(false));
            if(report.summary.result!=BuildResult.Succeeded||report.summary.totalErrors!=0)throw new InvalidOperationException("Map world Windows build failed: "+report.summary.result);
            Debug.Log("MAP WORLD MAIN WINDOWS BUILD PASS "+output);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    [Serializable] sealed class BuildInfo{public string utc,output,result,buildGuid,exeSha256,sourceRevision;public int errors;public ulong bytes;public double seconds;public bool mapWorld,qaPending;}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
}
#endif
