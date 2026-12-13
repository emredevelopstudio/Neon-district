using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NeonCustomerDeliveryChecks
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run()
    {
        Check(Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest, "isolated batch editor");
        CheckCatalogue();
        CheckQaFixture();
        CheckSaveAndLoan();
        NeonPrologueChecks.Run();
        NeonFinalEpilogueChecks.Run();
        Debug.Log("NEON CUSTOMER DELIVERIES PASS");
    }

    private static void CheckCatalogue()
    {
        var asset = Resources.Load<TextAsset>(NeonCustomerDeliveryData.Resource);
        var book = NeonCustomerDeliveryData.Current;
        Check(book != null && book.jobs.Length == 5 && asset != null &&
            !NeonCustomerDeliveryData.TryLoad("{", out _) &&
            !NeonCustomerDeliveryData.TryLoad(asset.text.Replace("gt2_osttor", "r8_stadtblick"), out _) &&
            !NeonCustomerDeliveryData.TryLoad(asset.text.Replace("842.5", "99999"), out _) &&
            !NeonCustomerDeliveryData.TryLoad(asset.text.Replace("18000", "-1"), out _),
            "five deliveries, invalid JSON, duplicate IDs, invalid targets and prices rejected");
        int[] fees = { 18000, 24000, 30000, 38000, 45000 }, bonuses = { 5000, 7000, 9000, 12000, 15000 };
        var gps = new NeonGpsRoute();
        for (int i = 0; i < book.jobs.Length; i++)
        {
            var job = book.jobs[i];
            Check(Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(job.model)) != null &&
                job.fee == fees[i] && job.bonus == bonuses[i], job.destination + " has an imported loan car and the specified fees");
            Check(gps.CalculateCustomerDelivery(book.departure, job.target) && gps.Distance > 200f &&
                job.AtTarget(gps.WorldPoints[gps.WorldPoints.Count - 1], 0),
                $"{job.destination} reachable in baked navigation ({gps.Distance:0} m)");
            Check(job.AtTarget(job.target, 3.9f) && !job.AtTarget(job.target, 4f) &&
                !job.AtTarget(job.target + Vector3.right * (job.radius + 1f), 0f), job.destination + " handoff needs a stopped car in the zone");
            Check(job.BaseReward(95) == fees[i] + bonuses[i] && job.BaseReward(94) == fees[i] + bonuses[i] / 2 &&
                job.BaseReward(50) == fees[i] + bonuses[i] / 2 && job.BaseReward(49) == fees[i], job.destination + " full, half and base reward tiers");
        }
        Check(NeonCustomerDeliveryController.ConditionLoss(new Vector3(1200, 7000, 0), 1500f) == 0 &&
            NeonCustomerDeliveryController.ConditionLoss(new Vector3(3500, 0, 0), 1500f) is >= 5 and <= 10 &&
            NeonCustomerDeliveryController.ConditionLoss(new Vector3(40000, 0, 0), 1500f) == 35,
            "scrapes and vertical bumps are ignored, significant horizontal impulses take progressive damage");
    }

    private static void CheckSaveAndLoan()
    {
        string path = Path.GetFullPath(Path.Combine("Temp", "CustomerDeliveries", Guid.NewGuid().ToString("N"), "save.json"));
        string key = NeonMapUiIsolation.SavePathKey;
        string previous = SessionState.GetString(key, "");
        var journal = NeonMissionJournal.Current;
        var homes = NeonVillaGarageStorage.Capture();
        var board = NeonRaceLeaderboard.Capture();
        GameObject owner = null, pavement = null;
        NeonSaveSystem save = null;
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(key, path);
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated customer delivery check");
            var car = owner.AddComponent<PrototypeCarController>();
            var selection = owner.AddComponent<VillaVehicleSelection>();
            var body = owner.GetComponent<Rigidbody>();
            body.isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            var tuning = owner.AddComponent<VehicleTuning>();
            var delivery = owner.AddComponent<NeonCustomerDeliveryController>();
            save = owner.AddComponent<NeonSaveSystem>();
            Invoke(save, "Awake");
            Invoke(save, "CacheReferences");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(NeonFinalEpilogueQa.Martin, path);
            Check(save.TryLoad(out string reason), "legacy Martin checkpoint " + reason);
            Invoke(garage, "LoadOwnership");
            save.BeginSession();
            Check(NeonCustomerDeliveryController.CanStart(car) && NeonMissionJournal.StoryChapter(NeonMissionJournal.Current) == 3,
                "Westbogen jobs are available after the prologue in old careers");

            var story = NeonMissionJournal.Current;
            story.prologue = NeonPrologueData.Phase.Approach;
            Check(!NeonCustomerDeliveryController.CanStart(car), "orders stay locked during the new prologue");
            story.prologue = NeonPrologueData.Phase.None;
            var safe = new Rect(0, 0, 1280, 720);
            Check(NeonCareerHud.Plan(safe, 720, NeonCareerHud.Cover.None, NeonCareerHud.TrackClock.None,
                    NeonCareerHud.EventLevel.None, NeonCareerHud.EventLevel.None).Visible &&
                !NeonCareerHud.Plan(safe, 720, NeonCareerHud.Cover.Map, NeonCareerHud.TrackClock.None,
                    NeonCareerHud.EventLevel.None, NeonCareerHud.EventLevel.None).Visible &&
                !NeonCareerHud.Plan(safe, 720, NeonCareerHud.Cover.Pause, NeonCareerHud.TrackClock.None,
                    NeonCareerHud.EventLevel.None, NeonCareerHud.EventLevel.None).Visible, "objective hides on the map and pause menu");

            var book = NeonCustomerDeliveryData.Current;
            var job = book.jobs[0];
            Pose original = book.Departure;
            int balance = garage.Credits, count = garage.OwnedVehicleIds.Count;
            string ownId = garage.GetOwnedVehicle("bmw").identity;
            var map = owner.AddComponent<NeonWorldMap>();
            var personalTarget = new Vector2(100, 200);
            map.SetWaypoint(personalTarget);
            Check(save.TryPrepareCustomerDeliveryCheckpoint(original, out original), "original car has a safe saved checkpoint");
            Begin(delivery, job, car, body, original, map);
            Check(selection.ActiveVehicleId == job.model && selection.CustomerLoanActive && selection.CheckpointVehicleId == "bmw" &&
                delivery.Condition == 100 && body.position == book.departure && !body.isKinematic && car.EngineRunning &&
                garage.OwnedVehicleIds.Count == count && garage.GetOwnedVehicle(job.model) == null &&
                map.MissionWaypoint && map.Waypoint == new Vector2(job.target.x, job.target.z) &&
                NeonMissionJournal.ActiveObjective(null, null).Instruction.Contains("100 %"),
                "temporary car, unchanged ownership and objective");
            Check(!tuning.TryOpenShop() && !selection.TrySelectRaceVehicle("bmw", garage) && !selection.EndRaceSelection() &&
                !save.Sell(NeonVehicleTrade.Sale(garage.GetOwnedVehicle("bmw")), out _) && !NeonCustomerDeliveryController.CanStart(car),
                "workshop, sale, race selection and concurrent orders are blocked");
            map.ClearWaypoint();
            Invoke(delivery, "Update");
            Check(map.MissionWaypoint, "objective restores the delivery GPS after the driver clears the marker");
            Check(save.TrySave(out reason) && save.TryLoad(out reason) &&
                NeonSaveSystem.TryConsumeVehiclePosition(out var loaded, out _) && loaded == original.position &&
                NeonSaveSystem.TryConsumeWaypoint(out bool hasWaypoint, out var loadedTarget, out _) && hasWaypoint &&
                loadedTarget == personalTarget && map.HasWaypoint && !map.MissionWaypoint && map.Waypoint == personalTarget &&
                !NeonCustomerDeliveryController.Running && selection.ActiveVehicleId == "bmw" &&
                garage.Credits == balance && garage.GetOwnedVehicle("bmw").identity == ownId,
                "save and load mid-job returns the owned model and prior position without payout");

            pavement = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pavement.transform.localScale = new Vector3(30, 1, 30);
            pavement.transform.position = original.position - Vector3.up * 1.3f;
            NeonPrologue.PlaceTemporaryVehicle(body, original);
            Begin(delivery, job, car, body, original, map);
            delivery.Abort();
            Check(!NeonCustomerDeliveryController.Running && selection.ActiveVehicleId == "bmw" && garage.Credits == balance &&
                !map.MissionWaypoint && map.Waypoint == personalTarget,
                "abort restores the owned model without any payout");

            NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
            Begin(delivery, job, car, body, original);
            typeof(NeonCustomerDeliveryController).GetProperty("Condition", Private | BindingFlags.Public).SetValue(delivery, 70);
            var handoff = new Pose(job.target + .8f * Vector3.up, original.rotation);
            Check(!(bool)Invoke(delivery, "TrySettle", original) && garage.Credits == balance, "no payout outside the handoff zone");
            NeonPrologue.PlaceTemporaryVehicle(body, handoff);
            int expected = (job.fee + job.bonus / 2) * 120 / 100;
            Check((bool)Invoke(delivery, "TrySettle", handoff) && garage.Credits == balance + expected &&
                selection.ActiveVehicleId == "bmw" && !NeonCustomerDeliveryController.Running &&
                !save.AwardCustomerDelivery(delivery, handoff, out _), "half bonus plus Sa Cala, owner restored and no duplicate payout");
            Check(save.TryLoad(out reason) && NeonSaveSystem.TryConsumeVehiclePosition(out loaded, out _) && loaded == handoff.position &&
                garage.Credits == balance + expected && garage.GetOwnedVehicle("bmw").identity == ownId,
                "verified payout and owned car at the handoff survive save and load");

            Begin(delivery, job, car, body, handoff);
            NeonPrologue.PlaceTemporaryVehicle(body, handoff);
            Check((bool)Invoke(delivery, "TrySettle", handoff) && garage.Credits == balance + expected + (job.fee + job.bonus) * 120 / 100,
                "a later delivery of the same job pays its own full bonus");

            int afterFullBonus = garage.Credits;
            Begin(delivery, job, car, body, handoff);
            typeof(NeonCustomerDeliveryController).GetProperty("Condition", Private | BindingFlags.Public).SetValue(delivery, 49);
            NeonPrologue.PlaceTemporaryVehicle(body, handoff);
            Check((bool)Invoke(delivery, "TrySettle", handoff) && garage.Credits == afterFullBonus + job.fee * 120 / 100,
                "severely damaged delivery pays the base fee with Sa Cala");
        }
        finally
        {
            save?.EndSession();
            if (owner != null) Object.DestroyImmediate(owner);
            if (pavement != null) Object.DestroyImmediate(pavement);
            NeonMissionJournal.Restore(journal);
            NeonRaceLeaderboard.Restore(board);
            NeonVillaGarageStorage.Restore(homes, null);
            SessionState.SetString(key, previous);
            NeonEditorTestPlayerPrefs.ClearMemory();
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    private static void CheckQaFixture()
    {
        const string qaKey = NeonCustomerDeliveryData.QaSessionKey;
        string key = NeonMapUiIsolation.SavePathKey;
        string previous = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Library", "customer-delivery-test-" + Guid.NewGuid().ToString("N") + ".json"));
        byte[] fixtureBefore = File.ReadAllBytes(NeonFinalEpilogueQa.Martin);
        try
        {
            SessionState.SetString(key, path);
            SessionState.SetBool(qaKey, true);
            NeonSaveSystem.WriteCustomerDeliveryQaSave(NeonFinalEpilogueQa.Martin, path);
            var envelope = JsonUtility.FromJson<QaEnvelope>(File.ReadAllText(path));
            var pose = JsonUtility.FromJson<QaPose>(envelope.payload);
            Check(pose.hasVehiclePosition && !pose.insideVilla && pose.activeVehicle == "bmw" &&
                new Vector3(pose.vehicleX, pose.vehicleY, pose.vehicleZ) == NeonCustomerDeliveryData.Current.Departure.position &&
                System.Linq.Enumerable.SequenceEqual(fixtureBefore, File.ReadAllBytes(NeonFinalEpilogueQa.Martin)),
                "QA menu seed parks the existing BMW at Westbogen in a separate profile");
        }
        finally
        {
            SessionState.SetString(key, previous);
            SessionState.SetBool(qaKey, false);
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    [Serializable] private sealed class QaEnvelope { public string payload; }

    [Serializable] private sealed class QaPose
    {
        public bool hasVehiclePosition, insideVilla;
        public float vehicleX, vehicleY, vehicleZ;
        public string activeVehicle;
    }

    private static void Begin(NeonCustomerDeliveryController controller, NeonCustomerDeliveryData.Job job,
        PrototypeCarController car, Rigidbody body, Pose checkpoint, NeonWorldMap map = null)
    {
        var args = new object[] { job, car, null, map, body, checkpoint, null };
        Check((bool)Invoke(controller, "Begin", args), "checkpoint saved and customer loan started " + args[6]);
    }

    private static object Invoke(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Private).Invoke(target, args);

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Debug.Log("NEON CUSTOMER DELIVERIES PASS · " + description);
    }
}
