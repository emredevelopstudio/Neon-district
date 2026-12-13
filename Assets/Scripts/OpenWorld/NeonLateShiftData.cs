using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonLateShiftData
{
    internal const string ResourcePath = "StoryData/spaetschicht_rivals";
    [Serializable] internal sealed class Book
    {
        public int version, stammfahrerAbSiegen, schichtleiterAbSiegen;
        public string titel, hinweis;
        public Intro auftakt;
        public string kreidestrich, fahrerlager;
        public Handover schluessel;
        public string[] raenge;
        public Rival[] rivalen;
    }
    [Serializable] internal sealed class Handover { public string ziel, aktion, text; }
    [Serializable] internal sealed class Intro { public string sprecher, text; }
    [Serializable] internal sealed class Rival
    {
        public string id, name, spitzname, bio, fahrzeugName, revier, recommendedClass;
        // Story chapter from which the rival calls (0 = as soon as the late shift opens after chapter four).
        public int abKapitel;
        public Destination gpsZiel;
        public Requirement[] aufgaben;
        public Showdown showdown;
        public Reward belohnung;
        public Conversation dialog;
        internal string ShowdownLabel
        {
            get
            {
                var route = gpsZiel.SprintRoute;
                string label = showdown.Label;
                return route == null ? label : label.Replace("{tore}", route.checkpoints.Length.ToString())
                    .Replace("{strecke}", route.Length.ToString("N0"));
            }
        }
    }
    [Serializable] internal sealed class Destination
    {
        public string anker, route;
        public float radius;
        internal NeonCitySprintData.Route SprintRoute => anker == "citySprint" ? NeonCitySprintData.Find(route) : null;
        internal Vector3 Position => anker switch
        {
            "harbor" => new Vector3(NeonDestinations.Drift.GpsTarget.x, NeonDestinations.RoadY, NeonDestinations.Drift.GpsTarget.y),
            "ridge" => NeonRidgeEntrance.Center,
            "ring" => NeonRingCircuit.Entrance,
            "suzuka" => NeonSuzukaCircuit.Entrance,
            "citySprint" => SprintStart(),
            _ => Vector3.zero
        };
        private Vector3 SprintStart()
        {
            Vector2 point = SprintRoute?.Staging ?? Vector2.zero;
            return new Vector3(point.x, NeonDestinations.RoadY, point.y);
        }
    }
    [Serializable] internal sealed class Requirement
    {
        public string typ, referenz, text;
        public int zielwert;
        public string[] rivalen;
        internal string Label => text.Replace("{ziel}", zielwert.ToString("N0"));
    }
    [Serializable] internal sealed class Showdown
    {
        public string typ, text;
        public int zielwert, runden, dauerSekunden;
        internal string Label
        {
            get
            {
                string goal = typ == "drift" ? zielwert.ToString("N0") :
                    $"{zielwert / 60000}:{zielwert / 1000 % 60:00}" + (zielwert % 1000 != 0 ? $".{zielwert % 1000:000}" : "");
                return text.Replace("{ziel}", goal).Replace("{dauer}", dauerSekunden.ToString())
                    .Replace("{runden}", runden.ToString());
            }
        }
        internal bool MeetsTarget(double value) => double.IsFinite(value) && value > 0 &&
            (typ == "drift" ? value >= zielwert : value < zielwert);
    }
    [Serializable] internal sealed class Reward { public int credits, rang; public string fahrzeugId; }
    [Serializable] internal sealed class Conversation { public string einladung, herausforderung, sieg, niederlage; }

    private static Book book;
    private static bool loaded;
    internal static Book Current
    {
        get
        {
            if (loaded) return book;
            loaded = true;
            if (TryLoad(StoryJson(ResourcePath), out book, out string error)) return book;
            Debug.LogWarning("Spätschicht JSON: " + error);
            return null;
        }
    }

    internal static Rival Find(string id) => Current == null || string.IsNullOrEmpty(id) ? null :
        Array.Find(Current.rivalen, rival => rival.id == id);

    internal static bool TryLoad(string json, out Book result, out string error)
    {
        result = null;
        error = "Missing or invalid book";
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (candidate == null || candidate.version != 1 || !Text(candidate.titel) || !Text(candidate.hinweis) || candidate.auftakt == null ||
            !Text(candidate.kreidestrich) || !Text(candidate.fahrerlager) || candidate.schluessel == null ||
            !Text(candidate.schluessel.ziel) || !Text(candidate.schluessel.aktion) || !Text(candidate.schluessel.text) ||
            !Text(candidate.auftakt.sprecher) || !Text(candidate.auftakt.text) || candidate.raenge == null || candidate.raenge.Length != 4 ||
            !Array.TrueForAll(candidate.raenge, value => Text(value)) || candidate.rivalen == null ||
            candidate.rivalen.Length == 0 || candidate.rivalen.Length > 32 || candidate.stammfahrerAbSiegen < 1 ||
            candidate.schichtleiterAbSiegen <= candidate.stammfahrerAbSiegen ||
            candidate.schichtleiterAbSiegen > candidate.rivalen.Length) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rival in candidate.rivalen)
        {
            if (rival == null || !Key(rival.id) || !Text(rival.name) || !Text(rival.spitzname) || !Text(rival.bio) ||
                !Text(rival.fahrzeugName) || !Text(rival.revier) || !ValidShowdown(rival) ||
                rival.abKapitel < 0 || rival.abKapitel > NeonCareerOverview.Chapters ||
                rival.belohnung == null || rival.belohnung.credits < 0 || rival.belohnung.credits > 1000000 ||
                rival.belohnung.rang < 0 || rival.belohnung.rang >= candidate.raenge.Length ||
                !string.IsNullOrEmpty(rival.belohnung.fahrzeugId) && !Key(rival.belohnung.fahrzeugId) ||
                rival.dialog == null || !Text(rival.dialog.einladung) || !Text(rival.dialog.herausforderung) ||
                !Text(rival.dialog.sieg) || !Text(rival.dialog.niederlage) ||
                rival.aufgaben == null || rival.aufgaben.Length != 3 ||
                !Array.TrueForAll(rival.aufgaben, task => ValidRequirement(task, ids)) || !ids.Add(rival.id))
            { error = "Invalid rival or requirement: " + rival?.id; return false; }
            rival.recommendedClass = NeonVehicleClassRecommendation.OptionalClass(rival.recommendedClass);
        }
        result = candidate;
        error = null;
        return true;
    }

    private static bool ValidRequirement(Requirement task, HashSet<string> earlier) =>
        task != null && Text(task.text) && task.zielwert > 0 && (task.typ switch
        {
            "courseFinish" or "courseBest" or "courseTime" => Array.IndexOf(NeonRaceLeaderboard.Courses, task.referenz) >= 0,
            "citySprintMedal" => task.zielwert <= 3 && string.IsNullOrEmpty(task.referenz),
            "rivalWins" => task.rivalen != null && task.zielwert <= task.rivalen.Length &&
                new HashSet<string>(task.rivalen).Count == task.rivalen.Length && Array.TrueForAll(task.rivalen, earlier.Contains),
            "driftScore" or "driftClean" or "driftRecord" or "performanceStage" or "distanceKm" => true,
            _ => false
        });

    private static bool ValidShowdown(Rival rival)
    {
        var goal = rival.gpsZiel;
        var race = rival.showdown;
        if (goal == null || race == null || race.zielwert <= 0 || !Text(race.text) ||
            !float.IsFinite(goal.radius) || goal.radius <= 0 || goal.radius > 300) return false;
        switch (race.typ)
        {
            case "drift": return goal.anker == "harbor" && race.dauerSekunden > 0 && race.dauerSekunden <= 300;
            case "ridge": return goal.anker == "ridge" && NeonRidgeTiming.SupportsTimedRace(race.runden);
            case "ring": case "suzuka": return goal.anker == race.typ && race.runden > 0 && race.runden <= 20;
            case "sprint":
                var route = goal.SprintRoute;
                return route != null && race.zielwert >= route.gold.seconds * 1000f &&
                    race.zielwert <= route.bronze.seconds * 1000f;
            default: return false;
        }
    }

    internal static bool Key(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 64) return false;
        foreach (char c in value) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')) return false;
        return true;
    }
    internal static bool Text(string value, int length = 2048) => !string.IsNullOrWhiteSpace(value) && value.Length <= length;

    // A loose copy under StreamingAssets/<resource>.json wins over the packed resource. That lets a story text update
    // reach the Windows player without a full export; the editor and fresh exports have no loose copy and read Resources.
    internal static string StoryJson(string resource)
    {
        try
        {
            string loose = System.IO.Path.Combine(Application.streamingAssetsPath, resource + ".json");
            if (System.IO.File.Exists(loose)) return System.IO.File.ReadAllText(loose);
        }
        catch (Exception error) { Debug.LogWarning("Story-Text " + resource + ": " + error.Message); }
        var asset = Resources.Load<TextAsset>(resource);
        return asset != null ? asset.text : null;
    }
}
