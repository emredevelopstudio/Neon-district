using System;
using UnityEngine;

internal sealed partial class NeonSceneAwakens
{
    private const float FinaleRadius = 42f;
    private enum FinaleBeat { None, Arrival, Starter, Tape, Save }
    private FinaleBeat finalBeat;
    private NeonFinalEpilogue.Line finalArrival;
    private NeonFinalEpilogue.Line finalStarter;
    private NeonFinalEpilogue.Tape finalTape;
    private float finalBeatUntil, finalInviteRetryAt;
    private bool finalPrompt, hanaPrompt;
    private float hanaFarewellUntil;
    private static Vector3 HanaPosition => FinalePosition + new Vector3(4.3f, 0f, 5.2f);
    private readonly NeonVenueCharacter finaleGuest = new NeonVenueCharacter();
    private bool FinalSequenceActive => finalBeat != FinaleBeat.None;
    private bool FinalCanInteract => finalPrompt || hanaPrompt || FinalSequenceActive;
    private static KeyCode FinaleKey => NeonInputBindings.Key(NeonInputBindings.Action.Interact);
    internal static bool FinaleInteractionVisible => active != null && active.FinalCanInteract && active.Gameplay && !active.Racing;
    internal static bool FinaleUsesInteract => FinaleInteractionVisible && NeonInputBindings.ReadKey(FinaleKey, true);
    private static Vector3 FinalePosition => Anchor(Place.Gleis);
    internal static Vector3 FinaleWaypoint => Waypoint(Place.Gleis);
    internal static bool AtFinaleMeeting(Vector3 position) => (position - FinalePosition).sqrMagnitude <= FinaleRadius * FinaleRadius;

    private static NeonMissionJournal.Objective? FinaleObjective(NeonWorldMap map, bool explicitOnly)
    {
        if (!NeonFinalEpilogue.Invited || NeonFinalEpilogue.Completed) return null;
        var goal = FinaleWaypoint;
        if (explicitOnly && (map?.HasWaypoint != true ||
            (map.Waypoint - new Vector2(goal.x, goal.z)).sqrMagnitude > 1f)) return null;
        var ui = NeonFinalEpilogue.Current.ui;
        return new NeonMissionJournal.Objective(ui.title, ui.objective, goal);
    }

    private void UpdateFinalEpilogue(bool indoors)
    {
        if (rideLive || NeonLateShift.IsRunning ||
            NeonThursdayRuns.IsRunning || car.GetComponent<NeonCitySprintController>()?.IsActive == true ||
            car.GetComponent<NeonDriftZoneController>()?.TimedRunActive == true ||
            car.GetComponent<NeonDriftZoneController>()?.MenuOpen == true)
        {
            ClearFinalSequence();
            return;
        }

        if (Time.unscaledTime >= finalInviteRetryAt && NeonFinalEpilogue.Current != null &&
            !(NeonFinalEpilogue.Invited && !NeonFinalEpilogue.Completed))
        {
            finalInviteRetryAt = Time.unscaledTime + 2f;
            var career = NeonCareerOverview.Capture();
            if (!NeonFinalEpilogue.Completed)
            {
                if (NeonFinalEpilogue.Eligible(career)) NeonSaveSystem.Instance.CommitFinalEpilogue(false);
            }
            else if (!NewcomerWaiting && NeonFinalEpilogue.PerfectPending(career)) DeliverPerfectCareer();
        }

        bool atYard = !indoors && AtFinaleMeeting(Player);
        bool keysHere = atYard && NeonLateShift.HanaKeysPending(NeonLateShift.Saved);
        hanaPrompt = keysHere && !Seated && Near(HanaPosition, 3.5f) && !Speaking && !FinalSequenceActive;
        if (keysHere || atYard && Time.time < hanaFarewellUntil)
        {
            finaleGuest.Show("hana", HanaPosition, Quaternion.Euler(0, 215, 0), NeonSaveSystem.Instance.transform);
            if (hanaPrompt)
            {
                finalPrompt = false;
                if (NeonInputBindings.ReadKey(FinaleKey, true))
                {
                    if (NeonLateShift.ReceiveHanaKeys())
                    {
                        seen = NeonMissionJournal.Current;
                        SyncJourney();
                        string words = NeonLateShiftData.Current.schluessel.text;
                        hanaFarewellUntil = Time.time + ReadSeconds(words);
                        Say(NeonLateShiftData.Find("hana").name, words, ReadSeconds(words));
                    }
                    else Say(NeonLateShiftData.Find("hana").name, NeonFinalEpilogue.Current.ui.savePending);
                }
                return;
            }
        }
        finalPrompt = !NeonFinalEpilogue.Completed && atYard && NeonFinalEpilogue.Invited && !Speaking && Time.time >= frameUntil &&
            Stopped;
        if (!finalPrompt)
        {
            ClearFinalSequence(keepGuest: keysHere || atYard && Time.time < hanaFarewellUntil);
            return;
        }

        StageFriends(ReturnMeet);
        var data = NeonFinalEpilogue.Current;
        bool interact = NeonInputBindings.ReadKey(FinaleKey, true);
        if (finalBeat == FinaleBeat.None && interact && !NeonWorldAmbience.StoryVoiceBusy &&
            NeonFinalEpilogue.Eligible(NeonCareerOverview.Capture()))
        {
            string vehicle = selection?.ActiveVehicleId;
            finalArrival = NeonFinalEpilogue.Arrival(data, vehicle);
            finalStarter = NeonFinalEpilogue.StarterArrival(data, vehicle, NeonMissionJournal.Current);
            finalTape = Array.Find(data.tapes, tape => tape.id == NeonFinalEpilogue.FinalTape);
            finalBeat = FinaleBeat.Arrival;
            finalBeatUntil = Time.time + ReadSeconds(finalArrival.text);
        }
        else if (finalBeat == FinaleBeat.Arrival && finalStarter != null && Time.time >= finalBeatUntil)
        {
            finalBeatUntil = Time.time + ReadSeconds(finalStarter.text);
            finalBeat = FinaleBeat.Starter;
        }
        else if ((finalBeat is FinaleBeat.Arrival or FinaleBeat.Starter) && Time.time >= finalBeatUntil)
        {
            float playback = NeonWorldAmbience.PlayTapeVoice(finalTape.id);
            finalBeatUntil = Time.time + Mathf.Max(ReadSeconds(finalTape.text), playback + .35f);
            finalBeat = FinaleBeat.Tape;
        }
        else if ((finalBeat == FinaleBeat.Tape && Time.time >= finalBeatUntil) ||
                 (finalBeat == FinaleBeat.Save && interact))
        {
            if (NeonSaveSystem.Instance.CommitFinalEpilogue(true)) ClearFinalSequence();
            else finalBeat = FinaleBeat.Save;
        }
    }

