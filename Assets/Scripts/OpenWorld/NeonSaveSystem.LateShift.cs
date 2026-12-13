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
    internal bool AwardLateShift(NeonLateShiftData.Rival rival)
    {
        if (rival == null || !NeonLateShift.Available || LocalGarage == null || IsIsolatedTest() || !SaveReady(out _)) return false;
        try
        {
            var current = NeonMissionJournal.Current;
            var progress = NeonLateShift.PrepareVictory(current.lateShift, rival);
            if (progress == null) return NeonLateShift.Defeated(rival);
            var data = Capture();
            if (current.lateShift?.tracked == rival.id && data.hasWaypoint &&
                NeonLateShift.IsRivalWaypoint(rival, new Vector2(data.waypointX, data.waypointZ))) data.hasWaypoint = false;
            data.journal = NeonMissionJournal.WithLateShift(current, progress);
            var reactions = StageCrewReactions(data, NeonCrewReactionData.RivalWin, rival.id);
            var replacement = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            string vehicle = rival.belohnung.fahrzeugId;
            bool grant = !string.IsNullOrEmpty(vehicle) && replacement.ByModel(vehicle) == null;
            int firstStockKey = data.integers.Count;
            if (grant)
            {
                if (Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(vehicle)) == null) return false;
                replacement.Add(NeonOwnedVehicle.Stock(vehicle));
                AddLateShiftVehicle(data, vehicle);
            }
            int reward = NeonPlayerPropertyCatalog.AddEventBonus(rival.belohnung.credits);
            if (rival.showdown.typ == "sprint") replacement.nightHeat.AddRisk(reward);
            WriteEventSettlement(data, replacement, reward, grant);
            current.lateShift = data.journal.lateShift;
            NeonLateShift.QueueReactions(reactions);
            if (grant)
                for (int i = firstStockKey; i < data.integers.Count; i++)
                    if (!data.integers[i].exists) PlayerPrefs.DeleteKey(data.integers[i].key);
            PlayerPrefs.Save();
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Spätschicht: " + error.Message);
            return false;
        }
    }

    private static void AddLateShiftVehicle(Snapshot data, string id)
    {
        var home = data.garageStorage.homes.Find(item => item.homeId == NeonPlayerPropertyCatalog.StarterHomeId);
        if (home == null)
        {
            home = new NeonVillaGarageStorage.Home { homeId = NeonPlayerPropertyCatalog.StarterHomeId, hasOwnership = true, owned = true };
            data.garageStorage.homes.Add(home);
        }
        if (!home.vehicles.Contains(id)) home.vehicles.Add(id);
        for (int i = 0; i < WorkshopCategoryCount; i++) data.integers.Add(new Entry { key = NeonTuningProfile.LevelKey(id, i) });
        foreach (int category in NeonTuningProfile.OwnedPartCategories)
            data.integers.Add(new Entry { key = NeonTuningProfile.PartOwnershipKey(id, category) });
        data.integers.Add(new Entry { key = WorkshopPrefix + id + BaselineSuffix });
        foreach (string key in PerVehicleUpgrades) data.integers.Add(new Entry { key = UpgradePrefix + key + id });
        foreach (string key in RidgeRecords) data.integers.Add(new Entry { key = RidgeRecordPrefix + id + "." + key });
        data.integers.Add(new Entry { key = NeonRingSession.RecordPrefix + id + ".lap" });
        AddIntIfPresent(data, NeonVehicleOdometer.KeyPrefix + id);
    }
}
