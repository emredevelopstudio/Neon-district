using UnityEngine;

internal sealed partial class NeonSceneAwakens
{
    internal const string SideCMissionId = "east-gate-side-c";
    const int ArchiveNames = 1, SealNames = 2;
    static NeonMissionJournal.Entry SideCEntry => NeonMissionJournal.Find(SideCMissionId);
    static bool MiraLeads => EastGateEntry?.choice == CopyRoute;
    internal static string SideCCompanion => MiraLeads ? "Mira" : "Niko";
    internal static Vector3 SideCParking => NeonDestinations.EastGate.At(19.5f, 46, NeonDestinations.RoadY);
    internal static Vector3 SideCLog => NeonDestinations.EastGate.At(20.3f, 52, NeonDestinations.RoadY);
    internal static Vector3 SideCGuest => NeonDestinations.EastGate.At(9, 54, NeonDestinations.RoadY);
    static Vector3 SideCDestination => NeonDestinations.EastGate.At(2.5f, 36, NeonDestinations.RoadY);
    static Quaternion AlongParking => Quaternion.LookRotation(Vector3.right);
    float sideCSettleUntil, sideCFrameEnds;
    bool sideCRendezvous, sideCWalkedToLog, sideCOpenedLog;
    int sideCBeat;

    internal static bool ValidSideCEntry(NeonMissionJournal.Entry value) => value.id != SideCMissionId ||
        value.routeVersion == 1 && (value.step == OnTheRoad && value.choice == 0 ||
        value.step == AtTheStop && value.choice == 0 && value.metres == 0 ||
        value.step == Done && (value.choice == ArchiveNames || value.choice == SealNames) && value.metres == 0);

    internal static NeonStoryConvoy PlanSideC(NeonWorldMap worldMap, int metres)
    {
        var exit = ClubSouthExit();
        var roadExit = exit[exit.Length - 1];
        var arrival = EastParkingApproach();
        return worldMap.PlanConvoy(exit, new[] { roadExit, SideCDestination }, arrival, metres);
    }

    static Vector3[] ClubSouthExit() => Points((1626,-1969.5f),(1626,-1972.3f),(1626.7f,-1974.9f),(1628.1f,-1977.2f),
            (1630.4f,-1978.7f),(1633.3f,-1979.4f),(1641,-1979.3f),(1655,-1978.2f),(1668,-1977.3f),
            (1671.5f,-1978.1f),(1674.4f,-1979.7f),(1676.4f,-1982.4f),(1677.5f,-1986));
    static Vector3[] EastParkingApproach()
    {
        var lot = NeonDestinations.EastGate;
        return new[] { lot.At(2.5f,39,NeonDestinations.RoadY), lot.At(3.1f,42,NeonDestinations.RoadY),
            lot.At(5,44.5f,NeonDestinations.RoadY), lot.At(8,45.8f,NeonDestinations.RoadY),
            lot.At(11,46,NeonDestinations.RoadY), SideCParking };
    }

    void UpdateSideC(bool contact, bool inGarage)
    {
        if (Tracking && inGarage)
        {
            prompt = Key + "   Die Spur zum Osttor vertagen";
            if (contact) Suspend(true, false);
            return;
        }
        if (Step == OnTheRoad && Tracking)
        {
            DriveSideC();
            return;
        }
        if (Step >= AtTheStop)
        {
            MeetAtOsttor(contact, inGarage);
            return;
        }

        bool atGleis = !inGarage && Near(FinishBay, 105);
        if (atGleis && Step == Ready)
        {
            var south = Quaternion.Euler(0, 180, 0);
            Show(ref leader, ref leaderName, SideCCompanion, FinishBay, south);
            Show(ref host, ref hostName, MiraLeads ? "Niko" : "Mira", FinishBay + Vector3.left * 8, south);
            if (Near(FinishBay, 21))
            {
                if (!Seated) { leader.Attend(Player); host.Attend(Player); }
                prompt = Seated ? Key + "   Mit " + SideCCompanion + " zum Osttor fahren" :
                    "Steig in deinen Wagen und gib " + SideCCompanion + " das Startzeichen.";
                if (contact && Seated && Stopped) BeginSideC();
                return;
            }
        }
        else { ClearActors(); ClearTapeTable(); }

        if (Tracking) prompt = Key + "   " + SideCCompanion + " wartet auf dem südlichen Parkplatz am Midnight Yard";
        if (!contact) return;
        if (Tracking) Suspend(true, false);
        else if (Step == OnTheRoad) ResumeSideC();
        else { Tracking = true; map.GuideMission(NeonFirstDrive.Meeting); }
    }

