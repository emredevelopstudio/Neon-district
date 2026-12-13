#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using UnityEngine;
using OwnedData = NeonGarageInventory;

public sealed partial class NeonSaveSystem
{
    // Story 2026-12-03: one step of "Die Stadt gehoert den Schnellsten" together with its prize and phone messages.
    internal bool CommitCityStory(int step, int reward, NeonCityStoryData.Line[] phone)
    {
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || reward < 0 || step < 1 || step > 255) return false;
        try
        {
            var current = NeonMissionJournal.Current;
            var next = JsonUtility.FromJson<NeonMissionJournal.State>(JsonUtility.ToJson(current));
            next.missions ??= new List<NeonMissionJournal.Entry>();
            var entry = next.missions.Find(item => item.id == NeonCityStoryData.MissionId);
            if (step != (entry?.step ?? 0) + 1) return false;
            if (entry == null) next.missions.Add(entry = new NeonMissionJournal.Entry { id = NeonCityStoryData.MissionId });
            entry.step = step;
            next.introPending = false;
            next.introBmwStartMetres = 0;
            List<NeonLateShift.Message> added = null;
            if (phone != null)
                foreach (var line in phone)
                {
                    var message = NeonLateShift.AddOneTimeMessage(next.lateShift ??= new NeonLateShift.State(), line.id, line.speaker, line.text);
                    if (message != null) (added ??= new List<NeonLateShift.Message>()).Add(message);
                }
            if (!NeonMissionJournal.Valid(next)) return false;
            var data = Capture();
            data.journal = next;
            var replacement = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            WriteEventSettlement(data, replacement, reward);
            NeonMissionJournal.Restore(next);
            if (added != null) NeonLateShift.QueueReactions(added);
            PlayerPrefs.Save();
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Stadt-Story: " + error.Message);
            return false;
        }
    }
}
