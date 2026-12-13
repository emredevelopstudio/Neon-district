#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonThursdayChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run with -batchmode -neon-ui-isolated.");
        CheckCatalog();
        CheckCareer();
        Debug.Log("NEON THURSDAY PASS");
    }

    private static void CheckCatalog()
    {
        var asset = Resources.Load<TextAsset>(NeonThursdayData.ResourcePath);
        Check(asset != null && NeonThursdayData.TryLoad(asset.text, out _) && NeonThursdayData.Current.runs.Length == 5,
            "five authored contracts");
        var runs = NeonThursdayData.Current.runs;
        Check(runs.Select(run => run.credits).SequenceEqual(new[] { 24000, 16000, 32000, 40000, 55000 }), "rebased club prizes");
        Check(runs.Select(run => run.speaker).Distinct().Count() == 5 && runs.Select(run => run.type).Distinct().Count() == 5 &&
            runs.All(run => float.IsFinite(run.destination.Position.x) && float.IsFinite(run.destination.Position.z)),
            "five modes and crew members with valid destinations");
        Check(!NeonThursdayData.TryLoad(asset.text.Replace("ostachsenlauf", "missing_route"), out _) &&
            !NeonThursdayData.TryLoad(asset.text.Replace("\"minimumHeat\": 2", "\"minimumHeat\": 0"), out _) &&
            !NeonThursdayData.TryLoad(asset.text.Replace("\"credits\": 16000", "\"credits\": 0"), out _) &&
            !NeonThursdayData.TryLoad(asset.text.Replace("berg_ausdauer", "ring_tempo"), out _) &&
            !NeonThursdayData.TryLoad(asset.text.Replace("\"laps\": 3", "\"laps\": 4"), out _),
            "missing route, unheated sprint, out-of-range reward, duplicate ID and unsupported Ridge laps rejected");
        var drift = runs.Single(run => run.IsDrift);
        var sprint = runs.Single(run => run.type == "sprint");
        Check(sprint.target == 51000 && sprint.minimumHeat == 2 && sprint.credits == 16000 &&
            drift.Meets(15500, 0) && !drift.Meets(15499, 0) && sprint.Meets(50999, 2) && sprint.Meets(50999, 3) &&
            !sprint.Meets(51000, 2) && !sprint.Meets(50999, 1), "Gold and the courier's strict 0:51, Heat 2 and 16,000 credit thresholds");
        Check(NeonPlayerPropertyCatalog.EventCredits(10000, 0, 3) == 11000 &&
            NeonPlayerPropertyCatalog.EventCredits(10000, 20, 3) == 13000 &&
            NeonPlayerPropertyCatalog.EventCredits(10000, 20, 2) == 12000, "honor and Sa Cala add to the base reward");
    }

    private static void CheckCareer()
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        string oldPath = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "Thursday", Guid.NewGuid().ToString("N"), "save.json"));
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
            owner = new GameObject("Isolated Thursday career");
            var car = owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            owner.GetComponent<Rigidbody>().isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            var tuning = owner.GetComponent<VehicleTuning>() ?? owner.AddComponent<VehicleTuning>();
            var profile = owner.GetComponent<NeonTuningProfile>() ?? owner.AddComponent<NeonTuningProfile>();
            save = owner.AddComponent<NeonSaveSystem>();
            Awake(save);
            Check(save.TryStartLegacyQaGame(out string reason), "new career " + reason);
            garage.SendMessage("LoadOwnership");
            save.BeginSession();
            Check(!NeonThursdayRuns.Available && NeonLateShift.Rank == 0, "campaign gates club events");
            CheckDealer();
            CheckWorkshop(save, tuning, profile);
            CheckResults(save, garage, car, path);
            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", path, true);
            NeonLateShift.QaUnlocked = false;
            Check(save.TryLoad(out reason) && !NeonThursdayRuns.Available && NeonThursdayRuns.Stats("ostachsen_kurier") == null &&
                NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"), "Martin migration " + reason);
        }
        finally
        {
            SetAttempt(null, 0);
            save?.EndSession();
            NeonLateShift.QaUnlocked = false;
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(journal);
            NeonRaceLeaderboard.Restore(board);
            NeonVillaGarageStorage.Restore(homes, null);
            SessionState.SetString(key, oldPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }

    private static void CheckDealer()
    {
        var inventory = NeonGarageInventory.Starter();
        var dealer = NeonDestinations.All.First(site => site.Id == "westbogen");
        var city = NeonDestinations.All.First(site => site.Id == "stadtblick");
        var basic = NeonVehicleTrade.Offer(dealer, "nissan_skyline_rb26");
        var sports = NeonVehicleTrade.Offer(dealer, "bmw_m4_f82");
        var high = NeonVehicleTrade.Offer(city, "porsche_911_turbo_s");
        var top = NeonVehicleTrade.Offer(city, "bugatti_chiron");
        string json = JsonUtility.ToJson(inventory);
        SetRank(0);
        Check(NeonVehicleTrade.TryPrepare(basic, json, "bmw", out _, out _) &&
            !NeonVehicleTrade.TryPrepare(sports, json, "bmw", out _, out string reason) && reason.Contains("Stammfahrer"),
            "starter has Skyline and sport trim has a rank gate");
        SetRank(1);
        Check(NeonVehicleTrade.TryPrepare(sports, json, "bmw", out _, out _) &&
            !NeonVehicleTrade.TryPrepare(high, json, "bmw", out _, out reason) && reason.Contains("Schichtleiter"), "regular rank");
        SetRank(2);
        Check(NeonVehicleTrade.TryPrepare(high, json, "bmw", out _, out _) &&
            !NeonVehicleTrade.TryPrepare(top, json, "bmw", out _, out reason) && reason.Contains("Legende"), "shift lead rank");
        SetRank(3);
        Check(NeonVehicleTrade.TryPrepare(top, json, "bmw", out _, out _), "legend unlocks top stock");
        SetRank(0);
        inventory.Add(NeonOwnedVehicle.Stock(top.Model));
        Check(NeonVehicleTrade.TryPrepare(NeonVehicleTrade.Sale(inventory.ByModel(top.Model)), JsonUtility.ToJson(inventory),
            "bmw", out _, out _) && inventory.IsValid(), "grandfathered high-end model stays owned and tradable");
    }

    private static void CheckWorkshop(NeonSaveSystem save, VehicleTuning tuning, NeonTuningProfile profile)
    {
        Awake(profile);
        int item = NeonWorkshopCatalog.Suspension;
        int variant = NeonWorkshopCatalog.Get(item).Variants.Length - 1;
        int[] settings = { 0, 5, 1 };
        typeof(VehicleTuning).GetProperty(nameof(VehicleTuning.ShopOpen)).SetValue(tuning, true);
        profile.BeginPreview();
        profile.SetPreviewLevel(item, variant + 1);
        Check(profile.MissingPreviewClubRank(0, 0) == 2 && profile.MissingPreviewClubRank(0, 2) == 0 &&
            !save.PurchaseWorkshopParts(profile, settings, settings, profile.PreviewPrice(0, 0), out string reason) &&
            reason.Contains("Schichtleiter"), "workshop quotes and purchase require shift lead");
        profile.Cancel();
        NeonEditorTestPlayerPrefs.SetInt(NeonTuningProfile.PartOwnershipKey(profile.VehicleId, item), 1 << variant);
        profile.BeginPreview();
        profile.SetPreviewLevel(item, variant + 1);
        Check(profile.MissingPreviewClubRank(0, 0) == 0 && profile.PreviewPrice(0, 0) == 0,
            "owned club part can be reinstalled free below required rank");
        profile.Cancel();
        NeonEditorTestPlayerPrefs.DeleteKey(NeonTuningProfile.PartOwnershipKey(profile.VehicleId, item));
        typeof(VehicleTuning).GetProperty(nameof(VehicleTuning.ShopOpen)).SetValue(tuning, false);
    }

    private static void CheckResults(NeonSaveSystem save, GarageVehicleCollection garage, PrototypeCarController car, string path)
    {
        NeonLateShift.QaUnlocked = true;
        SetRank(3);
        NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
        var sprint = NeonThursdayData.Find("ostachsen_kurier");
        var ring = NeonThursdayData.Find("ring_tempo");
        Check(NeonThursdayRuns.Available && !NeonThursdayRuns.AtVenue(sprint, car), "QA enables repeatable local contracts");
        Check(!save.AwardThursdayRun(sprint, 1, 50500, 1, out _) && NeonLateShift.UnreadCount == 0 && garage.Credits == 6000,
            "a fast finish at Heat 1 cannot earn a reward");
        const string savePath = NeonMapUiIsolation.SavePathKey;
        SessionState.SetString(savePath, Path.Combine(path, "blocked.json"));
        try
        {
            Check(!save.AwardThursdayRun(sprint, 1, 50500, 2, out _) && NeonThursdayRuns.Stats(sprint.id) == null &&
                NeonLateShift.UnreadCount == 0 && garage.Credits == 6000, "failed save neither pays nor records the attempt");
        }
        finally { SessionState.SetString(savePath, path); }
        Check(save.AwardThursdayRun(sprint, 1, 50500, 2, out int credits) && credits == 20800 &&
            NeonLateShift.UnreadCount == 1, "reward and notification committed together at +30 percent");
        Check(save.AwardThursdayRun(sprint, 2, 50000, 2, out _) && NeonThursdayRuns.Stats(sprint.id).best == 50000 &&
            NeonThursdayRuns.Stats(sprint.id).count == 2 && !save.AwardThursdayRun(sprint, 1, 49500, 2, out _),
            "new attempts improve best time and an older receipt cannot pay again");

        SetAttempt(ring, 3);
        NeonLateShift.Lap("ring", 240, false);
        Check(NeonThursdayRuns.IsRunning && NeonThursdayRuns.Stats(ring.id) == null &&
            NeonMissionJournal.ActiveObjective(null, null).Instruction.Contains("1/2"), "ring contract waits for both timed laps");
        NeonLateShift.Lap("ring", 240, true);
        Check(!NeonThursdayRuns.IsRunning && NeonThursdayRuns.Stats(ring.id) == null, "invalid lap cancels the contract");
        SetAttempt(ring, 3);
        NeonLateShift.Lap("ring", 238, false);
        NeonLateShift.Lap("ring", 240, false);
        Check(!NeonThursdayRuns.IsRunning && NeonThursdayRuns.Stats(ring.id).best == 478000 &&
            garage.Credits == 99600 && NeonLateShift.UnreadCount == 3, "two valid timed laps settle one reward and one inbox item");
        Check(save.TryLoad(out string reason) && NeonThursdayRuns.Stats(sprint.id).count == 2 &&
            NeonThursdayRuns.Stats(ring.id).best == 478000 && NeonLateShift.Rank == 3 &&
            NeonLateShift.Saved.messages.Count(message => message.text.Contains("Lauf ")) == 3,
            "receipts, rank, best values and messages survive reload " + reason);
        garage.SendMessage("LoadOwnership");
        Check(garage.Credits == 99600 && !save.AwardThursdayRun(sprint, 2, 49000, 3, out _), "reload preserves wallet and rejects receipt replay");

        var legacyRun = JsonUtility.FromJson<NeonThursdayData.Run>(JsonUtility.ToJson(sprint));
        legacyRun.target = 55000;
        legacyRun.minimumHeat = 1;
        legacyRun.credits = 5200;
        var journal = NeonMissionJournal.Current;
        var oldClub = JsonUtility.FromJson<NeonLateShift.State>(JsonUtility.ToJson(journal.lateShift));
        oldClub.thursday = new NeonThursdayRuns.Progress();
        Check(oldClub.thursday.Record(legacyRun, 1, 54000, 1, out _) &&
            save.CommitMission(NeonMissionJournal.WithLateShift(journal, oldClub)) && save.TryLoad(out reason) &&
            NeonThursdayRuns.Stats(sprint.id)?.best == 54000 && NeonThursdayRuns.Stats(sprint.id).count == 1,
            "a recorded pre-balance courier finish survives the stricter target");
    }

    private static void SetRank(int value) => (NeonMissionJournal.Current.lateShift ??= new NeonLateShift.State()).rank = value;

    private static void SetAttempt(NeonThursdayData.Run run, int receipt)
    {
        var owner = typeof(NeonThursdayRuns);
        object attempt = null;
        if (run != null)
        {
            var type = owner.GetNestedType("Attempt", BindingFlags.NonPublic);
            attempt = Activator.CreateInstance(type, true);
            type.GetField("run", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(attempt, run);
            type.GetField("journal", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(attempt, NeonMissionJournal.Current);
            type.GetField("receipt", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(attempt, receipt);
        }
        owner.GetField("attempt", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, attempt);
    }

    private static void Awake(MonoBehaviour component) => component.GetType()
        .GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, null);
    private static void Check(bool condition, string text)
    {
        if (!condition) throw new InvalidOperationException(text);
        Debug.Log("NEON THURSDAY PASS · " + text);
    }
}
#endif