    void BeginSideC()
    {
        var path = PlanSideC(map, 0);
        if (path == null) { NoRoute(); return; }
        if (!SaveSideC(OnTheRoad, 0, 0)) return;
        Tracking = true;
        Convoy = path;
        sideCBeat = 0;
        sideCSettleUntil = Time.time + .7f;
        GuideSideC(false);
        Say(SideCCompanion.ToUpperInvariant(), MiraLeads ?
            "Mein Polo hat noch die Kleber von der Spätschicht. Ich kenn die Einfahrt. Komm, ich zeig sie dir." :
            "Seit Papa nicht mehr fährt, liegt das Band im Handschuhfach vom R34. Ich hab es nie rausgenommen.", 7);
    }

    void ResumeSideC()
    {
        Convoy = PlanSideC(map, SideCEntry.metres);
        if (Convoy == null) { NoRoute(); return; }
        Tracking = true;
        float completed = Convoy.Distance / Convoy.Length;
        sideCBeat = completed >= .78f ? 3 : completed >= .52f ? 2 : completed >= .23f ? 1 : 0;
        GuideSideC(!Near(Convoy.Position, 43));
    }

    void GuideSideC(bool catchUp)
    {
        sideCRendezvous = catchUp;
        map.GuideMission(catchUp ? Convoy.Position : SideCDestination);
    }

    void DriveSideC()
    {
        if (Convoy == null) return;
        var position = Convoy.Position;
        if (!Near(FinishBay, 85)) { Drop(ref host, ref hostName); ClearTapeTable(); }
        if (Near(position, 130))
        {
            Ensure(ref leader, ref leaderName, SideCCompanion);
            if (Time.time < sideCSettleUntil) return;
            bool blocked = !Seated || leader.Blocked(Convoy, 4);
            float speed = Convoy.Advance(Time.deltaTime, Player, blocked);
            leader.Show(Convoy.Position, Convoy.Heading, false, speed, speed < 1);
        }
        else Drop(ref leader, ref leaderName);
        if (!sideCRendezvous && !Near(Convoy.Position, 85)) GuideSideC(true);
        else if (sideCRendezvous && Near(Convoy.Position, 43)) GuideSideC(false);
        prompt = sideCRendezvous ? SideCCompanion + " wartet · Zum Begleitwagen zurückkehren" :
            (MiraLeads ? "Miras Polo" : "Nikos Skyline R34") + " · In Sichtweite bleiben";
        DriveSideCDialogue();
        if (Time.unscaledTime < nextSave) return;
        if (Convoy.Arrived && Near(Convoy.Position, 21) && Stopped)
        {
            if (!SaveSideC(AtTheStop, 0, 0)) return;
            Convoy = null;
            map.GuideMission(SideCDestination);
            Say(SideCCompanion.ToUpperInvariant(), "Da vorne ist die alte Schichtablage. Park hier und komm rüber.");
        }
        else if (Convoy.Distance >= SideCEntry.metres + 100) SaveDistance();
    }

    void DriveSideCDialogue()
    {
        if (sideCBeat >= 3 || Time.time < lineUntil || !Near(Convoy.Position, 43) ||
            Convoy.Distance < Convoy.Length * (sideCBeat == 0 ? .23f : sideCBeat == 1 ? .52f : .78f)) return;
        int beat = sideCBeat++;
        if (MiraLeads)
        {
            if (beat == 0) Say("MIRA", "Ich hab früher hinten im Polo geschlafen. Mama durfte am Tor erst raus, wenn jemand ihre Schicht übernommen hatte.", 7);
            else if (beat == 1) { NeonWorldAmbience.PlayPhone(); Say("NIKO · FUNK", "Neben »Ost« steht noch eine Zahl. Ich hab sie dir auf die Rückseite der Kopie geschrieben.", 6); }
            else Say("MIRA", "Damals dachte ich, das Warten sei Zeitverschwendung. Heute bin ich froh, dass jemand gewartet hat.", 7);
        }
        else
        {
            if (beat == 0) Say("NIKO", "Papa hatte die Angewohnheit, den Motor auszumachen, bevor er was Wichtiges sagte. Auf Seite B hörst du das.", 7);
            else if (beat == 1) { NeonWorldAmbience.PlayNightTape(); Say("NIKO", "Das kurze Klicken am Ende ist sein Schlüsselbund. Ich hab ihn als Kind immer daran erkannt.", 6); }
            else { NeonWorldAmbience.PlayPhone(); Say("MIRA · FUNK", "Ich bin am Vorplatz. Die Ablage steht links vom Glaseingang. Ich hab sie für euch freigehalten.", 7); }
        }
    }

