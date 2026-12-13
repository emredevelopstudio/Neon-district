using System;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonPrologueData
{
    internal const string Resource = "StoryData/prologue_start";
    internal const string LoanModel = "lamborghini_svj";
    internal const int LegacyFee = 6000;
    private const int DefaultFee = 30000;
    internal static int Fee => Current?.fee ?? DefaultFee;
    // Delivery and Shopping retain their original persisted numeric values.
    internal enum Phase { None, Delivery, Shopping, Approach, Meeting, Race, Handoff }
    internal const int TutorialMask = 255;
#if UNITY_EDITOR
    internal const string QaKey = "NeonDistrict.Prologue.Preview";
#endif
    [Serializable] internal sealed class Line { public string id, speaker, text; }
    [Serializable] internal sealed class TutorialStep
    {
        public string text;
        public string[] actions;
        internal NeonInputBindings.Action[] Bindings { get; set; }
        internal int Mask { get; set; }
    }

    [Serializable] internal sealed class Race
    {
        public Vector3 spawn, meeting, finish;
        public float spawnYaw, meetingYaw, finishYaw, meetingRadius, meetingInteractRadius, meetingSpeedKmh, finishHalfWidth;
        public string rivalModel;
        public float rivalLeadMetres, rivalSpeedKmh, rivalAcceleration, rivalBraking;
        public int countdownSeconds, loanInductionLevel;
        internal Pose Meeting => new Pose(meeting + Vector3.up * .8f, Quaternion.Euler(0, meetingYaw, 0));
        internal bool WithinMeeting(Vector3 point, Vector3 martin, float radius)
        {
            Vector3 delta = point - Vector3.Lerp(meeting, martin, .5f);
            return delta.x * delta.x + delta.z * delta.z <= radius * radius;
        }
        internal bool AtMeeting(Vector3 point, float kmh, Vector3 martin, bool interact = false) =>
            kmh >= 0f && kmh < meetingSpeedKmh && WithinMeeting(point, martin, interact ? meetingInteractRadius : meetingRadius);
    }
    [Serializable] internal sealed class Pickup
    {
        public string model, skipHint;
        public Line invitation, cassette, arrival;
        public Vector3 approach, stop, roadDeparture, pickupCamera, passengerEye, chaseCamera, yardCamera, marketStop;
        public Vector2 driveCuts;
        public float approachSeconds, invitationSeconds, boardingSeconds, driveSeconds, arrivalSeconds, fadeSeconds, skipAfter, castWaitSeconds;
        internal float BoardAt => approachSeconds + invitationSeconds;
        internal float DriveAt => BoardAt + boardingSeconds;
        internal float ArrivalAt => DriveAt + driveSeconds;
        internal float Duration => ArrivalAt + arrivalSeconds;
    }
    [Serializable] internal sealed class Book
    {
        public int version, fee;
        public string title, loanLabel, deliveryObjective, handoffObjective, buyObjective, openDealer,
            garageTitle, garageObjective, garageFootObjective, tryAgain, travelBlocked, wrongPurchase,
            arrivalFailed, parked, gleisInvite, nightCar, garageMemory, terraceMemory;
        public string approachObjective, meetingObjective, meetingPrompt, raceObjective, tutorialLabel, raceHud, countdownHud, boardingHud;
        public Line delivery, handoff, garage, opening, meeting, win, second;
        public TutorialStep[] tutorial;
        public Race race;
        public Pickup pickup;
    }
    private static Book current;
    internal static Book Current
    {
        get
        {
            if (current != null) return current;
            string json = NeonLateShiftData.StoryJson(Resource);
            return json != null && TryLoad(json, out current) ? current : null;
        }
    }
    internal static Phase Stage => NeonMissionJournal.Current.prologue;
    internal static bool Pending => Stage != Phase.None;
    internal static bool ChosenStarter => !string.IsNullOrEmpty(NeonMissionJournal.Current.introVehicleId);
    internal static bool IsLoan(string id) => Pending && id == LoanModel;
    internal static readonly Vector3 LegacyStart = new Vector3(-895f, .825f, 645f);
    internal static Vector3 Start => Current?.race.spawn ?? LegacyStart;
    internal static float StartYaw => Current?.race.spawnYaw ?? WestYaw;
    internal const float WestYaw = 270f;
    internal static Vector3 Destination => NeonNightRun.EndBay(2);
    internal static Vector3 WestSpawn => Destination + Vector3.up * .8f;
    internal static Vector3 GuideTarget => Stage switch
    {
        Phase.Approach or Phase.Meeting => Current?.race.meeting ?? Destination,
        Phase.Race => Current?.race.finish ?? Destination,
        Phase.Shopping => NeonUsedCarMarket.Lot.road,
        _ => Destination
    };

    internal static Pose RestartPose(Phase phase) => phase switch
    {
        Phase.Meeting or Phase.Race => Current?.race.Meeting ?? new Pose(Start, Quaternion.Euler(0, StartYaw, 0)),
        Phase.Shopping => NeonUsedCarMarket.Lot.Exit,
        Phase.Handoff => new Pose(WestSpawn, Quaternion.Euler(0, WestYaw, 0)),
        Phase.Delivery => new Pose(LegacyStart, Quaternion.Euler(0, WestYaw, 0)),
        _ => new Pose(Start, Quaternion.Euler(0, StartYaw, 0))
    };

    internal static bool CanAdvance(Phase current, Phase next) =>
        (current, next) is (Phase.Approach, Phase.Meeting) or (Phase.Meeting, Phase.Race) or (Phase.Race, Phase.Handoff);

    internal static int TutorialIndex(Book book, int completed)
    {
        for (int i = 0; i < book.tutorial.Length; i++)
            if ((completed & book.tutorial[i].Mask) != book.tutorial[i].Mask) return i;
        return book.tutorial.Length;
    }

    internal static int RecordTutorialKey(TutorialStep step, int completed, NeonInputBindings.Action action)
    {
        int index = Array.IndexOf(step.Bindings, action);
        return index < 0 ? completed : completed | (step.Mask & -step.Mask) << index;
    }
    internal static bool AtMarket(Vector3 position) =>
        NeonUsedCarMarket.Lot?.Contains(position) == true;
    internal static bool AtHandoff(Vector3 position, float kmh) =>
        kmh < 5f && (position - Destination).sqrMagnitude < 9f * 9f;
    internal static bool OnDeliveryApron(Vector3 position) =>
        Mathf.Abs(position.x - Destination.x) < 22f && position.z >= 21f && position.z <= 49f && Mathf.Abs(position.y - Destination.y) < 3f;
    internal static NeonMissionJournal.Objective Objective(bool parked)
    {
        var data = Current;
        return data == null ? default : new NeonMissionJournal.Objective(data.title, Stage switch
        {
            Phase.Approach => data.approachObjective,
            Phase.Meeting => data.meetingObjective,
            Phase.Race => data.raceObjective,
            Phase.Shopping => data.buyObjective,
            Phase.Handoff => data.handoffObjective,
            _ => parked ? data.handoffObjective : data.deliveryObjective
        }, GuideTarget);
    }

    internal static NeonVehiclePerformance.Build LoanBuild()
    {
        var build = NeonVehiclePerformance.StockBuild(LoanModel);
        build.Motor = new PowertrainSetup(LoanModel, 3) { ForcedInduction = Current?.race.loanInductionLevel ?? 2 };
        return build;
    }

    internal static bool TryLoad(string json, out Book book)
    {
        book = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book data;
        try { data = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (data?.version != 1 || !ValidRace(data.race) || !ValidTutorial(data.tutorial)) return false;
        var ride = data.pickup;
        if (ride == null || !NeonLateShiftData.Key(ride.model) || !NeonLateShiftData.Text(ride.skipHint, 100) ||
            !ValidPoint(ride.approach) || !ValidPoint(ride.stop) || !ValidPoint(ride.roadDeparture) ||
            !(ride.driveCuts.x > 0 && ride.driveCuts.y > ride.driveCuts.x && ride.driveCuts.y < 1 && ride.approachSeconds > 0 && ride.invitationSeconds > 0 && ride.boardingSeconds > 0 && ride.driveSeconds > 0 &&
            ride.arrivalSeconds > 0 && ride.fadeSeconds > 0 && ride.skipAfter >= 1 &&
            ride.castWaitSeconds >= ride.skipAfter && ride.castWaitSeconds <= 15 && ride.Duration <= 90)) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in new[] { data.delivery, data.handoff, data.garage, data.opening, data.meeting, data.win, data.second, ride.invitation, ride.cassette, ride.arrival })
            if (!ValidLine(line) || !ids.Add(line.id)) return false;
        if ((1f - ride.driveCuts.x) * ride.driveSeconds < Mathf.Max(4f, ride.cassette.text.Length / 19f)) return false;
        if (data.fee == 0) data.fee = DefaultFee;
        if (data.fee < LegacyFee || data.fee > 1000000) return false;
        data.handoff.text = data.handoff.text.Replace("{fee}", data.fee.ToString("N0", CultureInfo.GetCultureInfo("de-DE")));
        foreach (string text in new[] { data.title, data.loanLabel, data.deliveryObjective, data.handoffObjective, data.buyObjective,
            data.approachObjective, data.meetingObjective, data.raceObjective, data.boardingHud, data.openDealer, data.garageTitle, data.garageObjective, data.garageFootObjective, data.tryAgain, data.travelBlocked,
            data.wrongPurchase, data.arrivalFailed, data.parked, data.gleisInvite, data.nightCar, data.garageMemory, data.terraceMemory })
            if (!NeonLateShiftData.Text(text, 250)) return false;
        foreach (string format in new[] { data.tutorialLabel, data.raceHud, data.countdownHud, data.meetingPrompt })
        {
            if (!NeonLateShiftData.Text(format, 80)) return false;
            try { string.Format(format, 1, 2); }
            catch (FormatException) { return false; }
        }
        book = data;
        return true;
    }

    private static bool ValidRace(Race race) => race != null && ValidPoint(race.spawn) && ValidPoint(race.meeting) &&
        ValidPoint(race.finish) && Vector3.Distance(race.spawn, race.meeting) > 500f &&
        Vector3.Distance(race.finish, Destination) < 9f &&
        ValidYaw(race.spawnYaw) && ValidYaw(race.meetingYaw) && ValidYaw(race.finishYaw) &&
        race.meetingRadius is >= 14f and <= 20f && race.meetingInteractRadius is >= 22f and <= 28f &&
        race.meetingSpeedKmh is >= 16f and <= 20f && race.finishHalfWidth is >= 2f and <= 8f &&
        race.countdownSeconds is >= 2 and <= 5 && race.rivalLeadMetres is >= 3f and <= 8f &&
        race.rivalSpeedKmh is >= 45f and <= 120f && race.rivalAcceleration is >= 1f and <= 8f &&
        race.rivalBraking is >= 1f and <= 10f && race.loanInductionLevel is >= 1 and <= 3 && NeonLateShiftData.Key(race.rivalModel);

    private static bool ValidPoint(Vector3 p) => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z) &&
        Mathf.Abs(p.y) < 5f && NeonWorldBounds.Playable(p);
    private static bool ValidYaw(float yaw) => float.IsFinite(yaw) && Mathf.Abs(yaw) <= 360f;

    private static bool ValidTutorial(TutorialStep[] steps)
    {
        if (steps?.Length != 6) return false;
        var actions = new HashSet<NeonInputBindings.Action>();
        int bit = 0;
        foreach (var step in steps)
        {
            if (step == null || !NeonLateShiftData.Text(step.text, 100) || step.actions == null || step.actions.Length is < 1 or > 2) return false;
            step.Bindings = new NeonInputBindings.Action[step.actions.Length];
            for (int i = 0; i < step.actions.Length; i++)
            {
                if (!Enum.TryParse(step.actions[i], out NeonInputBindings.Action action) ||
                    !Enum.IsDefined(typeof(NeonInputBindings.Action), action) || !actions.Add(action)) return false;
                step.Bindings[i] = action;
                step.Mask |= 1 << bit++;
            }
        }
        return (1 << bit) - 1 == TutorialMask;
    }

    private static bool ValidLine(Line line) => line != null && NeonLateShiftData.Key(line.id) &&
        NeonLateShiftData.Text(line.speaker, 60) && NeonLateShiftData.Text(line.text, 400);

    internal static void Archive(NeonMissionJournal.State journal, Line line) =>
        NeonLateShift.AddOneTimeMessage(journal.lateShift ??= new NeonLateShift.State(), line.id, line.speaker, line.text);
}
