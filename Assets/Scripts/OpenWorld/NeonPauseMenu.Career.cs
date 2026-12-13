using UnityEngine;

public sealed partial class NeonPauseMenu
{
    private bool journalOpen;

    private void DrawDecisionJournal(float width)
    {
        var story = NeonJourneyData.Current;
        NeonGarageMenuTheme.Label(new Rect(58, 270, width - 120, 40), story.journalTitle, NeonGarageMenuTheme.Body);
        if (NeonGarageMenuTheme.Button(new Rect(58 + width - 110, 272, 110, 36), NeonFinalEpilogue.Current.ui.back))
        {
            journalOpen = false;
            return;
        }
        float y = 322f;
        foreach (var result in NeonMissionJournal.DecisionResults(NeonMissionJournal.Current))
        {
            var text = new GUIContent(result);
            float h = phoneWrap.CalcHeight(text, width - 32f);
            NeonGarageMenuTheme.Fill(new Rect(58, y, width, h + 14f), NeonGarageMenuTheme.Paper);
            GUI.Label(new Rect(74, y + 7f, width - 32f, h), text, phoneWrap);
            y += h + 20f;
        }
    }

    private void DrawCareer(float width)
    {
        var finale = NeonFinalEpilogue.Current;
        if (journalOpen)
        {
            DrawDecisionJournal(width);
            return;
        }
        if (finale != null && tapeArchiveOpen)
        {
            DrawTapeArchive(finale, width);
            return;
        }
        var career = NeonCareerOverview.Capture();
        bool rated = TryGetActiveRating(out string model, out var rating);
        string vehicleClass = rated ? rating.Class : null;
        var recommendation = career.RecommendedClass;
        string advice = recommendation.Text(vehicleClass);
        float adviceWidth = advice == null ? 0f : NeonGarageMenuTheme.Small.CalcSize(new GUIContent(advice)).x + 12f;
        float extra = rated && advice != null && width < 240f + adviceWidth ? 20f : 0f;
        float archiveWidth = Mathf.Min(210f, width * .57f);
        if (finale != null && NeonGarageMenuTheme.Button(new Rect(58 + width - archiveWidth, 342f + extra, archiveWidth, 34f), finale.ui.archive))
        {
            tapeArchiveOpen = true;
            return;
        }
        bool hasResults = NeonMissionJournal.Find(NeonNightRun.MissionId)?.choice > 0;
        if (finale != null && hasResults && NeonGarageMenuTheme.Button(
            new Rect(58, 342f + extra, Mathf.Min(180f, width - archiveWidth - 8f), 34f), NeonJourneyData.Current.journalTitle))
        {
            journalOpen = true;
            return;
        }
        if (Event.current.type != EventType.Repaint) return;
        NeonGarageMenuTheme.Label(new Rect(58, 267, width - 100f, 48f), "Karriere", NeonGarageMenuTheme.Heading);
        NeonGarageMenuTheme.Label(new Rect(58 + width - 105f, 267, 105f, 48f), $"{career.Percent} %",
            NeonGarageMenuTheme.Heading, NeonGarageMenuTheme.Accent);
        if (rated)
        {
            NeonVehiclePiBadge.Draw(new Rect(58, 306, 96, 21), rating);
            NeonGarageMenuTheme.Label(new Rect(164, 306, width - 116f - (extra == 0f ? adviceWidth : 0f), 21),
                VillaVehicleSelection.DisplayName(model), NeonGarageMenuTheme.Small);
        }
        if (advice != null)
        {
            if (adviceWidth > width && recommendation.ShortStatus(vehicleClass) is string status)
                advice = $"Empfohlen: {recommendation.Label} · {status}";
            float adviceX = rated && extra == 0f ? 58 + width - adviceWidth : 58f;
            NeonGarageMenuTheme.Label(new Rect(adviceX, 306f + extra, 58 + width - adviceX, 21f),
                advice, NeonGarageMenuTheme.Small, recommendation.StatusTint(vehicleClass));
        }
        var track = new Rect(58, 328f + extra, width, 6);
        NeonGarageMenuTheme.Fill(track, NeonGarageMenuTheme.Line);
        NeonGarageMenuTheme.Fill(new Rect(track.x, track.y, track.width * career.Percent / 100f, 6), NeonGarageMenuTheme.Accent);
        if (finale != null && NeonFinalEpilogue.Completed)
            NeonGarageMenuTheme.Label(new Rect(58, 817f + extra, width, 24), finale.ui.badge,
                NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
        else if (!hasResults && (width >= 620f || finale == null))
            NeonGarageMenuTheme.Label(new Rect(58, 344f + extra, width - archiveWidth, 27), "Bronze zählt als Abschluss bei Sprint und Drift.", NeonGarageMenuTheme.Small);

        Row(0, "Hauptstory", NeonCityStory.Running ? NeonCityStory.ProgressLabel :
            career.Epilogue ? "Epilog abgeschlossen · 9/9" : $"Kapitel {career.Chapter}/9");
        Row(1, "Innenstadt-Sprints", $"{career.SprintBronze}/{NeonCareerOverview.Sprints} ab Bronze · {career.SprintGold}/{NeonCareerOverview.Sprints} Gold");
        Row(2, "Driftkai Südhafen", $"{NeonDriftScore.MedalLabel(career.Drift.BestMedal)} · {career.Drift.HighScore:N0} Pkt.");
        Row(3, "Immobilien", $"{career.Homes}/{NeonCareerOverview.Properties} im Besitz");
        Row(4, "Club-Rang", NeonClubUnlocks.RankName(career.Rank));

        void Row(int index, string title, string value) => CareerRow(383f + extra + index * 62f, width, title, value);
    }

    private bool TryGetActiveRating(out string model, out NeonVehiclePerformance.Rating rating)
    {
        model = car != null ? car.GetComponent<VillaVehicleSelection>()?.ActiveVehicleId : null;
        return NeonVehiclePerformance.TrySaved(model, out rating);
    }

    private static void CareerRow(float y, float width, string title, string value)
    {
        NeonGarageMenuTheme.Fill(new Rect(58, y, width, 56), NeonGarageMenuTheme.Paper);
        if (width < 565f)
        {
            NeonGarageMenuTheme.Label(new Rect(70, y + 3, width - 24, 22), title, NeonGarageMenuTheme.Small);
            NeonGarageMenuTheme.Label(new Rect(70, y + 26, width - 24, 26), value, NeonGarageMenuTheme.Body);
            return;
        }
        float left = Mathf.Min(width * .43f, 310f);
        NeonGarageMenuTheme.Label(new Rect(74, y, left - 16f, 56), title, NeonGarageMenuTheme.Body);
        NeonGarageMenuTheme.Label(new Rect(58 + left, y, width - left - 12f, 56), value, NeonGarageMenuTheme.Body, NeonGarageMenuTheme.Accent);
    }
}