    void MeetAtOsttor(bool contact, bool inGarage)
    {
        if (inGarage || !Near(SideCParking, 105))
        {
            ClearActors();
            if (Step == Done) return;
            if (Tracking) prompt = Key + "   Zum Osttor zurückkehren";
            if (contact)
            {
                if (Tracking) Suspend(true, false);
                else { Tracking = true; map.GuideMission(SideCDestination); }
            }
            return;
        }
        Show(ref leader, ref leaderName, SideCCompanion, SideCParking, AlongParking);
        string witness = MiraLeads ? "Niko" : "Mira";
        Show(ref host, ref hostName, witness, SideCGuest - Vector3.left * 1.55f - Vector3.forward * .45f, Quaternion.identity);
        bool atLog = !Seated && Near(SideCLog, 2.3f);
        bool atWitness = !Seated && Near(SideCGuest, 2.3f);
        if (Step == Done)
        {
            if (!atLog) return;
            prompt = Key + "   Zur Schichtablage zurückkehren";
            if (contact) Say("MIRA", SideCEntry.choice == ArchiveNames ? "Die erste Antwort landet bei mir. Die Namen bleiben bei der Gruppe." :
                "Niko hat die Liste bei sich. Wenn jemand von damals auftaucht, kann er selbst entscheiden, ob er sprechen will.", 7);
            return;
        }
        if (leader.Standing)
        {
            if (!sideCWalkedToLog) sideCWalkedToLog = leader.WalkTo(SideCLog + new Vector3(.9f,0,-1.0f));
            else leader.Attend(Player);
        }
        if (atWitness) host.Attend(Player);
        if (!sideCOpenedLog)
        {
            prompt = atLog ? Key + "   Schichtbuch öffnen" : "Steig aus und geh zur alten Schichtablage am Eingang.";
            if (!atLog || !contact) return;
            sideCOpenedLog = true;
            sideCFrameEnds = Time.time + 1.65f;
            NeonWorldAmbience.PlayMoment();
            Say(SideCCompanion.ToUpperInvariant(), (MiraLeads ?
                "Hier steht Mamas Unterschrift. Schau auf die letzte Zeile. Wir könnten die alte Schicht wieder zusammenrufen." :
                "Er hat die Uhrzeit durchgestrichen und die Namen stehen lassen. Vielleicht wartet längst jemand darauf, dass wir fragen.") + " " + NeonLateShiftData.Current.kreidestrich, 12);
            return;
        }
        prompt = atLog ? Key + "   Namen für die alte Schicht hinterlegen" : atWitness ? Key + "   Die Namen vorerst bei uns behalten" :
            "Entscheide am Schichtbuch oder sprich mit " + witness + ".";
        if (!contact || (!atLog && !atWitness) || !SaveSideC(Done, atLog ? ArchiveNames : SealNames, 0)) return;
        if (Tracking) map.ReleaseMissionWaypoint();
        Tracking = false;
        prompt = null;
        NeonWorldAmbience.PlayMoment();
        Say(atLog ? "MIRA" : "NIKO", atLog ? "Ich ruf die alte Schicht an. Heute wollte ich nur sehen, ob uns jemand die Tür aufmacht." :
            "Dann bleiben sie bei uns. Die nächste Einladung kommt von mir. Diesmal darf jeder selbst entscheiden, ob er fährt.", 8);
    }

    void FrameSideCLog()
    {
        float remaining = sideCFrameEnds - Time.time;
        if (remaining <= 0) return;
        if (Mission <= Ids.Length || Step != AtTheStop || !Gameplay || Seated ||
            Mathf.Abs(Input.GetAxisRaw("Mouse X")) + Mathf.Abs(Input.GetAxisRaw("Mouse Y")) > .08f ||
            NeonInputBindings.Get(NeonInputBindings.Action.DriveForward) || NeonInputBindings.Get(NeonInputBindings.Action.DriveReverse) ||
            NeonInputBindings.Get(NeonInputBindings.Action.SteerLeft) || NeonInputBindings.Get(NeonInputBindings.Action.SteerRight))
        {
            sideCFrameEnds = 0;
            return;
        }
        var view = Camera.main;
        if (view == null) return;
        Vector3 look = SideCLog + Vector3.up * 1.1f - view.transform.position;
        if (look.sqrMagnitude > .04f)
            view.transform.rotation = Quaternion.RotateTowards(view.transform.rotation, Quaternion.LookRotation(look),
                16 * Mathf.Sin(Mathf.PI * remaining / 1.65f));
    }

    bool SaveSideC(int step, int choice, int metres)
    {
        if (NeonMissionJournal.Checkpoint(SideCMissionId, step, choice, metres, 1))
        {
            seen = NeonMissionJournal.Current;
            return true;
        }
        Say("FAHRTENBUCH", "Der Eintrag konnte gerade nicht gespeichert werden. Versuch es bitte noch einmal.");
        nextSave = Time.unscaledTime + 4;
        return false;
    }
}
