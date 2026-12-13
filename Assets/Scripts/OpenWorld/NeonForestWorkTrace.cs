using System;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;

// Bounded, opt-in attribution. Native markers are also visible in a development
// CPU capture; CSV writes occur only when the diagnostic player quits.
public sealed class NeonForestWorkTrace : MonoBehaviour
{
    public enum Stage { ReservationKey, CacheRestore, StemMesh, StemAttach, TrailRead, TrailMesh, TrailAttach }
    static readonly ProfilerMarker[] markers = {
        new ProfilerMarker("Neon.Forest.ReservationKey"), new ProfilerMarker("Neon.Forest.CacheRestore"),
        new ProfilerMarker("Neon.Forest.StemMesh"), new ProfilerMarker("Neon.Forest.StemAttach"),
        new ProfilerMarker("Neon.Forest.TrailRead"), new ProfilerMarker("Neon.Forest.TrailMesh"),
        new ProfilerMarker("Neon.Forest.TrailAttach") };
    struct Row { public Stage stage; public int frame, x, z, cell; public bool immediate; public double ms; }
    static Row[] rows;
    static int count, dropped;
    static string output;
    public struct Scope : IDisposable
    {
        readonly ProfilerMarker.AutoScope marker;
        readonly long ticks;
        Row row;
        internal Scope(Stage stage, NeonForestChunk chunk, int cell, bool immediate)
        {
            marker = markers[(int)stage].Auto(); ticks = rows != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            Vector2Int key = rows != null && chunk.cells != null && chunk.cells.Length > 0
                ? NeonWorldStreamer.Cell(chunk.cells[0].bounds.center) : default;
            row = new Row { stage = stage, frame = Time.frameCount, x = key.x, z = key.y, cell = cell, immediate = immediate };
        }
        public void Dispose()
        {
            marker.Dispose();
            if (rows == null) return;
            row.ms = (System.Diagnostics.Stopwatch.GetTimestamp() - ticks) * 1000d / System.Diagnostics.Stopwatch.Frequency;
            if (count < rows.Length) rows[count++] = row; else dropped++;
        }
    }
    public static Scope Measure(Stage stage, NeonForestChunk chunk, int cell, bool immediate) => new Scope(stage, chunk, cell, immediate);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        rows = null; count = dropped = 0; output = null;
        var args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-forest-trace") < 0) return;
        int index = Array.IndexOf(args, "-neon-performance-qa");
        if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("-"))
            throw new ArgumentException("Forest trace requires an explicit protected performance output directory");
        output = Path.Combine(Path.GetFullPath(args[index + 1]), "Forest-Work.csv");
        if (File.Exists(output)) throw new IOException("Refusing to overwrite " + output);
        rows = new Row[65536];
        DontDestroyOnLoad(new GameObject("Opt-in forest work attribution").AddComponent<NeonForestWorkTrace>().gameObject);
    }
    void OnApplicationQuit()
    {
        if (output == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        using (var writer = new StreamWriter(output))
        {
            writer.WriteLine("frame,chunkX,chunkZ,cell,stage,immediate,cpuMs");
            for (int i = 0; i < count; i++)
            {
                var row = rows[i];
                writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6:F4}",
                    row.frame, row.x, row.z, row.cell, row.stage, row.immediate, row.ms));
            }
        }
        Debug.Log("FOREST WORK TRACE: samples=" + count + "; dropped=" + dropped);
        output = null;
    }
}
