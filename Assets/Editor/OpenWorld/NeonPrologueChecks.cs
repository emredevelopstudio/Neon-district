using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Phase = NeonPrologueData.Phase;

public static class NeonPrologueChecks
{
    private const string Martin = "Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json";
    private const string ActiveKey = "NeonDistrict.Garage.ActiveVehicle.v1";

    public static void RunStoryPacing()
    {
        Check(Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest, "isolated editor");
        var ride = NeonPrologueData.Current?.pickup;
        Check(ride?.cassette != null && ride.cassette.id == "prologue_niko_kassette" &&
            ride.cassette.speaker == "Kassette · Seite A" && ride.cassette.text.Contains("Martin macht hinten") &&
            ride.arrival.text.StartsWith("Das war Seite A.") && ride.arrival.text.Contains("Handschuhfach") &&
            ride.DriveAt + ride.driveSeconds * ride.driveCuts.x < ride.ArrivalAt &&
            ride.skipAfter == 1f && !NeonProloguePickup.ShouldFinish(ride, .99f, true) &&
            NeonProloguePickup.ShouldFinish(ride, 1f, true), "Niko's hook is staged in the passenger shot; skip opens at one second");
        var journal = new NeonMissionJournal.State();
        NeonPrologueData.Archive(journal, ride.cassette);
        NeonPrologueData.Archive(journal, ride.cassette);
        Check(journal.lateShift?.messages.Count == 1 && journal.lateShift.messages[0].text == ride.cassette.text,
            "the cassette conversation appears once in the inbox");
        NeonSceneAwakens.SeedFinaleQaStory(journal);
        var rehearsal = NeonMissionJournal.Find(journal, "night-rehearsal");
        rehearsal.step = 1;
        Check(NeonMissionJournal.Valid(journal) && NeonMissionJournal.StoryChapter(journal) == 7,
            "chapter 7 waits for the new radio check at the original mission checkpoint");
        rehearsal.metres = 723;
        Check(NeonMissionJournal.Valid(journal) && NeonMissionJournal.StoryChapter(journal) == 7,
            "a saved partial legacy rehearsal is still valid");
        rehearsal.step = 2;
        rehearsal.metres = 0;
        Check(NeonMissionJournal.Valid(journal) && NeonMissionJournal.StoryChapter(journal) == 9,
            "completed rehearsals and the epilogue retain their existing save format");
        Check(NeonSceneAwakens.AdvanceFinalTailHold(.5f, false, true, .5f) == 0f &&
            NeonSceneAwakens.AdvanceFinalTailHold(.5f, true, false, .5f) == 0f &&
            NeonSceneAwakens.AdvanceFinalTailHold(.5f, true, true, .5f) == 1f &&
            NeonSceneAwakens.AdvanceFinalTailHold(1f, true, true, 1f) == 1.5f,
            "chapter 8 requires the entire convoy and a continuous stop");
        Debug.Log("NEON STORY PACING PASS");
    }

