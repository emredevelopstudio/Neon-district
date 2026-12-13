using System;

internal readonly struct NeonCareerOverview
{
    // Story, three sprints, the harbour drift and two homes; the rival club and Thursday runs left the game on 2026-12-03.
    internal const int Chapters = 9, Sprints = 3, Properties = 2;
    internal const int CompletionUnits = Chapters + Sprints + 1 + Properties;
    internal readonly int Chapter, StoryCompleted, SprintBronze, SprintGold, Homes, Rank;
    internal readonly NeonDriftProgress Drift;
    internal bool Epilogue => Chapter == Chapters;
    internal NeonVehicleClassRecommendation RecommendedClass => NeonCareerVehicleClasses.For(Chapter, Epilogue);
    internal int CompletedUnits => StoryCompleted + SprintBronze +
        (Drift.HasMedal(NeonDriftMedal.Bronze) ? 1 : 0) + Homes;
    internal int Percent => 100 * CompletedUnits / CompletionUnits;

    // Story progress on the old 1..9 scale; the city story maps its steps onto it (city_story.json "careerChapter").
    internal static int ChapterOf(NeonMissionJournal.State journal) =>
        Math.Max(NeonMissionJournal.StoryChapter(journal), NeonCityStoryData.CareerChapter(journal));

    private NeonCareerOverview(NeonMissionJournal.State journal, Func<string, NeonCitySprintProgress.Result> sprintBest,
        NeonDriftProgress drift, bool stadtblick, bool saCala)
    {
        Chapter = ChapterOf(journal);
        StoryCompleted = Chapter == Chapters ? Chapters : Chapter - 1;
        Rank = NeonLateShift.CalculateRank(journal);
        SprintBronze = SprintGold = 0;
        var routes = NeonCitySprintData.Current?.routes;
        if (routes != null)
            foreach (var route in routes)
            {
                int medal = sprintBest(route.id)?.bestMedal ?? 0;
                if (medal >= 1) SprintBronze++;
                if (medal == 3) SprintGold++;
            }
        SprintBronze = Math.Min(Sprints, SprintBronze);
        SprintGold = Math.Min(Sprints, SprintGold);
        Drift = drift;
        Homes = (stadtblick ? 1 : 0) + (saCala ? 1 : 0);
    }

    internal static NeonCareerOverview Capture() => new NeonCareerOverview(NeonMissionJournal.Current,
        NeonRaceLeaderboard.CitySprintBest, NeonRaceLeaderboard.HarborDrift, NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId),
        NeonVillaGarageStorage.IsOwned(NeonVillaGarageStorage.PrimaryHomeId));
}
