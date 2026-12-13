using System;
using UnityEngine;

internal static class NeonCareerVehicleClasses
{
    internal const string ResourcePath = "StoryData/career_vehicle_classes";

    [Serializable] internal sealed class Book
    {
        public int version;
        public Phase[] chapters;
        public Phase epilogue;
    }

    [Serializable] internal sealed class Phase
    {
        public int from, through;
        public string recommendedClass, upperClass;
        internal NeonVehicleClassRecommendation Recommendation => new NeonVehicleClassRecommendation(recommendedClass, upperClass);
    }

    private static Book book;
    private static bool loaded;

    internal static NeonVehicleClassRecommendation For(int chapter, bool epilogue)
    {
        if (!loaded)
        {
            loaded = true;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset != null && !TryLoad(asset.text, out book)) Debug.LogWarning("Ungültige Fahrzeugklassen-Empfehlungen für die Karriere.");
        }
        if (book == null) return default;
        if (epilogue) return book.epilogue.Recommendation;
        foreach (var phase in book.chapters)
            if (chapter >= phase.from && chapter <= phase.through) return phase.Recommendation;
        return default;
    }

    internal static bool TryLoad(string json, out Book result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (candidate == null || candidate.version != 1 || candidate.chapters == null || !Valid(candidate.epilogue)) return false;
        int next = 1;
        foreach (var phase in candidate.chapters)
        {
            if (!Valid(phase) || phase.from != next || phase.through < phase.from || phase.through > NeonCareerOverview.Chapters) return false;
            next = phase.through + 1;
        }
        if (next != NeonCareerOverview.Chapters + 1) return false;
        result = candidate;
        return true;
    }

    private static bool Valid(Phase phase) => phase != null && phase.Recommendation.Visible &&
        (string.IsNullOrEmpty(phase.upperClass) || phase.Recommendation.Maximum != null);
}
