using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class NeonPauseMenu
{
    private static readonly string[] OnlinePauseItems = { "Spiel fortsetzen", "Spiel speichern", "Weltkarte", "Geistermodus", "Einstellungen", "Zum Hauptmenü", "Drohnenmodus" };
    private static readonly string[] OnlinePauseIcons = { "play", null, "map", "online", "settings", "restart", null };
    private NeonVillaPresence onlineVilla;
    private bool joiningVilla, leavingVilla;
    internal static string MultiplayerExitNotice { get; set; }

    private void ConnectToVilla()
    {
        if (joiningVilla || multiplayerSession == null) return;
        joiningVilla = true;
        MultiplayerStatus("Verbindung zur gemeinsamen Villa wird aufgebaut …");
        if (onlineVilla == null) onlineVilla = gameObject.AddComponent<NeonVillaPresence>();
        StartCoroutine(JoinVilla());
    }

    private IEnumerator JoinVilla()
    {
        yield return onlineVilla.Connect(multiplayerSession, multiplayerKey);
        if (onlineVilla.Error != null)
        {
            yield return onlineVilla.Leave();
            joiningVilla = false;
            MultiplayerStatus(onlineVilla.Error, true);
            yield break;
        }

        var villa = FindAnyObjectByType<NeonMeditationVilla>();
        var transition = car != null ? car.GetComponent<VillaGarageTransition>() : null;
        Resume();
        var save = NeonSaveSystem.Instance;
        NeonSaveSystem.OnlineCheckpoint checkpoint = null;
        if (save != null) save.TryReadOnlineCheckpoint(onlineVilla.AccountId, out checkpoint);
        if (checkpoint != null)
        {
            var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
            if (selection == null || !selection.TryRestoreOnlineVehicle(checkpoint.vehicle, FindFirstObjectByType<GarageVehicleCollection>()))
                checkpoint = null;
        }

        bool restoredRoad = false;
        if (checkpoint != null && checkpoint.onRoad && transition != null && walker != null && !walker.IsOnFoot)
        {
            var restore = gameObject.AddComponent<NeonSavedPositionRestore>();
            yield return restore.Restore(checkpoint.roadPosition, Quaternion.Euler(0f, checkpoint.roadYaw, 0f));
            restoredRoad = restore.Succeeded;
            restore.RestoreInterpolation();
            Destroy(restore);
        }
        var interior = checkpoint?.interior;
        bool joined = villa != null && walker != null && transition != null &&
            (restoredRoad || (interior != null && string.IsNullOrEmpty(interior.homeId)
                ? transition.EnterVillaForHouseStart() : transition.EnterMeditationForMultiplayer()));
        if (!joined)
        {
            yield return onlineVilla.Leave();
            joiningVilla = false;
            ShowMainMenu("Die Online-Villa konnte nicht geöffnet werden. Bitte versuche es erneut.");
            yield break;
        }

        bool restoredInterior = false;
        if (!restoredRoad && interior != null)
        {
            restoredInterior = transition.TryRestoreInteriorState(interior) || transition.TryRestoreChangedGarageLayout(interior);
            var streamer = FindFirstObjectByType<NeonWorldStreamer>();
            if (streamer != null && !walker.IsOnFoot) streamer.player = car.transform;
        }
        if (checkpoint != null) FindFirstObjectByType<NeonWorldMap>()?.RestoreOnlineWaypoint(checkpoint);
        onlineVilla.Enter(walker, villa, restoredInterior, checkpoint != null && checkpoint.ghost);
        if (!Application.isBatchMode)
        {
            NeonWorldLoading.ShowStartupCover();
            yield return NeonWorldLoading.PrepareCurrentArea();
            if (!NeonWorldLoading.Succeeded)
            {
                MultiplayerExitNotice = NeonWorldLoading.Error;
                yield return ReturnFromVilla();
                yield break;
            }
        }
        save?.BeginSession();
        joiningVilla = false;
    }

    private IEnumerator ReturnFromVilla()
    {
        if (leavingVilla) yield break;
        leavingVilla = true;
        NeonLaunchCover.Show();
        NeonSaveSystem.Instance?.EndSession();
        if (onlineVilla != null) yield return onlineVilla.Leave();
        Resume();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
