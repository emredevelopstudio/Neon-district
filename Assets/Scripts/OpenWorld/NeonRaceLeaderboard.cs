using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif

// Runtime race data is part of NeonSaveSystem's validated snapshot. No second
// file, account database or fabricated online entries are maintained here.
public static class NeonRaceLeaderboard
{
    [Serializable] public sealed class Result
    {
        public string driver, course, vehicle, userId, classKey, verification, authorityKey, trackHash;
        public int tickRate;
        public int milliseconds, rawMilliseconds, penaltyMilliseconds;
        public bool verified;
        public bool ServerAuthoritative => verified && verification == "neon-authority-v1" && tickRate == 100 &&
            !string.IsNullOrEmpty(authorityKey) && !string.IsNullOrEmpty(trackHash) && trackHash.Length == 64;
        public int Raw => rawMilliseconds > 0 ? rawMilliseconds : milliseconds;
        public int Penalty => penaltyMilliseconds;
        public string Class => string.IsNullOrEmpty(classKey) ? "legacy" : classKey;
    }
    [Serializable] public sealed class State
    {
        public string driver = "Spieler 1";
        public string profileId;
        public List<Result> results = new List<Result>();
        public NeonDriftProgress harborDrift;
        [SerializeField] internal NeonCitySprintProgress citySprints;
    }
    public static readonly string[] Courses = { "ridge.lap", "ridge.race.1", "ridge.race.3", "ridge.race.5", "ridge.race.10", "ring.lap", "trial", "suzuka.lap" };
    public static readonly string[] Labels = { "Neon Ridge · Runde", "Neon Ridge · Rennen / 1 Runde", "Neon Ridge · Rennen / 3 Runden", "Neon Ridge · Rennen / 5 Runden", "Neon Ridge · Rennen / 10 Runden", "Neon Ring · Runde", "Kurzstrecke · Zeitfahren", "Suzuka · Runde" };
    private static State current = new State();
    public static string Driver => current.driver;
    public static NeonDriftProgress HarborDrift => current.harborDrift;
    internal static NeonCitySprintProgress.Result CitySprintBest(string id) =>
        current.citySprints?.results.Find(row => row.route == id);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { current = new State(); }
    public static bool SetDriver(string name)
    {
        name = (name ?? "").Trim();
        if (!ValidName(name)) return false;
        EnsureProfile(current);
        foreach (var row in current.results) if (row.userId == current.profileId) row.driver = name;
        current.driver = name; NeonSaveSystem.RequestAutosave(); return true;
    }
    internal static bool ValidName(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 24) return false;
        foreach (char c in value) if (char.IsControl(c) || c == '<' || c == '>') return false;
        return true;
    }
    private static bool ValidVehicle(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 64 || value == "gtr" || value == "bmw_m240i_f22") return false;
        foreach (char c in value) if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_') return false;
        return true;
    }
    public static bool Validate(State state)
    {
        if (state == null) return true; // saves predating the boards
        if (!ValidName(state.driver) || state.results == null || state.results.Count > 400 || !state.harborDrift.IsValid() ||
            !NeonCitySprintProgress.Valid(state.citySprints)) return false;
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in state.results)
            if (row == null || !ValidName(row.driver) || Array.IndexOf(Courses,row.course) < 0 || !ValidVehicle(row.vehicle) ||
                row.milliseconds < 1 || row.milliseconds > 86400000 || row.penaltyMilliseconds < 0 ||
                (row.rawMilliseconds > 0 && (long)row.rawMilliseconds + row.penaltyMilliseconds != row.milliseconds) ||
                !unique.Add(row.course + "\n" + (string.IsNullOrEmpty(row.userId) ? row.driver : row.userId) + "\n" + row.Class)) return false;
        return true;
    }
    private static void EnsureProfile(State target)
    {
        if (string.IsNullOrEmpty(target.profileId)) target.profileId = Guid.NewGuid().ToString("N");
    }
    public static string CurrentClass(PrototypeCarController car)
    {
        var select = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        string id = select != null ? select.ActiveVehicleId : "bmw";
        // Exact model + existing PI class + handling mode. Tuning changing this
        // key during an attempt invalidates it in the track sessions.
        return id + "-" + NeonVehiclePerformance.Saved(id).Class + "-" + (car != null ? car.CurrentHandlingMode.ToString() : "Arcade");
    }
    public static State Capture() => JsonUtility.FromJson<State>(JsonUtility.ToJson(current));
    public static void Restore(State state)
    {
        if (!Validate(state)) throw new ArgumentException("Invalid race leaderboard");
        current = state == null ? new State() : JsonUtility.FromJson<State>(JsonUtility.ToJson(state));
        EnsureProfile(current);
        foreach (var row in current.results)
            if (string.IsNullOrEmpty(row.userId) && row.driver == current.driver) row.userId = current.profileId;
    }
    public static bool Record(string course, string vehicle, double seconds) => Record(course, vehicle, seconds, 0, "legacy");
    public static bool Record(string course, string vehicle, double raw, double penalty, string classKey)
    {
        // Local saves are never a source for the global ranking.
        if (NeonVillaPresence.Active != null || NeonSaveSystem.IsDiagnosticRun || !NeonSaveSystem.SessionRunning) return false;
        bool firstCourse = !current.results.Exists(row => row.course == course &&
            (row.userId == current.profileId || (string.IsNullOrEmpty(row.userId) && row.driver == current.driver)));
        bool changed = AddScored(current,course,vehicle,raw,penalty,classKey);
        if (changed && firstCourse) NeonSaveSystem.LocalGarage?.Reward(NeonPlayerPropertyCatalog.AddEventBonus(NeonGarageInventory.CourseBonus));
        if(changed) NeonSaveSystem.RequestAutosave(); return changed;
    }
    internal static bool AddResult(State target,string course,string vehicle,double seconds) => AddScored(target,course,vehicle,seconds,0,"legacy");

    internal static (int finish, int best) TimedRaceCredits(int laps) => laps switch
    {
        1 => (3600, 7200),
        3 => (8800, 12800),
        5 => (14000, 20000),
        10 => (24000, 32000),
        _ => (0, 0)
    };

    internal static int PrepareTimedRace(State target, int laps, string vehicle, double raw, double penalty, string classKey,
        int previousMilliseconds, out int milliseconds, out bool personalBest)
    {
        milliseconds = 0; personalBest = false;
        string course = "ridge.race." + laps;
        if (!NeonRidgeTiming.SupportsTimedRace(laps) || !ValidVehicle(vehicle) ||
            !TryScore(raw, penalty, out int rawMs, out int penaltyMs)) return 0;
        milliseconds = rawMs + penaltyMs;
        foreach (var row in target.results)
        {
            if (row.course != course || row.vehicle != vehicle || !IsPersonal(target, row)) continue;
            if (previousMilliseconds == 0 || row.milliseconds < previousMilliseconds) previousMilliseconds = row.milliseconds;
        }
        personalBest = previousMilliseconds == 0 || milliseconds < previousMilliseconds;
        AddScored(target, course, vehicle, raw, penalty, classKey);
        var credits = TimedRaceCredits(laps);
        return NeonPlayerPropertyCatalog.AddEventBonus(credits.finish + (personalBest ? credits.best : 0));
    }

    private static bool IsPersonal(State target, Result row) =>
        string.IsNullOrEmpty(row.userId) ? row.driver == target.driver : row.userId == target.profileId;

    private static bool TryScore(double raw, double penalty, out int rawMs, out int penaltyMs)
    {
        rawMs = penaltyMs = 0;
        if (!double.IsFinite(raw) || !double.IsFinite(penalty) || raw <= 0 || penalty < 0 || raw + penalty > 86400)
            return false;
        rawMs = Math.Max(1, (int)Math.Round(raw * 1000));
        penaltyMs = (int)Math.Round(penalty * 1000);
        return rawMs + penaltyMs <= 86400000;
    }

    internal static bool AddScored(State target,string course,string vehicle,double raw,double penalty,string classKey)
    {
        if(target==null || !ValidName(target.driver) || target.results==null || Array.IndexOf(Courses,course) < 0 ||
            !ValidVehicle(vehicle) || !TryScore(raw, penalty, out int rawMs, out int penaltyMs)) return false;
        EnsureProfile(target);
        int ms=rawMs+penaltyMs;
        var existing=target.results.Find(x=>x.course==course && IsPersonal(target,x) && x.Class==classKey);
        if(existing!=null && existing.milliseconds<=ms)return false;
        if(existing==null)
        {
            if(target.results.Count>=400)return false;
            existing=new Result {driver=target.driver,course=course,userId=target.profileId,classKey=classKey};target.results.Add(existing);
        }
        existing.vehicle=vehicle;existing.rawMilliseconds=rawMs;existing.penaltyMilliseconds=penaltyMs;existing.milliseconds=ms;return true;
    }
    public static List<Result> Rows(string course)
    {
        var rows = new List<Result>();
        EnsureProfile(current);
        foreach(var row in current.results) if(row.course==course && (row.userId==current.profileId || (string.IsNullOrEmpty(row.userId)&&row.driver==current.driver)))
            rows.Add(JsonUtility.FromJson<Result>(JsonUtility.ToJson(row)));
        // Legacy records have no driver identity. Label that explicitly rather
        // than attributing a previous run to the currently entered player name.
        var collection=UnityEngine.Object.FindFirstObjectByType<GarageVehicleCollection>();
        if(collection!=null && course!="suzuka.lap") foreach(string id in collection.OwnedVehicleIds)
        {
            string key=course=="ring.lap"?NeonRingSession.RecordPrefix+id+".lap":course.StartsWith("ridge.",StringComparison.Ordinal)?NeonRidgeSession.RecordPrefix+id+"."+course.Substring(6):null;
            if(key==null)continue;int ms=PlayerPrefs.GetInt(key,0);
            if(ms>0 && ms<=86400000 && !rows.Exists(x=>x.vehicle==id && x.milliseconds==ms))
                rows.Add(new Result{driver="Frühere Bestzeit",course=course,vehicle=id,milliseconds=ms});
        }
        if(course=="trial")
        {
            int ms=PlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey,0);
            if(ms>0 && ms<=86400000 && !rows.Exists(x=>x.milliseconds==ms))rows.Add(new Result{driver="Frühere Bestzeit",course=course,vehicle="",milliseconds=ms});
        }
        rows.Sort((a,b)=>{int order=a.milliseconds.CompareTo(b.milliseconds);return order!=0?order:string.Compare(a.driver,b.driver,StringComparison.Ordinal);});return rows;
    }

    internal static bool HasLocalResult(string course, int target) => target == 1 ? LocalBest(course) > 0 :
        current.results.FindAll(row => row.course == course && IsPersonal(current, row)).Count >= target;

    internal static int LocalBest(string course)
    {
        int best = int.MaxValue;
        foreach (var row in current.results)
            if (row.course == course && IsPersonal(current, row)) best = Math.Min(best, row.milliseconds);
        if (best == int.MaxValue)
        {
            if (course == "trial") best = PlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey, 0);
            else if (NeonSaveSystem.LocalGarage != null)
                foreach (string id in NeonSaveSystem.LocalGarage.OwnedVehicleIds)
                {
                    string key = course == "ring.lap" ? NeonRingSession.RecordPrefix + id + ".lap" :
                        course.StartsWith("ridge.", StringComparison.Ordinal) ? NeonRidgeSession.RecordPrefix + id + "." + course.Substring(6) : null;
                    if (key == null) continue;
                    int legacy = PlayerPrefs.GetInt(key, 0);
                    if (legacy > 0) best = Math.Min(best, legacy);
                }
        }
        return best > 0 && best <= 86400000 ? best : 0;
    }
    public static string Time(int ms) => (ms/60000).ToString("00",CultureInfo.InvariantCulture)+":"+((ms/1000)%60).ToString("00",CultureInfo.InvariantCulture)+"."+(ms%1000).ToString("000",CultureInfo.InvariantCulture);
}
