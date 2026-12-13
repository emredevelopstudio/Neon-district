using System;
using System.Collections.Generic;
#if UNITY_EDITOR
using System.IO;
#endif
using UnityEngine;

public sealed partial class NeonSaveSystem
{
    internal bool CommitFinalEpilogue(bool complete)
    {
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || selection.RaceSelectionActive) return false;
        if (NeonFinalEpilogue.Completed) return complete;
        var current = NeonMissionJournal.Current;
        var next = current.lateShift == null ? new NeonLateShift.State() :
            JsonUtility.FromJson<NeonLateShift.State>(JsonUtility.ToJson(current.lateShift));
        if (!NeonFinalEpilogue.Stage(next, NeonFinalEpilogue.Current, NeonFinalEpilogue.Eligible(NeonCareerOverview.Capture()),
            complete, out var message)) return false;
        try
        {
            var data = Capture();
            SetCheckpointLocation(data);
            data.journal = NeonMissionJournal.WithLateShift(current, next);
            WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
        }
        catch (Exception error)
        {
            Debug.LogWarning("Could not save Midnight Yard finale. " + error.Message);
            return false;
        }
        current.lateShift = next;
        NeonLateShift.QueueReactions(new List<NeonLateShift.Message> { message });
        return true;
    }

#if UNITY_EDITOR
    internal static void WriteFinaleQaSave(string source, string path, Vector3 position)
    {
        if (!IsIsolatedUiTest || NeonDeveloperMode.Active ||
            path != UnityEditor.SessionState.GetString("NeonDistrict.MapUi.SavePath", "") || File.Exists(path) || File.Exists(path + ".bak"))
            throw new InvalidOperationException("The finale QA save path must be isolated and unused.");
        if (!TryRead(source, out var data))
            throw new InvalidOperationException("Cannot read the chapter two QA fixture.");

        data.journal ??= new NeonMissionJournal.State();
        NeonSceneAwakens.SeedFinaleQaStory(data.journal);
        const string starter = GarageVehicleCollection.E46Id;
        var garage = JsonUtility.FromJson<NeonGarageInventory>(data.ownedVehiclesJson);
        if (garage.format == 0) garage.Migrate();
        if (garage.ByModel(starter) == null)
        {
            garage.Add(NeonOwnedVehicle.Stock(starter));
            for (int i = 0; i < WorkshopCategoryCount; i++)
                AddMissingEntry(data, data.version < WorkshopRideHeightVersion ?
                    WorkshopPrefix + starter + "." + i : NeonTuningProfile.LevelKey(starter, i));
            foreach (string key in PerVehicleUpgrades) AddMissingEntry(data, UpgradePrefix + key + starter);
        }
        data.ownedVehiclesJson = JsonUtility.ToJson(garage);
        data.activeVehicle = data.journal.introVehicleId = starter;

        var club = new NeonLateShift.State { introduced = true, rank = 3, thursday = new NeonThursdayRuns.Progress() };
        foreach (var rival in NeonLateShiftData.Current.rivalen) club.defeated.Add(rival.id);
        foreach (var run in NeonThursdayData.Current.runs)
            if (!club.thursday.Record(run, club.thursday.receipt + 1,
                run.IsDrift ? run.target : run.target - 1, run.minimumHeat, out _))
                throw new InvalidOperationException("Cannot seed Thursday run " + run.id);
        data.journal.lateShift = club;

        data.leaderboard ??= new NeonRaceLeaderboard.State();
        data.leaderboard.citySprints = new NeonCitySprintProgress();
        foreach (var route in NeonCitySprintData.Current.routes)
            if (!data.leaderboard.citySprints.Record(Guid.NewGuid().ToString("N"), route, (int)(route.bronze.seconds * 1000),
                out int medal) || medal < 1) throw new InvalidOperationException("Cannot seed city sprint " + route.id);
        data.leaderboard.harborDrift = default;
        if (!data.leaderboard.harborDrift.TryRecord(Guid.NewGuid().ToString("N"),
            NeonDriftScore.MedalTarget(NeonDriftMedal.Bronze), true, out _))
            throw new InvalidOperationException("Cannot seed the harbor drift medal.");

        data.garageStorage = NeonVillaGarageStorage.NewStarter();
        foreach (var home in data.garageStorage.homes) home.owned = true;
        data.insideVilla = false;
        data.interior = null;
        data.hasWaypoint = false;
        data.hasVehiclePosition = true;
        data.vehicleX = position.x;
        data.vehicleY = position.y;
        data.vehicleZ = position.z;
        data.vehicleYaw = 0;
        data.poiLayoutRevision = NeonExactPoiLayout.ActiveRevision;
        WriteVerified(path, path + ".bak", JsonUtility.ToJson(data));
    }
#endif
}
