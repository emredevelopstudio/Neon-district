#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonEconomyChecks
{
    private const string SavePathKey = NeonMapUiIsolation.SavePathKey;
    private const string Fixture = "Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json";

    public static void RunMarketRegression()
    {
        Run();
        NeonVehicleClassRecommendationChecks.Run();
        NeonDriftModeChecks.Run();
        Debug.Log("NEON MARKET REGRESSION PASS");
    }

    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run in a separate batch editor with -neon-ui-isolated.");

        string path = Path.GetFullPath(Path.Combine("Temp", "Economy", Guid.NewGuid().ToString("N"), "save.json"));
        string previousSavePath = SessionState.GetString(SavePathKey, "");
        var previousJournal = NeonMissionJournal.Current;
        var previousHomes = NeonVillaGarageStorage.Capture();
        var previousBoard = NeonRaceLeaderboard.Capture();
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(SavePathKey, path);
        GameObject owner = null;
        NeonSaveSystem save = null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated economy checks");
            owner.AddComponent<PrototypeCarController>();
            var selection = owner.AddComponent<VillaVehicleSelection>();
            owner.AddComponent<VillaGarageTransition>();
            owner.GetComponent<Rigidbody>().isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            var tuning = owner.GetComponent<VehicleTuning>() ?? owner.AddComponent<VehicleTuning>();
            var profile = owner.GetComponent<NeonTuningProfile>() ?? owner.AddComponent<NeonTuningProfile>();
            save = owner.AddComponent<NeonSaveSystem>();
            InvokeAwake(save);
            Check(save.TryStartLegacyQaGame(out string reason), "New save " + reason);
            garage.SendMessage("LoadOwnership");
            save.BeginSession();
            CheckTrade();
            InvokeAwake(profile);
            CheckWorkshop(save, garage, tuning, profile, path);
            CheckTimedRaces(save, garage, selection);
            CheckVerifiedSale(save, garage, path);

            File.Copy(Fixture, path, true);
            Check(save.TryLoad(out reason) && NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"),
                "Legacy Martin save and Chapter 3 objective " + reason);
            Debug.Log("NEON ECONOMY PASS");
        }
        finally
        {
            save?.EndSession();
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(previousJournal);
            NeonVillaGarageStorage.Restore(previousHomes, null);
            NeonRaceLeaderboard.Restore(previousBoard);
            SessionState.SetString(SavePathKey, previousSavePath);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }

    private static void CheckTrade()
    {
        foreach (var (model, price) in new (string, int)[] { (GarageVehicleCollection.E46Id, 42000), ("bmw", 45000), ("toyota_supra_a80", 52000),
            ("nissan_skyline_rb26", 55000), ("bmw_m4_f82", 68000), ("c63_coupe", 78000), ("bmw_m4_g82", 95000),
            ("bmw_m5_f90", 120000), ("nissan_gtr_r35_nismo", 145000), ("bmw_m8_f92", 150000),
            ("porsche_911_turbo_s", 215000), ("audi_r8_v10_gt", 225000), ("porsche_911_gt3_rs_992", 265000),
            ("porsche_911_gt2_rs", 310000), ("lamborghini_svj", 480000), ("ferrari_laferrari", 1400000), ("bugatti_chiron", 2400000) })
            Check(NeonVehicleTrade.Price(model) == price, "Market price " + model);
        Check(NeonVehicleTrade.SalePrice(NeonOwnedVehicle.Stock(GarageVehicleCollection.AmgGt63Id)) == 112000,
            "AMG GT 63 S stock resale is 112,000 Cr");
        const string e46 = GarageVehicleCollection.E46Id;
        var e46Used = Array.Find(NeonFirstDrive.Dealer.Models, model => model == e46);
        var usedCar = NeonOwnedVehicle.Stock(e46);
        usedCar.usedPurchasePrice = 28000;
        Check(e46Used != null && NeonVehicleTrade.Offer(NeonFirstDrive.Dealer, e46) != null &&
            NeonClubUnlocks.VehicleRank(e46) == 0 && NeonVehicleTrade.SalePrice(usedCar) == 19600,
            "E46 is sold new at Westbogen at entry rank and used resale uses the 28,000 Cr receipt");
        var inventory = NeonGarageInventory.Starter();
        var only = NeonVehicleTrade.Sale(inventory.ByModel("bmw"));
        Check(!NeonVehicleTrade.TryPrepare(only, JsonUtility.ToJson(inventory), "bmw", out _, out string reason) &&
            reason.Contains("letztes Fahrzeug"), "Last vehicle protected");
        var second = NeonOwnedVehicle.Stock("c63_coupe");
        inventory.Add(second);
        var sale = NeonVehicleTrade.Sale(second);
        string before = JsonUtility.ToJson(inventory);
        Check(!NeonVehicleTrade.TryPrepare(only, before, "bmw", out _, out reason) && reason.Contains("anderes"),
            "Active vehicle protected");
        Check(NeonVehicleTrade.TryPrepare(sale, before, "bmw", out var proposal, out reason), "Sale quote " + reason);
        var after = JsonUtility.FromJson<NeonGarageInventory>(proposal.ReplacementInventory);
        Check(after.IsValid() && after.vehicles.Count == 1 && after.ByModel("bmw") != null &&
            after.credits == inventory.credits + 54600 && after.earnedCredits == inventory.earnedCredits &&
            before == JsonUtility.ToJson(inventory), "Settlement pays only the verified vehicle and preserves earned credits");
        after.Add(NeonOwnedVehicle.Stock(second.model));
        Check(!NeonVehicleTrade.TryPrepare(sale, JsonUtility.ToJson(after), "bmw", out _, out _), "Old confirmation cannot sell a replacement");
    }

    private static void CheckWorkshop(NeonSaveSystem save, GarageVehicleCollection garage, VehicleTuning tuning, NeonTuningProfile profile, string path)
    {
        int induction = NeonWorkshopCatalog.Induction;
        int lastVariant = NeonWorkshopCatalog.Get(induction).Variants.Length - 1;
        Check(NeonWorkshopCatalog.StagePrice(1) == 2500 && NeonWorkshopCatalog.StagePrice(2) == 6000 &&
            NeonWorkshopCatalog.StagePrice(3) == 12000 && NeonWorkshopCatalog.Price(induction, lastVariant) == 28000 &&
            NeonWorkshopCatalog.Price(NeonWorkshopCatalog.Tires, NeonWorkshopCatalog.Get(NeonWorkshopCatalog.Tires).Variants.Length - 1) == 35000,
            "Tiered catalogue prices");
        Check(NeonPlayerPropertyCatalog.Find(NeonMeditationVilla.PropertyId).ReferencePrice == 180000 &&
            NeonPlayerPropertyCatalog.Find(NeonVillaGarageStorage.PrimaryHomeId).ReferencePrice == 450000,
            "Villa Stadtblick and Sa Cala have the new market prices");
        var settings = new[] { 0, 5, 1 };
        var shopOpen = typeof(VehicleTuning).GetProperty(nameof(VehicleTuning.ShopOpen));
        shopOpen.SetValue(tuning, true);
        profile.BeginPreview();
        profile.SetPreviewLevel(NeonWorkshopCatalog.Tires, 10);
        int price = profile.PreviewPrice(0, 0);
        Check(price > garage.Credits && !save.PurchaseWorkshopParts(profile, settings, settings, price, out string reason) &&
            reason.Contains("fehlen") && garage.Credits == 6000 && profile.GetSavedLevel(NeonWorkshopCatalog.Tires) == 0,
            "Insufficient funds leave installed parts and balance intact");
        profile.Cancel();
        NeonVillaGarageStorage.SetOwned(NeonMeditationVilla.PropertyId, true);
        Check(NeonPlayerPropertyCatalog.DiscountedPartPrice(2000) == 1700 && NeonPlayerPropertyCatalog.AddEventBonus(1000) == 1000,
            "Villa Stadtblick discount");
        NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
        Check(NeonPlayerPropertyCatalog.DiscountedPartPrice(2000) == 1500 && NeonPlayerPropertyCatalog.AddEventBonus(1000) == 1200,
            "Sa Cala takes precedence and adds race credits");
        profile.BeginPreview();
        profile.SetPreviewLevel(NeonWorkshopCatalog.Brakes, 2);
        price = profile.PreviewPrice(0, 0);
        Check(price == 1875, "Workshop quote accounts for property ownership");
        SessionState.SetString(SavePathKey, Path.Combine(path, "blocked.json"));
        try
        {
            Check(!save.PurchaseWorkshopParts(profile, settings, settings, price, out reason) && garage.Credits == 6000 &&
                profile.GetSavedLevel(NeonWorkshopCatalog.Brakes) == 0, "Failed write preserves funds and installed part");
        }
        finally { SessionState.SetString(SavePathKey, path); }
        Check(save.PurchaseWorkshopParts(profile, settings, settings, price, out reason), "Paid workshop purchase " + reason);
        profile.Commit();
        shopOpen.SetValue(tuning, false);
        Check(save.TryLoad(out reason), "Reload workshop purchase " + reason);
        garage.SendMessage("LoadOwnership");
        InvokeAwake(profile);
        Check(garage.Credits == 4125 && profile.GetSavedLevel(NeonWorkshopCatalog.Brakes) == 2, "Credits and installation survived reload");
        profile.BeginPreview();
        profile.SetPreviewLevel(NeonWorkshopCatalog.Brakes, 1);
        profile.Commit();
        profile.BeginPreview();
        profile.SetPreviewLevel(NeonWorkshopCatalog.Brakes, 2);
        Check(profile.PreviewPrice(0, 0) == 0, "Previously bought part can be refitted at no cost");
        profile.Cancel();
    }

    private static void CheckTimedRaces(NeonSaveSystem save, GarageVehicleCollection garage, VillaVehicleSelection selection)
    {
        Check(NeonRaceMenuUI.TimedRaceLaps(NeonRaceMenuUI.Choice.RaceOne) == 1 &&
            NeonRaceMenuUI.TimedRaceLaps(NeonRaceMenuUI.Choice.RaceThree) == 3 &&
            NeonRaceMenuUI.TimedRaceLaps(NeonRaceMenuUI.Choice.RaceFive) == 5, "Ridge menu actions select distinct distances");
        int before = garage.Credits;
        Check(selection.BeginRaceSelection(), "Ridge starts with road vehicle checkpoint intact");
        foreach (var attempt in new (int laps, double time, int credits, bool best)[] { (1, 60d, 12960, true), (1, 60d, 4320, false),
            (1, 59d, 12960, true), (3, 180d, 25920, true), (5, 300d, 40800, true) })
        {
            Check(save.AwardRidgeTimedRace(attempt.laps, "bmw", attempt.time, 0, "bmw-A-Arcade", out int amount, out bool best) &&
                amount == attempt.credits && best == attempt.best, "Timed race finish and personal best payout");
            before += amount;
        }
        Check(!save.AwardRidgeTimedRace(1, "bmw", double.NaN, 0, "bmw-A-Arcade", out _, out _), "Invalid timing pays nothing");
        Check(selection.EndRaceSelection() && save.TryLoad(out _), "Reload settled Ridge race");
        garage.SendMessage("LoadOwnership");
        Check(garage.Credits == before && NeonEditorTestPlayerPrefs.GetInt(NeonRidgeSession.RecordPrefix + "bmw.race.1") == 59000,
            "Ridge rewards and best time survived reload");
    }

    private static void CheckVerifiedSale(NeonSaveSystem save, GarageVehicleCollection garage, string path)
    {
        const string model = "nissan_skyline_rb26";
        int walletBeforeBuy = garage.Credits;
        Check(save.Purchase(NeonVehicleTrade.Offer(NeonFirstDrive.Dealer, model)).Contains("Schlüssel") &&
            garage.Credits == walletBeforeBuy - 55000 && save.TryLoad(out _), "New-car purchase debits 55,000 Cr and reloads");
        garage.SendMessage("LoadOwnership");
        Check(garage.GetOwnedVehicle(model)?.purchasePrice == 55000, "New-car purchase price persists after reload");
        var quote = NeonVehicleTrade.Sale(garage.GetOwnedVehicle(model));
        NeonEditorTestPlayerPrefs.SetInt(NeonTuningProfile.LevelKey(model, NeonWorkshopCatalog.Head), 2);
        int before = garage.Credits, earned = garage.EarnedCredits;
        var settle = typeof(NeonSaveSystem).GetMethod("SettleVehicleSale", BindingFlags.Instance | BindingFlags.NonPublic);
        object[] arguments = { quote, null };
        SessionState.SetString(SavePathKey, Path.Combine(path, "blocked.json"));
        try
        {
            Check(!(bool)settle.Invoke(save, arguments) && garage.Credits == before && garage.GetOwnedVehicle(model) != null,
                "Failed sale writes neither proceeds nor ownership changes");
        }
        finally { SessionState.SetString(SavePathKey, path); }
        Check((bool)settle.Invoke(save, arguments), "Vehicle sale persisted " + arguments[1]);
        Check(save.TryLoad(out string reason), "Reload vehicle sale " + reason);
        garage.SendMessage("LoadOwnership");
        Check(garage.GetOwnedVehicle(model) == null && garage.OwnedVehicleIds.Count == 1 &&
            garage.Credits == before + 38500 && garage.Credits < walletBeforeBuy && garage.EarnedCredits == earned,
            "Sale uses the stored regular purchase price and cannot mint credits");
    }

    private static void InvokeAwake(MonoBehaviour component) =>
        component.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, null);

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("NEON ECONOMY PASS · " + detail);
    }
}
#endif
