using UnityEngine;

public sealed partial class NeonPauseMenu
{
    private enum PhoneTab { LateShift, Messages, Thursday, Career }
    private bool phoneOpen;
    private PhoneTab phoneTab;
    private int phoneSelected;
    private Vector2 phoneScroll, rivalScroll;
    private static GUIStyle phoneWrap, recommendationWrap;
    private NeonSuzukaLapTimer phoneSuzuka;
    // The rival and Thursday tabs only show while the dormant late shift is opened for editor checks.
    private static bool ClubTabs => NeonLateShift.Available;

    private void OpenPhone()
    {
        phoneOpen = true;
        ShowPhoneTab(NeonLateShift.Available ? PhoneTab.LateShift : PhoneTab.Messages);
        phoneSelected = 0;
        phoneScroll = rivalScroll = Vector2.zero;
        notice = null;
    }

    private void HandlePhoneKeys()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (journalOpen) journalOpen = false;
            else if (tapeArchiveOpen) CloseTapeArchive();
            else { phoneOpen = false; notice = null; }
            return;
        }
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            ShowPhoneTab(ClubTabs ? (PhoneTab)(((int)phoneTab + 1) % 4) :
                phoneTab == PhoneTab.Messages ? PhoneTab.Career : PhoneTab.Messages);
            return;
        }
        if (phoneTab == PhoneTab.Thursday) { HandleThursdayKeys(); return; }
        var book = NeonLateShiftData.Current;
        if (phoneTab != PhoneTab.LateShift || !NeonLateShift.Available || book == null) return;
        if (Input.GetKeyDown(KeyCode.UpArrow)) phoneSelected = Mathf.Max(0, phoneSelected - 1);
        if (Input.GetKeyDown(KeyCode.DownArrow)) phoneSelected = Mathf.Min(book.rivalen.Length - 1, phoneSelected + 1);
        var rival = book.rivalen[phoneSelected];
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            if (NeonLateShift.Ready(rival, car) && NeonLateShift.AtVenue(rival, car) && !NeonLateShift.IsRunning)
                StartPhoneShowdown(rival);
            else SetPhoneGps(rival);
        }
    }

    private void DrawPhone(float width)
    {
        float panel = Mathf.Min(1040f, width - 100f);
        if (panel < 310f) return;
        var book = NeonLateShiftData.Current;
        phoneWrap ??= new GUIStyle(NeonGarageMenuTheme.Body) { wordWrap = true, alignment = TextAnchor.UpperLeft };
        NeonGarageMenuTheme.Label(new Rect(58, 102, panel, 50), "Handy", NeonGarageMenuTheme.Heading);
        NeonGarageMenuTheme.Label(new Rect(58, 158, panel, 30), "Club-Rang · " + NeonLateShift.RankName, NeonGarageMenuTheme.Small);
        if (!ClubTabs && phoneTab is PhoneTab.LateShift or PhoneTab.Thursday) ShowPhoneTab(PhoneTab.Messages);
        float tab = Mathf.Min(200f, (panel - 30f) / 4f), x = 58f;
        if (ClubTabs && NeonGarageMenuTheme.Button(new Rect(x, 205, tab, 44), "Spätschicht", selected: phoneTab == PhoneTab.LateShift))
            ShowPhoneTab(PhoneTab.LateShift);
        if (ClubTabs) x += tab + 10f;
        int unread = NeonLateShift.UnreadCount;
        string inbox = unread == 0 ? "Nachrichten" : $"Nachrichten ({unread} neu)";
        if (NeonGarageMenuTheme.Button(new Rect(x, 205, tab, 44), inbox, selected: phoneTab == PhoneTab.Messages))
            ShowPhoneTab(PhoneTab.Messages);
        x += tab + 10f;
        if (ClubTabs && NeonGarageMenuTheme.Button(new Rect(x, 205, tab, 44), "Donnerstag", selected: phoneTab == PhoneTab.Thursday))
            ShowPhoneTab(PhoneTab.Thursday);
        if (ClubTabs) x += tab + 10f;
        if (NeonGarageMenuTheme.Button(new Rect(x, 205, tab, 44), "Karriere", selected: phoneTab == PhoneTab.Career))
            ShowPhoneTab(PhoneTab.Career);
        if (phoneTab == PhoneTab.Messages) DrawPhoneMessages(panel);
        else if (phoneTab == PhoneTab.Thursday) DrawThursday(panel);
        else if (phoneTab == PhoneTab.Career) DrawCareer(panel);
        else if (book != null) DrawRivals(book, panel);
        NeonGarageMenuTheme.Label(new Rect(58, 839, panel, 28), notice ?? "TAB  Reiter wechseln     ESC  Zurück", NeonGarageMenuTheme.Small);
    }

    private void DrawPhoneMessages(float width)
    {
        MarkPhoneRead();
        var messages = NeonLateShift.Saved?.messages;
        if (messages == null || messages.Count == 0)
        { NeonGarageMenuTheme.Label(new Rect(58, 278, width, 40), "Noch keine Nachrichten"); return; }
        var finale = NeonFinalEpilogue.Completed ? null : NeonFinalEpilogue.Current;
        float inner = width - 28f, height = 0f;
        for (int i = messages.Count - 1; i >= 0; i--)
            height += 46f + phoneWrap.CalcHeight(new GUIContent(NeonMeetingPresentation.DisplayText(messages[i].text)), inner - 32f) +
                (finale != null && messages[i].reactionId == finale.invite.id ? 48f : 0f);
        phoneScroll = GUI.BeginScrollView(new Rect(58, 273, width, 542), phoneScroll, new Rect(0, 0, inner, height));
        float y = 0f;
        for (int i = messages.Count - 1; i >= 0; i--)
        {
            var message = messages[i];
            var body = new GUIContent(NeonMeetingPresentation.DisplayText(message.text));
            float textHeight = phoneWrap.CalcHeight(body, inner - 32f);
            bool finaleGps = finale != null && message.reactionId == finale.invite.id;
            float gpsHeight = finaleGps ? 48f : 0f;
            NeonGarageMenuTheme.Fill(new Rect(0, y, inner, textHeight + 38f + gpsHeight), NeonGarageMenuTheme.Paper);
            NeonGarageMenuTheme.Label(new Rect(16, y + 4, inner - 32, 24), message.speaker, NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
            GUI.Label(new Rect(16, y + 28f, inner - 32f, textHeight), body, phoneWrap);
            if (finaleGps && NeonGarageMenuTheme.Button(new Rect(16, y + 36f + textHeight, Mathf.Min(inner - 32f, 220f), 35f), finale.ui.gps))
            {
                if (map == null) map = FindAnyObjectByType<NeonWorldMap>();
                if (map != null) { map.SetLateShiftWaypoint(NeonSceneAwakens.FinaleWaypoint); notice = finale.ui.gps; }
            }
            y += textHeight + 46f + gpsHeight;
        }
        GUI.EndScrollView();
    }

    private void ShowPhoneTab(PhoneTab tab)
    {
        CloseTapeArchive();
        journalOpen = false;
        phoneTab = tab;
        phoneScroll = Vector2.zero;
        notice = null;
        if (tab == PhoneTab.Messages) MarkPhoneRead();
    }

    private static void MarkPhoneRead()
    {
        if (NeonLateShift.MarkRead(NeonLateShift.Saved)) NeonSaveSystem.RequestAutosave();
    }

    private void DrawRivals(NeonLateShiftData.Book book, float width)
    {
        phoneSelected = Mathf.Clamp(phoneSelected, 0, book.rivalen.Length - 1);
        float listWidth = Mathf.Min(300f, width * .37f);
        float x = 58 + listWidth + 22f, detail = width - listWidth - 22f;
        string vehicleClass = NeonVehicleClassRecommendation.ActiveClass(car);
        NeonGarageMenuTheme.Label(new Rect(58, 263, width, 48), book.titel, NeonGarageMenuTheme.Body, NeonGarageMenuTheme.Accent);
        for (int i = 0; i < book.rivalen.Length; i++)
        {
            var item = book.rivalen[i];
            float row = 319f + i * 88f;
            if (NeonGarageMenuTheme.Button(new Rect(58, row, listWidth, 40f), item.name, selected: i == phoneSelected))
            { phoneSelected = i; notice = null; rivalScroll = Vector2.zero; }
            string status = NeonLateShift.Defeated(item) ? "Besiegt" : NeonLateShift.Ready(item, car) ? "Herausforderbar" :
                NeonLateShift.ChapterLocked(item) ? "Ab Kapitel " + item.abKapitel : "Gesperrt";
            NeonGarageMenuTheme.Label(new Rect(70, row + 42f, listWidth - 14f, 20f), status, NeonGarageMenuTheme.Small);
            DrawPhoneListRecommendation(new Rect(70, row + 63f, listWidth - 14f, 18f), item.recommendedClass, vehicleClass);
        }
        rivalScroll = GUI.BeginScrollView(new Rect(x, 319, detail, 498), rivalScroll, new Rect(0, 0, detail - 23, 650));
        DrawRivalDetails(book.rivalen[phoneSelected], detail - 23, vehicleClass);
        GUI.EndScrollView();
    }

    private void DrawRivalDetails(NeonLateShiftData.Rival rival, float width, string vehicleClass)
    {
        float y = DrawPhoneText(rival.spitzname + " · " + rival.revier, width, 4f) + 10f;
        y = DrawPhoneText(rival.fahrzeugName, width, y) + 14f;
        y = DrawPhoneRecommendation(rival.recommendedClass, vehicleClass, width, y);
        y = DrawPhoneText(rival.bio, width, y) + 19f;
        if (NeonLateShift.ChapterLocked(rival))
            y = DrawPhoneText("○  Meldet sich ab Kapitel " + rival.abKapitel, width, y) + 6f;
        foreach (var requirement in rival.aufgaben)
        {
            bool complete = NeonLateShift.Meets(requirement, car);
            y = DrawPhoneText((complete ? "✓  " : "○  ") + requirement.Label, width, y) + 6f;
        }
        y = DrawPhoneText(rival.ShowdownLabel + $" · {NeonPlayerPropertyCatalog.AddEventBonus(rival.belohnung.credits):N0} Cr", width, y + 12f) + 18f;
        float buttonWidth = Mathf.Min(234f, width);
        if (NeonGarageMenuTheme.Button(new Rect(0, y, buttonWidth, 42f), "GPS setzen")) SetPhoneGps(rival);
        y += 50f;
        if (NeonLateShift.IsRunning)
        {
            if (NeonGarageMenuTheme.Button(new Rect(0, y, buttonWidth, 42f), "Versuch abbrechen")) NeonLateShift.Cancel();
        }
        else if (NeonLateShift.Ready(rival, car))
        {
            bool onSite = NeonLateShift.AtVenue(rival, car);
            bool previous = GUI.enabled;
            GUI.enabled = previous && onSite;
            if (NeonGarageMenuTheme.Button(new Rect(0, y, buttonWidth, 42f), "Showdown starten", primary: onSite))
                StartPhoneShowdown(rival);
            GUI.enabled = previous;
        }
    }

    private static float DrawPhoneText(string text, float width, float y)
    {
        var content = new GUIContent(text);
        float height = phoneWrap.CalcHeight(content, width);
        GUI.Label(new Rect(0, y, width, height), content, phoneWrap);
        return y + height;
    }

    private static void DrawPhoneListRecommendation(Rect line, string recommendedClass, string vehicleClass)
    {
        var recommendation = new NeonVehicleClassRecommendation(recommendedClass);
        if (!recommendation.Visible) return;
        NeonVehiclePiBadge.DrawClass(new Rect(line.x, line.y, 36f, line.height), recommendation);
        if (recommendation.ShortStatus(vehicleClass) is string status)
            NeonGarageMenuTheme.Label(new Rect(line.x + 42f, line.y, line.width - 42f, line.height),
                status, NeonGarageMenuTheme.Small, recommendation.StatusTint(vehicleClass));
    }

    private static float DrawPhoneRecommendation(string recommendedClass, string vehicleClass, float width, float y)
    {
        var recommendation = new NeonVehicleClassRecommendation(recommendedClass);
        if (!recommendation.Visible) return y;
        recommendationWrap ??= new GUIStyle(NeonGarageMenuTheme.Small) { wordWrap = true, alignment = TextAnchor.UpperLeft };
        string text = recommendation.Text(vehicleClass);
        float height = recommendationWrap.CalcHeight(new GUIContent(text), width);
        NeonGarageMenuTheme.Label(new Rect(0, y, width, height), text, recommendationWrap, recommendation.StatusTint(vehicleClass));
        return y + height + 10f;
    }

    private void SetPhoneGps(NeonLateShiftData.Rival rival)
    {
        if (map == null) map = FindAnyObjectByType<NeonWorldMap>();
        notice = NeonLateShift.Track(rival, map) ? "GPS · " + rival.revier : "Weltkarte ist noch nicht bereit";
    }

    private void StartPhoneShowdown(NeonLateShiftData.Rival rival)
    {
        Resume();
        if (NeonLateShift.TryStart(rival, car)) return;
        if (CanPause()) { Pause(); phoneOpen = true; notice = "Am Start anhalten und den Wagen in Fahrtrichtung ausrichten."; }
    }

    private bool CanShowTransmission()
    {
        if (car == null || IsPaused || Time.timeScale <= 0f || NeonWorldLoading.IsLoading || NeonWorldMap.TransitionActive ||
            NeonSaveSystem.PositionRestoreActive || NeonFirstDrive.HidesObjective || NeonSceneAwakens.HidesObjective ||
            NeonWorldAmbience.StoryVoiceBusy || NeonDroneMode.IsActive || tuning?.ShopOpen == true || walker?.VehicleMenuOpen == true ||
            car.GetComponent<NeonNightRun>()?.Speaking == true || car.GetComponent<NeonRidgeSession>()?.MenuOpen == true ||
            car.GetComponent<NeonRingSession>()?.MenuOpen == true || car.GetComponent<NeonDriftZoneController>()?.MenuOpen == true) return false;
        var dialog = car.GetComponent<NeonDestinationDialog>();
        if (dialog != null && dialog.CurrentPage != NeonDestinationDialog.Page.Closed) return false;
        if (map == null) map = FindAnyObjectByType<NeonWorldMap>();
        if (phoneSuzuka == null) phoneSuzuka = FindAnyObjectByType<NeonSuzukaLapTimer>();
        return map?.IsOpen != true && phoneSuzuka?.RaceMenuOpen != true;
    }

    private void DrawLateShiftAlert()
    {
        var alert = NeonLateShift.CurrentTransmission;
        if (Event.current.type != EventType.Repaint || alert == null || NeonSaveSystem.LocalGarage == null || !CanShowTransmission()) return;
        NeonCareerCaption.Draw(alert.speaker, alert.text, alert.reactionId == null ? "Handy · Pausenmenü" : "Funk · Handy");
    }
}
