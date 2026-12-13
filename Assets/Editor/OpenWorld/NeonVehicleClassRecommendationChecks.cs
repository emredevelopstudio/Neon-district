using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor.SceneManagement;
using UnityEngine;
using Fit = NeonVehicleClassRecommendation.Fit;

public static class NeonVehicleClassRecommendationChecks
{
    public static void Run()
    {
        Check(Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest, "isolated editor");
        CheckCatalogs();
        CheckComparison();
        CheckStarts();
        NeonUsedCarChecks.Run();
        NeonPrologueChecks.Run();
        NeonCareerChecks.Run();
        NeonLateShiftChecks.Run();
        NeonThursdayChecks.Run();
        NeonNightHeatChecks.Run();
        Debug.Log("NEON CLASS RECOMMENDATIONS PASS");
    }

    private static void CheckCatalogs()
    {
        string rivals = Text(NeonLateShiftData.ResourcePath), thursday = Text(NeonThursdayData.ResourcePath),
            sprints = Text(NeonCitySprintData.ResourcePath), career = Text(NeonCareerVehicleClasses.ResourcePath);
        Check(NeonLateShiftData.TryLoad(rivals, out var rivalBook, out _) &&
              rivalBook.rivalen.Select(r => r.id + "=" + r.recommendedClass).SequenceEqual(new[] { "selin=B", "cem=S1", "ada=A", "rafa=S1", "hana=S2" }),
            "rival recommendations match the five authored events");
        Check(NeonThursdayData.TryLoad(thursday, out var thursdayBook) &&
              thursdayBook.runs.Select(r => r.id + "=" + r.recommendedClass).SequenceEqual(new[] { "hafen_nachtschicht=B", "ostachsen_kurier=A", "berg_ausdauer=S1", "ring_tempo=S1", "gleis_7_koenigsklasse=S2" }),
            "Thursday recommendations match the five authored events");
        Check(NeonCitySprintData.TryLoad(sprints, out var sprintBook) &&
              sprintBook.routes.Select(r => r.id + "=" + r.recommendedClass).SequenceEqual(new[] { "ada_innenstadt=A", "ostachsenlauf=B", "westbogenlinie=A" }),
            "sprint recommendations match the three authored routes");

        foreach (string replacement in new[] { "", "\"recommendedClass\": \"Z\", ", "\"recommendedClass\": \"C\", " })
        {
            string WithoutAdvice(string source) => Regex.Replace(source, "\"recommendedClass\":\\s*\"[^\"]+\",\\s*", replacement);
            Check(NeonLateShiftData.TryLoad(WithoutAdvice(rivals), out rivalBook, out _) && rivalBook.rivalen.All(r => r.recommendedClass == null) &&
                  NeonThursdayData.TryLoad(WithoutAdvice(thursday), out thursdayBook) && thursdayBook.runs.All(r => r.recommendedClass == null) &&
                  NeonCitySprintData.TryLoad(WithoutAdvice(sprints), out sprintBook) && sprintBook.routes.All(r => r.recommendedClass == null),
                "missing or invalid optional advice leaves every catalog usable");
        }

        Check(NeonCareerVehicleClasses.TryLoad(career, out _) &&
              !NeonCareerVehicleClasses.TryLoad(career.Replace("\"from\": 5", "\"from\": 6"), out _) &&
              !NeonCareerVehicleClasses.TryLoad(career.Replace("\"upperClass\": \"S2\"", "\"upperClass\": \"A\""), out _),
            "career rejects uncovered chapters or a reversed epilogue range");
        string[] expected = { "B", "B", "B", "B", "A", "A", "A", "S1", "S1" };
        Check(expected.Select((_, i) => NeonCareerVehicleClasses.For(i + 1, false).Label).SequenceEqual(expected) &&
              NeonCareerVehicleClasses.For(9, true).Label == "S1–S2", "all career chapters and epilogue");
    }

    private static void CheckComparison()
    {
        int[] points = { 500, 600, 700, 800, 900, 998, 999 };
        var classes = points.Select(NeonVehiclePerformance.ClassForPI).ToArray();
        for (int target = 2; target < classes.Length; target++)
        for (int current = 0; current < classes.Length; current++)
        {
            var recommendation = new NeonVehicleClassRecommendation(classes[target]);
            var expected = current >= target ? Fit.Ready : current == target - 1 ? Fit.OneBelow : Fit.TwoOrMoreBelow;
            Check(recommendation.Compare(classes[current]) == expected, $"{classes[current]} against {classes[target]}");
        }
        var advice = new NeonVehicleClassRecommendation("A");
        Check(advice.Text("S1") == "Empfohlen: A · Bereit" &&
              advice.Text("B") == "Empfohlen: A · Dein Wagen: B · Upgrade ratsam" &&
              advice.Text("C") == "Empfohlen: A · Dein Wagen: C · deutlich darunter" &&
              advice.Text(null) == "Empfohlen: A" && default(NeonVehicleClassRecommendation).Text("C") == null,
            "ready, close, far below and missing-data messages");
    }

