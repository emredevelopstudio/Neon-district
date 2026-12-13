#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using UnityEngine;
using OwnedData = NeonGarageInventory;

public sealed partial class NeonSaveSystem
{
#if UNITY_EDITOR
    internal static void WritePoliceQaSave(string source, string path, bool warning = false)
    {
        if (!IsIsolatedUiTest || !UnityEditor.SessionState.GetBool(NeonPolicePursuitData.QaKey, false) ||
            path != NeonCareerTestFiles.SavePath ||
            System.IO.File.Exists(path) || System.IO.File.Exists(path + ".bak") || !TryRead(source, out var data) ||
            data.journal?.prologue is not (null or NeonPrologueData.Phase.None) || NeonPolicePursuitData.Current == null)
            throw new InvalidOperationException("Police QA requires an unused isolated save and a post-prologue fixture.");
        var book = NeonPolicePursuitData.Current;
        var inventory = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
        inventory.nightHeat = warning ? default : new NeonCityHeatState { level = 2, peak = 2 };
        data.ownedVehiclesJson = JsonUtility.ToJson(inventory);
        SetOutsidePose(data, book.qaPosition, book.qaYaw);
        data.hasWaypoint = false;
        data.poiLayoutRevision = NeonExactPoiLayout.ActiveRevision;
        WriteVerified(path, path + ".bak", JsonUtility.ToJson(data));
    }
#endif

    internal bool SettleNightHeat(NeonCityHeatState expected, NeonCityHeatState next, int walletChange, out int credited)
    {
        credited = 0;
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || !collection.NightHeat.Equals(expected) ||
            expected.level == 0 || next.level != 0 || !next.Valid) return false;
        try
        {
            var data = CaptureAtCheckpoint(true);
            var replacement = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            replacement.nightHeat = next;
            int paid = walletChange < 0 ? replacement.PayFine(-walletChange) : 0;
            var reactions = walletChange >= 0 && expected.Peak >= 2
                ? StageCrewReactions(data, NeonCrewReactionData.HeatCooldown, heat: expected.Peak) : null;
            WriteEventSettlement(data, replacement, Math.Max(walletChange, 0));
            PublishCrewReactions(data, reactions);
            PlayerPrefs.Save();
            credited = walletChange < 0 ? -paid : walletChange;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Nacht-Heat: " + error.Message);
            return false;
        }
    }

    internal bool AwardCitySprint(string run, NeonCitySprintData.Route route, int milliseconds, out int medal, out int credits)
    {
        medal = credits = 0;
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || selection.RaceSelectionActive) return false;
        try
        {
            var data = Capture();
            var progress = data.leaderboard.citySprints ??= new NeonCitySprintProgress();
            bool hadGold = progress.results.Exists(result => result.bestMedal == 3);
            if (!progress.Record(run, route, milliseconds, out int achieved)) return false;
            var replacement = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            int reward = NeonPlayerPropertyCatalog.AddEventBonus(route.CreditsFor(achieved));
            replacement.nightHeat.AddRisk(reward);
            var reactions = achieved == 3 && !hadGold
                ? StageCrewReactions(data, NeonCrewReactionData.EventGold, NeonCrewReactionData.CitySprint) : null;
            WriteEventSettlement(data, replacement, reward);
            PublishCrewReactions(data, reactions);
            PlayerPrefs.Save();
            medal = achieved;
            credits = reward;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Innenstadt-Sprint: " + error.Message);
            return false;
        }
    }
}