    public static void Run()
    {
        Check(Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest, "isolated editor");
        var book = NeonPrologueData.Current;
        Check(book != null && book.buyObjective.Contains("Klasse-B-Auto") && !NeonPrologueData.TryLoad("{", out _),
            "validated dialogue and class-B objective");
        Check(NeonPrologueData.Fee == 30000 && book.handoff.text.Contains("30.000"), "30,000 Cr fee and dialogue share one configured amount");
        var loan = NeonVehiclePerformance.Evaluate(NeonPrologueData.LoanBuild());
        Check(loan.Class == "S2" && loan.PI == 906, "temporary SVJ rating " + loan.Label);
        Check(Vector3.Distance(NeonPrologueData.Start, NeonPrologueData.LegacyStart) > 1200f &&
            NeonPrologueData.Destination == new Vector3(-1672f, .025f, 42f) &&
            !NeonPrologueData.AtHandoff(NeonPrologueData.Destination, 5f), "authored planar start and stopped handoff");
        var bake = Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        Check(bake != null, "existing navigation bake available for route check");
        var network = NeonEuropeanRoadNetwork.RestoreExactBake(bake);
        var gps = new NeonGpsRoute(network);
        var settings = book.race;
        Check(gps.Calculate(settings.spawn, new Vector2(settings.meeting.x, settings.meeting.z), NeonGpsRoute.TargetLevel.Ground) &&
            gps.Distance is >= 1200f and <= 2000f &&
            Vector3.Angle(gps.WorldPoints[1] - gps.WorldPoints[0], Quaternion.Euler(0, settings.spawnYaw, 0) * Vector3.forward) < 8f &&
            settings.AtMeeting(gps.WorldPoints[gps.WorldPoints.Count - 1], 0f, NeonPrologueRace.MartinAtMeeting(settings, null)),
            $"directed baked approach to Martin ({gps.Distance:0} m)");
        CheckSpawnSupport(network, settings);
        CheckSpawnMesh(settings);
        Check(gps.CalculatePrologue(NeonPrologueData.LegacyStart) && gps.Distance > 900f &&
            gps.WorldPoints[gps.WorldPoints.Count - 1] == NeonPrologueData.Destination, "legacy SVJ route reaches the original handoff bay");
        var garage = NeonFirstDrive.GarageDoor;
        Check(gps.CalculatePrologueGarage(NeonPrologueData.WestSpawn) &&
            gps.WorldPoints[gps.WorldPoints.Count - 1] == garage, $"baked garage route after purchase ({gps.Distance:0} m)");
        Check(NeonCharacterRegistry.Load(book.meeting.speaker).Asset != null &&
            NeonDistrict.LivingCity.CityTrafficVehicleCatalog.Get(settings.rivalModel) != null,
            "Martin's real character and Skyline are imported");
        var ride = book.pickup;
        Check(!NeonProloguePickup.ShouldFinish(ride, .99f, true) &&
            NeonProloguePickup.ShouldFinish(ride, ride.skipAfter, true) &&
            !NeonProloguePickup.ShouldFinish(ride, ride.ArrivalAt, false) &&
            NeonProloguePickup.ShouldFinish(ride, ride.Duration, false) && ride.ArrivalAt > ride.DriveAt,
            "Full pickup includes the arrival shot; manual skip opens after one second");
        CheckTutorial(book);
        var race = NeonPrologueRace.Plan(settings, gps);
        Check(race != null && race.Length is >= 1500f and <= 2200f, $"baked intro sprint to Westbogen ({race?.Length:0} m)");
        var forward = Quaternion.Euler(0, settings.finishYaw, 0) * Vector3.forward;
        var approach = settings.finish - forward * 3f + Vector3.up * .8f;
        var across = settings.finish + forward * 3f + Vector3.up * .8f;
        Check(NeonPrologueRace.CrossesFinish(settings, approach, across) &&
            !NeonPrologueRace.CrossesFinish(settings, across, approach) &&
            !NeonPrologueRace.CrossesFinish(settings, approach + Vector3.right * 30f, across + Vector3.right * 30f) &&
            race.FinishPlace == 1, "timed finish accepts a forward crossing inside the goal and recognizes first place");
        float initial = race.RivalStation;
        float maxSpeed = settings.rivalSpeedKmh / 3.6f;
        for (int i = 0; i < 6000 && !race.RivalFinished; ++i)
        {
            float before = race.RivalStation;
            race.AdvanceRival(.1f, false);
            if (race.RivalStation - before > maxSpeed * .1f + .002f)
                throw new InvalidOperationException("The rival jumped along the route.");
        }
        Check(race.RivalFinished && race.RivalStation > initial && race.FinishPlace == 2,
            "rival drives continuously and the second-place finish remains valid");
        CheckSave(book, NeonPrologueRace.Plan(settings, gps));
        Debug.Log("NEON PROLOGUE PASS");
    }

