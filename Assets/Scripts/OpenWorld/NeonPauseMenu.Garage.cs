using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class NeonPauseMenu
{
    private enum GaragePage { Home, Save, Restart, Quit, Multiplayer }
    private GaragePage garagePage;
    private int garageDialogSelection;
    private NeonSaveSystem.MenuSummary garageSave;
    private bool garageLaunchQueued, garageLaunching;

    private void BeginGaragePreparation()
    {
        if (!NeonStartupFlow.FullMenuPreparation) return;
        if (!Application.isBatchMode || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            NeonMenuPreloader.EnsureStarted();
    }

    private void RefreshSavePreview()
    {
        garageSave = null;
        if (NeonSaveSystem.Instance != null) NeonSaveSystem.Instance.TryGetMenuSummary(out garageSave);
        hasValidSave = garageSave != null;
    }

    private void ActivateGarageItem(int index)
    {
        switch (MainItems[index])
        {
            case "Spiel starten": RefreshSavePreview(); garagePage = GaragePage.Save; BeginGaragePreparation(); break;
            case "Rennen": OpenRaceWizard(); break;
            case "Spiel neu starten": garagePage = GaragePage.Restart; garageDialogSelection = 0; break;
            case "Einstellungen":
                settingsOpen = true;
                if (NeonGameSettings.Instance != null) NeonGameSettings.Instance.OpenGaragePresentation();
                break;
            case "Sprache": NeonLanguage.English = !NeonLanguage.English; break;
            case "Multiplayer": OpenMultiplayer(); break;
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
            case "Entwicklermodus":
                if (!NeonDeveloperMode.TrySwitch(true)) notice = "Der Entwicklermodus konnte nicht geöffnet werden.";
                break;
#endif
            case "Spiel beenden": garagePage = GaragePage.Quit; garageDialogSelection = 0; break;
        }
    }

    private void HandleGarageMenuKeys()
    {
        if (garageLaunching) return;
        if (garageLaunchQueued)
        {
            if (NeonMenuPreloader.Error != null) { garageLaunchQueued = false; notice = "Vorbereitung fehlgeschlagen. Bitte erneut versuchen."; }
            else if (NeonMenuPreloader.Ready || Application.isBatchMode)
            { garageLaunchQueued = false; if (garagePage == GaragePage.Save) LoadGarageSave(); else StartGarageNewGame(); return; }
        }
        if (settingsOpen)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (NeonGameSettings.Instance == null || !NeonGameSettings.Instance.HandleBack()) settingsOpen = false;
                return;
            }
            if (NeonGameSettings.Instance != null) NeonGameSettings.Instance.HandleKeys();
            return;
        }
        if (garagePage == GaragePage.Multiplayer)
        {
            if (joiningVilla) return;
            if (Input.GetKeyDown(KeyCode.Escape)) LeaveMultiplayer();
            else PollMultiplayerRequest();
            return;
        }
        if (Input.GetKeyDown(KeyCode.Escape)) { garageLaunchQueued = false; garagePage = GaragePage.Home; notice = null; return; }
        bool enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
        if (garagePage == GaragePage.Home)
        {
            if (Input.GetKeyDown(KeyCode.UpArrow)) selected = (selected + MainItems.Length - 1) % MainItems.Length;
            if (Input.GetKeyDown(KeyCode.DownArrow)) selected = (selected + 1) % MainItems.Length;
            if (enter) Activate(selected);
        }
        else if (garagePage == GaragePage.Save) { if (enter) LoadGarageSave(); }
        else
        {
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.Tab)) garageDialogSelection = 1 - garageDialogSelection;
            if (enter) { if (garageDialogSelection == 0) garagePage = GaragePage.Home; else ConfirmGarageDialog(); }
        }
    }

    private void LoadGarageSave()
    {
        if (!NeonStartupFlow.MenuCanStart && !Application.isBatchMode)
        { BeginGaragePreparation(); garageLaunchQueued = true; notice = "Vorbereitung läuft – das Spiel startet anschließend."; return; }
        if (NeonSaveSystem.Instance == null) { notice = "Spielstandsystem ist noch nicht bereit."; return; }
        if (!hasValidSave) { StartGarageNewGame(); return; }
        StartCoroutine(LaunchGarage(false));
    }

    private void ConfirmGarageDialog()
    {
        if (garagePage == GaragePage.Quit) { Application.Quit(); return; }
        StartGarageNewGame();
    }

    private void StartGarageNewGame()
    {
        if (!NeonStartupFlow.MenuCanStart && !Application.isBatchMode)
        { BeginGaragePreparation(); garageLaunchQueued = true; notice = "Vorbereitung läuft – das Spiel startet anschließend."; return; }
        if (NeonSaveSystem.Instance == null) { notice = "Spielstandsystem ist noch nicht bereit."; return; }
        StartCoroutine(LaunchGarage(true));
    }

    private System.Collections.IEnumerator LaunchGarage(bool fresh)
    {
        if (garageLaunching) yield break;
        garageLaunching = true;
        NeonLaunchCover.Show();
        // Present an opaque frame before save restoration or scene loading.
        yield return null;
        // A minimized window may not render an end-of-frame callback. The
        // opaque cover has already been installed; keep the launch progressing
        // on update frames. Final world release still requires rendered frames.
        if (!Application.isBatchMode) yield return null;
        if (NeonSaveSystem.Instance == null) { NeonLaunchCover.Hide(); garageLaunching = false; notice = "Spielstandsystem ist noch nicht bereit."; yield break; }
        string message;
        bool ok = fresh ? NeonSaveSystem.Instance.TryStartNewGame(out message) : NeonSaveSystem.Instance.TryLoad(out message);
        if (!ok) { NeonLaunchCover.Hide(); garageLaunching = false; notice = message; RefreshSavePreview(); yield break; }
        if (fresh) NeonStartMenu.FreshAfterReload = true;
        else { NeonStartMenu.ContinueAfterReload = true; NeonSaveSystem.Instance.BeginSession(); }
        NeonWorldLoading.UseGarageLaunchCover();
        Resume();
        // Async loading spans several old-scene frames. Keep simulation and
        // autosaving gated until the new scene takes over the same cover.
        NeonWorldLoading.ShowStartupCover();
        yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex, LoadSceneMode.Single);
    }

    public void StartFreshSession() { StartCoroutine(StartFirstDrive()); }

    private void DrawGarageMainMenu()
    {
        NeonGarageMenuTheme.Initialize();
        Matrix4x4 oldMatrix = GUI.matrix;
        Color oldColor = GUI.color;
        int oldDepth = GUI.depth;
        GUI.depth = -5000;
        float scale = Mathf.Max(.1f, Screen.height / 900f);
        float width = Screen.width / scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        GUI.color = Color.white;
        NeonGarageMenuTheme.Background(width, 900);
        var accent = NeonGarageMenuTheme.Accent;
        NeonGarageMenuTheme.Fill(new Rect(58, 40, 5, 24), accent);
        NeonGarageMenuTheme.Fill(new Rect(68, 40, 5, 24), new Color(accent.r, accent.g, accent.b, .45f));
        NeonGarageMenuTheme.Label(new Rect(87, 34, 310, 36), "N E O N  D I S T R I C T", NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Ink);
        if (raceWizardOpen) DrawRaceWizard(width);
        else if (settingsOpen) DrawGarageSettings(width);
        else if (garagePage == GaragePage.Home) DrawGarageHome(width);
        else if (garagePage == GaragePage.Save) DrawGarageSave(width);
        else if (garagePage == GaragePage.Multiplayer) DrawMultiplayer(width);
        else DrawGarageDialog(width);
        string help = garagePage == GaragePage.Home && !settingsOpen ? "↑ ↓  Auswählen       ENTER  Bestätigen" : "ESC  Zurück";
        if (garagePage != GaragePage.Multiplayer)
        {
            if (!raceWizardOpen)
                NeonGarageMenuTheme.Label(new Rect(58, 837, width - 530, 28), string.IsNullOrEmpty(notice) ? help : notice, NeonGarageMenuTheme.Small);
            if (garagePage != GaragePage.Home || NeonMenuPreloader.Running || NeonMenuPreloader.Ready || NeonMenuPreloader.Error != null)
                DrawGaragePreload(width);
        }
        GUI.matrix = oldMatrix;
        GUI.color = oldColor;
        GUI.depth = oldDepth;
    }

    private void DrawGaragePauseMenu()
    {
        NeonGarageMenuTheme.Initialize();
        Matrix4x4 oldMatrix = GUI.matrix;
        Color oldColor = GUI.color;
        int oldDepth = GUI.depth;
        GUI.depth = -5000;
        float scale = Mathf.Max(.1f, Screen.height / 900f);
        float width = Screen.width / scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        GUI.color = Color.white;
        NeonGarageMenuTheme.Fill(new Rect(0, 0, width, 900), new Color(.01f, .035f, .045f, .84f));
        NeonGarageMenuTheme.Fill(new Rect(58, 40, 5, 24), NeonGarageMenuTheme.Accent);
        NeonGarageMenuTheme.Label(new Rect(87, 34, 400, 36), "N E O N  D I S T R I C T", NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Ink);
        if (raceWizardOpen)
        {
            DrawRaceWizard(width);
        }
        else if (phoneOpen)
        {
            DrawPhone(width);
        }
        else if (settingsOpen)
        {
            DrawGarageSettings(width);
        }
        else
        {
            string profile = "D E I N  S P I E L";
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
            if (NeonDeveloperMode.Active) profile = "ENTWICKLERMODUS";
#endif
            NeonGarageMenuTheme.Label(new Rect(58, 132, 500, 30), profile, NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
            NeonGarageMenuTheme.Label(new Rect(54, 170, 650, 105), "PAUSE", NeonGarageMenuTheme.Logo);
            bool online = NeonVillaPresence.Active != null;
            var garage = NeonSaveSystem.SessionGarage;
            if (garage != null)
            {
                NeonGarageMenuTheme.Label(new Rect(58, 265, 820, 34), NeonGarageInventory.FormatCredits(garage.Credits, "District-Credits"), NeonGarageMenuTheme.Body);
                string goal = NeonPrologueData.Stage == NeonPrologueData.Phase.Shopping ? NeonPrologueData.Current?.buyObjective :
                    NeonPrologueData.Pending ? NeonPrologueData.Current?.loanLabel : garage.ClubCareer && !NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId)
                    ? (NeonVillaGarageStorage.UsesStarterCaravan ? "Hauskauf  ·  Stadtblick Immobilien auf der Weltkarte" :
                        $"Villa Stadtblick  ·  {garage.EarnedCredits:N0} / {NeonGarageInventory.VillaThreshold:N0} verdient")
                    : "Villa Stadtblick  ·  Garage verfügbar";
                NeonGarageMenuTheme.Label(new Rect(58, 298, 820, 30), goal, NeonGarageMenuTheme.Small);
                NeonGarageMenuTheme.Label(new Rect(58, 320, 820, 22), "Club-Rang · " + NeonLateShift.RankName, NeonGarageMenuTheme.Small);
                if (NeonPrologueData.Stage != NeonPrologueData.Phase.Shopping && TryGetActiveRating(out _, out var rating))
                    NeonVehiclePiBadge.Draw(new Rect(333, 319, 96, 23), rating);
                if (!online && !NeonPrologueData.Pending) NeonGarageMenuTheme.Label(new Rect(58, 867, width - 100, 25), NeonNightRun.JournalLine, NeonGarageMenuTheme.Small);
            }
            string[] items = online ? OnlinePauseItems : PauseItems;
            string[] icons = online ? OnlinePauseIcons : PauseIcons;
            int unread = online ? 0 : NeonLateShift.UnreadCount;
            for (int i = 0; i < items.Length; i++)
            {
                bool enabledBefore = GUI.enabled;
                if (NeonPrologueData.Pending && i == 1) GUI.enabled = false;
                if (online)
                {
                    GUI.enabled = enabledBefore && !leavingVilla;
                    if (i == 2)
                    {
                        if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
                        GUI.enabled = GUI.enabled && map != null && map.CanOpenMap;
                    }
                }
                else if (i == 3)
                {
                    if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
                    GUI.enabled = enabledBefore && map != null && map.CanOpenMap;
                }
                if (!online && i == 7) GUI.enabled = enabledBefore && NeonDroneMode.CanEnter(car, out _);
                if (online && i == 6) GUI.enabled = false;
                if (!online && i == 8) GUI.enabled = enabledBefore && garage != null;
                float top = online ? (garage != null ? 334 + i * 62 : 285 + i * 65) : 347 + i * 53;
                string label = online && i == 3 ? "Geistermodus: " + (NeonVillaPresence.Active.Ghost ? "AN" : "AUS") :
                    !online && i == 1 && NeonDealerTestDrive.Running ? "Probefahrt beenden" :
                    !online && i == 1 && NeonCustomerDeliveryController.Running ? NeonCustomerDeliveryData.Current.ui.cancel :
                    !online && i == 8 && unread > 0 ? $"Handy ({unread} neu)" : items[i];
                if (NeonGarageMenuTheme.Button(new Rect(58, top, Mathf.Min(420, width - 116), online ? 56 : 47), label,
                    i == 0, selected == i, icons[i]))
                { selected = i; Activate(i); GUI.enabled = enabledBefore; break; }
                GUI.enabled = enabledBefore;
            }
        }
        if (!raceWizardOpen && !phoneOpen)
            NeonGarageMenuTheme.Label(new Rect(58, 837, width - 116, 28),
            string.IsNullOrEmpty(notice) ? (settingsOpen ? "ESC  Zurück" : "↑ ↓  Auswählen       ENTER  Bestätigen       ESC  Fortsetzen") : notice,
            NeonGarageMenuTheme.Small);
        GUI.matrix = oldMatrix; GUI.color = oldColor; GUI.depth = oldDepth;
    }

    private void DrawGarageHome(float width)
    {
        NeonGarageMenuTheme.Label(new Rect(58, 132, 500, 30), "O P E N  W O R L D  ·  D R I V I N G", NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
        NeonGarageMenuTheme.Label(new Rect(54, 168, 650, 105), "NEON", NeonGarageMenuTheme.Logo);
        NeonGarageMenuTheme.Label(new Rect(54, 262, 650, 105), "DISTRICT", NeonGarageMenuTheme.Logo, NeonGarageMenuTheme.Accent);
        var items = MainItems;
        float step = Mathf.Min(67, 392f / (items.Length - 1));
        for (int i = 0; i < items.Length; i++)
        {
            Rect rect = new Rect(58, 385 + i * step, Mathf.Min(420, width - 116), Mathf.Min(58, step - 4));
            string item = items[i];
            string icon = item == "Spiel starten" || item == "Rennen" ? "play" : item == "Spiel neu starten" ? "restart" :
                item == "Multiplayer" ? "online" : item == "Spiel beenden" ? "power" : "settings";
            if (NeonGarageMenuTheme.Button(rect, item == "Sprache" ? NeonLanguage.MenuLabel : item, i == 0, selected == i, icon))
            { selected = i; Activate(i); break; }
        }
    }

    private void DrawGaragePageTitle(float width, string kicker, string titleText)
    {
        NeonGarageMenuTheme.Label(new Rect(58, 114, 650, 24), kicker, NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
        NeonGarageMenuTheme.Label(new Rect(58, 145, 800, 55), titleText, NeonGarageMenuTheme.Heading);
        if (NeonGarageMenuTheme.Button(new Rect(width - 238, 145, 180, 50), "‹  Zurück"))
        {
            if (settingsOpen) { if (NeonGameSettings.Instance == null || !NeonGameSettings.Instance.HandleBack()) settingsOpen = false; }
            else { garageLaunchQueued = false; garagePage = GaragePage.Home; }
        }
    }

    private void DrawGarageSave(float width)
    {
        DrawGaragePageTitle(width, "SPIEL STARTEN", "Dein Spielstand");
        Rect panel = new Rect(58, 230, Mathf.Min(880, width - 116), 520);
        NeonGarageMenuTheme.Fill(panel, NeonGarageMenuTheme.Paper);
        float x = panel.x + 34, right = panel.xMax - 34;
        NeonGarageMenuTheme.Label(new Rect(x, panel.y + 22, panel.width - 68, 42), garageSave == null ? "Noch kein Spielstand" : "Spielstand 01", NeonGarageMenuTheme.Heading);
        NeonGarageMenuTheme.Rule(x, panel.y + 85, panel.width - 68);
        NeonGarageMenuTheme.Label(new Rect(x, panel.y + 108, 500, 25), "S P I E L F O R T S C H R I T T", NeonGarageMenuTheme.Small);
        int percent = garageSave != null ? garageSave.Percent : 0;
        NeonGarageMenuTheme.Label(new Rect(x, panel.y + 140, 450, 100), percent + " %", NeonGarageMenuTheme.Value);
        NeonGarageMenuTheme.Fill(new Rect(x, panel.y + 260, right - x, 6), NeonGarageMenuTheme.Line);
        NeonGarageMenuTheme.Fill(new Rect(x, panel.y + 260, (right - x) * percent / 100f, 6), NeonGarageMenuTheme.Accent);
        string progress = garageSave == null ? "Entdecke die Stadt und schließe die Rennarten ab." :
            "Orte  " + garageSave.DiscoveredPlaces + " / " + garageSave.TotalPlaces + "       Rennarten  " + garageSave.CompletedCourses + " / " + garageSave.TotalCourses;
        NeonGarageMenuTheme.Label(new Rect(x, panel.y + 284, panel.width - 68, 30), progress);
        if (garageSave != null)
        {
            float part = (panel.width - 68) / 3;
            SaveDetail(x, panel.y + 335, part, "Letzter Standort", garageSave.Location);
            SaveDetail(x + part, panel.y + 335, part, "Gespeichert", garageSave.SavedAt);
            SaveDetail(x + part * 2, panel.y + 335, part, "Fahrzeug", garageSave.Vehicle);
        }
        else NeonGarageMenuTheme.Label(new Rect(x, panel.y + 337, panel.width - 68, 50), "Starte dein erstes Spiel mit 0 % Fortschritt.", NeonGarageMenuTheme.Small);
        bool previousEnabled = GUI.enabled;
        GUI.enabled = previousEnabled && !garageLaunching && !garageLaunchQueued && NeonMenuPreloader.Error == null;
        if (NeonGarageMenuTheme.Button(new Rect(x, panel.y + 425, 300, 58), garageLaunchQueued ? "Wird vorbereitet …" : garageSave == null ? "Neues Spiel starten" : "Spielstand laden", true, true, "play")) LoadGarageSave();
        GUI.enabled = previousEnabled;
        if (garageSave != null && garageSave.FromBackup) NeonGarageMenuTheme.Label(new Rect(x + 325, panel.y + 425, 400, 58), "Letzte gültige Sicherung", NeonGarageMenuTheme.Small);
    }

    private static void SaveDetail(float x, float y, float width, string labelText, string detail)
    {
        NeonGarageMenuTheme.Label(new Rect(x, y, width - 14, 24), labelText, NeonGarageMenuTheme.Small);
        var style = new GUIStyle(NeonGarageMenuTheme.Body) { fontSize = 17, wordWrap = true, alignment = TextAnchor.UpperLeft };
        NeonGarageMenuTheme.Label(new Rect(x, y + 30, width - 14, 54), detail, style);
    }

    private void DrawGarageSettings(float width)
    {
        DrawGaragePageTitle(width, "DEIN SETUP", "Einstellungen");
        if (NeonGameSettings.Instance != null)
        {
            if (NeonGameSettings.Instance.DrawGarage(new Rect(58, 230, width - 116, 560)))
            { settingsOpen = false; notice = "Einstellungen gespeichert."; }
        }
        else NeonGarageMenuTheme.Label(new Rect(58, 250, 800, 40), "Einstellungen werden vorbereitet …");
    }

    private void DrawGarageDialog(float width)
    {
        bool restart = garagePage == GaragePage.Restart;
        Rect panel = new Rect((width - 660) / 2, 285, 660, 350);
        NeonGarageMenuTheme.Fill(panel, NeonGarageMenuTheme.Paper);
        NeonGarageMenuTheme.Label(new Rect(panel.x + 34, panel.y + 30, 592, 60), restart ? "Von vorn beginnen?" : "Spiel beenden?", NeonGarageMenuTheme.Heading);
        var wrap = new GUIStyle(NeonGarageMenuTheme.Body) { wordWrap = true, alignment = TextAnchor.UpperLeft };
        NeonGarageMenuTheme.Label(new Rect(panel.x + 34, panel.y + 112, 592, 105), restart ?
            "Dein BMW wartet auf der Stadtterrasse in Fontanelles. Startguthaben: 6.000 Credits. Fuhrpark, Guthaben, Entdeckungen und Rennfortschritt werden durch die neue Karriere ersetzt. Der bisherige Spielstand wird gesichert." :
            "Möchtest du Neon District verlassen und zum Desktop zurückkehren?", wrap);
        if (NeonGarageMenuTheme.Button(new Rect(panel.x + 34, panel.y + 250, 260, 58), "Abbrechen", false, garageDialogSelection == 0)) garagePage = GaragePage.Home;
        if (NeonGarageMenuTheme.Button(new Rect(panel.x + 310, panel.y + 250, 316, 58), restart ? "Neu beginnen" : "Beenden", true, garageDialogSelection == 1, restart ? "restart" : "power", true)) ConfirmGarageDialog();
    }

    private void DrawGaragePreload(float width)
    {
        if (!NeonStartupFlow.FullMenuPreparation) return;
        float x = width - 398;
        string text = NeonMenuPreloader.Ready ? "BEREIT  ·  100 %" : NeonMenuPreloader.Error != null ? "Vorbereitung fehlgeschlagen" : "VORBEREITUNG  ·  " + Mathf.FloorToInt(NeonMenuPreloader.Progress * 100) + " %";
        string detail = NeonMenuPreloader.Ready ? "Du kannst jetzt starten." : NeonMenuPreloader.Stage;
        NeonGarageMenuTheme.ProgressIndicator(width, text, NeonMenuPreloader.Progress, detail);
        if (NeonMenuPreloader.Error != null && NeonGarageMenuTheme.Button(new Rect(x, 742, 340, 36), "Erneut vorbereiten")) NeonMenuPreloader.EnsureStarted(true);
    }
}
