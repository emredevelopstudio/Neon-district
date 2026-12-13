using UnityEngine;

public sealed partial class NeonPauseMenu
{
    private int thursdaySelected;
    private Vector2 thursdayScroll;

    private void HandleThursdayKeys()
    {
        if (!NeonThursdayRuns.Available) return;
        var runs = NeonThursdayData.Current.runs;
        int selectedRun = thursdaySelected;
        if (Input.GetKeyDown(KeyCode.UpArrow)) selectedRun--;
        if (Input.GetKeyDown(KeyCode.DownArrow)) selectedRun++;
        SelectThursday(Mathf.Clamp(selectedRun, 0, runs.Length - 1));
        if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter)) return;
        var run = runs[thursdaySelected];
        if (NeonThursdayRuns.CanStart(run, car)) StartThursday(run);
        else TrackThursday(run);
    }

    private void SelectThursday(int selectedRun)
    {
        if (selectedRun == thursdaySelected) return;
        thursdaySelected = selectedRun;
        thursdayScroll = Vector2.zero;
        notice = null;
    }

    private void DrawThursday(float width)
    {
        NeonGarageMenuTheme.Label(new Rect(58, 263, width, 42), NeonClubUnlocks.Benefits(NeonLateShift.Rank),
            NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
        if (!NeonThursdayRuns.Available)
        {
            NeonGarageMenuTheme.Label(new Rect(58, 316, width, 40), "Donnerstagsfahrten · ab dem Epilog", NeonGarageMenuTheme.Body);
            return;
        }
        var runs = NeonThursdayData.Current.runs;
        thursdaySelected = Mathf.Clamp(thursdaySelected, 0, runs.Length - 1);
        float listWidth = Mathf.Min(300f, width * .39f);
        float x = 58 + listWidth + 18f, detail = width - listWidth - 18f;
        string vehicleClass = NeonVehicleClassRecommendation.ActiveClass(car);
        for (int i = 0; i < runs.Length; i++)
        {
            var item = runs[i];
            float row = 319f + i * 88f;
            if (NeonGarageMenuTheme.Button(new Rect(58, row, listWidth, 41f), item.title, selected: i == thursdaySelected)) SelectThursday(i);
            int completed = NeonThursdayRuns.Stats(item.id)?.count ?? 0;
            string status = NeonThursdayRuns.Active == item ? "Läuft" : $"{completed:N0} Abschlüsse";
            NeonGarageMenuTheme.Label(new Rect(67, row + 42f, listWidth - 12f, 21f), status, NeonGarageMenuTheme.Small);
            DrawPhoneListRecommendation(new Rect(67, row + 63f, listWidth - 12f, 18f), item.recommendedClass, vehicleClass);
        }
        thursdayScroll = GUI.BeginScrollView(new Rect(x, 319, detail, 498), thursdayScroll, new Rect(0, 0, detail - 22f, 650f));
        DrawThursdayDetails(runs[thursdaySelected], detail - 22f, vehicleClass);
        GUI.EndScrollView();
    }

    private void DrawThursdayDetails(NeonThursdayData.Run run, float width, string vehicleClass)
    {
        var stats = NeonThursdayRuns.Stats(run.id);
        float y = DrawPhoneText(run.speaker + " · Midnight Yard", width, 4f) + 12f;
        y = DrawPhoneRecommendation(run.recommendedClass, vehicleClass, width, y);
        y = DrawPhoneText(run.description, width, y) + 15f;
        y = DrawPhoneText(run.Target, width, y) + 12f;
        y = DrawPhoneText($"{NeonPlayerPropertyCatalog.AddEventBonus(run.credits):N0} Cr Club-Prämie", width, y) + 12f;
        string best = stats == null ? "—" : run.Format(stats.best);
        y = DrawPhoneText($"Abschlüsse {stats?.count ?? 0:N0} · Bestwert {best}", width, y) + 18f;
        float buttonWidth = Mathf.Min(234f, width);
        if (NeonGarageMenuTheme.Button(new Rect(0, y, buttonWidth, 42f), "GPS setzen")) TrackThursday(run);
        y += 50f;
        if (NeonThursdayRuns.Active == run)
        {
            if (NeonThursdayRuns.IsPending) DrawPhoneText("Ergebnis wird gespeichert", width, y);
            else if (NeonGarageMenuTheme.Button(new Rect(0, y, buttonWidth, 42f), "Lauf abbrechen")) NeonThursdayRuns.Abort();
        }
        else if (NeonThursdayRuns.CanStart(run, car))
        {
            if (NeonGarageMenuTheme.Button(new Rect(0, y, buttonWidth, 42f), "Lauf starten", primary: true)) StartThursday(run);
        }
        else DrawPhoneText(NeonThursdayRuns.IsRunning || NeonLateShift.IsRunning ? "Ein Wettbewerb läuft bereits." :
            "Zum Startpunkt fahren und dort anhalten.", width, y);
        if (NeonThursdayRuns.Feedback is string feedback) DrawPhoneText(feedback, width, y + 56f);
    }

    private void TrackThursday(NeonThursdayData.Run run)
    {
        if (map == null) map = FindAnyObjectByType<NeonWorldMap>();
        notice = NeonThursdayRuns.Track(run, map) ? "GPS · " + run.title : "Weltkarte ist noch nicht bereit";
    }

    private void StartThursday(NeonThursdayData.Run run)
    {
        Resume();
        if (NeonThursdayRuns.TryStart(run, car)) return;
        if (CanPause()) { Pause(); phoneOpen = true; phoneTab = PhoneTab.Thursday; notice = NeonThursdayRuns.Feedback ?? "Startpunkt prüfen"; }
    }
}
