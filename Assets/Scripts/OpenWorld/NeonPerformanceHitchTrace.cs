using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using NeonDistrict.LivingCity;

// Diagnostic-only storage. Sampling writes value types into preallocated arrays;
// all CSV formatting and file IO happen after the measured probe has stopped.
public sealed class NeonPerformanceHitchTrace : IDisposable
{
    const int RingCapacity = 65536, HitchCapacity = 65536;
    public const double HitchThresholdMs = 45;
    [Serializable] public sealed class Summary
    {
        public string framesFile, hitchesFile;
        public string attribution = "End-of-frame wall intervals include the complete rendered game. Grass and streamer fields describe work observed in that completed frame. Actor, nature and environment timings retain their producing frame ID; stale values are not current-frame work. Nature timings require -neon-nature-profile and natureProfileEnabled=True. ProfilerRecorder counters may lag a frame; their availability is explicit and -1 means unavailable. Counters and chunk/GC events show correlation, not exclusive causal attribution. Frames and all >45ms hitches are buffered without per-frame file IO.";
        public bool gcAllocationRecorder, mainThreadRecorder, renderThreadRecorder, drawCallsRecorder, trianglesRecorder, verticesRecorder, setPassRecorder;
        public string reflectionAttribution = "Diagnostic request owner bits:1 sky,2 city,4 villa luxury,8 villa surfaces. Request duration measures RenderProbe submission on the main thread; pending render IDs can correlate later camera work but do not prove exclusive causality. Producing frame ID must match before attributing request cost.";
        public int recordedFrames, retainedFrames, overwrittenFrames, hitchesOver45Ms, retainedHitches, droppedHitches, gc0Collections, gc1Collections, gc2Collections;
        public int firstFrameSequence, lastFrameSequence, firstHitchSequence, lastHitchSequence;
        public double maximumWallMs;
        public long peakGcAllocatedInFrame, peakManagedBytes, peakUnityAllocatedBytes;
    }
    struct Frame
    {
        public int frame, loadedChunks, chunkRevision, cellX, cellZ, lastBuildFrame, lastBuildCellX, lastBuildCellZ;
        public int grassPending, grassPatches, grassCompleted, grassDrawCalls, grassExpected, grassMissing;
        public int gc0, gc1, gc2, gc0Delta, gc1Delta, gc2Delta;
        public int pedestrianCreateFrame, pedestrianCreateCount, vehicleBuildFrame, vehicleBuildCount;
        public int natureDrawFrame, natureDrawCalls, natureNearInstances, natureMediumInstances, natureFarInstances, natureRefreshFrame, natureRegistrationFrame;
        public int environmentPhysicsFrame, environmentMaintenanceFrame;
        public bool pendingBuild, focused;
        public bool natureProfileEnabled;
        public string buildStage;
        public double realtime, elapsed, wallMs, unityMs, grassCpuMs, grassLatencyMs, buildMs;
        public double pedestrianCreateMs, pedestrianLoadMs, pedestrianInstantiateMs, vehicleBuildMs, vehicleLoadMs, vehicleInstantiateMs;
        public double natureDrawMs, natureCullMs, natureSubmitMs, natureRefreshMs, natureRegistrationMs, environmentPhysicsMs, environmentMaintenanceMs;
        public long gcAllocatedBytes, managedBytes, unityAllocatedBytes, grassCacheBytes, mainThreadNs, renderThreadNs, drawCalls, triangles, vertices, setPass;
        public Vector3 position;
        public NeonReflectionCaptureTelemetry.Snapshot reflections;
    }
    readonly Frame[] ring = new Frame[RingCapacity], hitches = new Frame[HitchCapacity];
    ProfilerRecorder gcAllocated, mainThread, renderThread, drawCalls, triangles, vertices, setPass;
    Summary summary = new Summary();
    readonly List<Summary> segments = new List<Summary>(24);
    int written, hitchWritten, previousGc0, previousGc1, previousGc2;
    double started, previous;
    bool disposed;

