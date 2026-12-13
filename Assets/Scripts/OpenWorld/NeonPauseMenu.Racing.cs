using System.Collections.Generic;
using UnityEngine;

// The same four-step race setup is available from the main and pause menus.
public sealed partial class NeonPauseMenu
{
    private static readonly string[] RaceTracks = { "ridge", "ring", "suzuka" };
    private readonly List<string> raceVehicles = new List<string>();
    private bool raceWizardOpen;
    private int raceStep, raceTrack, raceVehicle, raceMode, raceCursor;
    private Vector2 raceVehicleScroll;

    private void OpenRaceWizard()
    {
        if (NeonVillaPresence.Active != null) { notice = "Rennen sind im Multiplayer gerade nicht verfügbar."; return; }
        if (car == null) { notice = "Das Fahrzeug wird noch vorbereitet."; return; }
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        if (collection == null || selection == null) { notice = "Die Fahrzeugauswahl wird noch vorbereitet."; return; }
        raceVehicles.Clear();
        foreach (string id in collection.OwnedVehicleIds)
            if (selection.CanSelectRaceVehicle(id, collection)) raceVehicles.Add(id);
        if (raceVehicles.Count == 0) { notice = "Kein verfügbares Fahrzeug in der Garage."; return; }
        raceVehicle = Mathf.Max(0, raceVehicles.IndexOf(selection.ActiveVehicleId));
        raceTrack = raceMode = raceStep = raceCursor = 0;
        raceVehicleScroll = Vector2.zero; raceWizardOpen = true; notice = null;
    }