    private static void CheckStarts()
    {
        var previousJournal = NeonMissionJournal.Current;
        var previousBoard = NeonRaceLeaderboard.Capture();
        bool previousQa = NeonLateShift.QaUnlocked;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var owner = new GameObject("Isolated class recommendation event checks");
        var gate = new GameObject("Sprint gate fixture");
        var save = owner.AddComponent<NeonSaveSystem>();
        var car = owner.AddComponent<PrototypeCarController>();
        var collection = owner.AddComponent<GarageVehicleCollection>();
        var selection = owner.AddComponent<VillaVehicleSelection>();
        var controller = owner.AddComponent<NeonCitySprintController>();
        try
        {
            NeonMissionJournal.Restore(NeonMissionJournal.NewCareer(0));
            NeonEditorTestPlayerPrefs.ClearMemory();
            var inventory = NeonGarageInventory.EmptyCareer();
            var offer = NeonUsedCarMarket.At(NeonUsedCarMarket.DealerId).Single(row => row.model == "nissan_skyline_rb26");
            var used = NeonOwnedVehicle.Stock(offer.model);
            used.usedPurchasePrice = offer.price;
            used.usedConditionPermille = offer.conditionPermille;
            inventory.Add(used);
            NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.OwnedVehicles.v1", JsonUtility.ToJson(inventory));
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + offer.model + NeonTuningProfile.PowertrainBaselineSuffix, 0);
            collection.AcceptPurchase(inventory);
            Invoke(save, "Awake");
            Invoke(save, "CacheReferences");
            Invoke(controller, "Awake");
            typeof(VillaVehicleSelection).GetField("activeId", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(selection, offer.model);
            // StartRoute places its gate normally. Supply an empty scene-local gate in Edit Mode.
            typeof(NeonCitySprintController).GetField("gate", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(controller, gate);
            save.BeginSession();
            Check(NeonVehicleClassRecommendation.ActiveClass(car) == "B", "the active used Skyline is class B");
            var rival = NeonLateShiftData.Find("ada");
            var route = rival.gpsZiel.SprintRoute;
            Position(route);
            Check(controller.StartRoute(route, false), "regular city sprint starts in class B below A");
            Invoke(controller, "End", false);

            NeonLateShift.QaUnlocked = true;
            Check(NeonLateShift.TryStart(rival, car) && controller.IsActive, "rival sprint starts in class B below A");
            Invoke(controller, "End", false);

            var run = NeonThursdayData.Find("ostachsen_kurier");
            Position(run.destination.SprintRoute);
            Check(NeonThursdayRuns.TryStart(run, car) && controller.IsActive, "Thursday sprint starts in class B below A");
            Invoke(controller, "End", false);
        }
        finally
        {
            NeonThursdayRuns.Abort();
            NeonLateShift.Cancel();
            NeonLateShift.QaUnlocked = previousQa;
            save.EndSession();
            typeof(NeonCitySprintController).GetField("gate", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(controller, null);
            UnityEngine.Object.DestroyImmediate(gate);
            UnityEngine.Object.DestroyImmediate(owner);
            NeonRaceLeaderboard.Restore(previousBoard);
            NeonMissionJournal.Restore(previousJournal);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }

        void Position(NeonCitySprintData.Route route)
        {
            route.At(0f, out var forward);
            owner.transform.SetPositionAndRotation(new Vector3(route.Staging.x, NeonDestinations.RoadY, route.Staging.y),
                Quaternion.LookRotation(new Vector3(forward.x, 0f, forward.y)));
            Physics.SyncTransforms();
        }
    }

    private static void Invoke(object owner, string name, params object[] arguments) =>
        owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, arguments);

    private static string Text(string resource) => Resources.Load<TextAsset>(resource).text;

    private static void Check(bool result, string detail)
    {
        if (!result) throw new InvalidOperationException(detail);
        Debug.Log("NEON CLASS RECOMMENDATIONS PASS · " + detail);
    }
}
