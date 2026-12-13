using System;
using System.Collections.Generic;

[Serializable] internal sealed class NeonCitySprintProgress
{
    [Serializable] internal sealed class Result
    {
        public string route;
        public int bestMilliseconds, bestMedal;
    }
    public string lastRun;
    public List<Result> results = new List<Result>();

    internal static bool Valid(NeonCitySprintProgress progress)
    {
        if (progress == null) return true;
        if ((!string.IsNullOrEmpty(progress.lastRun) && !ValidRun(progress.lastRun)) ||
            progress.results == null || progress.results.Count > 64) return false;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var result in progress.results)
            if (result == null || !NeonLateShiftData.Key(result.route) || !keys.Add(result.route) ||
                result.bestMilliseconds < 1 || result.bestMilliseconds > 3600000 || result.bestMedal < 0 ||
                result.bestMedal > 3) return false;
        return true;
    }

    internal bool Record(string run, NeonCitySprintData.Route route, int milliseconds, out int medal)
    {
        medal = 0;
        if (!ValidRun(run) || route == null || lastRun == run || milliseconds <= 0 || milliseconds > 3600000) return false;
        var result = results.Find(row => row.route == route.id);
        if (result == null)
        {
            if (results.Count >= 64) return false;
            result = new Result { route = route.id, bestMilliseconds = milliseconds };
            results.Add(result);
        }
        medal = route.MedalFor(milliseconds);
        result.bestMilliseconds = Math.Min(result.bestMilliseconds, milliseconds);
        result.bestMedal = Math.Max(result.bestMedal, medal);
        lastRun = run;
        return true;
    }

    private static bool ValidRun(string key) => Guid.TryParseExact(key, "N", out Guid id) && id != Guid.Empty;
}
