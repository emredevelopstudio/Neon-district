using System;
using System.Collections.Generic;
using UnityEngine;

// The journal belongs to the local verified save. A mission owns its step meanings,
// while saving, restart, checkpoint distance and the choice are shared mechanisms.
internal static class NeonMissionJournal
{
    [Serializable] internal sealed class Entry
    {
        public string id;
        public int step, choice, metres;
        public int routeVersion;
        public bool forkCleared;
        public string vehicle;
    }
    [Serializable] internal sealed class State
    {
        public List<Entry> missions = new List<Entry>();
        public bool introPending;
        public int introBmwStartMetres;
        public string introVehicleId;
        public NeonPrologueData.Phase prologue;
        public int prologueTutorial, prologuePlace;
        public int usedCarRotation;
        public long usedCarRefreshAt;
        public NeonLateShift.State lateShift;
    }
    internal readonly struct Objective
    {
        internal readonly string Title, Instruction;
        internal readonly Vector3? Target;

        internal Objective(string title, string instruction, Vector3? target = null)
        { Title = title; Instruction = instruction; Target = target; }
    }

    internal const string StarterVehicle = "bmw";
    internal const int IntroDriveMetres = 600;
    static State current = new State();
    internal static State Current => current;
    internal static State NewCareer(int bmwMetres) => new State
    { introPending = true, introBmwStartMetres = Math.Max(0, bmwMetres) };
    internal static string IntroVehicle => current.introVehicleId ?? StarterVehicle;

    internal static bool IntroDistanceReached(double bmwKilometres) =>
        bmwKilometres >= ((long)current.introBmwStartMetres + IntroDriveMetres) / 1000d;

    internal static void CompleteIntro()
    {
        if (!current.introPending) return;
        current.introPending = false;
        current.introBmwStartMetres = 0;
        NeonSaveSystem.RequestAutosave();
    }

    internal static Objective ActiveObjective(NeonWorldMap map, NeonNightRun nightRun)
    {
        if (NeonDealerTestDrive.Active is NeonDealerTestDrive drive) return drive.Objective();
        if (NeonCityPreview.Running) return NeonCityPreview.Objective();
        if (NeonPrologueData.Pending) return NeonPrologueData.Objective(NeonPrologue.ReadyToHandoff);
        if (NeonCustomerDeliveryController.Active is NeonCustomerDeliveryController delivery) return delivery.Objective();
        // Story 2026-12-03: the new city story replaces the night run and the journey once the first car is home.
        if (NeonCityStory.Running) return NeonCityStory.Objective();
        var thursday = NeonThursdayRuns.Objective();
        if (thursday.HasValue) return thursday.Value;
        var lateShift = NeonLateShift.Objective(map);
        if (lateShift.HasValue) return lateShift.Value;
        if (NeonSceneAwakens.Unlocked) return NeonSceneAwakens.ActiveObjective(map);
        if (current.introPending && Find(NeonNightRun.MissionId) == null && (nightRun == null || !nightRun.Tracking))
            return NeonFirstDrive.Objective;
        return NeonNightRun.DescribeObjective(nightRun);
    }
    internal static int StoryChapter(State journal)
    {
        if (journal == null) return 1;
        var night = Find(journal, NeonNightRun.MissionId);
        if (night?.step == NeonNightRun.CompletedStep) return NeonSceneAwakens.StoryChapter(journal);
        return journal.introPending && night == null ? 1 : 2;
    }

    internal static IEnumerable<string> DecisionResults(State journal)
    {
        var story = NeonJourneyData.Current;
        foreach (var decision in story.decisions)
        {
            var entry = Find(journal, decision.mission);
            if (entry?.choice == 1) yield return decision.first;
            if (entry?.choice == 2) yield return decision.second;
        }
        var favorite = Find(journal, "night-home")?.vehicle;
        if (!string.IsNullOrEmpty(favorite))
            yield return string.Format(story.favorite, VillaVehicleSelection.DisplayName(favorite));
        var departure = Find(journal, "night-drive")?.vehicle ?? Find(journal, "night-car")?.vehicle;
        if (!string.IsNullOrEmpty(departure))
            yield return string.Format(story.departureCar, VillaVehicleSelection.DisplayName(departure));
    }

    internal static Entry Find(string id) => Find(current, id);
    internal static Entry Find(State journal, string id)
    {
        if (journal?.missions == null) return null;
        foreach (var entry in journal.missions)
            if (entry.id == id) return entry;
        return null;
    }
    internal static void Restore(State saved)
    {
        if (!ReferenceEquals(current.lateShift, saved?.lateShift)) NeonLateShift.ClearTransmissions();
        current = saved ?? new State();
    }

