#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonDriftModeChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run in a separate batch editor with -neon-ui-isolated.");

        CheckScoring();
        const string pathKey = NeonMapUiIsolation.SavePathKey;
        string previousPath = SessionState.GetString(pathKey, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "Drift", Guid.NewGuid().ToString("N"), "save.json"));
        var previousJournal = NeonMissionJournal.Current;
        var previousLeaderboard = NeonRaceLeaderboard.Capture();
        var previousHomes = NeonVillaGarageStorage.Capture();
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(pathKey, path);
        GameObject owner = null;
        NeonSaveSystem save = null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated Driftkai checks");
            owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            var body = owner.GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.position = NeonDestinations.Drift.At(2.5f, 51f, NeonDestinations.RoadY + .5f);
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            save = owner.AddComponent<NeonSaveSystem>();
            typeof(NeonSaveSystem).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(save, null);
            Check(save.TryStartLegacyQaGame(out string reason), "New save " + reason);
            garage.SendMessage("LoadOwnership");
            save.BeginSession();
            CheckSettlement(save, garage, path);

            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", path, true);
            Check(save.TryLoad(out reason) && NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"),
                "Legacy Martin save and Chapter 3 objective " + reason);
            var legacy = NeonRaceLeaderboard.HarborDrift;
            Check(legacy.HighScore == 0 && legacy.CleanRuns == 0 && legacy.BestMedal == NeonDriftMedal.None,
                "Legacy save starts with empty Driftkai statistics");
            Debug.Log("NEON DRIFT MODE PASS");
        }
        finally
        {
            save?.EndSession();
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(previousJournal);
            NeonRaceLeaderboard.Restore(previousLeaderboard);
            NeonVillaGarageStorage.Restore(previousHomes, null);
            SessionState.SetString(pathKey, previousPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }

    private static void CheckScoring()
    {
        var harbor = NeonDestinations.Drift;
        var gps = harbor.GpsTarget;
        Check(NeonDriftZoneController.Contains(new Vector3(gps.x, NeonDestinations.RoadY + .5f, gps.y)) &&
            !NeonDriftZoneController.Contains(harbor.RoadStart) && !NeonDriftZoneController.Contains(harbor.At(150f, 100f)) &&
            !NeonDriftZoneController.Contains(harbor.At(2.5f, 51f, 8f)), "Arrival inside, public road, basin and roof outside");
        foreach (Vector3 point in NeonDestinations.DriftLine())
            Check(NeonDriftZoneController.Contains(point), "Marked drift line lies in the scoring area", false);

        var score = new NeonDriftScore();
        Drive(score, 20, 35f, 60f, grounded: false);
        Drive(score, 20, 35f, 8f);
        Check(score.Combo == 0 && score.Total == 0 && score.Remaining == 90f, "Airborne/slow practice does not score or tick");
        Drive(score, 30, 40f, 70f);
        Check(score.Combo > 0 && score.Multiplier == 2 && score.Total == 0, "Unbanked combo increases to 2x");
        Drive(score, 2, 0f, 70f);
        Drive(score, 52, -40f, 70f);
        Check(score.Multiplier == 4 && score.Total == 0, "A quick direction change links the combo up to 4x");
        int combo = score.Combo;
        Drive(score, 5, 5f, 60f);
        Check(score.Total == combo && score.Combo == 0 && !score.HadFault && score.Feedback == NeonDriftScore.Change.Banked, "A clean exit banks the combo once");

        Drive(score, 20, 40f, 70f);
        Check(!NeonDriftZoneController.IsStrongImpact(new Vector3(1100f, 5000f, 0f), 1400f) &&
            NeonDriftZoneController.IsStrongImpact(new Vector3(4800f, 900f, 0f), 1400f), "Impact threshold responds to strong horizontal hits");
        score.Impact();
        Drive(score, 2, 40f, 70f);
        Check(score.Combo == 0 && score.Total == combo && score.HadFault && score.Feedback == NeonDriftScore.Change.Impact,
            "Impact drops the unbanked combo and suppresses immediate scoring");
        Drive(score, 20, 40f, 70f);
        Drive(score, 1, 88f, 68f);
        Check(score.Combo == 0 && score.Total == combo && score.Feedback == NeonDriftScore.Change.Spin, "Spin drops the combo");
        Drive(score, 20, 37f, 70f);
        Drive(score, 1, 0f, 0f);
        Check(score.Combo == 0 && score.Total == combo && score.Feedback == NeonDriftScore.Change.Stop, "Complete stop drops the combo");
        Drive(score, 20, 34f, 62f);
        int lost = score.Combo;
        score.Step(.1f, 34f, 62f, true, false, false);
        Check(score.Total == combo && score.Combo == 0 && score.FeedbackPoints == lost &&
            score.Feedback == NeonDriftScore.Change.LeftZone, "Leaving the zone forfeits only the pending points");
        score.Step(4f, 34f, 62f, true, false, false);
        Check(score.Total == combo && score.Combo == 0, "Outside travel earns nothing");
        Drive(score, 20, 34f, 62f);
        int linked = score.Combo;
        Drive(score, 12, 13f, 45f);
        Check(score.Total == combo+linked && score.Combo == 0, "Re-entry and the grounded transition timeout bank correctly");
        var skipped = new NeonDriftProgress();
        Check(skipped.TryRecord(Guid.NewGuid().ToString("N"), 15500, true, out var first) &&
            first.NewMedals == 3 && first.PreviousBest == 0, "Gold in a fresh career unlocks every first medal once");
        Check(skipped.TryRecord(Guid.NewGuid().ToString("N"), 15501, true, out var repeat) &&
            repeat.NewMedals == 0 && repeat.PreviousBest == 15500 && repeat.Credits < first.Credits, "A new record at the same tier pays only the repeat award");

        var timed = new NeonDriftScore();
        bool ended = false;
        for (int i = 0; i < 90; i++) ended = timed.Step(1f, 40f, 65f, true, true);
        Check(ended && timed.Remaining == 0f && timed.Total == 0 && timed.Combo == 0, "Timer ends at 90 seconds and discards unbanked points");
    }

    private static void Drive(NeonDriftScore score, int samples, float slip, float speed, bool grounded = true)
    {
        for (int i = 0; i < samples; i++) score.Step(.1f, slip, speed, grounded, false);
    }

    private static void CheckSettlement(NeonSaveSystem save, GarageVehicleCollection garage, string path)
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        var stats = NeonRaceLeaderboard.HarborDrift;
        Check(stats.HighScore == 0 && stats.CleanRuns == 0, "Fresh career starts empty");
        int startingCredits = garage.Credits;
        string bronze = Guid.NewGuid().ToString("N");
        SessionState.SetString(key, Path.Combine(path, "blocked.json"));
        try
        {
            Check(!save.AwardHarborDrift(bronze, 3500, true, out _) && garage.Credits == startingCredits &&
                NeonRaceLeaderboard.HarborDrift.HighScore == 0, "Failed write changes neither balance nor progress");
        }
        finally { SessionState.SetString(key, path); }
        Check(save.AwardHarborDrift(bronze, 3500, true, out var result) && result.Credits == 9600 && result.PersonalBest &&
            result.Medal == NeonDriftMedal.Bronze && result.NewMedals == 1, "Bronze plus its first medal bonus");
        Check(!save.AwardHarborDrift(bronze, 3500, true, out _) && garage.Credits == startingCredits + 9600,
            "Same run cannot be paid again");
        Check(save.AwardHarborDrift(Guid.NewGuid().ToString("N"), 8500, false, out result) &&
            result.Credits == 14000 && result.Medal == NeonDriftMedal.Silver &&
            NeonRaceLeaderboard.HarborDrift.CleanRuns == 1, "Silver first bonus, interrupted run does not count as clean");
        NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
        string gold = Guid.NewGuid().ToString("N");
        Check(save.AwardHarborDrift(gold, 15500, true, out result) && result.Credits == 24000 && result.Medal == NeonDriftMedal.Gold,
            "Gold and its first bonus both receive the 20 percent Sa Cala bonus");
        string tie = Guid.NewGuid().ToString("N");
        Check(save.AwardHarborDrift(tie, 15500, true, out result) && result.Credits == 16800 && !result.PersonalBest,
            "Tied score receives medal payout only");
        Check(save.TryLoad(out string reason), "Load verified payout " + reason);
        garage.SendMessage("LoadOwnership");
        stats = NeonRaceLeaderboard.HarborDrift;
        Check(stats.HighScore == 15500 && stats.BestMedal == NeonDriftMedal.Gold && stats.HasMedal(NeonDriftMedal.Bronze) &&
            stats.CleanRuns == 3 && garage.Credits == startingCredits + 64400 &&
            !save.AwardHarborDrift(tie, 15500, true, out _), "Progress, credits and latest run receipt survive reload");
    }

    private static void Check(bool condition, string detail, bool log = true)
    {
        if (!condition) throw new InvalidOperationException(detail);
        if (log) Debug.Log("NEON DRIFT PASS · " + detail);
    }
}
#endif
