#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonWorldLifeBuild
{
    public static void Prepare() => Execute(false);
    public static void Run() => Execute(true);
    static void Execute(bool build)
    {
        Directory.CreateDirectory("Projektmaterial/WorldLife");
        try
        {
            NeonWorldLifeAssets.Prepare();
            // This validator builds a temporary circuit and restores/destroys
            // its inspection state in finally; the saved main scene is untouched.
            if(build)NeonSuzukaValidation.Run();
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            AssetDatabase.SaveAssets();
            if(build)
            {
                if(!NeonWorldLifeRuntime.Enabled)throw new InvalidOperationException("Original-only placements must be enabled and validated before building");
                BuildReport report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                    locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",
                    target=BuildTarget.StandaloneWindows64,options=BuildOptions.None });
                File.WriteAllText("Projektmaterial/WorldLife/Build.txt",$"{report.summary.result}\nScope=Suzuka circuit roads and original downloaded scenery only\nOriginalAssetTypes={NeonWorldLifeAssets.Ids.Length}\nSuzukaGroups={NeonWorldLifeRuntime.Groups.Count}\nRoadGeometryValidation=Projektmaterial/Suzuka/Suzuka-Geometry-QA.json\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds:F1}\nBytes={report.summary.totalSize}\nCompleted={DateTime.Now:s}\n");
                if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Suzuka original scenery main Windows build failed");
            }
            File.WriteAllText("Projektmaterial/WorldLife/Preparation-PASS.txt",DateTime.Now.ToString("s")+"\nScope: Suzuka circuit only. "+NeonWorldLifeAssets.Ids.Length+" unchanged original Poly Haven glTF/PBR asset types prepared and validated for "+NeonWorldLifeRuntime.Groups.Count+" Suzuka groups. Every authored placement lies within Suzuka bounds. Source SHA256, direct original mesh/material/texture references, UVs, linear PBR data/sRGB color texture imports and wrapper ground pivots checked. No self-modelled replacement assets. Actual circuit ownership, support feet, unobstructed track/pit/access corridors, unload/reload and production-framebuffer screenshots require the opt-in Windows survey.\n");
            const string staleFailure="Projektmaterial/WorldLife/Preparation-FAILED.txt";
            if(File.Exists(staleFailure))File.Delete(staleFailure);
            EditorApplication.Exit(0);
        }
        catch(Exception error)
        {
            Debug.LogException(error); File.WriteAllText("Projektmaterial/WorldLife/Preparation-FAILED.txt",error.ToString()); EditorApplication.Exit(1);
        }
    }
}
#endif
