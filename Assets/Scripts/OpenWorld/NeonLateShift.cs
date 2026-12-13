using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif

internal static partial class NeonLateShift
{
    [Serializable] internal sealed class Message
    {
        public string speaker, text, reactionId;
        public bool unread;
    }

    [Serializable] internal sealed class State
    {
        public bool introduced;
        public bool finalEpilogueCompleted, hanaKeysReceived;
        public int rank;
        public string tracked;
        public List<string> invited = new List<string>();
        public List<string> defeated = new List<string>();
        public List<Message> messages = new List<Message>();
        public List<string> reactionIds = new List<string>();
        public NeonThursdayRuns.Progress thursday;
    }

    private sealed class Attempt
    {
        internal NeonMissionJournal.State journal;
        internal NeonLateShiftData.Rival rival;
        internal int laps;
        internal double total;
        internal bool pendingVictory;
        internal float retryAt;
    }

    private static Attempt attempt;
    private static float nextCheck;
    private static readonly NeonVenueCharacter venueCharacter = new NeonVenueCharacter();

    internal static bool HanaKeysPending(State state) =>
        Available && state?.defeated?.Contains("hana") == true && !state.hanaKeysReceived;

    internal static bool ReceiveHanaKeys()
    {
        var current = NeonMissionJournal.Current;
        if (!HanaKeysPending(current.lateShift) || NeonSaveSystem.Instance == null) return false;
        var next = JsonUtility.FromJson<State>(JsonUtility.ToJson(current.lateShift));
        next.hanaKeysReceived = true;
        return NeonSaveSystem.Instance.CommitMission(NeonMissionJournal.WithLateShift(current, next));
    }

