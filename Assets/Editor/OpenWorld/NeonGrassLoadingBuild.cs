#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonGrassLoadingBuild
{
    public const string Output = "Projektmaterial/Gras-Vorladen";
    public static void Run()
    {
        Directory.CreateDirectory(Output);
        try
        {
            int edgeCases = NeonInstancedGrass.ValidateInterpolationGrid();
            Debug.Log("GRASS GRID EDGE PASS: " + edgeCases + " lower/upper-edge and bilinear plane checks.");
            CheckColdReadiness();
            for (int i = 0; i < 6; i++)
            {
                var mesh = Resources.Load<Mesh>("NeonNature/Plant" + i);
                var material = Resources.Load<Material>("NeonNature/Plant" + i);
                if (mesh == null || material == null || !material.enableInstancing || material.shader == null ||
                    !material.shader.isSupported || material.GetTexture("_BaseMap") == null)
                    throw new InvalidOperationException("Active instanced plant bank missing: " + i);
            }
            AssetDatabase.SaveAssets();
            string player = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args,"-neon-grass-build-output");
            if (at >= 0 && at + 1 < args.Length) player = Path.GetFullPath(args[at + 1]);
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = player, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            File.WriteAllText(Output + "/Build.txt", $"{result.summary.result}\nUnity={Application.unityVersion}\nOutput={Path.GetFullPath(player)}\nErrors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\nSeconds={result.summary.totalTime.TotalSeconds}\nBytes={result.summary.totalSize}\n");
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("Grass-loading Windows build failed");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            File.WriteAllText(Output + "/Build-Failed.txt",error.ToString());
            Debug.LogException(error); EditorApplication.Exit(1);
        }
    }
    static void CheckColdReadiness()
    {
        var owner = new GameObject("Cold meadow readiness validation");
        try
        {
            var grass = owner.AddComponent<NeonInstancedGrass>();
            if (grass.ResourcesReady || grass.Settled || grass.AreaReady(Vector3.zero,out int expected,out int missing) || expected == 0 || missing != expected)
                throw new InvalidOperationException("A cold empty meadow may not report ready");
            grass.BeginPreload(new Vector3(1000,0,1000));
            if (!grass.LoadBudgetActive || grass.AreaReady(new Vector3(1000,0,1000),out expected,out missing) || missing != expected)
                throw new InvalidOperationException("Preload request falsely reported an empty seam ready");
            grass.EndPreload();
            if (grass.LoadBudgetActive || grass.Settled) throw new InvalidOperationException("Ending preload may not manufacture readiness");
            if (grass.AreaReady(new Vector3(7000,0,7000),out expected,out missing) || expected != 0)
                throw new InvalidOperationException("An out-of-world empty query may not report ready");
            Debug.Log("GRASS COLD READINESS PASS: empty resources/queue, chunk seam preload, end preload and out-of-world queries never report ready.");
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }
}
#endif
