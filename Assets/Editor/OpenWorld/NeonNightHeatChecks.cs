#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonNightHeatChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run with -batchmode -neon-ui-isolated.");
        CheckHeat();
        var book = CheckCatalog();
        CheckSave(book.routes[0]);
        Debug.Log("NEON NIGHT HEAT PASS");
    }

    private static void CheckHeat()
    {
        int mask = 0;
        Check(!NeonCityHeatSystem.TryFlash(true, false, 110, 90, 1, ref mask) &&
            !NeonCityHeatSystem.TryFlash(true, true, 90, 90, 1, ref mask), "daytime and legal speeds are quiet");
        Check(NeonCityHeatSystem.TryFlash(true, true, 110, 90, 1, ref mask) &&
            !NeonCityHeatSystem.TryFlash(true, true, 110, 90, 1, ref mask), "radar triggers once per visit");
        NeonCityHeatSystem.TryFlash(false, true, 110, 90, 1, ref mask);
        Check(NeonCityHeatSystem.TryFlash(true, true, 110, 90, 1, ref mask), "radar rearms after leaving");

        var heat = new NeonCityHeatState();
        heat.Raise();
        heat.AddDistance(1000f);
        float next = 600f;
        Check(heat.PendingCredits == 160 && heat.Rate == 10 && !NeonCitySprintController.AdvanceHeat(600f, 60f, ref next) &&
            NeonCitySprintController.AdvanceHeat(600f, 72f, ref next) && next == 1200f, "sprint start, driven stage and 10 percent distance bonus");
        heat.Raise();
        heat.AddRisk(1000d);
        Check(heat.level == 2 && heat.PendingCredits == 410 && heat.Rate == 25, "second heat stage and 25 percent event bonus");
        Check(NeonCitySprintController.AdvanceHeat(1200, 75, ref next), "second driven sprint stage");
        heat.Raise();
        heat.AddRisk(1000d);
        Check(heat.level == 3 && heat.PendingCredits == 810 && heat.Rate == 40 && heat.Valid, "third heat stage and 40 percent bonus");
        var ordinary = heat;
        var publicShelter = heat;
        var ownedShelter = heat;
        ordinary.Tick(9f, 40f, 0, true, false, false);
        publicShelter.Tick(9f, 0, NeonCityHeatSystem.CoolingRate(false), false, false, false);
        int banked = ownedShelter.Tick(9f, 0, NeonCityHeatSystem.CoolingRate(true), false, false, false);
        Check(ordinary.level == 3 && publicShelter.level == 2 && ownedShelter.level == 0 && banked == 810,
            "slow driving, public refuge and purchased property cool at different speeds");
        var sprint = heat;
        sprint.Tick(19f, 40f, 0, true, false, true);
        Check(sprint.level == 3 && sprint.Cooldown == 0f, "no cooldown during active sprint");
        Check(heat.Tick(1.1f, 0, 0, true, true, false) == 0 &&
            heat.Tick(1f, 0, 0, true, true, false) == -1200 && heat.PendingCredits == 0 && heat.level == 0,
            "stationary control discards risk and proposes Heat 3 fine");
    }

    private static NeonCitySprintData.Book CheckCatalog()
    {
        var resource = Resources.Load<TextAsset>(NeonCitySprintData.ResourcePath);
        Check(resource != null && NeonCitySprintData.TryLoad(resource.text, out _) && NeonCitySprintData.Current.routes.Length == 3,
            "three valid sprint definitions");
        var routes = NeonCitySprintData.Current.routes;
        Check(routes[0].gold.credits == 14000 && routes[1].gold.credits == 12000 && routes[2].gold.credits == 14800,
            "rebased sprint rewards");
        Check(!NeonCitySprintData.TryLoad(resource.text.Replace("\"seconds\":86", "\"seconds\":14"), out _) &&
            !NeonCitySprintData.TryLoad(resource.text.Replace("190,380", "190,180"), out _),
            "reject implausible medal time and out-of-order gates");
        var book = NeonCitySprintData.Current;
        var ada = NeonLateShiftData.Find("ada");
        Check(ada != null && ada.gpsZiel.SprintRoute == book.routes[0] && ada.showdown.zielwert == 68000 &&
            ada.showdown.MeetsTarget(67999) && !ada.showdown.MeetsTarget(68000), "Ada uses the long route with strict 1:08 target");
        var bake = Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        Check(bake != null, "existing road bake loaded without rebuilding");
        var edges = new List<(Vector2 a, Vector2 b, float half)>();
        foreach (var road in bake.roads)
        {
            if (road.kind != NeonEuropeanRoadNetwork.RoadKind.Street && road.kind != NeonEuropeanRoadNetwork.RoadKind.Roundabout) continue;
            for (int i = 1; i < road.points.Length; i++)
            {
                Vector3 a = road.points[i - 1], b = road.points[i];
                if (Mathf.Abs(a.x) < 1100 && Mathf.Abs(a.z) < 1150 && Mathf.Abs(a.y) < 4f && Mathf.Abs(b.y) < 4f)
                    edges.Add((new Vector2(a.x, a.z), new Vector2(b.x, b.z), road.width * .5f));
            }
        }
        foreach (var route in book.routes)
        {
            RequireRoad(edges, route.Staging);
            for (int i = 0; i < route.GateCount; i++) RequireRoad(edges, route.At(route.GateDistance(i), out _));
            for (float distance = 0; distance < route.Length; distance += 8f) RequireRoad(edges, route.At(distance, out _));
            CheckTiming(route);
            Debug.Log($"NEON NIGHT HEAT ROUTE · {route.name} {route.Length:0.0} m · {route.bronze.seconds:0}/{route.silver.seconds:0}/{route.gold.seconds:0} s");
        }
        foreach (var radar in book.radars) RequireRoad(edges, radar.Position);
        foreach (var control in book.controls) RequireRoad(edges, control.Position);
        Check(true, "all checkpoints, continuous corridors, radar and controls on the baked roads");
        return book;
    }

    private static void RequireRoad(List<(Vector2 a, Vector2 b, float half)> edges, Vector2 point)
    {
        foreach (var edge in edges)
        {
            if (point.x < Mathf.Min(edge.a.x, edge.b.x) - 15f || point.x > Mathf.Max(edge.a.x, edge.b.x) + 15f ||
                point.y < Mathf.Min(edge.a.y, edge.b.y) - 15f || point.y > Mathf.Max(edge.a.y, edge.b.y) + 15f) continue;
            Vector2 delta = edge.b - edge.a;
            if (delta.sqrMagnitude < .001f) continue;
            float along = Mathf.Clamp01(Vector2.Dot(point - edge.a, delta) / delta.sqrMagnitude);
            float threshold = edge.half + 1f;
            if ((point - (edge.a + delta * along)).sqrMagnitude <= threshold * threshold) return;
        }
        throw new InvalidOperationException("Outside baked road: " + point);
    }

    private static void CheckTiming(NeonCitySprintData.Route route)
    {
        var timing = new NeonCitySprintTiming(route);
        Vector2 last = route.Staging;
        NeonCitySprintTiming.Result result = default;
        for (float station = -NeonCitySprintData.RunUp + 2.5f; station <= route.Length + 3f; station += 2.5f)
        {
            Vector2 position = route.At(station, out _);
            result = timing.Sample(last, position, .1f);
            last = position;
            if (result != NeonCitySprintTiming.Result.Driving) break;
        }
        Check(result == NeonCitySprintTiming.Result.Finished && timing.NextGate == route.GateCount &&
            Math.Abs(timing.Seconds - route.Length / 25f) < .11, "start, directed corners, all checkpoints and finish " + route.id);
        var skipped = new NeonCitySprintTiming(route);
        Check(skipped.Sample(route.Staging, route.At(route.Length, out _), .02f) == NeonCitySprintTiming.Result.Invalid,
            "teleport cannot finish " + route.id);
    }

    private static void CheckSave(NeonCitySprintData.Route route)
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        string previousPath = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "NightHeat", Guid.NewGuid().ToString("N"), "save.json"));
        var journal = NeonMissionJournal.Current;
        var board = NeonRaceLeaderboard.Capture();
        var homes = NeonVillaGarageStorage.Capture();
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(key, path);
        GameObject owner = null;
        NeonSaveSystem save = null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated heat and sprint ledger");
            owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            owner.GetComponent<Rigidbody>().isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            save = owner.AddComponent<NeonSaveSystem>();
            typeof(NeonSaveSystem).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(save, null);
            Check(save.TryStartLegacyQaGame(out string reason), "fresh isolated career " + reason);
            garage.SendMessage("LoadOwnership");
            save.BeginSession();
            var heat = new NeonCityHeatState { level = 2 };
            garage.NightHeat = heat;
            NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
            string run = Guid.NewGuid().ToString("N");
            Check(save.AwardCitySprint(run, route, 63000, out int medal, out int credits) && medal == 3 &&
                credits == 16800 && garage.Credits == 22800 && garage.NightHeat.PendingCredits == 4200,
                "Sa Cala affects immediate sprint prize and risk remains unsecured");
            Check(!save.AwardCitySprint(run, route, 63000, out _, out _) && garage.Credits == 22800, "duplicate sprint payout rejected");
            Check(save.TryLoad(out reason), "sprint save reload " + reason);
            garage.SendMessage("LoadOwnership");
            Check(garage.NightHeat.level == 2 && garage.NightHeat.PendingCredits == 4200 &&
                NeonRaceLeaderboard.CitySprintBest(route.id)?.bestMilliseconds == 63000, "persisted sprint PB, heat and pending credits");
            heat = garage.NightHeat;
            var cooled = heat;
            int payout = cooled.Tick(6, 0, NeonCityHeatSystem.CoolingRate(true), false, false, false);
            Check(save.SettleNightHeat(heat, cooled, payout, out int paid) && paid == 4200 &&
                garage.Credits == 27000 && garage.NightHeat.level == 0, "bank risk exactly once");
            Check(!save.SettleNightHeat(heat, cooled, payout, out _) && garage.Credits == 27000, "stale risk receipt does not pay twice");

            var police = NeonPolicePursuitData.Current;
            var chased = new NeonCityHeatState { level = 2, pending = 800, hasSearchCenter = true, searchCenter = police.qaPosition };
            chased.MarkPursued();
            garage.NightHeat = chased;
            Check(save.TrySave(out _) && save.TryLoad(out _), "active pursuit save reloads");
            garage.SendMessage("LoadOwnership");
            var resumed = garage.NightHeat;
            Check(resumed.pursuitPeak == 2 && resumed.PendingCredits == 800 && resumed.hasSearchCenter && resumed.searchCenter == police.qaPosition,
                "pursuit history and search center survive reload alongside risk");
            var escaped = resumed;
            int escape = NeonCityHeatSystem.EscapeReward(police, resumed.pursuitPeak, escaped.TickPursuitCooldown(6, 6, false));
            Check(escape == 8000 && save.SettleNightHeat(resumed, escaped, escape, out int secured) && secured == 8000 &&
                !save.SettleNightHeat(resumed, escaped, escape, out _) && garage.Credits == 35000,
                "Sa Cala adds 20 percent to the 6000 credit escape bonus, then existing risk is banked once");

            var lowWallet = NeonGarageInventory.Starter();
            lowWallet.credits = 225;
            lowWallet.nightHeat = new NeonCityHeatState { level = 3, pending = 900 };
            garage.AcceptPurchase(lowWallet);
            heat = garage.NightHeat;
            var detained = heat;
            int fine = detained.Tick(2.1f, 0, 0, true, true, false);
            Check(save.SettleNightHeat(heat, detained, fine, out paid) && paid == -225 && garage.Credits == 0 &&
                garage.NightHeat.pending == 0 && garage.NightHeat.level == 0, "fine capped at wallet balance and forfeiture saved");
            lowWallet.credits = 5000;
            lowWallet.nightHeat = new NeonCityHeatState { level = 3, peak = 3, pursuitPeak = 3, pending = 900 };
            garage.AcceptPurchase(lowWallet);
            Check(police.ForHeat(2).fine == 4000 && police.ForHeat(3).fine == 10000 &&
                NeonCityHeatSystem.EscapeReward(police, 3, 900) == 18900 &&
                save.SettleNightHeat(garage.NightHeat, default, -police.ForHeat(3).fine, out paid) && paid == -5000 &&
                garage.Credits == 0 && garage.NightHeat.level == 0 && garage.NightHeat.PendingCredits == 0,
                "Heat 3 fine is capped, clears pending risk and cannot pay an escape bonus");
            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", path, true);
            Check(save.TryLoad(out reason), "Martin save migration " + reason);
            garage.SendMessage("LoadOwnership");
            Check(garage.NightHeat.level == 0 && garage.NightHeat.pending == 0 && NeonRaceLeaderboard.CitySprintBest(route.id) == null &&
                NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"), "old saves default to zero heat and no sprint history");
        }
        finally
        {
            save?.EndSession();
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(journal);
            NeonRaceLeaderboard.Restore(board);
            NeonVillaGarageStorage.Restore(homes, null);
            SessionState.SetString(key, previousPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }

    private static void Check(bool pass, string text)
    {
        if (!pass) throw new InvalidOperationException(text);
        Debug.Log("NEON NIGHT HEAT PASS · " + text);
    }
}
#endif
