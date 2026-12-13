using System.Collections.Generic;
using UnityEngine;

public sealed partial class NeonSaveSystem
{
    private static List<NeonLateShift.Message> StageCrewReactions(Snapshot data, string trigger, string subject = null, int heat = 0)
    {
        var old = data.journal.lateShift;
        var next = old == null ? new NeonLateShift.State() : JsonUtility.FromJson<NeonLateShift.State>(JsonUtility.ToJson(old));
        var added = NeonLateShift.AddReactions(next, trigger, subject, heat);
        if (added != null) data.journal = NeonMissionJournal.WithLateShift(data.journal, next);
        return added;
    }

    private static void PublishCrewReactions(Snapshot data, List<NeonLateShift.Message> reactions)
    {
        if (reactions == null) return;
        NeonMissionJournal.Current.lateShift = data.journal.lateShift;
        NeonLateShift.QueueReactions(reactions);
    }
}