    // 100 % career after Side D and Leon's welcome: one radio message, kept in the phone inbox.
    private static void DeliverPerfectCareer()
    {
        var line = NeonFinalEpilogue.Current.perfect;
        var state = NeonMissionJournal.Current.lateShift ??= new NeonLateShift.State();
        var message = NeonLateShift.AddOneTimeMessage(state, line.id, line.speaker, line.text);
        if (message == null) return;
        NeonSaveSystem.RequestAutosave();
        NeonLateShift.QueueReactions(new System.Collections.Generic.List<NeonLateShift.Message> { message });
    }

    private static float ReadSeconds(string text) => Mathf.Max(5f, text.Length / 17f + 1f);

    private void ClearFinalSequence(bool keepGuest = false)
    {
        if (!keepGuest) { finaleGuest.Clear(); hanaFarewellUntil = 0; }
        hanaPrompt = false;
        if (finalBeat == FinaleBeat.Tape) NeonWorldAmbience.StopTapeVoice();
        finalPrompt = false;
        finalBeat = FinaleBeat.None;
        finalArrival = null;
        finalStarter = null;
        finalTape = null;
    }

    private void DrawFinalEpilogue()
    {
        var ui = NeonFinalEpilogue.Current.ui;
        if (hanaPrompt)
        {
            NeonCareerCaption.Draw(NeonLateShiftData.Find("hana").name, NeonLateShiftData.Current.schluessel.aktion,
                NeonInputBindings.Label(NeonInputBindings.Action.Interact));
            return;
        }
        switch (finalBeat)
        {
            case FinaleBeat.Arrival: NeonCareerCaption.Draw(finalArrival.speaker, finalArrival.text, null); break;
            case FinaleBeat.Starter: NeonCareerCaption.Draw(finalStarter.speaker, finalStarter.text, null); break;
            case FinaleBeat.Tape: NeonCareerCaption.Draw(finalTape.speaker, finalTape.text, null); break;
            case FinaleBeat.Save: NeonCareerCaption.Draw(ui.title, ui.savePending, NeonInputBindings.Label(NeonInputBindings.Action.Interact)); break;
            default: NeonCareerCaption.Draw(ui.title, ui.interact, NeonInputBindings.Label(NeonInputBindings.Action.Interact)); break;
        }
    }

#if UNITY_EDITOR
    internal static Vector3 FinaleQaPosition => RoadPoint(FinaleWaypoint.x, FinaleWaypoint.z) + Vector3.up * .7f;

    internal static void SeedFinaleQaStory(NeonMissionJournal.State journal)
    {
        journal.introPending = false;
        journal.missions.Clear();
        journal.missions.Add(new NeonMissionJournal.Entry { id = NeonNightRun.MissionId, step = NeonNightRun.CompletedStep, choice = 2 });
        for (int i = 0; i < Ids.Length; ++i)
            journal.missions.Add(new NeonMissionJournal.Entry { id = Ids[i], step = Done, choice = i == 2 ? 1 : 0 });
        journal.missions.Add(new NeonMissionJournal.Entry { id = EastGateMissionId, step = TapeReturned, choice = 1 });
        journal.missions.Add(new NeonMissionJournal.Entry { id = SideCMissionId, step = Done, choice = 1, routeVersion = 1 });
        for (int i = 0; i < book.Length; ++i)
        {
            var chapter = (ChapterMission)i;
            journal.missions.Add(new NeonMissionJournal.Entry
            {
                id = book[i].id, step = book[i].moments.Length, routeVersion = 1,
                choice = chapter is ChapterMission.Invite or ChapterMission.Race ? 1 : 0,
                vehicle = chapter is ChapterMission.Home or ChapterMission.Selection or ChapterMission.Night ?
                    NeonFinalEpilogue.BMW : null
            });
        }
    }
#endif
}
