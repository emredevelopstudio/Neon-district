// Stichproben-Profiler fuer den Unity-Player: startet das Spiel mit UNITY_MIXED_CALLSTACK=1,
// haelt alle ~1 ms den Hauptthread an, liest RIP + Stapel und ordnet Werte den Mono-JIT-Methoden
// aus %TEMP%\pmip_<pid>_*.txt zu. Ausgabe: zeitlinie.txt (Log mit Zeit), samples.tsv (Zeit, innerste Methoden).
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

static class P
{
    [DllImport("kernel32")] static extern IntPtr OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32")] static extern uint SuspendThread(IntPtr h);
    [DllImport("kernel32")] static extern uint ResumeThread(IntPtr h);
    [DllImport("kernel32")] static extern bool GetThreadContext(IntPtr h, IntPtr ctx);
    [DllImport("kernel32")] static extern bool ReadProcessMemory(IntPtr p, IntPtr addr, byte[] buf, int size, out IntPtr read);
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("winmm")] static extern uint timeBeginPeriod(uint ms);

    static readonly List<(ulong a, ulong b, string n)> methods = new();
    static ulong[] starts = Array.Empty<ulong>();
    static readonly Dictionary<string, long> pmipPos = new();

    static void LoadPmip(int pid)
    {
        bool added = false;
        foreach (var f in Directory.GetFiles(Path.GetTempPath(), $"pmip_{pid}_*.txt"))
        {
            try
            {
                using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                pmipPos.TryGetValue(f, out long pos); fs.Seek(pos, SeekOrigin.Begin);
                var sr = new StreamReader(fs); string all = sr.ReadToEnd();
                int last = all.LastIndexOf('\n'); if (last < 0) continue;
                pmipPos[f] = pos + Encoding.UTF8.GetByteCount(all.Substring(0, last + 1));
                foreach (var line in all.Substring(0, last).Split('\n'))
                {
                    var p = line.TrimEnd('\r').Split(';');
                    if (p.Length < 3) continue;
                    try { methods.Add((Convert.ToUInt64(p[0], 16), Convert.ToUInt64(p[1], 16), string.Join(";", p.Skip(2)))); added = true; } catch { }
                }
            }
            catch { }
        }
        if (added) { methods.Sort((x, y) => x.a.CompareTo(y.a)); starts = methods.Select(m => m.a).ToArray(); }
    }
    static string Resolve(ulong v)
    {
        int i = Array.BinarySearch(starts, v); if (i < 0) i = ~i - 1;
        if (i < 0) return null; var m = methods[i];
        return v >= m.a && v < m.b ? m.n : null;
    }

    static int Main(string[] args)
    {
        // args: out-dir exe [game args...]
        string outDir = args[0], exe = args[1];
        Directory.CreateDirectory(outDir);
        string log = Path.Combine(outDir, "Player.log");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in args.Skip(2)) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add("-logFile"); psi.ArgumentList.Add(log);
        psi.Environment["UNITY_MIXED_CALLSTACK"] = "1";
        timeBeginPeriod(1);
        var sw = Stopwatch.StartNew();
        var proc = Process.Start(psi);
        Thread.Sleep(300);
        proc.Refresh();
        var main = proc.Threads.Cast<ProcessThread>().OrderBy(t => { try { return t.StartTime.Ticks; } catch { return long.MaxValue; } }).First();
        IntPtr th = OpenThread(0x0002 | 0x0008 | 0x0010, false, (uint)main.Id); // suspend/resume, get context, query
        IntPtr ph = OpenProcess(0x0010 | 0x0400, false, proc.Id);
        IntPtr ctx = Marshal.AllocHGlobal(1232 + 16);
        IntPtr actx = (IntPtr)(((long)ctx + 15) & ~15L);
        var buf = new byte[64 * 1024];
        var samples = new StreamWriter(Path.Combine(outDir, "samples.tsv"));
        var stamped = new StreamWriter(Path.Combine(outDir, "zeitlinie.txt"));
        long logPos = 0; double nextLog = 0, nextPmip = 0; int n = 0;
        string from = Environment.GetEnvironmentVariable("NEON_SAMPLE_FROM"); bool sampling = string.IsNullOrEmpty(from);
        double lastLine = 0; bool gaveUp = false;
        int pause = int.TryParse(Environment.GetEnvironmentVariable("NEON_SAMPLE_MS"), out var pm) ? pm : 1;
        while (!proc.HasExited)
        {
            double t = sw.Elapsed.TotalSeconds;
            if (t >= nextPmip) { LoadPmip(proc.Id); nextPmip = t + .25; }
            if (t >= nextLog && File.Exists(log))
            {
                nextLog = t + .1;
                try
                {
                    using var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    fs.Seek(logPos, SeekOrigin.Begin); var txt = new StreamReader(fs).ReadToEnd();
                    int last = txt.LastIndexOf('\n');
                    if (last >= 0) { logPos += Encoding.UTF8.GetByteCount(txt.Substring(0, last + 1)); foreach (var l in txt.Substring(0, last).Split('\n')) if (l.Trim().Length > 0) { lastLine = t; stamped.WriteLine($"{t,7:F2} {l.TrimEnd('\r')}"); if (!sampling && l.Contains(from)) sampling = true; } }
                }
                catch { }
            }
            // Never keep halting a game that stopped logging (one profiled run hung): stop sampling after 30 s of silence.
            if (sampling && !gaveUp && lastLine > 0 && t - lastLine > 30) { gaveUp = true; stamped.WriteLine($"{t,7:F2} [Sampler] 30 s ohne Logzeile - Stichproben beendet"); }
            if (!sampling || gaveUp) { Thread.Sleep(20); continue; }
            Marshal.WriteInt32(actx, 0x30, 0x100003); // CONTEXT_CONTROL | CONTEXT_INTEGER
            if (SuspendThread(th) == 0xFFFFFFFF) break;
            ulong rip = 0, rsp = 0; int got = 0;
            if (GetThreadContext(th, actx))
            {
                rsp = (ulong)Marshal.ReadInt64(actx, 0x98); rip = (ulong)Marshal.ReadInt64(actx, 0xF8);
                // Stapel bis zum Ende lesen (in 16-KB-Schritten, bis Lesefehler)
                for (int off = 0; off < buf.Length; off += 16384)
                {
                    var part = new byte[16384];
                    if (!ReadProcessMemory(ph, (IntPtr)(long)(rsp + (ulong)off), part, part.Length, out var r) || r == IntPtr.Zero) break;
                    Buffer.BlockCopy(part, 0, buf, off, (int)r); got += (int)r; if ((int)r < part.Length) break;
                }
            }
            ResumeThread(th);
            if (rsp != 0)
            {
                var sb = new StringBuilder(); sb.Append(t.ToString("F4")).Append('\t');
                string leaf = Resolve(rip); sb.Append(leaf ?? ("native:" + rip.ToString("X"))).Append('\t');
                int hits = 0; string prev = null;
                for (int o = 0; o + 8 <= got && hits < 25; o += 8)
                {
                    string m = Resolve(BitConverter.ToUInt64(buf, o));
                    if (m == null || m == prev) continue;
                    sb.Append(m).Append(" | "); prev = m; hits++;
                }
                samples.WriteLine(sb.ToString()); n++;
            }
            Thread.Sleep(pause);
        }
        samples.Close();
        // letzte Logzeilen
        try { var txt = File.ReadAllText(log); stamped.WriteLine($"{sw.Elapsed.TotalSeconds,7:F2} [Ende] {txt.Length} Zeichen Log"); } catch { }
        stamped.Close();
        Console.WriteLine($"samples={n} methods={methods.Count} exit={proc.ExitCode} seconds={sw.Elapsed.TotalSeconds:F1}");
        return 0;
    }
}