    public NeonPerformanceHitchTrace()
    {
        gcAllocated = StartRecorder(ProfilerCategory.Memory, "GC Allocated In Frame");
        mainThread = StartRecorder(ProfilerCategory.Internal, "Main Thread");
        renderThread = StartRecorder(ProfilerCategory.Internal, "Render Thread");
        drawCalls = StartRecorder(ProfilerCategory.Render, "Draw Calls Count");
        triangles = StartRecorder(ProfilerCategory.Render, "Triangles Count");
        vertices = StartRecorder(ProfilerCategory.Render, "Vertices Count");
        setPass = StartRecorder(ProfilerCategory.Render, "SetPass Calls Count");
    }
    static ProfilerRecorder StartRecorder(ProfilerCategory category, string name)
    {
        try { return ProfilerRecorder.StartNew(category, name, 1); }
        catch (Exception) { return default; }
    }
    static long Value(ProfilerRecorder recorder) => recorder.Valid && recorder.Count > 0 ? recorder.LastValue : -1;
    public void Begin()
    {
        summary.firstFrameSequence = written; summary.firstHitchSequence = hitchWritten;
        previousGc0 = GC.CollectionCount(0); previousGc1 = GC.CollectionCount(1); previousGc2 = GC.CollectionCount(2);
        started = previous = Time.realtimeSinceStartupAsDouble;
    }
    public double Capture(NeonWorldStreamer streamer, NeonInstancedGrass grass, Vector3 position, int expected, int missing)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        Vector2Int cell = NeonWorldStreamer.Cell(position);
        var value = new Frame {
            frame = Time.frameCount, realtime = now, elapsed = now - started, wallMs = (now - previous) * 1000,
            unityMs = Time.unscaledDeltaTime * 1000.0, position = position, cellX = cell.x, cellZ = cell.y,
            loadedChunks = streamer.LoadedCount, chunkRevision = streamer.ChunkRevision,
            lastBuildFrame = streamer.LastBuildFrame, lastBuildCellX = streamer.LastBuildCell.x, lastBuildCellZ = streamer.LastBuildCell.y,
            buildStage = streamer.LastBuildStage, buildMs = streamer.LastBuildMs, pendingBuild = streamer.HasPendingBuild,
            grassCpuMs = grass.MainThreadMs, grassLatencyMs = grass.LastLatencyMs, grassPending = grass.PendingCount,
            grassPatches = grass.PatchCount, grassCompleted = grass.Completed, grassCacheBytes = grass.CacheBytes,
            grassDrawCalls = grass.DrawCalls, grassExpected = expected, grassMissing = missing,
            gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2),
            gcAllocatedBytes = Value(gcAllocated), managedBytes = Profiler.GetMonoUsedSizeLong(),
            unityAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong(), mainThreadNs = Value(mainThread),
            renderThreadNs = Value(renderThread), drawCalls = Value(drawCalls), focused = Application.isFocused,
            triangles = Value(triangles), vertices = Value(vertices), setPass = Value(setPass),
            reflections = NeonReflectionCaptureTelemetry.Sample(),
            pedestrianCreateFrame = CityPedestrian.LastCreateFrame, pedestrianCreateMs = CityPedestrian.LastCreateMs,
            pedestrianLoadMs = CityPedestrian.LastResourceLoadMs, pedestrianInstantiateMs = CityPedestrian.LastInstantiateMs,
            pedestrianCreateCount = CityPedestrian.CreateCount,
            vehicleBuildFrame = CityVehiclePresentation.LastBuildFrame, vehicleBuildMs = CityVehiclePresentation.LastBuildMs,
            vehicleLoadMs = CityVehiclePresentation.LastResourceLoadMs, vehicleInstantiateMs = CityVehiclePresentation.LastInstantiateMs,
            vehicleBuildCount = CityVehiclePresentation.BuildCount,
            natureProfileEnabled = NeonNaturePresentation.ProfileEnabled,
            natureDrawFrame = NeonNaturePresentation.LastDrawFrame, natureDrawMs = NeonNaturePresentation.LastDrawMs,
            natureCullMs = NeonNaturePresentation.LastCullMs, natureSubmitMs = NeonNaturePresentation.LastSubmitMs,
            natureDrawCalls = NeonNaturePresentation.LastDrawCalls, natureNearInstances = NeonNaturePresentation.LastNearInstances,
            natureMediumInstances = NeonNaturePresentation.LastMediumInstances, natureFarInstances = NeonNaturePresentation.LastFarInstances,
            natureRefreshFrame = NeonNaturePresentation.LastRefreshFrame, natureRefreshMs = NeonNaturePresentation.LastRefreshMs,
            natureRegistrationFrame = NeonNaturePresentation.LastRegistrationFrame, natureRegistrationMs = NeonNaturePresentation.LastRegistrationMs,
            environmentPhysicsFrame = NeonEnvironmentSystem.LastPhysicsFrame, environmentPhysicsMs = NeonEnvironmentSystem.LastPhysicsMs,
            environmentMaintenanceFrame = NeonEnvironmentSystem.LastMaintenanceFrame, environmentMaintenanceMs = NeonEnvironmentSystem.LastMaintenanceMs
        };
        value.gc0Delta = value.gc0 - previousGc0; value.gc1Delta = value.gc1 - previousGc1; value.gc2Delta = value.gc2 - previousGc2;
        previousGc0 = value.gc0; previousGc1 = value.gc1; previousGc2 = value.gc2; previous = now;
        ring[written++ % RingCapacity] = value;
        summary.recordedFrames++;
        summary.maximumWallMs = Math.Max(summary.maximumWallMs, value.wallMs);
        summary.peakGcAllocatedInFrame = Math.Max(summary.peakGcAllocatedInFrame, value.gcAllocatedBytes);
        summary.peakManagedBytes = Math.Max(summary.peakManagedBytes, value.managedBytes);
        summary.peakUnityAllocatedBytes = Math.Max(summary.peakUnityAllocatedBytes, value.unityAllocatedBytes);
        summary.gc0Collections += value.gc0Delta; summary.gc1Collections += value.gc1Delta; summary.gc2Collections += value.gc2Delta;
        if (value.wallMs > HitchThresholdMs)
        {
            summary.hitchesOver45Ms++;
            hitches[hitchWritten++ % HitchCapacity] = value;
        }
        return value.wallMs;
    }
    public Summary End(string name)
    {
        // Retain this segment and its metadata. No string formatting, disk IO,
        // JSON conversion or large copies occur between measured probes.
        summary.gcAllocationRecorder = gcAllocated.Valid && gcAllocated.Count > 0;
        summary.mainThreadRecorder = mainThread.Valid && mainThread.Count > 0;
        summary.renderThreadRecorder = renderThread.Valid && renderThread.Count > 0;
        summary.drawCallsRecorder = drawCalls.Valid && drawCalls.Count > 0;
        summary.trianglesRecorder = triangles.Valid && triangles.Count > 0;
        summary.verticesRecorder = vertices.Valid && vertices.Count > 0;
        summary.setPassRecorder = setPass.Valid && setPass.Count > 0;
        summary.lastFrameSequence = written; summary.lastHitchSequence = hitchWritten;
        summary.framesFile = name + "-frames.csv"; summary.hitchesFile = name + "-hitches.csv";
        Summary completed = summary; segments.Add(completed); summary = new Summary();
        return completed;
    }
    public void WriteAll(string directory)
    {
        foreach (Summary segment in segments)
        {
            int firstFrame = Math.Max(segment.firstFrameSequence, written - RingCapacity);
            int firstHitch = Math.Max(segment.firstHitchSequence, hitchWritten - HitchCapacity);
            segment.retainedFrames = Math.Max(0, segment.lastFrameSequence - firstFrame);
            segment.overwrittenFrames = segment.recordedFrames - segment.retainedFrames;
            segment.retainedHitches = Math.Max(0, segment.lastHitchSequence - firstHitch);
            segment.droppedHitches = segment.hitchesOver45Ms - segment.retainedHitches;
            using (var writer = new StreamWriter(Path.Combine(directory, segment.framesFile)))
            {
                Header(writer);
                for (int i = firstFrame; i < segment.lastFrameSequence; i++) WriteFrame(writer, ring[i % RingCapacity]);
            }
            using (var writer = new StreamWriter(Path.Combine(directory, segment.hitchesFile)))
            { Header(writer); for (int i = firstHitch; i < segment.lastHitchSequence; i++) WriteFrame(writer, hitches[i % HitchCapacity]); }
        }
    }
    static void Header(StreamWriter writer) => writer.WriteLine("frame,realtime,probeSeconds,wallMs,unityDeltaMs,x,y,z,cellX,cellZ,loadedChunks,chunkRevision,lastBuildFrame,lastBuildMs,lastBuildStage,lastBuildCellX,lastBuildCellZ,hasPendingBuild,grassCpuMs,grassLatencyMs,grassPending,grassPatches,grassCompleted,grassCacheBytes,grassDrawCalls,grassExpected,grassMissing,gcAllocatedInFrameBytes,gc0,gc1,gc2,gc0Delta,gc1Delta,gc2Delta,managedBytes,unityAllocatedBytes,mainThreadNs,renderThreadNs,drawCalls,focused,pedestrianCreateFrame,pedestrianCreateMs,pedestrianLoadMs,pedestrianInstantiateMs,pedestrianCreateCount,vehicleBuildFrame,vehicleBuildMs,vehicleLoadMs,vehicleInstantiateMs,vehicleBuildCount,natureProfileEnabled,natureDrawFrame,natureDrawMs,natureCullMs,natureSubmitMs,natureDrawCalls,natureNearInstances,natureMediumInstances,natureFarInstances,natureRefreshFrame,natureRefreshMs,natureRegistrationFrame,natureRegistrationMs,environmentPhysicsFrame,environmentPhysicsMs,environmentMaintenanceFrame,environmentMaintenanceMs,triangles,vertices,setPass,reflectionRequestFrame,reflectionFrameRequests,reflectionTotalRequests,reflectionRequestOwners,reflectionPending,reflectionPendingOwners,reflectionDropped,reflectionRequestMs");
    static void WriteFrame(StreamWriter writer, Frame value)
    {
        writer.Write(string.Format(CultureInfo.InvariantCulture,
            "{0},{1:F6},{2:F6},{3:F4},{4:F4},{5:F3},{6:F3},{7:F3},{8},{9},{10},{11},{12},{13:F4},\"{14}\",{15},{16},{17},{18:F4},{19:F4},{20},{21},{22},{23},{24},{25},{26},{27},{28},{29},{30},{31},{32},{33},{34},{35},{36},{37},{38},{39},{40},{41:F4},{42:F4},{43:F4},{44},{45},{46:F4},{47:F4},{48:F4},{49},{50},{51},{52:F4},{53:F4},{54:F4},{55},{56},{57},{58},{59},{60:F4},{61},{62:F4},{63},{64:F4},{65},{66:F4}",
            value.frame, value.realtime, value.elapsed, value.wallMs, value.unityMs, value.position.x, value.position.y, value.position.z,
            value.cellX, value.cellZ, value.loadedChunks, value.chunkRevision, value.lastBuildFrame, value.buildMs,
            (value.buildStage ?? "").Replace("\"", "\"\""), value.lastBuildCellX, value.lastBuildCellZ, value.pendingBuild,
            value.grassCpuMs, value.grassLatencyMs, value.grassPending, value.grassPatches, value.grassCompleted, value.grassCacheBytes,
            value.grassDrawCalls, value.grassExpected, value.grassMissing, value.gcAllocatedBytes, value.gc0, value.gc1, value.gc2,
            value.gc0Delta, value.gc1Delta, value.gc2Delta, value.managedBytes, value.unityAllocatedBytes,
            value.mainThreadNs, value.renderThreadNs, value.drawCalls, value.focused,
            value.pedestrianCreateFrame, value.pedestrianCreateMs, value.pedestrianLoadMs, value.pedestrianInstantiateMs, value.pedestrianCreateCount,
            value.vehicleBuildFrame, value.vehicleBuildMs, value.vehicleLoadMs, value.vehicleInstantiateMs, value.vehicleBuildCount,
            value.natureProfileEnabled, value.natureDrawFrame, value.natureDrawMs, value.natureCullMs, value.natureSubmitMs,
            value.natureDrawCalls, value.natureNearInstances, value.natureMediumInstances, value.natureFarInstances,
            value.natureRefreshFrame, value.natureRefreshMs, value.natureRegistrationFrame, value.natureRegistrationMs,
            value.environmentPhysicsFrame, value.environmentPhysicsMs, value.environmentMaintenanceFrame, value.environmentMaintenanceMs));
        writer.Write(string.Format(CultureInfo.InvariantCulture,",{0},{1},{2}",value.triangles,value.vertices,value.setPass));
        var reflection = value.reflections;
        writer.WriteLine(string.Format(CultureInfo.InvariantCulture,",{0},{1},{2},{3},{4},{5},{6},{7:F4}",
            reflection.requestFrame, reflection.frameRequests, reflection.totalRequests, reflection.requestOwners,
            reflection.pendingCount, reflection.pendingOwners, reflection.dropped, reflection.requestMs));
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        gcAllocated.Dispose(); mainThread.Dispose(); renderThread.Dispose(); drawCalls.Dispose();
        triangles.Dispose(); vertices.Dispose(); setPass.Dispose();
    }
}
