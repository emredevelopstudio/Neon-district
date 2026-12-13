using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NeonUsedCarChecks
{
    private const string Martin = "Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json";

    public static void Run()
    {
        Check(Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest, "isolated batch editor");
        CheckE46Model();
        CheckCatalog();
        CheckPurchases();
        Debug.Log("NEON USED CARS PASS");
    }

    private static void CheckCatalog()
    {
        var asset = Resources.Load<TextAsset>(NeonUsedCarMarket.Resource);
        Check(asset != null, "used car JSON imported");
        var offers = NeonUsedCarMarket.At(NeonUsedCarMarket.DealerId);
        Check(offers.Count == 3 && NeonUsedCarMarket.At("stadtblick").Count == 0 && NeonUsedCarMarket.At("osttor").Count == 0,
            "three available class-B offers exclusive to Westbogen");
        Check(!NeonUsedCarMarket.TryLoad("{", out _) &&
            !NeonUsedCarMarket.TryLoad(asset.text.Replace("toyota_supra_a80", "nissan_skyline_rb26"), out _) &&
            !NeonUsedCarMarket.TryLoad(asset.text.Replace("22000", "30001"), out _) &&
            !NeonUsedCarMarket.TryLoad(asset.text.Replace("westbogen", "osttor"), out _) &&
            !NeonUsedCarMarket.TryLoad(asset.text.Replace("635", "394"), out _),
            "invalid JSON, duplicates, price, dealer and non-B condition rejected");

        var e92 = NeonVehiclePerformance.Evaluate(NeonVehiclePerformance.StockBuild("bmw"));
        var legacyUsed = NeonGarageInventory.Starter();
        var usedE92 = legacyUsed.ByModel("bmw");
        usedE92.usedPurchasePrice = 5800;
        usedE92.usedConditionPermille = 299;
        Check(e92.Class == "A" && Mathf.Abs(e92.PowerKw - 331f) < 1f && NeonVehicleTrade.Offer(NeonFirstDrive.Dealer, "bmw") != null &&
            NeonVehicleTrade.Price("bmw") == 45000 && NeonVehicleTrade.SalePrice(NeonOwnedVehicle.Stock("bmw")) == 31500 &&
            legacyUsed.IsValid() && NeonVehicleTrade.SalePrice(usedE92) == 4060,
            $"stock E92 {e92.Label}, {e92.PowerKw:0.0} kW; dealer and historic used sale values verified");

        foreach (var offer in offers)
        {
            int expected = offer.model switch { "nissan_skyline_rb26" => 22000, "toyota_supra_a80" => 25000, GarageVehicleCollection.E46Id => 28000, _ => -1 };
            Check(expected == offer.price && offer.Rating.PI is >= 601 and <= 700,
                $"{offer.model} delivered as {offer.Rating.Label} for {offer.price} Cr");
            var build = NeonVehiclePerformance.StockBuild(offer.model);
            var stock = NeonVehiclePerformance.Evaluate(build);
            if (offer.model == GarageVehicleCollection.E46Id)
            {
                var calibration = NeonVehicleCalibration.ForVehicle(offer.model);
                Check(offer.Rating.PI > 647 && offer.Rating.PI <= 675 && stock.PI is >= 601 and <= 735 &&
                    Mathf.Abs(stock.PowerKw - 343f * .73549875f) < .1f && calibration.massKg == 1549f &&
                    calibration.stockDrivetrain == PrototypeCarController.DrivetrainMode.Rwd && calibration.forwardRatios.Length == 6,
                    $"E46 used {offer.Rating.Label}, stock {stock.Label}, 343 PS, 1549 kg and six-speed RWD");
            }
            Check(offer.Rating.PowerKw < stock.PowerKw && offer.Rating.TopSpeedKmh < stock.TopSpeedKmh,
                "used condition changes real output and attainable speed");
            int previous = offer.Rating.PI;
            bool reachedA = false, reachedS1 = false;
            for (int stage = 1; stage <= 4; stage++)
            {
                int[] levels = BuildEngineStage(offer.model, stage);
                build.Motor = NeonTuningProfile.PowertrainFromLevels(offer.model, levels, true, 0, offer.conditionPermille);
                var rating = NeonVehiclePerformance.Evaluate(build);
                Check(rating.PI > previous, $"{offer.model} stage {stage} reaches {rating.Label}");
                previous = rating.PI;
                reachedA |= rating.Class == "A";
                reachedS1 |= rating.Class == "S1";
                if (stage == 4)
                {
                    build.Motor.UsedConditionPermille = 0;
                    var restored = NeonVehiclePerformance.Evaluate(build);
                    Check(reachedA && reachedS1 && restored.PI == rating.PI &&
                        Mathf.Approximately(restored.PowerKw, rating.PowerKw) && Mathf.Approximately(restored.TorqueNm, rating.TorqueNm),
                        "normal workshop progression from B reaches A and S1 and restores the full motor envelope");
                    build.Motor.UsedConditionPermille = offer.conditionPermille;
                    build.Motor.Transmission = 4;
                    build.Brakes = build.Suspension = build.WeightReduction = 3;
                    var tyres = NeonWorkshopCatalog.Get(NeonWorkshopCatalog.Tires).Variants;
                    levels[NeonWorkshopCatalog.Tires] = Array.FindIndex(tyres, variant => variant.Stage == 5 && variant.Calibration > 0) + 1;
                    build.CatalogTireGripBonus = NeonTuningProfile.TireGripBonus(levels);
                    build.CatalogTireLongitudinalGrip = NeonTuningProfile.TireLongitudinalGrip(levels, offer.model);
                    var full = NeonVehiclePerformance.Evaluate(build);
                    Check(full.Class == "S2", $"{offer.model} with transmission, chassis and grip upgrades reaches {full.Label}");

                    var induction = NeonWorkshopCatalog.Get(NeonWorkshopCatalog.Induction).Variants;
                    levels[NeonWorkshopCatalog.Induction] = Array.FindIndex(induction, variant => variant.Stage == 4 && variant.Calibration == 6) + 1;
                    build.Motor = NeonTuningProfile.PowertrainFromLevels(offer.model, levels, true, 0, offer.conditionPermille);
                    build.Motor.Transmission = 4;
                    build.RideHeight = 3;
                    if (offer.model != GarageVehicleCollection.E46Id)
                        build.Drivetrain = PrototypeCarController.DrivetrainMode.Awd;
                    var elite = NeonVehiclePerformance.Evaluate(build);
                    Check(elite.PI > full.PI && (elite.Class == "S2" || elite.Class == "X"),
                        $"{offer.model} gains PI from the highest race turbo and setup ({full.Label} → {elite.Label})");
                }
            }
        }
    }

    private static void CheckE46Model()
    {
        const string model = GarageVehicleCollection.E46Id;
        const string resource = "GarageVehicles/" + model;
        var asset = Resources.Load<GameObject>(resource);
        Check(asset != null && VillaVehicleSelection.ResourcePath(model) == resource &&
            AssetDatabase.GetAssetPath(asset) == "Assets/Resources/" + resource + ".glb", "E46 loads from the GLB in Resources");
        var owner = new GameObject("Isolated E46 visual check");
        try
        {
            var car = owner.AddComponent<PrototypeCarController>();
            car.wheels = new PrototypeCarController.Wheel[4];
            for (int i = 0; i < car.wheels.Length; i++)
            {
                var mount = new GameObject("WheelCollider " + i).transform;
                mount.SetParent(owner.transform, false);
                mount.localPosition = new Vector3(i % 2 == 0 ? -.75f : .75f, -.366f, 0);
                car.wheels[i] = new PrototypeCarController.Wheel { collider = mount.gameObject.AddComponent<WheelCollider>(), steering = i < 2 };
            }
            var selection = owner.AddComponent<VillaVehicleSelection>();
            Check((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(selection, new object[] { model, false }), "E46 applies through the playable vehicle selector");
            var visual = owner.GetComponentInChildren<BmwM3E46WheelVisuals>();
            Check(visual != null, "playing E46 binds its wheel rig");
            for (int i = 0; i < car.wheels.Length; i++)
            {
                var pivot = visual.transform.Find("E46 steering pivot " + i);
                var roller = pivot != null ? pivot.Find("E46 rolling pivot " + i) : null;
                var tyre = roller != null ? Array.Find(roller.GetComponentsInChildren<MeshRenderer>(),
                    renderer => renderer.name.Contains("_tire_0")) : null;
                var mount = car.wheels[i].collider.transform.localPosition;
                Check(tyre != null && Mathf.Abs(pivot.localPosition.x - mount.x) < .035f &&
                    Mathf.Abs(pivot.localPosition.z - mount.z) < .035f &&
                    Mathf.Abs(tyre.bounds.min.y + .7f) < .015f && Mathf.Abs(tyre.bounds.size.y - .668f) < .02f &&
                    roller.GetComponentsInChildren<MeshRenderer>().Length >= 7,
                    "original E46 tyre, rim and disc align with collider and ground at corner " + i);
            }
            Check(VillaVehicleSelection.DisplayName(model) == "BMW M3 E46" &&
                NeonTuningProfile.MaterialKind(model, "body") == 1 && NeonTuningProfile.MaterialKind(model, "outer_rim") == 2,
                "E46 name and workshop materials are registered");
        }
        finally { Object.DestroyImmediate(owner); }
    }

    private static int[] BuildEngineStage(string model, int stage)
    {
        var levels = new int[NeonTuningProfile.CategoryCount];
        for (int i = 0; i < levels.Length; i++) levels[i] = NeonTuningProfile.DefaultLevel(model, i);
        for (int item = NeonWorkshopCatalog.Air; item <= NeonWorkshopCatalog.Exhaust; item++)
        {
            int index = Array.FindIndex(NeonWorkshopCatalog.Get(item).Variants, variant => variant.Stage == stage);
            for (int lower = stage - 1; index < 0 && lower >= 1; lower--)
                index = Array.FindIndex(NeonWorkshopCatalog.Get(item).Variants, variant => variant.Stage == lower);
            if (index >= 0) levels[item] = index + 1;
        }
        return levels;
    }

    private static void CheckPurchases()
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        string previousPath = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "UsedCars", Guid.NewGuid().ToString("N"), "save.json"));
        var journal = NeonMissionJournal.Current;
        var homes = NeonVillaGarageStorage.Capture();
        var board = NeonRaceLeaderboard.Capture();
        GameObject owner = null;
        NeonSaveSystem save = null;
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(key, path);
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated used car check");
            owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            owner.AddComponent<VillaGarageTransition>();
            owner.GetComponent<Rigidbody>().isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            save = owner.AddComponent<NeonSaveSystem>();
            Invoke(save, "Awake");
            Check(save.TryStartLegacyQaGame(out string reason), "new career " + reason);
            Invoke(garage, "LoadOwnership");
            save.BeginSession();

            var dealer = NeonFirstDrive.Dealer;
            var other = NeonDestinations.EastGate;
            foreach (var offer in NeonUsedCarMarket.At(dealer.Id))
            {
                var inventory = new NeonGarageInventory { format = NeonGarageInventory.CurrentFormat, credits = NeonPrologueData.Fee, clubCareer = true };
                inventory.Add(NeonOwnedVehicle.Stock("c63_coupe"));
                var buy = NeonVehicleTrade.UsedOffer(dealer, offer);
                Check(NeonVehicleTrade.UsedOffer(other, offer) == null && NeonVehicleTrade.TryPrepare(buy,
                    JsonUtility.ToJson(inventory), "c63_coupe", out var proposal, out _) && proposal.Price == offer.price,
                    "verified Westbogen quote for " + offer.model);
                CheckRoundTripPrice(inventory, offer, buy);
            }

            const string e46 = GarageVehicleCollection.E46Id;
            var used = NeonUsedCarMarket.Find(dealer.Id + "/used/" + e46, e46);
            const string starter = "bmw";
            string starterId = garage.GetOwnedVehicle(starter).identity;
            string starterPart = NeonTuningProfile.LevelKey(starter, NeonWorkshopCatalog.Block);
            NeonEditorTestPlayerPrefs.SetInt(starterPart, 2);
            var starterRating = NeonVehiclePerformance.Saved(starter);
            Check(save.Purchase(NeonVehicleTrade.Offer(dealer, starter)).Contains("bereits") &&
                garage.GetOwnedVehicle(starter).identity == starterId && garage.Credits == 6000 &&
                NeonVehiclePerformance.Saved(starter).PI == starterRating.PI, "existing M3 and its parts are preserved");
            var quote = NeonVehicleTrade.UsedOffer(dealer, used);
            garage.Reward(NeonPrologueData.Fee - garage.Credits);
            Check(save.Purchase(quote).Contains("Schlüssel") && garage.Credits == 2000, "actual E46 purchase debits exactly 28,000 Cr");
            Check(save.TryLoad(out reason), "used car snapshot reloads " + reason);
            Invoke(garage, "LoadOwnership");
            var owned = garage.GetOwnedVehicle(used.model);
            Check(owned.usedPurchasePrice == used.price && owned.usedConditionPermille == used.conditionPermille &&
                NeonVehiclePerformance.Saved(used.model).PI == used.Rating.PI &&
                garage.GetOwnedVehicle(starter).identity == starterId && NeonEditorTestPlayerPrefs.GetInt(starterPart) == 2 &&
                NeonVehiclePerformance.Saved(starter).PI == starterRating.PI, "price, condition, starting PI and existing M3 tuning survive reload");
            const string legacyTires = "NeonDistrict.VehicleTuning.Tires";
            NeonEditorTestPlayerPrefs.SetInt(legacyTires, 3);
            Check(NeonVehiclePerformance.Saved(used.model).PI == used.Rating.PI &&
                NeonVehiclePerformance.Saved(starter).PI > starterRating.PI, "legacy tyre upgrades apply only to the original car");
            NeonEditorTestPlayerPrefs.DeleteKey(legacyTires);

            int[] levels = BuildEngineStage(used.model, 4);
            for (int item = NeonWorkshopCatalog.Air; item <= NeonWorkshopCatalog.Exhaust; item++)
                NeonEditorTestPlayerPrefs.SetInt(NeonTuningProfile.LevelKey(used.model, item), levels[item]);
            Check(NeonVehiclePerformance.Saved(used.model).PI >= 801, "installed used car parts raise the persisted build into S1+");
            var sale = NeonVehicleTrade.Sale(owned);
            var args = new object[] { sale, null };
            Check((bool)typeof(NeonSaveSystem).GetMethod("SettleVehicleSale", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(save, args) && garage.Credits == 21600 && garage.GetOwnedVehicle(used.model) == null &&
                ((string)args[1]).Contains(19600.ToString("N0")), "verified E46 sale refunds 19,600 Cr after upgrades");
            Check(save.TryLoad(out reason), "sale snapshot reloads " + reason);
            Invoke(garage, "LoadOwnership");
            Check(garage.Credits == 21600 && garage.GetOwnedVehicle(used.model) == null &&
                GarageVehicleCollection.SavedUsedCondition(used.model) == 0, "sale leaves no stale used status");

            var historicalE92 = garage.GetOwnedVehicle(starter);
            historicalE92.usedPurchasePrice = 5800;
            historicalE92.usedConditionPermille = 299;
            Check(save.TrySave(out reason) && save.TryLoad(out reason), "historical used E92 purchase reloads " + reason);
            Invoke(garage, "LoadOwnership");
            Check(garage.GetOwnedVehicle(starter).usedPurchasePrice == 5800 &&
                NeonVehicleTrade.SalePrice(garage.GetOwnedVehicle(starter)) == 4060,
                "old stored purchase price controls the resale even after market rebalance");

            File.Copy(Martin, path, true);
            Check(save.TryLoad(out reason), "original Martin save reloads " + reason);
            Invoke(garage, "LoadOwnership");
            Check(NeonCareerOverview.Capture().Chapter == 3 && garage.GetOwnedVehicle(starter).usedPurchasePrice == 0 &&
                garage.GetOwnedVehicle(e46) == null &&
                GarageVehicleCollection.SavedUsedCondition(starter) == 0, "legacy M3 and chapter progression stay intact");
        }
        finally
        {
            save?.EndSession();
            if (owner != null) Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(journal);
            NeonVillaGarageStorage.Restore(homes, null);
            NeonRaceLeaderboard.Restore(board);
            SessionState.SetString(key, previousPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    private static void CheckRoundTripPrice(NeonGarageInventory inventory, NeonUsedCarMarket.Offer offer, NeonVehicleTrade.Quote buy)
    {
        Check(NeonVehicleTrade.TryPrepare(buy, JsonUtility.ToJson(inventory), "c63_coupe", out var purchase, out _), "prepare used purchase");
        var bought = JsonUtility.FromJson<NeonGarageInventory>(purchase.ReplacementInventory);
        Check(bought.TrySpend(purchase.Price), "starter budget covers purchase");
        var sale = NeonVehicleTrade.Sale(bought.ByModel(offer.model));
        Check(NeonVehicleTrade.TryPrepare(sale, JsonUtility.ToJson(bought), "c63_coupe", out var result, out _) &&
            result.Price == offer.price * 70 / 100 &&
            JsonUtility.FromJson<NeonGarageInventory>(result.ReplacementInventory).credits < inventory.credits,
            "buying and reselling " + offer.model + " cannot mint credits");
    }

    private static void Invoke(MonoBehaviour instance, string method) =>
        instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(instance, null);

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("NEON USED CARS PASS · " + detail);
    }
}