    private static void CheckSpawnSupport(NeonEuropeanRoadNetwork.Network network, NeonPrologueData.Race settings)
    {
        var profile = PrototypeCarController.ProfileForVehicle(NeonPrologueData.LoanModel);
        var heading = Quaternion.Euler(0, settings.spawnYaw, 0);
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        for (int wheel = 0; wheel < 4; wheel++)
        {
            float track = wheel < 2 ? profile.frontTrack : profile.rearTrack;
            Vector3 point = settings.spawn + heading * new Vector3((wheel % 2 == 0 ? -1 : 1) * track / 2f, 0,
                profile.axleCenterZ + (wheel < 2 ? 1 : -1) * profile.wheelbase / 2f);
            float best = float.PositiveInfinity, height = 0f, width = 0f;
            foreach (var road in network.Roads)
            {
                for (int i = 1; i < road.Points.Count; i++)
                {
                    var a = road.Points[i - 1];
                    var b = road.Points[i];
                    if (Mathf.Abs(a.x - point.x) > 24f || Mathf.Abs(a.z - point.z) > 24f || Mathf.Abs(a.y - point.y) > 2f) continue;
                    var span = new Vector2(b.x - a.x, b.z - a.z);
                    if (span.sqrMagnitude < .001f) continue;
                    var offset = new Vector2(point.x - a.x, point.z - a.z);
                    float t = Mathf.Clamp01(Vector2.Dot(offset, span) / span.sqrMagnitude);
                    float distance = (offset - span * t).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance; height = Mathf.Lerp(a.y, b.y, t); width = road.Width;
                }
            }
            Check(Mathf.Sqrt(best) + .3f < width * .5f && Mathf.Abs(settings.spawn.y - height - .8f) < .12f,
                "baked asphalt under SVJ wheel " + (wheel + 1));
            min = Mathf.Min(min, height); max = Mathf.Max(max, height);
        }
        Check(max - min < .06f, "all four baked wheel support points lie on a flat road");
    }

    private static void CheckTutorial(NeonPrologueData.Book book)
    {
        int progress = 0;
        Check(NeonPrologueData.RecordTutorialKey(book.tutorial[0], progress, NeonInputBindings.Action.Map) == progress &&
            NeonPrologueData.RecordTutorialKey(book.tutorial[0], progress, NeonInputBindings.Action.DriveForward) != progress,
            "tutorial only accepts the displayed bindings");
        foreach (var step in book.tutorial)
        {
            int index = NeonPrologueData.TutorialIndex(book, progress);
            foreach (var action in step.Bindings) progress = NeonPrologueData.RecordTutorialKey(step, progress, action);
            Check(NeonPrologueData.TutorialIndex(book, progress) == index + 1, "inputs automatically advance tutorial step " + (index + 1));
        }
        Check(progress == NeonPrologueData.TutorialMask && NeonPrologueData.CanAdvance(Phase.Approach, Phase.Meeting),
            "all controls checked and meeting is independent of the tutorial");
    }

