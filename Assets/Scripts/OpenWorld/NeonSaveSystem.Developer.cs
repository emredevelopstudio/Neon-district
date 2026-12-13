#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
using System.IO;
using UnityEngine;

public sealed partial class NeonSaveSystem
{
    private static (NeonMissionJournal.State Journal, NeonRaceLeaderboard.State Leaderboard, NeonVillaGarageStorage.State Garage)? careerState;

    private static string DeveloperPath
    {
        get
        {
#if UNITY_EDITOR
            if (IsIsolatedUiTest)
                return UnityEditor.SessionState.GetString("NeonDistrict.MapUi.SavePath", "") + ".developer";
#endif
            return Path.Combine(Application.persistentDataPath, "neon-district-developer-v1.json");
        }
    }

    internal static void ResetDeveloperProfile() => careerState = null;

    internal static void ChangeDeveloperProfile(bool entering)
    {
        if (entering)
            careerState = (NeonMissionJournal.Current, NeonRaceLeaderboard.Capture(), NeonVillaGarageStorage.Capture());

        pendingWaypoint = pendingHasWaypoint = pendingPosition = pendingDoorState = pendingDoorOpen = false;
        pendingInterior = null;
        pendingWaypointLevel = 0;
        PositionRestoreActive = false;
        var restore = entering ? null : careerState;
        NeonMissionJournal.Restore(restore?.Journal);
        NeonRaceLeaderboard.Restore(restore?.Leaderboard);
        NeonVillaGarageStorage.Restore(restore?.Garage, null);
        if (!entering) careerState = null;
    }

    internal static bool TryPrepareDeveloperSession(out string message)
    {
        message = null;
        string path = DeveloperPath;
        bool backup = !TryRead(path, out var data);
        if (backup && !TryRead(path + ".bak", out data))
        {
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return true;
            message = "Der Entwickler-Spielstand konnte nicht gelesen werden.";
            return false;
        }
        if (TryRead(path + ".bak", out var history)) MergeOdometerRecords(history);
        if (!ApplySnapshot(data, backup, out message)) return false;

        // Each developer session starts by the fleet and the tablet.
        pendingInterior = null;
        pendingPosition = pendingDoorState = false;
        message = null;
        return true;
    }
}
#endif
