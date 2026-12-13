using System;
using UnityEngine;

// Story 2026-12-03: "Die Stadt gehoert den Schnellsten" replaces the old story (no car delivery, no tapes).
// Texts and race layout live in StoryData/city_story.json; progress is one journal entry ("stadt", step = next step).
internal static class NeonCityStoryData
{
    internal const string Resource = "StoryData/city_story";
    internal const string MissionId = "stadt";

    [Serializable] internal sealed class Line { public string id, speaker, text; }
    [Serializable] internal sealed class Point
    {
        public float x, z;
        internal Vector2 Flat => new Vector2(x, z);
        internal Vector3 Road => new Vector3(x, NeonDestinations.RoadY + .8f, z);
    }
    [Serializable] internal sealed class Rival { public string who, model; public float speedKmh, lead; }
    [Serializable] internal sealed class Spot { public float at; public int level; public Line line; }
    [Serializable] internal sealed class Race
    {
        public string name;
        public Point start, finish;
        public Point[] via;
        public int prize;
        public float dangerKmh;
        public Rival[] rivals;
        public Spot[] spots;
        public Line[] intro, win, lost, escape, escaped, busted;
    }
    [Serializable] internal sealed class Step
    {
        public string id, kind, chapter, objective, place;
        public int rank;   // club rank the player holds from this step on (0 Neuling .. 3 Legende)
        // Career page chapter on the old story's 1..9 scale (percent, recommended class); 9 = story finished.
        public int careerChapter;
        public string[] cast;
        public Line[] lines, phone;
        public Race race;
        internal bool IsRace => kind == "race";
        internal bool IsTalk => kind == "talk";
    }
    // The look ahead that opens a new career (NeonCityPreview): the final night in a borrowed top car.
    [Serializable] internal sealed class Preview
    {
        public string model, policeModel, title, subtitle, objective, raceTitle, raceHud, controlsTitle, skipHint, endTitle, endSubtitle;
        public string[] controls;   // Gas/Bremse, Lenken, Handbremse, Nitro, Kamera (keys come from the player's bindings)
        public float[] policeAt;   // share of the course at which a patrol joins the chase
        public Race race;
    }
    [Serializable] internal sealed class Book
    {
        public int version;
        public string startTitle, startObjective, startPrompt, heatFirst, gridBlocked, raceTitle, raceHud, countdownHud;
        public string escapeTitle, escapeObjective, prize, saveProblem, crashLine, speedLine;
        public Preview preview;
        public Step[] steps;
    }
    internal const int PreviewControls = 5;

    private static Book current;
    internal static Book Current
    {
        get
        {
            if (current != null) return current;
            string json = NeonLateShiftData.StoryJson(Resource);
            return json != null && TryLoad(json, out current) ? current : null;
        }
    }

    // Step numbers start at 1; the saved entry holds the step the player is on.
    internal static Step At(Book book, int step) =>
        book != null && step >= 1 && step <= book.steps.Length ? book.steps[step - 1] : null;

    internal static int Rank(NeonMissionJournal.State journal) => Reached(journal, false);
    internal static int CareerChapter(NeonMissionJournal.State journal) => Reached(journal, true);

    // The "Kapitel N" of the first step that reaches the given career chapter; 0 while the story does not go that far.
    internal static int ChapterNumber(int careerChapter)
    {
        var book = Current;
        if (book == null) return 0;
        foreach (var step in book.steps)
        {
            if (step.careerChapter < careerChapter) continue;
            const string prefix = "Kapitel ";
            int number = 0;
            for (int i = step.chapter.StartsWith(prefix) ? prefix.Length : step.chapter.Length; i < step.chapter.Length && char.IsDigit(step.chapter[i]); i++)
                number = number * 10 + step.chapter[i] - '0';
            return number;
        }
        return 0;
    }

    // The highest club rank or career chapter among the steps the saved story has reached.
    private static int Reached(NeonMissionJournal.State journal, bool career)
    {
        var book = Current;
        int reached = journal != null ? NeonMissionJournal.Find(journal, MissionId)?.step ?? 0 : 0;
        int best = 0;
        for (int i = 0; book != null && i < Mathf.Min(reached, book.steps.Length); i++)
            best = Mathf.Max(best, career ? book.steps[i].careerChapter : book.steps[i].rank);
        return best;
    }

