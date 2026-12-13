using System;
using UnityEngine;

[Serializable]
internal sealed class NeonJourneyData
{
    [Serializable] internal sealed class Decision { public string mission, first, second; }
    public NeonFinalEpilogue.Line invitation;
    public string invitePrompt, soundcheck, briefingTitle, briefingTask, briefing, dismissTask, dismiss;
    public string jonaYard, forkApproach, forkStop, forkWait, forkClear, journalTitle, favorite, departureCar;
    public Decision[] decisions;

    private static NeonJourneyData book;
    internal static NeonJourneyData Current => book ??=
        JsonUtility.FromJson<NeonJourneyData>(NeonLateShiftData.StoryJson("StoryData/night_journey"));
}
