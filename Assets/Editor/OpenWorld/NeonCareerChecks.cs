#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Cover = NeonCareerHud.Cover;
using Clock = NeonCareerHud.TrackClock;
using Level = NeonCareerHud.EventLevel;
using Panel = NeonCareerHud.EventPanel;

public static class NeonCareerChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run with -batchmode -neon-ui-isolated.");
        CheckTips();
        CheckLayout();
        CheckSave();
        Debug.Log("NEON CAREER PASS");
    }

    private static void CheckTips()
    {
        var asset = Resources.Load<TextAsset>(NeonCareerMilestones.ResourcePath);
        Check(asset != null && NeonCareerMilestones.TryLoad(asset.text, out var book) && book.tips.Length == 5, "five valid optional tips");
        Check(!NeonCareerMilestones.TryLoad(asset.text.Replace("career_ridge", "career_workshop"), out _) &&
            !NeonCareerMilestones.TryLoad(asset.text.Replace("\"throughChapter\":8", "\"throughChapter\":9"), out _) &&
            !NeonCareerMilestones.TryLoad(asset.text.Replace("\"fromChapter\":7", "\"fromChapter\":8").Replace("\"throughChapter\":8", "\"throughChapter\":7"), out _) &&
            !NeonCareerMilestones.TryLoad("{", out _), "duplicate IDs and invalid chapter ranges or JSON are rejected");
        var journal = NeonMissionJournal.NewCareer(0);
        Check(NeonCareerMilestones.Deliver(journal) == 0 && journal.lateShift == null, "fresh chapter one gets no tip");
        journal.introPending = false;
        Check(NeonCareerMilestones.Deliver(journal) == 1 && NeonCareerMilestones.Deliver(journal) == 0 &&
            journal.lateShift.reactionIds[0] == "career_workshop", "returning to chapter two does not duplicate the workshop tip");
        journal.missions.Add(Entry(NeonNightRun.MissionId, 5, 2));
        Check(NeonMissionJournal.StoryChapter(journal) == 3 && NeonCareerMilestones.Deliver(journal) == 1, "chapter three earns the Ridge tip");
        AddChapterThree(journal);
        Check(NeonMissionJournal.StoryChapter(journal) == 4 && NeonCareerMilestones.Deliver(journal) == 1, "chapter four earns the property tip");
        AddChapterFour(journal);
        Check(NeonMissionJournal.StoryChapter(journal) == 5 && NeonCareerMilestones.Deliver(journal) == 1, "chapter five earns the city and drift tip");
        AppendJourney(journal, 0, 3);
        Check(NeonMissionJournal.StoryChapter(journal) == 6 && NeonCareerMilestones.Deliver(journal) == 0, "five and six share one tip");
        AppendJourney(journal, 3, 6);
        Check(NeonMissionJournal.StoryChapter(journal) == 7 && NeonCareerMilestones.Deliver(journal) == 1, "chapter seven earns the final preparation tip");
        AppendJourney(journal, 6, 9);
        Check(NeonMissionJournal.StoryChapter(journal) == 8 && NeonCareerMilestones.Deliver(journal) == 0, "seven and eight share one tip");
        AppendJourney(journal, 9, Journey.Length);
        Check(NeonMissionJournal.StoryChapter(journal) == 9 && NeonCareerMilestones.Deliver(journal) == 0 &&
            journal.lateShift.messages.Count == 5 && NeonMissionJournal.Valid(journal), "epilogue adds no tips and the story checkpoint data remains valid");
    }

    private static void CheckLayout()
    {
        var sizes = new[] { new Rect(0, 0, 1920, 1080), new Rect(31, 15, 1210, 690), new Rect(0, 0, 640, 360), new Rect(11, 19, 338, 591) };
        foreach (var safe in sizes)
        {
            float height = safe.yMax + 8f;
            var bounds = new Rect(safe.x, height - safe.yMax, safe.width, safe.height);
            var normal = NeonCareerHud.Plan(safe, height, Cover.None, Clock.None, Level.Hint, Level.None);
            var sprint = NeonCareerHud.Plan(safe, height, Cover.None, Clock.None, Level.Result, Level.Running);
            var drift = NeonCareerHud.Plan(safe, height, Cover.None, Clock.None, Level.Running, Level.Result, 66f);
            Check(!normal.Compact && sprint.Compact && sprint.Panel == Panel.Sprint && drift.Compact && drift.Panel == Panel.Drift,
                "active event takes priority over a hint or result and compacts the objective " + safe.size);
            foreach (var layout in new[] { normal, sprint, drift })
            {
                Check(Inside(bounds, layout.Objective) && Inside(bounds, layout.Heat) && Inside(bounds, layout.Event) &&
                    !layout.Objective.Overlaps(layout.Heat) && !layout.Objective.Overlaps(layout.Event) && !layout.Heat.Overlaps(layout.Event),
                    "HUD slots stay inside safe area with no collision " + safe.size);
            }
            Check(drift.Objective.yMin > bounds.yMin + 66f && drift.Event.yMin > bounds.yMin + 66f,
                "mandatory contextual caption keeps its own space " + safe.size);
            var shortTrial = NeonCareerHud.Plan(safe, height, Cover.None, Clock.ShortTrial, Level.Hint, Level.None);
            float s = Mathf.Clamp(height / 720f, .8f, 1.5f);
            var timer = new Rect(safe.xMax - 264f * s, 14f * s, 250f * s, 131f * s);
            Check(shortTrial.Compact && !shortTrial.Objective.Overlaps(timer) && !shortTrial.Heat.Overlaps(timer) &&
                !shortTrial.Event.Overlaps(timer), "short trial retains space for the existing timer " + safe.size);
            var circuit = NeonCareerHud.Plan(safe, height, Cover.None, Clock.Circuit, Level.Result, Level.Result);
            Check(circuit.Visible && circuit.Compact && !circuit.HeatVisible && circuit.Panel == Panel.None && Inside(bounds, circuit.Objective),
                "legal circuits only show the compact career banner " + safe.size);
        }
        foreach (Cover cover in Enum.GetValues(typeof(Cover)))
        {
            if (cover == Cover.None) continue;
            var hidden = NeonCareerHud.Plan(sizes[0], 1080, cover, Clock.None, Level.Running, Level.Running);
            Check(!hidden.Visible && !hidden.HeatVisible && hidden.Panel == Panel.None, "all driving overlays hide for " + cover);
        }
    }

    private static bool Inside(Rect outer, Rect inner) => inner.xMin >= outer.xMin && inner.xMax <= outer.xMax &&
        inner.yMin >= outer.yMin && inner.yMax <= outer.yMax;

    private static void CheckSave()
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        string previousPath = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "Career", Guid.NewGuid().ToString("N"), "save.json"));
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
            owner = new GameObject("Isolated career and HUD check");
            owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            owner.GetComponent<Rigidbody>().isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            save = owner.AddComponent<NeonSaveSystem>();
            typeof(NeonSaveSystem).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(save, null);
            Check(save.TryStartLegacyQaGame(out string reason), "new save " + reason);
            LoadOwnership(garage);
            save.BeginSession();
            var overview = NeonCareerOverview.Capture();
            Check(overview.Chapter == 1 && overview.Percent == 0 && overview.Homes == 0 && overview.Rank == 0 &&
                overview.RecommendedClass.Label == "B", "fresh career is chapter one, zero percent and class B");

            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", path, true);
            Check(save.TryLoad(out reason), "Martin fixture reload " + reason);
            LoadOwnership(garage);
            overview = NeonCareerOverview.Capture();
            Check(overview.Chapter == 3 && overview.StoryCompleted == 2 && overview.Homes == 1 && overview.Percent == 20 &&
                overview.RecommendedClass.Label == "B" &&
                NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"), "Martin is chapter three with two completed chapters and legacy Sa Cala");
            var beforeTip = NeonMissionJournal.WithLateShift(NeonMissionJournal.Current, null);
            NeonCareerMilestones.Tick();
            Check(NeonMissionJournal.SameProgress(beforeTip, NeonMissionJournal.Current) && NeonLateShift.UnreadCount == 1 &&
                NeonLateShift.Saved.reactionIds.Contains("career_ridge") && !NeonLateShift.HasTransmissions, "loaded Martin receives his current optional tip without a radio interruption");
            Check(NeonMissionJournal.Checkpoint("scene-place", 1, 0, 0) && save.TryLoad(out reason), "next mandatory chapter-three checkpoint saves normally " + reason);
            LoadOwnership(garage);
            NeonCareerMilestones.Tick();
            Check(NeonLateShift.Saved.reactionIds.Count == 1 && NeonLateShift.UnreadCount == 1 &&
                NeonMissionJournal.Find("scene-place")?.step == 1, "reload preserves both tip receipt and mandatory checkpoint exactly once");

            var complete = CompleteCareer();
            var scores = NeonRaceLeaderboard.Capture();
            scores.citySprints = new NeonCitySprintProgress();
            foreach (var route in NeonCitySprintData.Current.routes)
                Check(scores.citySprints.Record(Guid.NewGuid().ToString("N"), route, (int)(route.gold.seconds * 1000), out int medal) && medal == 3,
                    "real sprint Gold saved for " + route.id);
            Check(scores.harborDrift.TryRecord(Guid.NewGuid().ToString("N"), 16000, true, out _), "real drift Gold saved");
            NeonRaceLeaderboard.Restore(scores);
            NeonVillaGarageStorage.SetOwned(NeonMeditationVilla.PropertyId, true);
            NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
            Check(NeonMissionJournal.Valid(complete) && save.CommitMission(complete) && save.TryLoad(out reason), "full career verifies and reloads " + reason);
            overview = NeonCareerOverview.Capture();
            Check(overview.Epilogue && overview.RecommendedClass.Label == "S1–S2" && overview.Percent == 100 &&
                overview.SprintBronze == 3 && overview.SprintGold == 3 && overview.Drift.HighScore == 16000 && overview.Homes == 2 && overview.Rank == 3,
                "all four saved categories produce 100 percent and the finished story gives legend rank");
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

    private static readonly (string id, int steps, int choice, string vehicle)[] Journey =
    {
        ("night-names", 4, 0, null), ("night-tail", 3, 0, null), ("night-invites", 2, 1, null),
        ("night-ridge", 3, 1, null), ("night-help", 4, 0, null), ("night-home", 1, 0, "bmw"),
        ("night-map", 2, 0, null), ("night-rehearsal", 2, 0, null), ("night-lookout", 2, 0, null),
        ("night-evening", 2, 0, null), ("night-car", 1, 0, "bmw"), ("night-signal", 2, 0, null),
        ("night-drive", 2, 0, "bmw"), ("night-tape", 2, 0, null), ("night-tradition", 1, 0, null)
    };

    private static NeonMissionJournal.State CompleteCareer()
    {
        var complete = new NeonMissionJournal.State { lateShift = new NeonLateShift.State { rank = 3, thursday = new NeonThursdayRuns.Progress() } };
        complete.missions.Add(Entry(NeonNightRun.MissionId, 5, 2));
        AddChapterThree(complete);
        AddChapterFour(complete);
        AppendJourney(complete, 0, Journey.Length);
        foreach (var rival in NeonLateShiftData.Current.rivalen) complete.lateShift.defeated.Add(rival.id);
        foreach (var run in NeonThursdayData.Current.runs)
            Check(complete.lateShift.thursday.Record(run, complete.lateShift.thursday.receipt + 1,
                run.IsDrift ? run.target : run.target - 1, run.minimumHeat, out _), "real Thursday result for " + run.id);
        return complete;
    }

    private static void AddChapterThree(NeonMissionJournal.State journal)
    {
        journal.missions.Add(Entry("scene-place", 3));
        journal.missions.Add(Entry("scene-traces", 3));
        journal.missions.Add(Entry("scene-respect", 3, 1));
    }

    private static void AddChapterFour(NeonMissionJournal.State journal)
    {
        journal.missions.Add(Entry(NeonSceneAwakens.EastGateMissionId, 3, 1));
        journal.missions.Add(Entry(NeonSceneAwakens.SideCMissionId, 3, 1, 1));
    }

    private static void AppendJourney(NeonMissionJournal.State journal, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            var row = Journey[i];
            journal.missions.Add(Entry(row.id, row.steps, row.choice, 1, row.vehicle));
        }
    }

    private static NeonMissionJournal.Entry Entry(string id, int step, int choice = 0, int version = 0, string vehicle = null) =>
        new NeonMissionJournal.Entry { id = id, step = step, choice = choice, routeVersion = version, vehicle = vehicle };

    private static void LoadOwnership(GarageVehicleCollection garage) => typeof(GarageVehicleCollection)
        .GetMethod("LoadOwnership", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(garage, null);

    private static void Check(bool condition, string text)
    {
        if (!condition) throw new InvalidOperationException(text);
        Debug.Log("NEON CAREER PASS · " + text);
    }
}
#endif
