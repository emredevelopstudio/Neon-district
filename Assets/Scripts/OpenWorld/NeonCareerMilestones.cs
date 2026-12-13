using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonCareerMilestones
{
    internal const string ResourcePath = "StoryData/career_milestones";
    [Serializable] internal sealed class Tip
    {
        public string id, speaker, text;
        public int fromChapter, throughChapter;
    }
    [Serializable] internal sealed class Book { public int version; public Tip[] tips; }

    private static Book book;
    private static bool loaded;
    private static NeonMissionJournal.State checkedJournal;
    private static bool checkedIntro;

    internal static Book Current
    {
        get
        {
            if (loaded) return book;
            loaded = true;
            if (!TryLoad(NeonLateShiftData.StoryJson(ResourcePath), out book)) Debug.LogWarning("Optionale Karriere-Tipps fehlen oder sind ungültig.");
            return book;
        }
    }

    internal static bool TryLoad(string json, out Book result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (candidate == null || candidate.version != 1 || candidate.tips == null || candidate.tips.Length is < 1 or > 32) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tip in candidate.tips)
        {
            if (tip == null || !NeonLateShiftData.Key(tip.id) || !tip.id.StartsWith("career_", StringComparison.Ordinal) || !ids.Add(tip.id) ||
                tip.fromChapter < 2 || tip.throughChapter > 8 || tip.throughChapter < tip.fromChapter ||
                !NeonLateShiftData.Text(tip.speaker, 60) || !NeonLateShiftData.Text(tip.text, 400)) return false;
        }
        result = candidate;
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { checkedJournal = null; }

    internal static void Tick()
    {
        if (NeonSaveSystem.LocalGarage == null || NeonWorldLoading.IsLoading || NeonSaveSystem.PositionRestoreActive) return;
        var journal = NeonMissionJournal.Current;
        if (journal == checkedJournal && journal.introPending == checkedIntro) return;
        checkedJournal = journal;
        checkedIntro = journal.introPending;
        if (Deliver(journal) > 0) NeonSaveSystem.RequestAutosave();
    }

    internal static int Deliver(NeonMissionJournal.State journal)
    {
        int chapter = NeonCareerOverview.ChapterOf(journal);   // city story steps carry their place on the old 1..9 scale
        if (chapter is < 2 or > 8 || Current == null) return 0;
        int delivered = 0;
        foreach (var tip in Current.tips)
        {
            if (chapter < tip.fromChapter || chapter > tip.throughChapter) continue;
            var inbox = journal.lateShift ??= new NeonLateShift.State();
            if (NeonLateShift.AddOneTimeMessage(inbox, tip.id, tip.speaker, tip.text) != null) delivered++;
        }
        return delivered;
    }
}
