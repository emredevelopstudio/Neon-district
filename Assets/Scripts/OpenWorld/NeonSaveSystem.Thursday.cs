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
    internal bool AwardThursdayRun(NeonThursdayData.Run run, int receipt, int value, int heat, out int credits)
    {
        credits = 0;
        if (LocalGarage == null || !NeonThursdayRuns.Available || run == null || NeonThursdayData.Find(run.id) != run ||
            IsIsolatedTest() || !SaveReady(out _)) return false;
        try
        {
            var data = Capture();
            var old = data.journal.lateShift;
            var next = old == null ? new NeonLateShift.State() : JsonUtility.FromJson<NeonLateShift.State>(JsonUtility.ToJson(old));
            var progress = next.thursday ??= new NeonThursdayRuns.Progress();
            if (!progress.Record(run, receipt, value, heat, out var stats)) return false;
            int reward = NeonPlayerPropertyCatalog.AddEventBonus(run.credits);
            NeonLateShift.Append(next, run.speaker, $"{run.confirmation}\n{run.title} · Lauf {stats.count:N0} · {run.Format(value)} · +{reward:N0} Cr");
            data.journal = NeonMissionJournal.WithLateShift(data.journal, next);
            var inventory = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            if (run.type == "sprint") inventory.nightHeat.AddRisk(reward);
            WriteEventSettlement(data, inventory, reward);
            NeonMissionJournal.Current.lateShift = next;
            PlayerPrefs.Save();
            credits = reward;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Donnerstagsfahrt: " + error.Message);
            return false;
        }
    }
}