    internal static State WithLateShift(State journal, NeonLateShift.State lateShift) => new State
    {
        missions = journal.missions,
        introPending = journal.introPending,
        introBmwStartMetres = journal.introBmwStartMetres,
        introVehicleId = journal.introVehicleId,
        prologue = journal.prologue,
        prologueTutorial = journal.prologueTutorial,
        prologuePlace = journal.prologuePlace,
        usedCarRotation = journal.usedCarRotation,
        usedCarRefreshAt = journal.usedCarRefreshAt,
        lateShift = lateShift
    };

    internal static bool SameProgress(State saved, State live) => saved != null &&
        JsonUtility.ToJson(WithLateShift(saved, NeonLateShift.WithoutInbox(saved.lateShift))) ==
        JsonUtility.ToJson(WithLateShift(live, NeonLateShift.WithoutInbox(live.lateShift)));
    internal static bool Valid(State state)
    {
        if (state == null) return true; // Saves up to v12 predate the journal.
        if (state.usedCarRotation < 0 || state.usedCarRefreshAt < 0) return false;
        if (state.missions == null || state.missions.Count > 128 || state.introBmwStartMetres < 0 || !NeonLateShift.Valid(state.lateShift)) return false;
        if (!string.IsNullOrEmpty(state.introVehicleId) && !NeonVehicleCalibration.TryForVehicle(state.introVehicleId, out _)) return false;
        if (!Enum.IsDefined(typeof(NeonPrologueData.Phase), state.prologue) ||
            (state.prologueTutorial & ~NeonPrologueData.TutorialMask) != 0 || state.prologuePlace is < 0 or > 2 ||
            state.prologue == NeonPrologueData.Phase.Handoff && state.prologuePlace == 0 ||
            state.prologuePlace != 0 && state.prologue is not (NeonPrologueData.Phase.Handoff or NeonPrologueData.Phase.Shopping) ||
            state.prologue != NeonPrologueData.Phase.None && (!state.introPending || state.introBmwStartMetres != 0 ||
            !string.IsNullOrEmpty(state.introVehicleId) || state.missions.Count != 0)) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in state.missions)
        {
            if (m == null || string.IsNullOrEmpty(m.id) || m.id.Length > 80 || !ids.Add(m.id) ||
                m.step < 1 || m.step > 255 || m.metres < 0 || m.metres > 100000 || m.choice < 0) return false;
            if (m.forkCleared && m.id != "night-drive") return false;
            if (m.id == NeonNightRun.MissionId && (m.step > 5 || m.choice > 2 || (m.step >= 3) != (m.choice != 0) ||
                (m.step != 1 && m.step != 3 && m.metres != 0))) return false;
            if (!NeonSceneAwakens.ValidJourneyEntry(m) || !NeonSceneAwakens.ValidEntry(m) || !NeonSceneAwakens.ValidEastGateEntry(m) || !NeonSceneAwakens.ValidSideCEntry(m)) return false;
        }
        return true;
    }
    internal static bool Checkpoint(string id, int step, int choice, int metres, int newRouteVersion = 0, string vehicle = null, bool repeat = false, bool forkCleared = false)
    {
        var old = Find(id);
        var retained = old;
        if (repeat && id == NeonSceneAwakens.RepeatJourneyId && old?.step == 2 && step == 1) old = null;
        if (old?.vehicle != null && vehicle != null && old.vehicle != vehicle) return false;
        if (step < 1 || step > (old?.step ?? 0) + 1 ||
            (old != null && (step < old.step || old.choice != 0 && old.choice != choice ||
            step == old.step && metres < old.metres))) return false;
        if (old != null && old.step == step && old.choice == choice && old.metres == metres && (!forkCleared || old.forkCleared)) return true;
        var next = WithLateShift(current, current.lateShift);
        next.missions = new List<Entry>(current.missions);
        if (retained != null) next.missions.Remove(retained);
        next.missions.Add(new Entry { id = id, step = step, choice = choice, metres = metres,
            forkCleared = forkCleared || old?.forkCleared == true, vehicle = vehicle ?? old?.vehicle, routeVersion = old?.routeVersion ?? newRouteVersion });
        return Valid(next) && NeonSaveSystem.Instance != null && NeonSaveSystem.Instance.CommitMission(next);
    }
}
