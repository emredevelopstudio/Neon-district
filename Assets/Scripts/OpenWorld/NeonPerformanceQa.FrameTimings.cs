using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

public sealed partial class NeonPerformanceQa
{
    struct TimingRead
    {
        public int frame;
        public ulong timestamp;
        public double realtime,cpuFrame,main,render,present,gpu;
        public float timeScale;
    }
    readonly List<TimingRead> timingRows=new List<TimingRead>(32768);
    void RecordFrameTiming(FrameTiming timing)
    {
        timingRows.Add(new TimingRead{frame=Time.frameCount,realtime=Time.realtimeSinceStartupAsDouble,
            timestamp=timing.frameStartTimestamp,cpuFrame=timing.cpuFrameTime,
            main=timing.cpuMainThreadFrameTime,render=timing.cpuRenderThreadFrameTime,
            present=timing.cpuMainThreadPresentWaitTime,gpu=timing.gpuFrameTime,timeScale=Time.timeScale});
    }
    string WriteFrameTimings(string probeName)
    {
        // Native GPU timings can arrive several frames after their source
        // frame. Retain the engine timestamp and the read frame separately;
        // delivery in a hitch frame is not proof of that hitch's GPU cost.
        string file=probeName+"-cpu-gpu-timings.csv";
        var text=new StringBuilder("readFrame,readRealtime,engineFrameStartTimestamp,timeScaleAtRead,cpuFrameMs,cpuMainThreadMs,cpuRenderThreadMs,cpuPresentWaitMs,gpuMs\n");
        foreach(var row in timingRows)
            text.AppendLine(System.FormattableString.Invariant($"{row.frame},{row.realtime:F6},{row.timestamp},{row.timeScale:F2},{row.cpuFrame:F4},{row.main:F4},{row.render:F4},{row.present:F4},{row.gpu:F4}"));
        File.WriteAllText(Path.Combine(output,file),text.ToString());
        return file;
    }
}
