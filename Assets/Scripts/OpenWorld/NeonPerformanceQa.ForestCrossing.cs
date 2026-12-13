using System;
using System.Collections;
using UnityEngine;

public sealed partial class NeonPerformanceQa
{
    IEnumerator ForestCrossingSuite()
    {
        Require(report.apiComparison && NeonSaveSystem.IsDiagnosticRun,
            "Continuous forest crossing requires protected original-controller comparison mode");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-performance-allow-background") < 0,
            "The continuous crossing must remain in the foreground");
        Require(streamer.loadRadius == 1 && streamer.unloadRadius == 2,
            "Use the production streaming radii for the cold/warm crossing");
        report.method = "New Windows process, native 1920x1080 Ultra, scale 1, original vehicle controller and WheelColliders. " +
            "Prepare the western start once; physically cross 2850 m east at 65 km/h, return west on the opposite lane, " +
            "then repeat the identical eastbound crossing after target chunk unload. Only stationary lane changes occur outside samples. " +
            "No preload, forced circuit availability or covered loading during measured driving. Process-cold does not mean OS file-cache-cold.";
        var target = new Vector2Int(9, 1);
        repeat = 1;
        float y = NeonOpenWorldRoads.RoadHeight + .82f;
        Site Route(bool west)
        {
            var value = DrivingSite(west ? "Wald-Rueckfahrt" : "Wald-Durchfahrt", 65,
                d => new Vector3(west ? 4350 - d : 1500 + d, y, west ? -2996.5f : -3003.5f));
            value.distance = 2850;
            value.progress = p => west ? 4350 - p.x : p.x - 1500;
            return value;
        }
        site = Route(false); SetStartPose();
        yield return NeonWorldLoading.Prepare(site.start);
        Require(NeonWorldLoading.Succeeded, "Forest crossing initial area could not be prepared");
        follow.enabled = false; SetStartPose();
        Require(!streamer.IsChunkLoaded(target) && !NeonForestChunk.HasSessionReservations(target),
            "Target forest was already resident or reservation-cached before cold crossing");
        for (int leg = 0; leg < 3; leg++)
        {
            if (leg > 0) { site = Route(leg == 1); SetStartPose(); }
            if (leg == 2)
            {
                double until = Time.realtimeSinceStartupAsDouble + 45;
                while (streamer.IsChunkLoaded(target) && Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(!streamer.IsChunkLoaded(target), "Target chunk did not unload before warm crossing");
                Require(NeonForestChunk.HasSessionReservations(target), "Cold crossing did not create the expected reservation cache");
            }
            int emergencies = streamer.EmergencySupportCount;
            int cacheHits = NeonForestChunk.SessionReservationHits;
            string phase = leg == 0 ? "Kalt" : leg == 1 ? "Rueckfahrt" : "Warm";
            if (leg != 1) NeonPerformanceCapture.WatchForest(car.transform, streamer, phase);
            Debug.Log($"FOREST CROSSING BEGIN {phase}: targetLoaded={streamer.IsChunkLoaded(target)}; cache={NeonForestChunk.HasSessionReservations(target)}; emergencyCount={emergencies}");
            yield return Measure(phase, 160, true);
            var result = report.probes[report.probes.Count - 1];
            Require(streamer.EmergencySupportCount == emergencies, "Emergency synchronous support interrupted " + phase);
            Require(result.missingGrassFrames == 0, "Visible grass missing during " + phase);
            Require(result.wheelContactFrames >= result.samples * .99f && result.allRoadWheelContactFrames >= result.samples * .95f,
                "Continuous crossing failed collision/asphalt support in " + phase);
            Require(result.maxLaneError < 2, "Continuous crossing left the lane in " + phase);
            if (leg == 2) Require(NeonForestChunk.SessionReservationHits > cacheHits, "Warm crossing did not reuse a forest reservation cache");
            Debug.Log($"FOREST CROSSING END {phase}: targetLoaded={streamer.IsChunkLoaded(target)}; cacheHits={NeonForestChunk.SessionReservationHits - cacheHits}; maximumMs={result.maximumMs:F2}; emergencyCount={streamer.EmergencySupportCount}");
        }
    }
}
