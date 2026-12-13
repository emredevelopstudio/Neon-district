using System;
using System.Collections;
using UnityEngine;

internal static class NeonStartupChunks
{
    private static readonly string[] Arguments = Environment.GetCommandLineArgs();
    private static readonly bool UseFullStartupRing =
        Array.IndexOf(Arguments, "-loading-full-startup-ring") >= 0;

    internal static bool ProfileStartup =>
        Array.IndexOf(Arguments, "-loading-startup-chunk-profile") >= 0;

    // WorldLoading reaches 20% after the required neighbourhood is present.
    // Let streaming use its covered budget until then, before graphics work.
    internal static bool BoostCoveredStreaming =>
        !UseFullStartupRing && !NeonStartupFlow.FullMenuPreparation &&
        NeonWorldLoading.IsLoading && !NeonWorldLoading.MenuPreparation && NeonWorldLoading.Progress < .2f;

    internal static bool BuildBeforeFirstFrame(Vector3 position, int x, int z, float margin)
    {
        if (Application.isBatchMode || NeonStartupFlow.FullMenuPreparation || UseFullStartupRing)
            return true;

        return HasImmediateSupport(position, x, z, margin);
    }

    internal static IEnumerator PrepareIndoorCheckpoint()
    {
        if (Application.isBatchMode || NeonStartupFlow.FullMenuPreparation || UseFullStartupRing)
            return NeonWorldLoading.PrepareCurrentArea();

        // Garage restores have already positioned the car or walker. Apply the
        // same reachable-area gate as outdoor saves and fast travel.
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        return streamer != null && streamer.player != null
            ? NeonWorldLoading.Prepare(streamer.player.position, NeonWorldMap.TravelReach)
            : NeonWorldLoading.PrepareCurrentArea();
    }

    private static bool HasImmediateSupport(Vector3 position, int x, int z, float margin)
    {
        return x >= ChunkCoordinate(position.x - margin) && x <= ChunkCoordinate(position.x + margin) &&
               z >= ChunkCoordinate(position.z - margin) && z <= ChunkCoordinate(position.z + margin);
    }

    private static int ChunkCoordinate(float coordinate) =>
        Mathf.FloorToInt((coordinate - NeonWorldStreamer.WorldMin) / NeonWorldStreamer.ChunkSize);
}
