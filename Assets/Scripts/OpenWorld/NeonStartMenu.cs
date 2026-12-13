using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// One scene: the menu overlays the real world instead of loading a duplicate.
public sealed class NeonStartMenu : MonoBehaviour
{
    internal static bool ContinueAfterReload;
    internal static bool FreshAfterReload;
    private static bool introPlayed;
    private bool showIntro;
    private bool fontanellesReady;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetIntro() { introPlayed = false; }
#if UNITY_EDITOR
    private static bool uiQaFirstScene;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetUiQa() { uiQaFirstScene = false; }
#endif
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
            if (root.GetComponentInChildren<NeonStartMenu>(true) != null) return;
        var owner = new GameObject("Neon main menu startup");
        SceneManager.MoveGameObjectToScene(owner, scene);
        var startup = owner.AddComponent<NeonStartMenu>();
        if (NeonIntroFilmDirector.Requested && FindFirstObjectByType<NeonIntroFilmDirector>() == null) NeonIntroFilmDirector.Install();
        if (!SkipStartupMenu())
        {
            NeonWorldLoading.ShowStartupCover();
            if (!introPlayed && !FreshAfterReload && !ContinueAfterReload && !Application.isBatchMode && NeonStartIntro.ShouldPlay)
            {
                introPlayed = true;
                startup.showIntro = true;
                NeonWorldLoading.ShowIntro();
                NeonStartScreenPhotos.Install();
            }
        }
    }
    private static bool SkipStartupMenu()
    {
        // Batch validation owns its own scene and must never be blocked by menus.
        if (NeonIntroFilmDirector.Requested) return true;
        if (Application.isBatchMode && !(NeonSaveSystem.IsIsolatedUiTest &&
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-menu-load-validation") >= 0)) return true;
        foreach (string arg in System.Environment.GetCommandLineArgs())
            if (arg == "-neon-skip-menu" || arg == "-neon-player-test" ||
                arg == "-neon-profile-metrics" || arg == "-neon-city-fps-drive" ||
                arg == "-neon-chunk-profile" || arg == "-neon-phase43-road-drive" ||
                arg == "-neon-phase4-turn" || arg == "-neon-city-visual-check" ||
                arg == "-neon-phase2-visual" || arg == "-neon-phase4-photo" ||
                arg == "-neon-phase44-photo" || arg == "-neon-phase4-lod-capture" ||
                arg == "-neon-visual-check") return true;
        return false;
    }
    private IEnumerator Start()
    {
        if (SkipStartupMenu()) yield break;
        yield return null; // Runtime-installed garage and pause components are ready.
        if (showIntro)
        {
            // The world keeps streaming behind the opaque intro.
            while (!NeonStartIntro.Finished) yield return null;
            yield return new WaitForSecondsRealtime(.15f);
        }
#if UNITY_EDITOR
        if (NeonSaveSystem.IsIsolatedUiTest && !uiQaFirstScene &&
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-ui-car-start") >= 0)
        {
            uiQaFirstScene = true;
            NeonWorldLoading.DismissCover();
            if (NeonSaveSystem.Instance != null) NeonSaveSystem.Instance.BeginSession();
            yield break;
        }
#endif
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        if (menu == null) { NeonWorldLoading.DismissCover(); Debug.LogError("Main menu unavailable: pause controller missing"); yield break; }
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
        if (NeonDeveloperMode.Active)
        {
            yield return StartDeveloperGarage(menu);
            yield break;
        }
#endif
        if (FreshAfterReload)
        {
            FreshAfterReload = false;
            NeonWorldLoading.DismissCover();
            menu.StartFreshSession();
            yield break;
        }
        if (ContinueAfterReload)
        {
            ContinueAfterReload = false;
            if (NeonPrologueData.Pending)
            {
                menu.ResumePrologue();
                yield break;
            }
            NeonSavedPositionRestore savedPositionRestore = null;
            // Keep the opaque presentation, but release the startup controller
            // suspension before calling the normal house/seat restore APIs.
            NeonWorldLoading.ReleaseStartupHoldForRestore();
            bool hasDoorState = NeonSaveSystem.TryConsumeDoorState(out bool doorOpen);
            // The newer villa creates the exterior door lazily. A saved door
            // state needs the same controller before restoring its pose.
            var exteriorDoor = hasDoorState ? NeonExteriorGarageDoor.EnsureCreated() : null;
            if (hasDoorState && (exteriorDoor == null || (doorOpen && !exteriorDoor.PrepareOpenForLoad())))
            { NeonWorldLoading.DismissCover(); menu.ShowMainMenu("Der gespeicherte Garagentorzustand konnte nicht sicher hergestellt werden."); yield break; }
            bool openHome = false, hasInterior = false;
            VillaGarageTransition.SavedInteriorState interiorState = null;
            string homeId = NeonVillaGarageStorage.UsesStarterCaravan ? NeonPlayerPropertyCatalog.StarterHomeId : null;
            if (NeonSaveSystem.TryConsumeVehiclePosition(out Vector3 position, out Quaternion rotation))
            {
                savedPositionRestore = gameObject.AddComponent<NeonSavedPositionRestore>();
                yield return savedPositionRestore.Restore(position, rotation);
                if (!savedPositionRestore.Succeeded)
                {
                    // A changed world can invalidate an otherwise valid saved
                    // road pose. Keep the loaded progress and enter the safe
                    // house through the normal API and full world/shader gate.
                    Debug.LogWarning("SAVED POSITION FALLBACK: keeping saved progress and starting at home");
                    Destroy(savedPositionRestore); savedPositionRestore = null;
                    openHome = true;
                }
            }
            else
            {
                openHome = true;
                hasInterior = NeonSaveSystem.TryConsumeInteriorState(out interiorState);
                // A recorded null homeId is the original Sa Cala interior.
                if (hasInterior) homeId = interiorState.homeId;
            }
            if (openHome)
            {
                if (homeId == NeonPlayerPropertyCatalog.StarterHomeId)
                {
                    yield return PrepareFontanelles();
                    if (!fontanellesReady)
                    { NeonWorldLoading.DismissCover(); menu.ShowMainMenu("Das Grundstück in Fontanelles konnte nicht sicher geladen werden."); yield break; }
                }
                if (!menu.StartInHouse(homeId))
                { NeonWorldLoading.DismissCover(); menu.ShowMainMenu("Das Haus konnte nicht sicher geöffnet werden."); yield break; }
                if (hasInterior)
                {
                    var car = FindFirstObjectByType<PrototypeCarController>();
                    var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
                    if (villa == null || (!villa.TryRestoreInteriorState(interiorState) && !villa.TryRestoreChangedGarageLayout(interiorState)))
                    { NeonWorldLoading.DismissCover(); menu.ShowMainMenu("Der gespeicherte Villa- oder Garagenzustand konnte nicht sicher geladen werden."); yield break; }
                    // Seating destroys the temporary walking object. The villa
                    // component is held during loading and cannot retarget the
                    // streamer in Update, so do it before awaiting the world.
                    var walker = car.GetComponent<GarageFirstPerson>();
                    var streamer = FindFirstObjectByType<NeonWorldStreamer>();
                    if (streamer != null && walker != null && !walker.IsOnFoot) streamer.player = car.transform;
                }
            }
            if (hasDoorState && !doorOpen && !exteriorDoor.RestoreRequestedState(false))
            { NeonWorldLoading.DismissCover(); menu.ShowMainMenu("Der gespeicherte Garagentorzustand konnte nicht sicher hergestellt werden."); yield break; }
            if (Application.isBatchMode && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            { if (savedPositionRestore != null) Destroy(savedPositionRestore); NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide(); yield break; }
            // An outside checkpoint is a covered teleport, like fast travel.
            // Keep its same reachable departure area through final readiness,
            // including full vegetation and world shader GPU preparation.
            if (savedPositionRestore != null && savedPositionRestore.Succeeded)
                yield return NeonWorldLoading.Prepare(position, NeonWorldMap.TravelReach);
            else yield return NeonStartupChunks.PrepareIndoorCheckpoint();
            if (savedPositionRestore != null) Destroy(savedPositionRestore);
            if (!NeonWorldLoading.Succeeded) menu.ShowMainMenu(NeonWorldLoading.Error);
            else NeonPrologue.BeginGarageDrive(FindFirstObjectByType<PrototypeCarController>(), FindFirstObjectByType<NeonWorldMap>(), false);
        }
        else
        {
            // The opaque garage menu is ready before world streaming. Prepare
            // the area only after the player actually starts or loads a game.
            NeonWorldLoading.DismissCover();
            string message = NeonPauseMenu.MultiplayerExitNotice;
            NeonPauseMenu.MultiplayerExitNotice = null;
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
            message = NeonDeveloperMode.ConsumeReturnNotice() ?? message;
#endif
            menu.ShowMainMenu(message);
        }
    }

#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
    private IEnumerator StartDeveloperGarage(NeonPauseMenu menu)
    {
        NeonWorldLoading.ReleaseStartupHoldForRestore();
        if (!menu.StartInHouse(NeonMeditationVilla.PropertyId))
        {
            NeonDeveloperMode.TrySwitch(false, "Die Entwicklergarage konnte nicht geöffnet werden.");
            yield break;
        }
        FindFirstObjectByType<NeonVillaTablet>()?.StartBesideDeveloperTablet();
        if (Application.isBatchMode && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            NeonWorldLoading.DismissCover();
            NeonWorldLoading.ClearGarageLaunchCover();
            NeonLaunchCover.Hide();
        }
        else
        {
            yield return NeonStartupChunks.PrepareIndoorCheckpoint();
            if (!NeonWorldLoading.Succeeded)
            {
                NeonDeveloperMode.TrySwitch(false, NeonWorldLoading.Error);
                yield break;
            }
        }
        NeonSaveSystem.SaveGarageArrival();
    }
#endif

    IEnumerator PrepareFontanelles()
    {
        fontanellesReady = false;
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || !streamer.isActiveAndEnabled) yield break;
        var anchor = new GameObject("Fontanelles · gespeicherter Wohnort");
        anchor.transform.SetParent(transform, false);
        anchor.transform.position = NeonFontanellesHouse.Origin;
        var previous = streamer.player;
        bool burst = streamer.CoveredBurst;
        float scale = Time.timeScale;
        try
        {
            // Keep the real chassis and pedestrian still under the opaque restore cover.
            Time.timeScale = 0;
            streamer.player = anchor.transform;
            streamer.CoveredBurst = true;
            float deadline = Time.realtimeSinceStartup + 60;
            var poll = new WaitForSecondsRealtime(.1f);
            while (Time.realtimeSinceStartup < deadline)
            {
                if (NeonWorldMap.NeighborhoodReady(streamer, anchor.transform.position, NeonWorldMap.TravelReach))
                {
                    var house = FindFirstObjectByType<NeonFontanellesHouse>();
                    if (house != null && house.GarageFloor != null) { fontanellesReady = true; break; }
                }
                yield return poll;
            }
        }
        finally
        {
            if (streamer != null)
            {
                if (streamer.player == anchor.transform) streamer.player = previous;
                streamer.CoveredBurst = burst;
            }
            Time.timeScale = scale;
            Destroy(anchor);
        }
    }
}
