using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonThursdayData
{
    internal const string ResourcePath = "StoryData/thursday_runs";

    [Serializable] internal sealed class Book { public int version; public Run[] runs; }

    [Serializable] internal sealed class Run
    {
        public string id, title, speaker, type, description, confirmation, recommendedClass;
        public NeonLateShiftData.Destination destination;
        public int target, laps, seconds, minimumHeat, credits;
        internal bool IsDrift => type == "drift";
        internal bool Meets(int value, int heat) => heat >= minimumHeat && value > 0 &&
            (IsDrift ? value >= target && value <= NeonDriftScore.MaximumScore : value < target);
        internal string Format(int value) => IsDrift ? $"{value:N0} Pkt." : NeonRaceLeaderboard.Time(value);
        internal string Target => IsDrift ? $"{seconds} s · mindestens {Format(target)}" :
            (laps > 0 ? $"{laps} Runden · " : "") + $"unter {Format(target)}" +
            (minimumHeat > 0 ? $" · Zielankunft ab Heat {minimumHeat}" : "");
    }

    private static bool loaded;
    private static Book current;
    internal static Book Current
    {
        get
        {
            if (loaded) return current;
            loaded = true;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || !TryLoad(asset.text, out current)) Debug.LogWarning("Ungültiger Donnerstagsfahrten-Katalog.");
            return current;
        }
    }

    internal static Run Find(string id) => Current == null ? null : Array.Find(Current.runs, run => run.id == id);

    internal static bool TryLoad(string json, out Book result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (candidate == null || candidate.version != 1 || candidate.runs == null ||
            candidate.runs.Length == 0 || candidate.runs.Length > 24) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var run in candidate.runs)
        {
            if (run == null || !NeonLateShiftData.Key(run.id) || !ids.Add(run.id) ||
                !NeonLateShiftData.Text(run.title, 80) || !NeonLateShiftData.Text(run.description, 400) ||
                !NeonLateShiftData.Text(run.confirmation, 260) ||
                run.speaker is not ("Niko" or "Mira" or "Leyla" or "Martin" or "Jona") ||
                run.credits <= 0 || run.credits > 1000000 || !ValidGoal(run)) return false;
            run.recommendedClass = NeonVehicleClassRecommendation.OptionalClass(run.recommendedClass);
        }
        result = candidate;
        return true;
    }

    private static bool ValidGoal(Run run)
    {
        var gps = run.destination;
        if (gps == null || !float.IsFinite(gps.radius) || gps.radius is < 10f or > 160f || run.target <= 0) return false;
        if (run.IsDrift) return gps.anker == "harbor" && run.seconds == 90 && run.laps == 0 && run.minimumHeat == 0 &&
            run.target >= NeonDriftScore.MedalTarget(NeonDriftMedal.Gold) && run.target <= NeonDriftScore.MaximumScore;
        if (run.seconds != 0 || run.target > 86400000) return false;
        if (run.type == "sprint") return gps.SprintRoute != null && run.laps == 0 && run.minimumHeat is >= 1 and <= 3 &&
            run.target >= 15000 && run.target <= 180000;
        if (gps.anker != run.type || run.minimumHeat != 0 || run.target < 60000) return false;
        return run.type switch
        {
            "ridge" => NeonRidgeTiming.SupportsTimedRace(run.laps),
            "ring" or "suzuka" => run.laps is >= 1 and <= 10,
            _ => false
        };
    }
}
