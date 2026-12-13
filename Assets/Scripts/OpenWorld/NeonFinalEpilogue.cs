using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonFinalEpilogue
{
    internal const string Resource = "StoryData/final_epilogue";
    internal const string BMW = "bmw", Porsche = "porsche_911_gt3_rs_992";
    internal const string FallbackVehicle = "other";
    internal const string SideA = "prologue_niko_kassette", EastGate = "east-gate-side-b", Lookout = "night-tape-0-0", FinalTape = "final_tape_gleis7";
#if UNITY_EDITOR
    internal const string QaSessionKey = "NeonDistrict.FinalEpilogue.Qa";
#endif

    [Serializable] internal sealed class Line { public string id, speaker, text; }
    [Serializable] internal sealed class Tape { public string id, title, speaker, text, location; }
    [Serializable] internal sealed class Labels
    {
        public string title, badge, objective, interact, gps, savePending, archive, back, locked, listen, stop;
    }

    [Serializable] internal sealed class Book
    {
        public int version;
        public Labels ui;
        public Line invite, completion, starterArrival;
        // Optional extra once the whole career reaches 100 % (after Side D).
        public Line perfect;
        public Line[] vehicles;
        public Tape[] tapes;
    }

    private static Book book;
    private static bool loaded;
    internal static Book Current
    {
        get
        {
            if (loaded) return book;
            loaded = true;
            if (TryParse(NeonLateShiftData.StoryJson(Resource), out book)) return book;
            Debug.LogWarning("Invalid or missing finale data at Resources/" + Resource);
            return null;
        }
    }

    internal static bool Completed => NeonLateShift.Saved?.finalEpilogueCompleted == true;
    internal static bool Invited => Current != null && NeonLateShift.Saved?.reactionIds?.Contains(Current.invite.id) == true;
    // Side D closes the story right after the big night drive (chapter nine). 100 % stays an extra goal with its own
    // message (perfect), it never holds back the ending.
    internal static bool Eligible(NeonCareerOverview career) => career.Epilogue;
    internal static bool PerfectPending(NeonCareerOverview career) => Completed && career.Percent == 100 && Current?.perfect != null &&
        NeonLateShift.Saved?.reactionIds?.Contains(Current.perfect.id) != true;

    internal static Line Arrival(Book data, string vehicleId) =>
        Array.Find(data.vehicles, line => line.id == vehicleId) ??
        Array.Find(data.vehicles, line => line.id == FallbackVehicle);

    internal static Line StarterArrival(Book data, string vehicleId, NeonMissionJournal.State journal) =>
        !string.IsNullOrEmpty(vehicleId) && vehicleId == journal?.introVehicleId ? data.starterArrival : null;

    internal static bool TapeUnlocked(string id, NeonMissionJournal.State journal) => id switch
    {
        // Seite A plays on Niko's pickup ride, which ends the prologue with the first own car.
        SideA => journal != null && journal.prologue == NeonPrologueData.Phase.None && !string.IsNullOrEmpty(journal.introVehicleId),
        EastGate => NeonSceneAwakens.SideBHeard(journal),
        Lookout => NeonMissionJournal.Find(journal, "night-tape")?.step >= 1,
        FinalTape => journal?.lateShift?.finalEpilogueCompleted == true,
        _ => false
    };

    internal static bool Stage(NeonLateShift.State state, Book data, bool eligible, bool complete, out NeonLateShift.Message message)
    {
        message = null;
        if (!eligible || state.finalEpilogueCompleted || data == null) return false;
        bool invited = state.reactionIds?.Contains(data.invite.id) == true;
        if (complete != invited) return false;
        var line = complete ? data.completion : data.invite;
        message = NeonLateShift.AddOneTimeMessage(state, line.id, line.speaker, line.text);
        if (message == null) return false;
        state.finalEpilogueCompleted = complete;
        return true;
    }

    internal static bool TryParse(string json, out Book data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (candidate?.version != 1 || candidate.ui == null || !ValidLine(candidate.invite) ||
            !ValidLine(candidate.completion) || candidate.invite.id == candidate.completion.id) return false;
        var ui = candidate.ui;
        foreach (string label in new[] { ui.title, ui.badge, ui.objective, ui.interact, ui.gps, ui.savePending,
            ui.archive, ui.back, ui.locked, ui.listen, ui.stop })
            if (!NeonLateShiftData.Text(label, 160)) return false;

        var vehicles = new HashSet<string>(StringComparer.Ordinal)
        {
            GarageVehicleCollection.E46Id, "nissan_skyline_rb26", GarageVehicleCollection.SupraId, BMW, Porsche, FallbackVehicle
        };
        if (candidate.vehicles?.Length != vehicles.Count) return false;
        foreach (var line in candidate.vehicles)
            if (!ValidLine(line) || !vehicles.Remove(line.id)) return false;
        var starter = candidate.starterArrival;
        // JsonUtility can deserialize an omitted inline object as an empty object.
        if (starter != null && string.IsNullOrEmpty(starter.id) &&
            string.IsNullOrEmpty(starter.speaker) && string.IsNullOrEmpty(starter.text))
            candidate.starterArrival = null;
        else if (starter != null && (!ValidLine(starter) || starter.id == candidate.invite.id ||
            starter.id == candidate.completion.id || HasVehicleLine(candidate.vehicles, starter.id)))
            return false;
        var perfect = candidate.perfect;
        if (perfect != null && string.IsNullOrEmpty(perfect.id) &&
            string.IsNullOrEmpty(perfect.speaker) && string.IsNullOrEmpty(perfect.text))
            candidate.perfect = null;
        else if (perfect != null && (!ValidLine(perfect) || perfect.id == candidate.invite.id ||
            perfect.id == candidate.completion.id || perfect.id == candidate.starterArrival?.id || HasVehicleLine(candidate.vehicles, perfect.id)))
            return false;

        var tapes = new HashSet<string>(StringComparer.Ordinal) { SideA, EastGate, Lookout, FinalTape };
        if (candidate.tapes?.Length != tapes.Count) return false;
        foreach (var tape in candidate.tapes)
            if (tape == null || !tapes.Remove(tape.id) || !NeonLateShiftData.Text(tape.title, 100) ||
                !NeonLateShiftData.Text(tape.location) || !NeonLateShiftData.Text(tape.speaker, 100) || !NeonLateShiftData.Text(tape.text)) return false;
        data = candidate;
        return true;
    }

    private static bool ValidLine(Line line) => line != null && NeonLateShiftData.Key(line.id) &&
        NeonLateShiftData.Text(line.speaker, 100) && NeonLateShiftData.Text(line.text);

    private static bool HasVehicleLine(Line[] lines, string id)
    {
        foreach (var line in lines) if (line != null && line.id == id) return true;
        return false;
    }
}
