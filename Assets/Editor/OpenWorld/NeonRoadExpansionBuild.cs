#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonRoadExpansionBuild
{
    public static void BakeAndRun()
    {
        try{NeonMasterPlanRoadsReport.Bake();Run();}
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Validate()
    {
        try
        {
            NeonRingTerrainBake.BakeMenu();
            NeonMasterPlanRoundaboutValidation.Validate();
            NeonExpansionJunctionSurfaceValidation.Validate();
            NeonRoadExpansionSurfaceValidation.Validate();
            NeonMasterPlanNavigationValidation.Validate();
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Run()
    {
        const string folder="Projektmaterial/Strassenausbau/Abnahme";
        Directory.CreateDirectory(folder);
        try
        {
            NeonRingTerrainBake.BakeMenu();
            NeonMasterPlanRoundaboutValidation.Validate();
            NeonExpansionJunctionSurfaceValidation.Validate();
            NeonRoadExpansionSurfaceValidation.Validate();
            NeonMasterPlanNavigationValidation.Validate();
            const string output="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=output,
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4
            });
            File.WriteAllText(folder+"/Windows-Build.txt",
                $"Result={report.summary.result}\nOutput={Path.GetFullPath(output)}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds:F2}\nBytes={report.summary.totalSize}\nCompression=Lossless LZ4\nPlan={NeonWorldExpansionPlan.MasterPlanSummary}\n");
            if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Road expansion build "+report.summary.result);
            Debug.Log("ROAD EXPANSION WINDOWS BUILD PASS "+Path.GetFullPath(output));
            EditorApplication.Exit(0);
        }
        catch(Exception e)
        {File.WriteAllText(folder+"/Build-Failed.txt",e.ToString());Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
