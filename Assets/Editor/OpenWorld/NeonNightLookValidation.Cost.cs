#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class NeonNightLookValidation
{
    // Compare both presentations in the same loaded world and driver session.
    // Only nonpersistent Play Mode renderers are rebound. The real pre-change run
    // provides the separate cold-start reference and the original screenshots.
    static readonly bool PairedCost = Environment.GetCommandLineArgs().Contains("-neon-paired-cost");
    static readonly FrameTiming[] timing = new FrameTiming[1];
    static readonly double[] gpuTimes = new double[DriveFrames];
    static readonly Dictionary<Material, Material> originalGraph = new();
    static readonly List<(Renderer renderer, Material[] full, Material[] before)> bodies = new();
    static readonly List<(Light lamp, Color full, Color before)> fixtures = new();
    static Renderer[] additions;
    static string costSite;
    static int arm, armFrame;
    static ulong lastTiming;

    static bool SamplePairedCost(string site)
    {
        if (!PairedCost) return true;
        if (site != costSite)
        {
            costSite = site;
            arm = 0;
            CollectComparisonBindings();
            BeginArm();
        }
        if (arm == 4) return true;
        if (File.Exists(Path.Combine(ComparisonFolder,"Parallelbetrieb.tmp")))
        {
            armFrame = -SettleFrames;
            deadline = EditorApplication.timeSinceStartup + 120;
            return false;
        }
        double now = Time.realtimeSinceStartupAsDouble;
        FrameTimingManager.CaptureFrameTimings();
        if (armFrame > 0)
        {
            int i = armFrame-1;
            times[i] = (now-previous)*1000;
            programs[i] = uploads.isValid ? uploads.sampleBlockCount : -1;
            gpuTimes[i] = -1;
            if (FrameTimingManager.GetLatestTimings(1,timing) > 0 && timing[0].frameStartTimestamp != lastTiming)
            {
                lastTiming = timing[0].frameStartTimestamp;
                gpuTimes[i] = timing[0].gpuFrameTime;
            }
        }
        if (armFrame == DriveFrames)
        {
            string mode = arm == 1 || arm == 2 ? "Teil2" : "Referenz";
            File.WriteAllLines(Path.Combine(ComparisonFolder,$"{site}-{arm+1}-{mode}.csv"),
                new[]{"frame;wall_ms;gpu_ms;shader_create_gpu_program"}.Concat(times.Select((t,i)=>
                    FormattableString.Invariant($"{i+1};{t:F4};{gpuTimes[i]:F4};{programs[i]}"))));
            if (++arm == 4)
            {
                ApplyArm(true);
                foreach (var mat in originalGraph.Values) Object.Destroy(mat);
                originalGraph.Clear();
                PositionForFrame(DriveFrames);
                return true;
            }
            BeginArm();
            return false;
        }
        PositionForFrame(armFrame++);
        previous = now;
        return false;
    }

    static void BeginArm()
    {
        deadline = EditorApplication.timeSinceStartup + 120;
        armFrame = -SettleFrames;
        ApplyArm(arm == 1 || arm == 2);
    }

    static void CollectComparisonBindings()
    {
        bodies.Clear();
        fixtures.Clear();
        var graph = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath("b9d29dfa1474148e792ac720cbd45122"));
        Require(graph && graph.isSupported,"original opaque glTF shader");
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        additions = renderers.Where(r=>r.name=="Yard light cones" || r.name=="Luminous surfaces in wet-road cubemap").ToArray();
        foreach (var r in renderers)
        {
            if (!r.enabled || r.bounds.SqrDistance(carPosition)>120*120) continue;
            var full = r.sharedMaterials;
            Material[] before = null;
            for (int i=0;i<full.Length;i++)
            {
                var m = full[i];
                if (!m || !m.IsKeywordEnabled("_CLEARCOAT") ||
                    (!m.name.StartsWith("carPaint",StringComparison.OrdinalIgnoreCase) && !m.name.StartsWith("MidnightBlue",StringComparison.Ordinal))) continue;
                before ??= (Material[])full.Clone();
                if (!originalGraph.TryGetValue(m,out var clone))
                {
                    clone = new Material(m) { shader=graph, hideFlags=HideFlags.DontSave };
                    clone.DisableKeyword("_CLEARCOAT");
                    originalGraph.Add(m,clone);
                }
                before[i]=clone;
            }
            if (before!=null) bodies.Add((r,full,before));
        }
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = typeof(NeonDestinationPresentation);
        foreach (var yard in Object.FindObjectsByType<NeonDestinationPresentation>(FindObjectsSortMode.None))
        {
            if (!(type.GetField("daylightColors",fields).GetValue(yard) is Color[] original)) continue;
            var lamps=(List<Light>)type.GetField("lights",fields).GetValue(yard);
            for(int i=0;i<original.Length;i++) fixtures.Add((lamps[i],lamps[i].color,original[i]));
        }
        Require(bodies.Count>0 && fixtures.Count>0 && additions.Length>0,"paired A/B render bindings");
    }

    static void ApplyArm(bool full)
    {
        foreach (var slot in bodies) if (slot.renderer) slot.renderer.sharedMaterials = full ? slot.full : slot.before;
        foreach (var fixture in fixtures) if (fixture.lamp) fixture.lamp.color = full ? fixture.full : fixture.before;
        foreach (var addition in additions) if (addition) addition.forceRenderingOff = !full;
    }
}
#endif