    internal static bool TryLoad(string json, out Book book)
    {
        book = null;
        try { book = JsonUtility.FromJson<Book>(json); }
        catch (Exception error) { Debug.LogWarning("Stadt-Story: " + error.Message); return false; }
        if (book == null || book.version != 1 || book.steps == null || book.steps.Length is < 1 or > 200 ||
            !Texts(book.startTitle, book.startObjective, book.startPrompt, book.heatFirst, book.gridBlocked, book.raceTitle, book.raceHud,
                book.countdownHud, book.escapeTitle, book.escapeObjective, book.prize, book.saveProblem, book.crashLine, book.speedLine))
        { book = null; Debug.LogWarning("Stadt-Story: ungueltige Daten"); return false; }
        var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var step in book.steps)
            if (step == null || !NeonLateShiftData.Key(step.id) || !ids.Add(step.id) || !Valid(step))
            { Debug.LogWarning("Stadt-Story: ungueltiger Schritt " + step?.id); book = null; return false; }
        // A broken look ahead only drops the look ahead; the career then starts at the lot as before.
        if (book.preview != null && !Valid(book.preview)) { Debug.LogWarning("Stadt-Story: Vorschau ungueltig"); book.preview = null; }
        return true;
    }

    private static bool Valid(Preview preview)
    {
        if (!NeonLateShiftData.Key(preview.model) || string.IsNullOrEmpty(preview.policeModel) || preview.policeModel.Length > 120 ||
            !Texts(preview.title, preview.subtitle, preview.objective, preview.raceTitle, preview.raceHud, preview.controlsTitle,
                preview.skipHint, preview.endTitle, preview.endSubtitle) ||
            preview.controls is not { Length: PreviewControls } || !Texts(preview.controls) ||
            preview.policeAt is not { Length: <= 4 } || !ValidRace(preview.race)) return false;
        foreach (float at in preview.policeAt) if (at is <= 0f or >= 1f) return false;
        return true;
    }

    private static bool Valid(Step step)
    {
        if (!Texts(step.chapter, step.objective) || !Lines(step.lines) || !Lines(step.phone) || step.rank is < 0 or > 3 ||
            step.careerChapter < 0 || step.careerChapter > NeonCareerOverview.Chapters) return false;
        if (step.kind == "end") return true;
        if (step.IsTalk) return step.place == "yard" && Cast(step.cast) && step.lines is { Length: > 0 };
        return step.IsRace && ValidRace(step.race);
    }

    private static bool ValidRace(Race race)
    {
        if (race == null) return false;
        if (!Texts(race.name) || !OnMap(race.start) || !OnMap(race.finish) || race.prize is < 0 or > 100000 ||
            race.dangerKmh is < 80f or > 400f || race.rivals is not { Length: >= 1 and <= 4 } || race.via != null && race.via.Length > 8)
            return false;
        if (race.via != null) foreach (var point in race.via) if (!OnMap(point)) return false;
        foreach (var rival in race.rivals)
            if (rival == null || !NeonLateShiftData.Key(rival.who) || !NeonLateShiftData.Key(rival.model) ||
                rival.speedKmh is < 40f or > 260f || rival.lead is < 0f or > 60f) return false;
        if (race.spots != null)
            foreach (var spot in race.spots)
                if (spot == null || spot.at is <= 0f or >= 1f || spot.level is < 1 or > 3 || !ValidLine(spot.line)) return false;
        return Lines(race.intro) && Lines(race.win) && Lines(race.lost) && Lines(race.escape) && Lines(race.escaped) && Lines(race.busted);
    }

    private static bool OnMap(Point point) => point != null && float.IsFinite(point.x) && float.IsFinite(point.z) &&
        Mathf.Abs(point.x) < 20000f && Mathf.Abs(point.z) < 20000f;
    private static bool Cast(string[] cast)
    {
        if (cast == null || cast.Length > 4) return false;
        foreach (string who in cast) if (!NeonLateShiftData.Key(who)) return false;
        return true;
    }
    private static bool ValidLine(Line line) => line != null && NeonLateShiftData.Key(line.id) &&
        NeonLateShiftData.Text(line.speaker, 40) && NeonLateShiftData.Text(line.text, 600);
    private static bool Lines(Line[] lines)
    {
        if (lines == null) return true;
        if (lines.Length > 16) return false;
        foreach (var line in lines) if (!ValidLine(line)) return false;
        return true;
    }
    private static bool Texts(params string[] texts)
    {
        foreach (string text in texts) if (!NeonLateShiftData.Text(text, 300)) return false;
        return true;
    }
}
