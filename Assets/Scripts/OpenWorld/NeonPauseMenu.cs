using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// One context-aware overlay owns the main menu and pause state. Actions which
// leave active play first require a successful save.
[DefaultExecutionOrder(-10000)]
public sealed partial class NeonPauseMenu : MonoBehaviour
{
    public static bool IsPaused { get; private set; }
    public bool MainMenuOpen { get; private set; }
    private bool settingsOpen;
    private bool hasValidSave;
    private int selected;
    private string notice;
    private readonly List<Behaviour> suspended = new List<Behaviour>();
    private PrototypeCarController car;
    private GarageFirstPerson walker;
    private GarageVehicleUI garageUi;
    private VehicleTuning tuning;
    private NeonWorldMap map;
    private PrototypeFollowCamera follow;
    private M4F82FmodEngine fmod;
    private float previousTimeScale;
    private bool previousAudioPause, previousCursorVisible;
    private CursorLockMode previousCursorLock;
    private GUIStyle title, button, hint;
    private static readonly string[] CareerMainItems = { "Spiel starten", "Rennen", "Spiel neu starten", "Einstellungen", "Sprache", "Multiplayer", "Spiel beenden" };
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
    private static readonly string[] DeveloperMainItems =
        { "Spiel starten", "Rennen", "Spiel neu starten", "Einstellungen", "Sprache", "Multiplayer", "Entwicklermodus", "Spiel beenden" };
    private static string[] MainItems => NeonDeveloperMode.Available ? DeveloperMainItems : CareerMainItems;
#else
    private static string[] MainItems => CareerMainItems;
#endif
    private static readonly string[] PauseItems = { "Spiel fortsetzen", "Rennen", "Spiel speichern", "Weltkarte", "Einstellungen", "Zum Hauptmenü", "Spiel beenden", "Drohnenmodus", "Handy" };
    private static readonly string[] PauseIcons = { "play", "play", null, null, "settings", "restart", "power", null, null };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install() { InstallForScene(SceneManager.GetActiveScene()); }
    private static void SceneLoaded(Scene scene, LoadSceneMode mode) { InstallForScene(scene); }
    private static void InstallForScene(Scene scene)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<NeonPauseMenu>(true) != null) return;
        var owner = new GameObject("Open world pause menu");
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<NeonPauseMenu>();
    }
    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        if (car == null) { enabled = false; return; }
        walker = car.GetComponent<GarageFirstPerson>();
        garageUi = car.GetComponent<GarageVehicleUI>();
        tuning = car.GetComponent<VehicleTuning>();
        fmod = car.GetComponent<M4F82FmodEngine>();
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
    }
    private void Update()
    {
        if (NeonDroneMode.IsActive || NeonDroneMode.ExitFrame == Time.frameCount) return;
        if (leavingVilla || NeonProloguePickup.ConsumesInput) return;
        if (NeonWorldLoading.IsLoading && !(MainMenuOpen && NeonWorldLoading.MenuPreparation)) return;
        NeonCareerMilestones.Tick();
        if (NeonLateShift.HasTransmissions) NeonLateShift.TickTransmissions(CanShowTransmission());
        NeonLateShift.Tick(car);
        NeonThursdayRuns.Tick();
        if (IsPaused)
        {
            if (phoneOpen) { HandlePhoneKeys(); return; }
            if (raceWizardOpen) { HandleRaceWizardKeys(); return; }
            if (MainMenuOpen) { HandleGarageMenuKeys(); return; }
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
            if (Input.GetKeyDown(KeyCode.Escape) && !MainMenuOpen) { Resume(); return; }
            int count = NeonVillaPresence.Active != null ? OnlinePauseItems.Length : PauseItems.Length;
            if (Input.GetKeyDown(KeyCode.UpArrow)) selected = (selected + count - 1) % count;
            if (Input.GetKeyDown(KeyCode.DownArrow)) selected = (selected + 1) % count;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Activate(selected);
            return;
        }
        if (Input.GetKeyDown(KeyCode.Escape) && CanPause()) Pause();
    }
    private bool CanPause()
    {
        if (NeonWorldLoading.IsLoading || Time.timeScale <= 0f || car == null) return false;
        if (car.TryGetComponent<NeonDriftZoneController>(out var drift) && drift.BlocksPause) return false;
        if (NeonSuzukaLapTimer.MenuClosedFrame == Time.frameCount) return false;
        var race = car.GetComponent<NeonRidgeSession>();
        if (race != null && race.MenuOpen) return false;
        var ring = car.GetComponent<NeonRingSession>();
        if (ring != null && (ring.MenuOpen || ring.ClosedFrame == Time.frameCount)) return false;
        if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
        if ((map != null && (map.IsOpen || map.ClosedFrame == Time.frameCount)) ||
            (tuning != null && tuning.ShopOpen) || (garageUi != null && garageUi.IsOpen) ||
            (walker != null && walker.VehicleMenuOpen)) return false;
        return true;
    }
    private void Pause()
    {
        if (IsPaused || !CanPause()) return;
        previousTimeScale = Time.timeScale;
        previousAudioPause = AudioListener.pause;
        IsPaused = true; selected = 0; notice = null;
        Time.timeScale = 0f; AudioListener.pause = true;
        if (fmod != null) fmod.SetGamePaused(true);
        Suspend(car); Suspend(tuning); Suspend(car.GetComponent<VehicleNitro>());
        Suspend(car.GetComponent<PrototypeDrivingHUD>()); Suspend(car.GetComponent<PrototypeTimeTrial>());
        Suspend(car.GetComponent<GarageWorkshopInteractions>()); Suspend(garageUi);
        Suspend(car.GetComponent<VillaGarageTransition>()); Suspend(car.GetComponent<VillaVehicleSelection>());
        Suspend(FindFirstObjectByType<NeonCityLighting>());
        // Disabling the walker while on foot would invoke EnterCar().
        if (walker != null && !walker.IsOnFoot) Suspend(walker);
        if (follow != null) follow.PreservePausedView = true;
        Suspend(follow);
        previousCursorLock = Cursor.lockState; previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
    private void Suspend(Behaviour component)
    {
        if (component == null || !component.enabled) return;
        suspended.Add(component); component.enabled = false;
    }
    private void Resume()
    {
        if (NeonDroneMode.IsActive) return;
        if (!IsPaused) return;
        CloseTapeArchive();
        ResetMultiplayer();
        if (car != null) car.ClearDriverInput();
        foreach (Behaviour component in suspended) if (component != null) component.enabled = true;
        suspended.Clear();
        if (follow != null) follow.PreservePausedView = false;
        if (fmod != null) fmod.SetGamePaused(false);
        AudioListener.pause = previousAudioPause; Time.timeScale = previousTimeScale;
        Cursor.lockState = previousCursorLock; Cursor.visible = previousCursorVisible;
        Input.ResetInputAxes(); IsPaused = false; MainMenuOpen = false; settingsOpen = false; raceWizardOpen = false; phoneOpen = false;
    }
    public void ShowMainMenu(string message)
    {
        CloseTapeArchive();
        NeonLaunchCover.Hide();
        NeonWorldLoading.ClearGarageLaunchCover();
        if (!IsPaused) Pause();
        if (!IsPaused) { Debug.LogError("Main menu could not pause the scene"); return; }
        if (NeonSaveSystem.Instance != null) NeonSaveSystem.Instance.EndSession();
        ResetMultiplayer();
        MainMenuOpen = true; settingsOpen = false; selected = 0; notice = message;
        hasValidSave = NeonSaveSystem.Instance != null && NeonSaveSystem.Instance.HasValidSave;
        garagePage = GaragePage.Home;
        RefreshSavePreview();
        // Prepare under the opaque menu while the player chooses an action.
        // Work yields a frame before requesting assets; all GPU gates remain.
        BeginGaragePreparation();
    }
    // Called after the scene's normal runtime components have initialized.
    public bool StartInHouse(string homeId = null)
    {
        if (IsPaused) Resume();
        var transition = car != null ? car.GetComponent<VillaGarageTransition>() : null;
        if (transition == null) return false;
        if (!transition.InVilla && !(homeId == NeonFontanellesHouse.PropertyId ? transition.EnterFontanelles(true) : homeId == NeonMeditationVilla.PropertyId
            ? transition.EnterMeditationForHouseStart() : transition.EnterVillaForHouseStart())) return false;
        if (walker == null || !walker.IsOnFoot) return false;
        if (NeonSaveSystem.Instance != null) NeonSaveSystem.Instance.BeginSession();
        return true;
    }
    private void Activate(int index)
    {
        notice = null;
        if (MainMenuOpen)
        {
            ActivateGarageItem(index);
            return;
        }
        if (NeonVillaPresence.Active is NeonVillaPresence presence)
        {
            if (index == 0) Resume();
            else if (index == 1) Save();
            else if (index == 2)
            {
                if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
                if (map == null || !map.CanOpenMap) { notice = "Karte ist gerade nicht verfügbar."; return; }
                Resume();
                map.TryOpenMap();
            }
            else if (index == 3)
            {
                presence.ToggleGhost();
                notice = presence.Ghost ? "Geistermodus an · Du bist unsichtbar und ohne Spielerkollision." :
                    "Geistermodus aus · Du bist sichtbar und kannst mit anderen Spielern kollidieren.";
            }
            else if (index == 4)
            {
                settingsOpen = true;
                if (NeonGameSettings.Instance != null) NeonGameSettings.Instance.OpenGaragePresentation();
            }
            else if (index == 5 && Save()) StartCoroutine(ReturnFromVilla());
            else if (index == 6) notice = "Drohnenmodus ist in Online-Sitzungen gesperrt.";
            return;
        }
        switch (index)
        {
            case 0: Resume(); break;
            case 1:
                if (NeonDealerTestDrive.Active is NeonDealerTestDrive testDrive)
                {
                    Resume();
                    testDrive.Abort();
                    break;
                }
                if (NeonCustomerDeliveryController.Active is NeonCustomerDeliveryController delivery)
                {
                    Resume();
                    delivery.Abort();
                    break;
                }
                if (NeonPrologueData.Pending) break;
                if (NeonLateShift.IsRunning || NeonThursdayRuns.IsRunning ||
                    car != null && car.TryGetComponent<NeonCitySprintController>(out var sprint) && sprint.IsActive)
                    notice = "Zuerst den laufenden Wettbewerb beenden.";
                else OpenRaceWizard();
                break;
            case 2: Save(); break;
            case 3:
                if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
                if (map == null || !map.CanOpenMap) { notice = "Karte ist gerade nicht verfügbar."; break; }
                Resume();
                if (!map.TryOpenMap()) Debug.LogWarning("Weltkarte konnte nicht geöffnet werden.");
                break;
            case 4: settingsOpen = true; if (NeonGameSettings.Instance != null) NeonGameSettings.Instance.OpenGaragePresentation(); break;
            case 5:
                if (!Save()) break;
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
                if (NeonDeveloperMode.Active)
                {
                    if (!NeonDeveloperMode.TrySwitch(false)) notice = "Das Hauptmenü konnte nicht geöffnet werden.";
                    break;
                }
#endif
                NeonSaveSystem.Instance.EndSession();
                Resume(); SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                break;
            case 6: if (Save()) { Resume(); Application.Quit(); } break;
            case 7: StartDrone(); break;
            case 8: if (NeonSaveSystem.LocalGarage != null) OpenPhone(); break;
        }
    }
    internal bool StartDrone()
    {
        if (!IsPaused || MainMenuOpen || settingsOpen || raceWizardOpen) return false;
        if (!NeonDroneMode.CanEnter(car, out string reason)) { notice = reason; return false; }
        var drone = GetComponent<NeonDroneMode>();
        if (drone == null) drone = gameObject.AddComponent<NeonDroneMode>();
        if (drone.Begin(this, car)) return true;
        notice = "Drohnenkamera oder Welt-Streaming ist noch nicht bereit.";
        return false;
    }
    internal void ResumeFromDrone() { Resume(); }
    private IEnumerator StartFirstDrive()
    {
        if (IsPaused) Resume();
        if (NeonPrologueData.Pending)
        {
            yield return NeonPrologue.StartDrive(car, this, false);
            yield break;
        }
        NeonWorldLoading.ShowStartupCover();
        NeonWorldLoading.ReleaseStartupHoldForRestore();
        var restore = gameObject.AddComponent<NeonSavedPositionRestore>();
        Vector3 arrival = NeonFirstDrive.FreshArrival;
        yield return restore.Restore(arrival, Quaternion.Euler(0f, NeonFirstDrive.FreshYaw, 0f));
        bool arrived = restore.Succeeded;
        restore.RestoreInterpolation();
        Destroy(restore);
        if (!arrived)
        {
            NeonWorldLoading.DismissCover();
            ShowMainMenu("Der Startplatz in Fontanelles ist noch nicht befahrbar.");
            yield break;
        }
        yield return NeonWorldLoading.Prepare(arrival, NeonWorldMap.TravelReach);
        if (!NeonWorldLoading.Succeeded) { ShowMainMenu(NeonWorldLoading.Error); yield break; }
        if (NeonFirstDrive.StartAtCaravan)
        {
            var home = FindFirstObjectByType<NeonFontanellesHouse>();
            var garage = car.GetComponent<VillaGarageTransition>();
            if (home == null || !home.IsCaravan || garage == null || !garage.EnterFontanelles(true))
            {
                ShowMainMenu("Der Wohnhof konnte nicht bezogen werden.");
                yield break;
            }
            car.EngineRunning = false;
            NeonSaveSystem.Instance.BeginSession();
            NeonSaveSystem.SaveGarageArrival();
            yield break;
        }
        if (!car.GetComponent<GarageFirstPerson>().StartBesideFirstCar())
        {
            ShowMainMenu("Der Platz neben dem BMW ist noch nicht frei.");
            yield break;
        }
        NeonSaveSystem.Instance.BeginSession();
        car.EngineRunning = true;
        car.gameObject.AddComponent<NeonFirstDrive>().Begin(FindFirstObjectByType<NeonWorldMap>(), follow);
    }

    internal void ResumePrologue() => StartCoroutine(NeonPrologue.StartDrive(car, this, true));
    private bool Save()
    {
        if (NeonSaveSystem.Instance == null) { notice = "Speichern ist momentan nicht verfügbar."; return false; }
        bool success = NeonSaveSystem.Instance.TrySave(out string message);
        notice = message; return success;
    }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (leavingVilla || (NeonWorldLoading.IsLoading && !(MainMenuOpen && NeonWorldLoading.MenuPreparation))) return;
        if (!IsPaused) { DrawLateShiftAlert(); return; }
        if (MainMenuOpen) { DrawGarageMainMenu(); return; }
        DrawGaragePauseMenu();
    }
    private void OnDisable() { if (IsPaused) Resume(); }
    private void OnDestroy() { if (IsPaused) Resume(); }
}