    private void HandleRaceWizardKeys()
    {
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace)) { RaceWizardBack(); return; }
        int count = raceStep == 0 ? RaceTracks.Length : raceStep == 1 ? raceVehicles.Count : raceStep == 2 ? 2 : 1;
        if (Input.GetKeyDown(KeyCode.UpArrow)) raceCursor = (raceCursor + count - 1) % count;
        if (Input.GetKeyDown(KeyCode.DownArrow)) raceCursor = (raceCursor + 1) % count;
        if (raceStep == 1)
        {
            float top = raceCursor * 59f, bottom = top + 52f;
            if (top < raceVehicleScroll.y) raceVehicleScroll.y = top;
            else if (bottom > raceVehicleScroll.y + 410f) raceVehicleScroll.y = bottom - 410f;
        }
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) RaceWizardChoose(raceCursor);
    }

    private void RaceWizardBack()
    {
        notice = null;
        if (raceStep == 0) { raceWizardOpen = false; return; }
        raceStep--; raceCursor = raceStep == 0 ? raceTrack : raceStep == 1 ? raceVehicle : raceMode;
    }

    private void RaceWizardChoose(int index)
    {
        notice = null;
        if (raceStep == 0) { raceTrack = index; raceStep = 1; raceCursor = raceVehicle; }
        else if (raceStep == 1) { raceVehicle = index; raceStep = 2; raceCursor = raceMode; }
        else if (raceStep == 2) { raceMode = index; raceStep = 3; raceCursor = 0; }
        else StartSelectedRace();
    }

    private void StartSelectedRace()
    {
        if (car == null || raceVehicle < 0 || raceVehicle >= raceVehicles.Count) { notice = "Fahrzeug ist nicht mehr verfügbar."; return; }
        bool fromMain = MainMenuOpen;
        string vehicle = raceVehicles[raceVehicle], track = RaceTracks[raceTrack];
        bool timed = raceMode == 0;
        Resume();
        bool ready = true;
        var walk = car.GetComponent<GarageFirstPerson>();
        var home = car.GetComponent<VillaGarageTransition>();
        if (walk != null && walk.IsOnFoot)
            ready = walk.TryEnterNearbyVehicle(false) || walk.TryRestoreSeatedInGarage();
        if (ready && home != null && home.InVilla) ready = home.LeaveVilla();
        var oldRidge = car.GetComponent<NeonRidgeSession>();
        var oldRing = car.GetComponent<NeonRingSession>();
        if (ready && oldRidge != null && oldRidge.SessionActive) ready = oldRidge.Leave();
        if (ready && oldRing != null && oldRing.SessionActive) ready = oldRing.Leave();
        var oldSuzuka = FindFirstObjectByType<NeonSuzukaLapTimer>();
        if (ready && oldSuzuka != null) ready = oldSuzuka.EndDirectSession();
        bool accepted = false;
        if (ready)
        {
            if (track == "ridge") { var session = car.GetComponent<NeonRidgeSession>(); accepted = session != null && session.StartDirect(vehicle, timed); }
            else if (track == "ring") { var session = car.GetComponent<NeonRingSession>(); accepted = session != null && session.StartDirect(vehicle, timed); }
            else accepted = oldSuzuka != null && oldSuzuka.StartDirect(vehicle, timed);
        }
        if (accepted)
        {
            if (fromMain && NeonSaveSystem.Instance != null) NeonSaveSystem.Instance.BeginSession();
            return;
        }
        // A rejected start remains reviewable. Never silently change mode or start a race.
        string error = ready ? "Rennstart gerade nicht möglich. Bitte prüfe die laufende Session." :
            "Fahrzeug oder Ausfahrt ist blockiert. Bitte Bereich freimachen.";
        if (fromMain) ShowMainMenu(error); else { Pause(); notice = error; }
        if (IsPaused) { raceWizardOpen = true; raceStep = 3; raceCursor = 0; notice = error; }
    }

    private void DrawRaceWizard(float width)
    {
        string track = RaceTracks[raceStep == 0 ? raceCursor : raceTrack];
        float x = 58f, contentWidth = Mathf.Max(500f, width - 116f);
        NeonGarageMenuTheme.Label(new Rect(x, 115, contentWidth, 27), "R E N N E N  ·  " + (raceStep + 1) + " / 4", NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
        string[] titles = { "Rennstrecke auswählen", "Fahrzeug auswählen", "Spielmodus auswählen", "Bereit zum Start" };
        NeonGarageMenuTheme.Label(new Rect(x, 151, contentWidth, 55), titles[raceStep], NeonGarageMenuTheme.Heading);
        NeonGarageMenuTheme.Label(new Rect(x, 210, contentWidth, 26), "STRECKE   /   FAHRZEUG   /   MODUS   /   START", NeonGarageMenuTheme.Small);
        if (NeonGarageMenuTheme.Button(new Rect(width - 238, 145, 180, 50), "‹  Zurück")) RaceWizardBack();
        float listWidth = Mathf.Min(470f, contentWidth * .46f);
        float previewX = x + listWidth + 32f;
        float previewWidth = Mathf.Max(100f, width - 58f - previewX);
        if (raceStep == 0)
        {
            for (int i = 0; i < RaceTracks.Length; i++)
                if (NeonGarageMenuTheme.Button(new Rect(x, 270 + i * 77, listWidth, 62), NeonRaceMenuUI.TrackName(RaceTracks[i]), false, raceCursor == i)) RaceWizardChoose(i);
        }
        else if (raceStep == 1)
        {
            Rect view = new Rect(x, 263, listWidth, 410);
            raceVehicleScroll = GUI.BeginScrollView(view, raceVehicleScroll, new Rect(0, 0, listWidth - 20, Mathf.Max(410, raceVehicles.Count * 59)));
            for (int i = 0; i < raceVehicles.Count; i++)
                if (NeonGarageMenuTheme.Button(new Rect(0, i * 59, listWidth - 26, 52), VillaVehicleSelection.DisplayName(raceVehicles[i]), false, raceCursor == i)) RaceWizardChoose(i);
            GUI.EndScrollView();
        }
        else if (raceStep == 2)
        {
            string[] modes = { "Zeitfahren", "Freie Fahrt" };
            for (int i = 0; i < modes.Length; i++)
                if (NeonGarageMenuTheme.Button(new Rect(x, 270 + i * 77, listWidth, 62), modes[i], false, raceCursor == i)) RaceWizardChoose(i);
            NeonGarageMenuTheme.Label(new Rect(x, 450, listWidth, 50), "Der Start erfolgt erst nach deiner Bestätigung.", NeonGarageMenuTheme.Small);
        }
        else
        {
            NeonGarageMenuTheme.Label(new Rect(x, 275, listWidth, 38), NeonRaceMenuUI.TrackName(track), NeonGarageMenuTheme.Body);
            NeonGarageMenuTheme.Label(new Rect(x, 325, listWidth, 38), VillaVehicleSelection.DisplayName(raceVehicles[raceVehicle]), NeonGarageMenuTheme.Body);
            NeonGarageMenuTheme.Label(new Rect(x, 375, listWidth, 38), raceMode == 0 ? "Zeitfahren" : "Freie Fahrt", NeonGarageMenuTheme.Body);
            if (NeonGarageMenuTheme.Button(new Rect(x, 458, listWidth, 66), "Starten", true, true, "play")) RaceWizardChoose(0);
        }
        NeonGarageMenuTheme.Fill(new Rect(previewX, 263, previewWidth, 410), NeonGarageMenuTheme.Paper);
        NeonGarageMenuTheme.Label(new Rect(previewX + 20, 280, previewWidth - 40, 38), NeonRaceMenuUI.TrackName(track), NeonGarageMenuTheme.Body);
        NeonGarageMenuTheme.Label(new Rect(previewX + 20, 321, previewWidth - 40, 30), NeonRaceMenuUI.TrackInfo(track), NeonGarageMenuTheme.Small);
        NeonRaceMenuUI.DrawPreview(new Rect(previewX + 20, 365, previewWidth - 40, 285), track);
        NeonGarageMenuTheme.Label(new Rect(x, 710, contentWidth, 38), string.IsNullOrEmpty(notice) ? "↑ ↓  Auswählen     ENTER  Bestätigen     ESC  Zurück" : notice, NeonGarageMenuTheme.Small);
    }
}