    private static void CheckSpawnMesh(NeonPrologueData.Race settings)
    {
        var production = EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        var original = UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
        Check(original != null && original.wheels?.Length == 4, "production scene supplies four wheel colliders");
        var cell = NeonWorldStreamer.Cell(settings.spawn);
        var road = NeonExactRoadWorld.CreateMeshData(cell.x, cell.y);
        var isolated = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        try
        {
            mesh.vertices = road.Asphalt.Vertices;
            mesh.triangles = road.Asphalt.Triangles;
            var asphalt = new GameObject("Exact production asphalt");
            SceneManager.MoveGameObjectToScene(asphalt, isolated);
            asphalt.transform.position = road.Origin;
            var surface = asphalt.AddComponent<MeshCollider>();
            surface.sharedMesh = mesh;
            var chassis = new GameObject("Isolated SVJ wheel contact");
            SceneManager.MoveGameObjectToScene(chassis, isolated);
            chassis.transform.SetPositionAndRotation(settings.spawn, Quaternion.Euler(0, settings.spawnYaw, 0));
            var car = chassis.AddComponent<PrototypeCarController>();
            chassis.GetComponent<Rigidbody>().isKinematic = true;
            car.wheels = new PrototypeCarController.Wheel[4];
            for (int i = 0; i < car.wheels.Length; i++)
            {
                var source = original.wheels[i];
                var wheel = new GameObject("SVJ wheel " + (i + 1)).transform;
                wheel.SetParent(chassis.transform, false);
                wheel.localPosition = original.transform.InverseTransformPoint(source.collider.transform.position);
                wheel.localRotation = Quaternion.Inverse(original.transform.rotation) * source.collider.transform.rotation;
                var collider = wheel.gameObject.AddComponent<WheelCollider>();
                EditorUtility.CopySerialized(source.collider, collider);
                car.wheels[i] = new PrototypeCarController.Wheel { collider = collider, steering = source.steering, driven = source.driven };
            }
            EditorSceneManager.SetActiveScene(isolated);
            EditorSceneManager.CloseScene(production, true);
            car.ApplyVehicleProfileGeometry(NeonPrologueData.LoanModel);
            Physics.SyncTransforms();
            float lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
            for (int i = 0; i < car.wheels.Length; i++)
            {
                var collider = car.wheels[i].collider;
                var center = collider.transform.TransformPoint(collider.center);
                var ray = new Ray(center + Vector3.up * .5f, Vector3.down);
                bool found = surface.Raycast(ray, out var hit, 2f);
                float clearance = center.y - hit.point.y - collider.radius;
                Check(found && clearance >= -.1f && clearance <= collider.suspensionDistance + .2f,
                    $"production mesh within suspension reach of SVJ wheel {i + 1} (asphalt {found}, clearance {clearance:F3} m)");
                lowest = Mathf.Min(lowest, hit.point.y);
                highest = Mathf.Max(highest, hit.point.y);
            }
            Check(highest - lowest < .06f, "production asphalt is level across the SVJ's four wheels");
        }
        finally
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    private static void CheckSave(NeonPrologueData.Book book, NeonPrologueRace openingRace)
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        string previous = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "PrologueChecks", Guid.NewGuid().ToString("N"), "save.json"));
        var journal = NeonMissionJournal.Current;
        var homes = NeonVillaGarageStorage.Capture();
        var board = NeonRaceLeaderboard.Capture();
        GameObject owner = null, meetingOwner = null;
        NeonSaveSystem save = null;
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(key, path);
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated prologue check");
            var car = owner.AddComponent<PrototypeCarController>();
            var selection = owner.AddComponent<VillaVehicleSelection>();
            owner.AddComponent<VillaGarageTransition>();
            var body = owner.GetComponent<Rigidbody>();
            body.isKinematic = true;
            meetingOwner = new GameObject("Isolated meeting trigger");
            var flow = meetingOwner.AddComponent<NeonPrologue>();
            SetField(car, "body", body);
            SetField(flow, "body", body);
            SetField(flow, "car", car);
            SetField(flow, "race", openingRace);
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            save = owner.AddComponent<NeonSaveSystem>();
            Invoke(save, "Awake");
            var dealer = NeonFirstDrive.Dealer;
            var offers = NeonUsedCarMarket.At(dealer.Id);
            Check(offers.Count == 3, "three class-B starters are available");
            var active = typeof(VillaVehicleSelection).GetField("activeId", BindingFlags.NonPublic | BindingFlags.Instance);
            int index = 0;
            foreach (var offer in offers)
            {
                int place = ++index == 2 ? 2 : 1;
                Check(save.TryStartNewGame(out string reason), "create prologue " + reason);
                Invoke(garage, "LoadOwnership");
                save.BeginSession();
                active.SetValue(selection, NeonPrologueData.LoanModel);
                body.position = NeonPrologueData.Start;
                NeonPrologue.ResumePose(false, out var start, out var heading);
                Check(start == NeonPrologueData.Start && Quaternion.Angle(heading, Quaternion.Euler(0, NeonPrologueData.StartYaw, 0)) < .01f &&
                    NeonPrologueData.Stage == Phase.Approach && garage.Credits == 0 && garage.OwnedVehicleIds.Count == 0 &&
                    NeonEditorTestPlayerPrefs.GetString(ActiveKey, "") == NeonPrologueData.LoanModel &&
                    NeonSaveSystem.LocalGarage == null && NeonSaveSystem.SessionGarage == garage &&
                    !selection.BeginRaceSelection(), "fresh drive has an isolated loan car, no ownership and zero credits");
                Check(!garage.TryAddOwnedVehicle(GarageVehicleCollection.E46Id) && garage.OwnedVehicleIds.Count == 0,
                    "the legacy E46 donor cannot pollute the prologue save or garage");
                Check(NeonMissionJournal.ActiveObjective(null, null).Target == book.race.meeting &&
                    !save.CommitPrologueHandoff() && garage.Credits == 0 &&
                    !save.CommitPrologueAdvance(Phase.Race) &&
                    save.Purchase(NeonVehicleTrade.UsedOffer(dealer, offer)) == book.wrongPurchase, "meeting GPS and no premature race, handoff or purchase");
                NeonMissionJournal.Current.prologueTutorial = 1;
                Check(save.TrySave(out reason) && save.TryLoad(out reason), "save/load during approach " + reason);
                Invoke(garage, "LoadOwnership");
                NeonPrologue.ResumePose(true, out var before, out _);
                Check(before == NeonPrologueData.Start && NeonPrologueData.Stage == Phase.Approach && garage.Credits == 0 &&
                    garage.OwnedVehicleIds.Count == 0 && NeonMissionJournal.Current.prologueTutorial == 1,
                    "approach resumes with the saved partial tutorial");
                CheckMeetingTrigger(flow, body, book.race, openingRace, index);
                Check(save.TrySave(out _) && save.TryLoad(out _), "reaching Martin saves even with the tutorial incomplete");
                NeonPrologue.ResumePose(true, out var meeting, out _);
                Check(meeting == book.race.Meeting.position && NeonPrologueData.Stage == Phase.Meeting &&
                    NeonLateShift.Saved.messages.Exists(line => line.reactionId == book.meeting.id), "meeting and dialogue survive load");
                Check(save.CommitPrologueAdvance(Phase.Race) && save.TrySave(out _) && save.TryLoad(out _),
                    "save/load in the sprint");
                NeonPrologue.ResumePose(true, out var grid, out _);
                Check(grid == meeting && NeonPrologueData.Stage == Phase.Race &&
                    NeonMissionJournal.ActiveObjective(null, null).Target == book.race.finish && !save.CommitPrologueHandoff() &&
                    !save.CommitPrologueAdvance(Phase.Handoff), "race resumes at the countdown and requires a valid finish");
                Check(save.CommitPrologueAdvance(Phase.Handoff, place) && save.TrySave(out _) && save.TryLoad(out _),
                    "finished sprint and place survive load");
                NeonPrologue.ResumePose(true, out var handoff, out _);
                Check(handoff == NeonPrologueData.WestSpawn && NeonPrologueData.Stage == Phase.Handoff &&
                    NeonMissionJournal.Current.prologuePlace == place && garage.Credits == 0 &&
                    NeonLateShift.Saved.messages.Exists(line => line.reactionId == (place == 1 ? book.win.id : book.second.id)),
                    $"place {place} opens the handoff with its own dialogue");
                body.position = NeonPrologueData.WestSpawn;
                Check(save.CommitPrologueHandoff() && save.CommitPrologueHandoff() && garage.Credits == 30000 &&
                    garage.EarnedCredits == 30000 && NeonPrologueData.Stage == Phase.Shopping &&
                    NeonLateShift.Saved.messages.FindAll(line => line.reactionId == book.handoff.id).Count == 1,
                    "handoff settles once");
                Check(save.TrySave(out reason) && save.TryLoad(out reason), "save/load while shopping " + reason);
                Invoke(garage, "LoadOwnership");
                NeonPrologue.ResumePose(true, out var west, out _);
                Check(west == NeonUsedCarMarket.Lot.Exit.position && garage.OwnedVehicleIds.Count == 0 && garage.Credits == 30000 &&
                    NeonMissionJournal.ActiveObjective(null, null).Instruction == book.buyObjective && NeonSaveSystem.LocalGarage == null,
                    "after handoff or interrupted pickup the funded shopper resumes at the separate market");
                var hook = book.pickup.cassette;
                Check(!NeonLateShift.Saved.messages.Exists(line => line.reactionId == hook.id),
                    "skipped pickup needs no cassette receipt to resume at the market");
                NeonPrologueData.Archive(NeonMissionJournal.Current, hook);
                Check(save.TrySave(out reason) && save.TryLoad(out reason) &&
                    NeonLateShift.Saved.messages.FindAll(line => line.reactionId == hook.id && line.text == hook.text).Count == 1 &&
                    garage.Credits == 30000 && NeonPrologueData.Stage == Phase.Shopping,
                    "watched pickup hook persists once with the funded market checkpoint " + reason);
                CheckLegacyHandoff(path, save, garage, book);
                Check(save.Purchase(NeonVehicleTrade.Offer(dealer, "bmw")) == book.wrongPurchase, "only used cars can end the prologue");
                NeonEditorTestPlayerPrefs.SetInt(NeonVehicleOdometer.KeyPrefix + offer.model, 42000);
                save.Purchase(NeonVehicleTrade.UsedOffer(dealer, offer));
                Check(!NeonPrologueData.Pending && garage.OwnedVehicleIds.Count == 1 &&
                    garage.GetOwnedVehicle(offer.model)?.usedPurchasePrice == offer.price && garage.Credits == 30000 - offer.price &&
                    NeonVehiclePerformance.Saved(offer.model).Class == "B" && NeonMissionJournal.IntroVehicle == offer.model && NeonMissionJournal.Current.introPending &&
                    NeonMissionJournal.ActiveObjective(null, null).Target == NeonFirstDrive.GarageDoor &&
                    NeonEditorTestPlayerPrefs.GetString(ActiveKey, "") == offer.model && NeonSaveSystem.LocalGarage == garage,
                    "purchase, market exit delivery and Mira's objective committed for " + offer.model);
                if (offer.model == GarageVehicleCollection.E46Id)
                    Check(garage.Credits == 2000 && NeonMissionJournal.StoryChapter(NeonMissionJournal.Current) == 1,
                        "E46 leaves 2,000 Cr and begins chapter one");
                Check(save.TryLoad(out reason), "first owned car reloads " + reason);
                Invoke(garage, "LoadOwnership");
                Check(NeonSaveSystem.TryConsumeVehiclePosition(out var carSpawn, out _) && carSpawn == NeonUsedCarMarket.Lot.Exit.position &&
                    !NeonMissionJournal.IntroDistanceReached(42.599) && NeonMissionJournal.IntroDistanceReached(42.600) &&
                    !NeonPrologueData.Pending && NeonMissionJournal.IntroVehicle == offer.model && !save.CommitPrologueHandoff(),
                    "spawn and 600 m baseline survive reload for " + offer.model);
                NeonMissionJournal.CompleteIntro();
                Check(NeonMissionJournal.StoryChapter(NeonMissionJournal.Current) == 2, "garage arrival releases chapter two");
            }
            Check(save.TryStartNewGame(out _), "legacy delivery migration fixture starts empty");
            Invoke(garage, "LoadOwnership");
            save.BeginSession();
            NeonMissionJournal.Current.prologue = Phase.Delivery;
            active.SetValue(selection, NeonPrologueData.LoanModel);
            body.position = NeonPrologueData.LegacyStart;
            Check(save.TrySave(out _) && save.TryLoad(out _), "old delivery phase loads with its original meaning");
            NeonPrologue.ResumePose(true, out var legacyStart, out _);
            body.position = NeonPrologueData.WestSpawn;
            Check(NeonPrologueData.Stage == Phase.Delivery && legacyStart == NeonPrologueData.LegacyStart &&
                save.CommitPrologueHandoff() && garage.Credits == 30000, "old delivery still hands the loan back directly");
            File.Copy(Martin, path, true);
            Check(save.TryLoad(out string oldReason), "original Martin checkpoint " + oldReason);
            Invoke(garage, "LoadOwnership");
            Check(!NeonPrologueData.Pending && !NeonPrologueData.ChosenStarter && garage.GetOwnedVehicle("bmw") != null &&
                NeonMissionJournal.StoryChapter(NeonMissionJournal.Current) == 3, "legacy garage and chapter three bypass the prologue");
        }
        finally
        {
            save?.EndSession();
            if (meetingOwner != null) UnityEngine.Object.DestroyImmediate(meetingOwner);
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(journal);
            NeonVillaGarageStorage.Restore(homes, null);
            NeonRaceLeaderboard.Restore(board);
            SessionState.SetString(key, previous);
            NeonEditorTestPlayerPrefs.ClearMemory();
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    private static void CheckMeetingTrigger(NeonPrologue flow, Rigidbody body, NeonPrologueData.Race settings,
        NeonPrologueRace route, int index)
    {
        Vector3 martin = NeonPrologueRace.MartinAtMeeting(settings, route);
        if (index == 1)
            Check(settings.AtMeeting(settings.Meeting.position, 0f, martin) && settings.AtMeeting(settings.Meeting.position, 12f, martin) &&
                settings.AtMeeting(martin, 0f, martin) && settings.AtMeeting(martin, 12f, martin),
                "both the road and Martin's shoulder accept a stopped or gently rolling SVJ");
        Vector3 centre = Vector3.Lerp(settings.meeting, martin, .5f);
        Vector3 outward = settings.Meeting.rotation * Vector3.right;
        bool manual = index == 3;
        Vector3 point = index == 1 ? settings.Meeting.position : index == 2 ? martin + Vector3.up * .8f : centre - outward * 21.8f;
        float speed = index == 2 ? 12f : 0f;
        body.isKinematic = false;
        SetField(flow, "nextCommit", 0f);
        NeonPrologue.PlaceTemporaryVehicle(body, new Pose(centre - outward * 23f, Quaternion.identity));
        Check(!flow.TryStartMeeting(true), "E outside 22 m keeps Phase 1");
        NeonPrologue.PlaceTemporaryVehicle(body, new Pose(point, settings.Meeting.rotation * Quaternion.Euler(0, 180f, 0)));
        body.linearVelocity = Vector3.forward * (19f / 3.6f);
        Check(!flow.TryStartMeeting(true), "19 km/h keeps Phase 1 even with E");
        body.linearVelocity = Vector3.forward * (speed / 3.6f);
        if (manual) Check(!flow.TryStartMeeting(false), "21.8 m requires E");
        Check(settings.AtMeeting(point + 30f * Vector3.up, speed, martin, manual), "meeting radius ignores height");
        Check(flow.TryStartMeeting(manual) && NeonPrologueData.Stage == Phase.Meeting &&
            NeonMissionJournal.Current.prologueTutorial == 1 && body.constraints == RigidbodyConstraints.FreezeAll &&
            body.linearVelocity.sqrMagnitude < .001f && !flow.TryStartMeeting(true) &&
            NeonLateShift.Saved.messages.FindAll(line => line.reactionId == NeonPrologueData.Current.meeting.id).Count == 1,
            $"one live meeting commit with unfinished tutorial ({(manual ? "E at 21.8 m" : index == 1 ? "road at rest" : "Martin's shoulder at 12 km/h")})");
        Invoke(flow, "ReleaseCar");
        body.isKinematic = true;
        if (index == 1) Debug.Log($"NEON PROLOGUE MEETING GEOMETRY · road={settings.meeting:F3}; Martin={martin:F3}; horizontal gap={Vector2.Distance(new Vector2(settings.meeting.x, settings.meeting.z), new Vector2(martin.x, martin.z)):F2} m");
    }

    private static void CheckLegacyHandoff(string path, NeonSaveSystem save, GarageVehicleCollection garage, NeonPrologueData.Book book)
    {
        // Simulate a verified pre-rebalance checkpoint after the key handoff.
        var snapshot = typeof(NeonSaveSystem).GetMethod("Capture", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(save, null);
        var ownership = snapshot.GetType().GetField("ownedVehiclesJson");
        var inventory = NeonGarageInventory.EmptyCareer();
        inventory.Earn(NeonPrologueData.LegacyFee);
        ownership.SetValue(snapshot, JsonUtility.ToJson(inventory));
        var journal = (NeonMissionJournal.State)snapshot.GetType().GetField("journal").GetValue(snapshot);
        journal.lateShift.messages.Find(message => message.reactionId == book.handoff.id).text = "Deine 6.000 Credits sind da.";
        typeof(NeonSaveSystem).GetMethod("WriteVerified", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { path, path + ".bak", JsonUtility.ToJson(snapshot) });

        Check(save.TryLoad(out _) && save.TryLoad(out _), "pre-rebalance 6,000 Cr handoff save loads repeatedly");
        Invoke(garage, "LoadOwnership");
        Check(garage.Credits == 30000 && garage.EarnedCredits == 30000 &&
            NeonLateShift.Saved.messages.Find(message => message.reactionId == book.handoff.id).text == book.handoff.text,
            "legacy handoff credits and inbox update once without duplicating the payment");
    }

    private static void Invoke(MonoBehaviour target, string method) =>
        target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, null);

    private static void SetField(MonoBehaviour target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("NEON PROLOGUE PASS · " + detail);
    }
}
