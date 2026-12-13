using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonThursdayRuns
{
    [Serializable] internal sealed class Result
    {
        public string id;
        public int count, best;
    }

    [Serializable] internal sealed class Progress
    {
        public int receipt;
        public List<Result> results = new List<Result>();

        internal bool Record(NeonThursdayData.Run run, int sequence, int value, int heat, out Result result)
        {
            result = null;
            if (run == null || receipt == int.MaxValue || sequence != receipt + 1 || !run.Meets(value, heat)) return false;
            result = results.Find(row => row.id == run.id);
            if (result == null)
            {
                if (results.Count == 128) return false;
                results.Add(result = new Result { id = run.id, best = value });
            }
            result.count++;
            result.best = run.IsDrift ? Math.Max(result.best, value) : Math.Min(result.best, value);
            receipt = sequence;
            return true;
        }
    }

    private sealed class Attempt
    {
        internal NeonMissionJournal.State journal;
        internal NeonThursdayData.Run run;
        internal int receipt, laps, value, heat;
        internal double milliseconds;
        internal bool pending;
        internal float retryAt;
    }

    private static Attempt attempt;
    private static string feedback;
    private static NeonMissionJournal.State feedbackJournal;

    // The Thursday tradition starts at the end of chapter eight, so these runs stay in the epilogue.
    internal static bool Available => NeonLateShift.Available && NeonLateShift.EpilogueOpen && NeonThursdayData.Current != null;
    private static Progress Saved => NeonLateShift.Saved?.thursday;
    internal static Result Stats(string id) => Saved?.results.Find(row => row.id == id);
    internal static NeonThursdayData.Run Active => attempt != null && attempt.journal == NeonMissionJournal.Current ? attempt.run : null;
    internal static bool IsRunning => Active != null;
    internal static bool IsRunningType(string type) => Active?.type == type;
    internal static bool IsPending => IsRunning && attempt.pending;
    internal static string Feedback => feedbackJournal == NeonMissionJournal.Current ? feedback : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { attempt = null; feedback = null; feedbackJournal = null; }

    internal static bool Valid(Progress state)
    {
        if (state == null) return true;
        if (state.receipt < 0 || state.results == null || state.results.Count > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        long count = 0;
        foreach (var result in state.results)
        {
            if (result == null || !NeonLateShiftData.Key(result.id) || !ids.Add(result.id) || result.count < 1 ||
                result.best is < 1 or > 86400000) return false;
            count += result.count;
        }
        return count == state.receipt;
    }

    internal static bool AtVenue(NeonThursdayData.Run run, PrototypeCarController car)
    {
        if (run == null || car == null) return false;
        if (run.IsDrift) return NeonDriftZoneController.Contains(car.transform.position);
        Vector3 offset = car.transform.position - run.destination.Position;
        return Mathf.Abs(offset.y) < 12f && offset.x * offset.x + offset.z * offset.z <= run.destination.radius * run.destination.radius;
    }

    internal static bool CanStart(NeonThursdayData.Run run, PrototypeCarController car, bool inRaceMenu = false)
    {
        if (!Available || IsRunning || NeonLateShift.IsRunning || NeonSaveSystem.LocalGarage == null ||
            run == null || car == null || NeonWorldLoading.IsLoading || NeonWorldMap.TransitionActive ||
            NeonSaveSystem.PositionRestoreActive || (Saved?.receipt ?? 0) == int.MaxValue) return false;
        if (inRaceMenu) return run.type switch
        {
            "ridge" => car.GetComponent<NeonRidgeSession>()?.MenuOpen == true,
            "ring" => car.GetComponent<NeonRingSession>()?.MenuOpen == true,
            "suzuka" => UnityEngine.Object.FindAnyObjectByType<NeonSuzukaLapTimer>()?.RaceMenuOpen == true,
            _ => false
        };
        return AtVenue(run, car) && car.SpeedKmh < 3f && car.GetComponent<GarageFirstPerson>()?.IsOnFoot != true &&
            car.GetComponent<VillaGarageTransition>()?.InVilla != true && car.GetComponent<VehicleTuning>()?.ShopOpen != true &&
            car.GetComponent<VillaVehicleSelection>()?.RaceSelectionActive != true &&
            car.GetComponent<NeonRidgeSession>()?.SessionActive != true && car.GetComponent<NeonRingSession>()?.SessionActive != true &&
            car.GetComponent<NeonCitySprintController>()?.IsActive != true && car.GetComponent<NeonDriftZoneController>()?.TimedRunActive != true &&
            UnityEngine.Object.FindAnyObjectByType<NeonSuzukaLapTimer>()?.DroneBlocked != true;
    }

    internal static bool TryStart(NeonThursdayData.Run run, PrototypeCarController car, bool inRaceMenu = false)
    {
        if (!CanStart(run, car, inRaceMenu) || NeonPauseMenu.IsPaused) return false;
        attempt = new Attempt { run = run, journal = NeonMissionJournal.Current, receipt = (Saved?.receipt ?? 0) + 1 };
        string vehicle = car.GetComponent<VillaVehicleSelection>()?.ActiveVehicleId ?? "bmw";
        bool started = run.type switch
        {
            "drift" => car.GetComponent<NeonDriftZoneController>()?.StartLateShift(run.seconds) == true,
            "sprint" => car.GetComponent<NeonCitySprintController>()?.StartRoute(run.destination.SprintRoute, true) == true,
            "ridge" => car.GetComponent<NeonRidgeSession>()?.StartLateShift(vehicle, run.laps, inRaceMenu) == true,
            "ring" => car.GetComponent<NeonRingSession>()?.StartLateShift(vehicle, inRaceMenu) == true,
            "suzuka" => UnityEngine.Object.FindAnyObjectByType<NeonSuzukaLapTimer>()?.StartLateShift(vehicle, inRaceMenu) == true,
            _ => false
        };
        if (!started) attempt = null;
        SetFeedback(started ? null : "Startplatz prüfen und den Wagen in Fahrtrichtung ausrichten.");
        return started;
    }

    internal static bool Track(NeonThursdayData.Run run, NeonWorldMap map)
    {
        if (!Available || run == null || map == null) return false;
        map.SetLateShiftWaypoint(run.destination.Position);
        return true;
    }

    internal static NeonMissionJournal.Objective? Objective()
    {
        var run = Active;
        if (run == null) return null;
        string goal = IsPending ? "Ergebnis wird gespeichert" : run.Target;
        if (!IsPending && (run.type == "ring" || run.type == "suzuka")) goal += $" · {attempt.laps}/{run.laps}";
        return new NeonMissionJournal.Objective(run.title, goal);
    }

    internal static void Lap(string type, double seconds, bool invalid)
    {
        if (!IsRunningType(type) || IsPending) return;
        if (invalid) { Finish(type, 0, false); return; }
        if (!double.IsFinite(seconds) || seconds <= 0d) return;
        attempt.milliseconds += seconds * 1000d;
        if (++attempt.laps == attempt.run.laps) Finish(type, attempt.milliseconds, true);
    }

    internal static void Finish(string type, double result, bool valid)
    {
        if (!IsRunningType(type) || IsPending) return;
        int heat = NeonSaveSystem.LocalGarage?.NightHeat.level ?? 0;
        int value = double.IsFinite(result) && result is > 0 and <= 86400000 ? (int)Math.Round(result) : 0;
        if (!valid || !attempt.run.Meets(value, heat)) { Cancel("Lauf beendet · Ziel nicht erreicht"); return; }
        attempt.value = value;
        attempt.heat = heat;
        attempt.pending = true;
        Settle();
    }

    internal static void Tick()
    {
        if (IsPending && Time.unscaledTime >= attempt.retryAt) Settle();
    }

    private static void Settle()
    {
        attempt.retryAt = Time.unscaledTime + 2f;
        var save = NeonSaveSystem.Instance;
        if (save == null || !save.AwardThursdayRun(attempt.run, attempt.receipt, attempt.value, attempt.heat, out int credits)) return;
        Cancel($"{attempt.run.title} · +{credits:N0} Cr");
    }

    internal static void Abort() { if (IsRunning && !IsPending) Cancel("Donnerstagsfahrt abgebrochen"); }
    private static void Cancel(string text) { attempt = null; SetFeedback(text); }
    private static void SetFeedback(string text) { feedback = text; feedbackJournal = NeonMissionJournal.Current; }
}