    // Story 2026-12-03: the rival club ("die alte Spaetschicht") and with it the Thursday runs are taken out of the game.
    // The code stays dormant for editor checks (QaUnlocked); State still carries the phone inbox and old saves.
    internal static bool Available => QaUnlocked && NeonLateShiftData.Current != null;
    internal static bool EpilogueOpen => NeonSceneAwakens.ChapterNineComplete || QaUnlocked;
    internal static bool ChapterLocked(NeonLateShiftData.Rival rival) => rival != null && !QaUnlocked &&
        NeonMissionJournal.StoryChapter(NeonMissionJournal.Current) < rival.abKapitel;
    internal static State Saved => NeonMissionJournal.Current.lateShift;
    internal static bool IsRunning => attempt != null && attempt.journal == NeonMissionJournal.Current;
    internal static bool IsRunningType(string type) => IsRunning && attempt.rival.showdown.typ == type;
    internal static NeonLateShiftData.Rival Tracked => Available ? NeonLateShiftData.Find(Saved?.tracked) : null;
    internal static int Rank => CalculateRank(NeonMissionJournal.Current);
    internal static string RankName => NeonClubUnlocks.RankName(Rank);
    // The city story (since 2026-12-03) earns its ranks per step ("rank" in city_story.json); the old story's chapters
    // and a saved rank still count, so nobody loses a rank they had.
    internal static int CalculateRank(NeonMissionJournal.State journal) =>
        Math.Max(CalculateRank(journal?.lateShift?.rank ?? 0, NeonMissionJournal.StoryChapter(journal)), NeonCityStoryData.Rank(journal));
    // Without rival wins the story alone earns the club ranks (dealer cars, club parts): chapter five Stammfahrer,
    // chapter seven Schichtleiter, the finished story Legende. A rank saved by an older game is never taken away.
    internal static int CalculateRank(int stored, int chapter) =>
        Math.Max(stored, chapter >= NeonCareerOverview.Chapters ? 3 : chapter >= 7 ? 2 : chapter >= 5 ? 1 : 0);

#if UNITY_EDITOR
    internal static bool QaUnlocked { get; set; }
#else
    private const bool QaUnlocked = false;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        attempt = null; nextCheck = 0;
        venueCharacter.Clear();
        ClearTransmissions();
#if UNITY_EDITOR
        QaUnlocked = false;
#endif
    }

    internal static bool Valid(State state)
    {
        if (state == null) return true;
        if (state.rank < 0 || state.rank > 3 || (!string.IsNullOrEmpty(state.tracked) && !NeonLateShiftData.Key(state.tracked)) ||
            !IdsValid(state.invited) || !IdsValid(state.defeated) || state.messages == null || state.messages.Count > 512) return false;
        if ((state.reactionIds != null && !IdsValid(state.reactionIds, 512)) || !NeonThursdayRuns.Valid(state.thursday)) return false;
        var reactions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var msg in state.messages)
            if (msg == null || !NeonLateShiftData.Text(msg.speaker, 100) || !NeonLateShiftData.Text(msg.text) ||
                (!string.IsNullOrEmpty(msg.reactionId) && (!reactions.Add(msg.reactionId) ||
                state.reactionIds?.Contains(msg.reactionId) != true))) return false;
        return true;
    }

    private static bool IdsValid(List<string> ids, int maximum = 32)
    {
        if (ids == null || ids.Count > maximum) return false;
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ids) if (!NeonLateShiftData.Key(id) || !unique.Add(id)) return false;
        return true;
    }

    private static State EnsureState() => NeonMissionJournal.Current.lateShift ??= new State();

    internal static void LogStory(string speaker, string text)
    {
        if (NeonSaveSystem.LocalGarage == null || !NeonLateShiftData.Text(speaker, 100) || !NeonLateShiftData.Text(text)) return;
        if (Append(EnsureState(), speaker, text)) NeonSaveSystem.RequestAutosave();
    }

    internal static bool Append(State state, string speaker, string text)
    {
        if (state.messages.Exists(line => string.IsNullOrEmpty(line.reactionId) && line.speaker == speaker && line.text == text)) return false;
        AddMessage(state, new Message { speaker = speaker, text = text, unread = true });
        return true;
    }

    private static void Announce(string speaker, string text, string clipId)
    {
        LogStory(speaker, text);
        StoryTransmissions.Enqueue(new Transmission(new Message { speaker = speaker, text = text }, clipId));
    }

    internal static void Tick(PrototypeCarController car)
    {
        if (NeonSaveSystem.LocalGarage == null || car == null || NeonWorldLoading.IsLoading)
        { venueCharacter.Clear(); return; }
        ShowTrackedRival(car);
        if (attempt != null && !IsRunning) attempt = null;
        if (attempt?.pendingVictory == true && Time.unscaledTime >= attempt.retryAt) SettleVictory();
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .6f;
        if (Rank > (Saved?.rank ?? 0))
        {
            EnsureState().rank = Rank;
            NeonSaveSystem.RequestAutosave();
        }
        if (!Available || NeonSceneAwakens.HidesObjective || NeonPauseMenu.IsPaused || StoryRideActive(car)) return;
        var state = EnsureState();
        var book = NeonLateShiftData.Current;
        if (!state.introduced)
        {
            state.introduced = true;
            Announce(book.auftakt.sprecher, book.auftakt.text, "late_shift_niko_auftakt");
            return;
        }
        if (CurrentAlert != null || StoryTransmissions.Count > 0 || IsRunning) return;
        foreach (var rival in book.rivalen)
        {
            if (state.invited.Contains(rival.id) || !Ready(rival, car)) continue;
            state.invited.Add(rival.id);
            Announce(rival.name, rival.dialog.einladung, RivalClip(rival.id, "einladung"));
            return;
        }
    }

    private static void ShowTrackedRival(PrototypeCarController car)
    {
        var rival = IsRunning ? attempt.rival : Tracked;
        if (rival == null || Defeated(rival)) { venueCharacter.Clear(); return; }
        Vector3 centre = rival.gpsZiel.Position;
        if ((car.transform.position - centre).sqrMagnitude > 75 * 75 || NeonSaveSystem.Instance == null)
        { venueCharacter.Clear(); return; }
        var entry = NeonCharacterRegistry.Find(rival.id);
        if (entry == null) return;
        Vector3 direction = Vector3.ProjectOnPlane(-entry.venueOffset, Vector3.up);
        var heading = direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : Quaternion.identity;
        venueCharacter.Show(entry.id, centre + entry.venueOffset, heading, NeonSaveSystem.Instance.transform);
    }

    // Rivals call between the chapters, not while the crew drives ahead of you.
    private static bool StoryRideActive(PrototypeCarController car) =>
        car.GetComponent<NeonSceneAwakens>()?.Tracking == true || car.GetComponent<NeonNightRun>()?.Tracking == true;

    internal static bool Defeated(NeonLateShiftData.Rival rival) => rival != null && Saved?.defeated.Contains(rival.id) == true;
    internal static bool Ready(NeonLateShiftData.Rival rival, PrototypeCarController car)
    {
        if (!Available || rival == null || Defeated(rival) || ChapterLocked(rival)) return false;
#if UNITY_EDITOR
        // During QA, bypass the four independent requirements. The final
        // remains gated by the actual four wins.
        if (QaUnlocked && Array.Find(rival.aufgaben, task => task.typ == "rivalWins") == null) return true;
#endif
        return Array.TrueForAll(rival.aufgaben, task => Meets(task, car));
    }

    internal static bool Meets(NeonLateShiftData.Requirement task, PrototypeCarController car)
    {
        var drift = NeonRaceLeaderboard.HarborDrift;
        return task.typ switch
        {
            "driftScore" => drift.HighScore >= task.zielwert,
            "driftClean" => drift.CleanRuns >= task.zielwert,
            "driftRecord" => (drift.HighScore > 0 ? 1 : 0) >= task.zielwert,
            "courseFinish" => NeonRaceLeaderboard.HasLocalResult(task.referenz, task.zielwert),
            "courseBest" => NeonRaceLeaderboard.HasLocalResult(task.referenz, task.zielwert),
            "courseTime" => HasTime(task),
            "citySprintMedal" => HasCitySprintMedal(task.zielwert),
            "performanceStage" => PerformanceStage(NeonTuningProfile.ReadSavedLevels(
                car != null ? car.GetComponent<VillaVehicleSelection>()?.ActiveVehicleId ?? "bmw" : "bmw")) >= task.zielwert,
            "distanceKm" => Distance(car) >= task.zielwert,
            "rivalWins" => Array.FindAll(task.rivalen, id => Saved?.defeated.Contains(id) == true).Length >= task.zielwert,
            _ => false
        };
    }

    private static bool HasTime(NeonLateShiftData.Requirement task)
    {
        int ms = NeonRaceLeaderboard.LocalBest(task.referenz);
        return ms > 0 && ms <= task.zielwert;
    }

    private static bool HasCitySprintMedal(int minimum)
    {
        var routes = NeonCitySprintData.Current?.routes;
        return routes != null && Array.Exists(routes,
            route => (NeonRaceLeaderboard.CitySprintBest(route.id)?.bestMedal ?? 0) >= minimum);
    }

    private static int PerformanceStage(int[] levels)
    {
        int stage = 0;
        for (int i = 0; i < levels.Length; i++)
        {
            if (NeonWorkshopCatalog.Contains(i)) stage = Math.Max(stage, NeonWorkshopCatalog.Stage(levels, i));
            else if (NeonTuningProfile.IsEngineCategory(i) || i >= 19 && i <= 23) stage = Math.Max(stage, levels[i]);
        }
        return stage;
    }

    private static double Distance(PrototypeCarController car)
    {
        var garage = NeonSaveSystem.LocalGarage;
        if (garage == null) return 0;
        var odometer = car != null ? car.GetComponent<NeonVehicleOdometer>() : null;
        double km = 0;
        foreach (string id in garage.OwnedVehicleIds)
            km += odometer != null ? odometer.KilometresFor(id) : PlayerPrefs.GetInt(NeonVehicleOdometer.KeyPrefix + id, 0) / 1000d;
        return km;
    }

    internal static bool Track(NeonLateShiftData.Rival rival, NeonWorldMap map)
    {
        if (!Available || rival == null || map == null) return false;
        EnsureState().tracked = rival.id;
        map.SetLateShiftWaypoint(rival.gpsZiel.Position);
        return true;
    }

    internal static NeonMissionJournal.Objective? Objective(NeonWorldMap map)
    {
        if (!Available) return null;
        if (IsRunning)
        {
            var showdown = attempt.rival.showdown;
            string instruction = attempt.rival.ShowdownLabel;
            if (showdown.typ == "ring" || showdown.typ == "suzuka") instruction += $" · {attempt.laps}/{showdown.runden}";
            return new NeonMissionJournal.Objective(attempt.rival.revier, instruction);
        }
        var target = Tracked;
        if (target == null || Defeated(target) || map != null && (!map.HasWaypoint || !IsRivalWaypoint(target, map.Waypoint))) return null;
        return new NeonMissionJournal.Objective(NeonLateShiftData.Current.titel, target.name + " · " + target.revier, target.gpsZiel.Position);
    }

    internal static NeonMissionJournal.Objective? EpilogueMilestone()
    {
        var book = NeonLateShiftData.Current;
        if (!Available || Saved?.introduced != true || Array.TrueForAll(book.rivalen, Defeated)) return null;
        return new NeonMissionJournal.Objective(book.titel, book.hinweis);
    }

    internal static bool AtVenue(NeonLateShiftData.Rival rival, PrototypeCarController car)
    {
        if (car == null || rival == null) return false;
        if (rival.showdown.typ == "drift") return NeonDriftZoneController.Contains(car.transform.position);
        Vector3 offset = car.transform.position - rival.gpsZiel.Position;
        return offset.x * offset.x + offset.z * offset.z <= rival.gpsZiel.radius * rival.gpsZiel.radius && Mathf.Abs(offset.y) < 12f;
    }

    internal static bool TryStart(NeonLateShiftData.Rival rival, PrototypeCarController car, bool inRaceMenu = false)
    {
        if (IsRunning || NeonThursdayRuns.IsRunning || !Ready(rival, car) || car == null || (!inRaceMenu && (!AtVenue(rival, car) || car.SpeedKmh >= 4f)) ||
            car.GetComponent<GarageFirstPerson>()?.IsOnFoot == true || NeonSaveSystem.LocalGarage == null) return false;
        attempt = new Attempt { rival = rival, journal = NeonMissionJournal.Current };
        string vehicle = car.GetComponent<VillaVehicleSelection>()?.ActiveVehicleId ?? "bmw";
        bool started = rival.showdown.typ switch
        {
            "drift" => car.GetComponent<NeonDriftZoneController>()?.StartLateShift(rival.showdown.dauerSekunden) == true,
            "ridge" => car.GetComponent<NeonRidgeSession>()?.StartLateShift(vehicle, rival.showdown.runden, inRaceMenu) == true,
            "sprint" => car.GetComponent<NeonCitySprintController>()?.StartRoute(rival.gpsZiel.SprintRoute, true) == true,
            "ring" => car.GetComponent<NeonRingSession>()?.StartLateShift(vehicle, inRaceMenu) == true,
            "suzuka" => UnityEngine.Object.FindAnyObjectByType<NeonSuzukaLapTimer>()?.StartLateShift(vehicle, inRaceMenu) == true,
            _ => false
        };
        if (!started) { attempt = null; return false; }
        Announce(rival.name, rival.dialog.herausforderung, RivalClip(rival.id, "herausforderung"));
        return true;
    }

    internal static void Lap(string type, double seconds, bool invalid)
    {
        NeonThursdayRuns.Lap(type, seconds, invalid);
        if (!IsRunningType(type) || attempt.pendingVictory) return;
        if (invalid) { Finish(type, 0, false); return; }
        if (!double.IsFinite(seconds) || seconds <= 0) return;
        attempt.total += seconds * 1000d;
        if (++attempt.laps >= attempt.rival.showdown.runden) Finish(type, attempt.total, true);
    }

    internal static void Finish(string type, double result, bool valid)
    {
        NeonThursdayRuns.Finish(type, result, valid);
        if (!IsRunningType(type) || attempt.pendingVictory) return;
        var rival = attempt.rival;
        if (valid && rival.showdown.MeetsTarget(result))
        {
            attempt.pendingVictory = true;
            SettleVictory();
        }
        else
        {
            attempt = null;
            Announce(rival.name, rival.dialog.niederlage, RivalClip(rival.id, "niederlage"));
        }
    }

    private static void SettleVictory()
    {
        var rival = attempt.rival;
        attempt.retryAt = Time.unscaledTime + 3f;
        bool clearTrackedRoute = Saved?.tracked == rival.id;
        if (NeonSaveSystem.Instance == null || !NeonSaveSystem.Instance.AwardLateShift(rival)) return;
        attempt = null;
        if (clearTrackedRoute)
        {
            var map = UnityEngine.Object.FindAnyObjectByType<NeonWorldMap>();
            if (map != null && map.HasWaypoint && IsRivalWaypoint(rival, map.Waypoint)) map.ClearWaypoint();
        }
        Announce(rival.name, rival.dialog.sieg, RivalClip(rival.id, "sieg"));
    }

    internal static bool IsRivalWaypoint(NeonLateShiftData.Rival rival, Vector2 point)
    {
        Vector3 target = rival.gpsZiel.Position;
        return (point - new Vector2(target.x, target.z)).sqrMagnitude <= 2f;
    }

    internal static void Cancel()
    {
        if (IsRunning) Finish(attempt.rival.showdown.typ, 0, false);
    }

    internal static State PrepareVictory(State old, NeonLateShiftData.Rival rival)
    {
        if (old?.defeated.Contains(rival.id) == true) return null;
        var next = old == null ? new State() : JsonUtility.FromJson<State>(JsonUtility.ToJson(old));
        next.defeated.Add(rival.id);
        if (next.tracked == rival.id) next.tracked = null;
        next.rank = Math.Max(next.rank, rival.belohnung.rang);
        var book = NeonLateShiftData.Current;
        if (next.defeated.Count >= book.schichtleiterAbSiegen) next.rank = Math.Max(next.rank, 2);
        else if (next.defeated.Count >= book.stammfahrerAbSiegen) next.rank = Math.Max(next.rank, 1);
        Append(next, rival.name, rival.dialog.sieg);
        return next;
    }
}
