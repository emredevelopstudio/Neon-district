using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Bakes the master-plan road layout (with detours) and writes diagnostics:
//   Unity.exe -batchmode -quit -executeMethod NeonMasterPlanRoadsReport.Run -neon-report-out <file>
public static class NeonMasterPlanRoadsReport
{
    public static void Run()
    {
        try{Bake();EditorApplication.Exit(0);}
        catch(System.Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Bake()
    {
        string output = "Projektmaterial/Strassenausbau/Planer-Bericht.txt";
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-report-out") output = args[i + 1];
        var lines = new List<string>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        // Bake with detours into Resources so the game loads the layout instantly.
        string json = NeonWorldExpansionPlan.BakeMasterPlanRoads();
        const string bakePath = "Assets/Resources/NeonMap/MasterPlanRoads.json";
        File.WriteAllText(bakePath, json);
        AssetDatabase.ImportAsset(bakePath);
        int count = NeonWorldExpansionPlan.Roads.Count;
        lines.Add("Bake wall time: " + watch.ElapsedMilliseconds + " ms; all infill roads=" + count + "; bake=" + bakePath + " (" + json.Length / 1024 + " KB)");
        lines.Add(NeonWorldExpansionPlan.MasterPlanSummary);
        lines.Add("Blocked metres by reason:");
        foreach (var pair in NeonWorldExpansionPlan.PlanBlockedMetres.OrderByDescending(p => p.Value))
            lines.Add($"  {pair.Value / 1000f,7:F1} km  {pair.Key}");
        lines.Add("Rejected runs by reason:");
        foreach (var pair in NeonWorldExpansionPlan.PlanRejectedRuns.OrderByDescending(p => p.Value))
            lines.Add($"  {pair.Value,5}  {pair.Key}");
        var byClass = new Dictionary<string, float>();
        foreach (var r in NeonWorldExpansionPlan.Roads)
            if (r.masterPlan) { byClass.TryGetValue(r.planClass, out float m); byClass[r.planClass] = m + r.length; }
        lines.Add("Built by class:");
        foreach (var pair in byClass) lines.Add($"  {pair.Value / 1000f,7:F1} km  {pair.Key}");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        File.WriteAllLines(output, lines);
        File.WriteAllLines(Path.ChangeExtension(output, ".samples.txt"), NeonWorldExpansionPlan.PlanDebugLines);
        File.WriteAllLines(Path.ChangeExtension(output, ".mainruns.txt"), NeonWorldExpansionPlan.PlanDebugRuns);
        var built = new List<string>();
        foreach (var r in NeonWorldExpansionPlan.Roads) if (r.masterPlan) built.Add(string.Join(";", r.points.Select(q => q.x.ToString("F0") + "," + q.z.ToString("F0"))));
        File.WriteAllLines(Path.ChangeExtension(output, ".built.txt"), built);
        foreach (var line in lines) Debug.Log("PLAN ROADS REPORT: " + line);
    }
}
