using UnityEngine;

internal sealed partial class NeonSceneAwakens
{
    internal const string EastGateMissionId = "east-gate-side-b";
    const int TapeReady = 1, TapeHeard = 2, TapeReturned = 3;
    internal static bool SideBHeard(NeonMissionJournal.State journal) =>
        NeonMissionJournal.Find(journal, EastGateMissionId)?.step >= TapeHeard;
    const int CopyRoute = 1, KeepPrivate = 2;
    static NeonMissionJournal.Entry EastGateEntry => NeonMissionJournal.Find(EastGateMissionId);
    internal static Vector3 TapeTablePoint => FinishBay + new Vector3(-3.6f, 0, -5.25f);
    internal static Vector3 MiraAtGleis => FinishBay + Vector3.left * 8 + new Vector3(1.55f, 0, -.45f);
    static string EastGateJournalLine => SideCEntry?.step == Done ? "Osttor · Die alte Schicht hat einen Namen" : EastGateEntry?.choice switch
    {
        CopyRoute => "Tor Ost · Mira hat die Streckenhinweise",
        KeepPrivate => "Tor Ost · Niko meldet sich wegen der Kassette",
        _ => Key + "   Kapitel 4 · Seite B am Midnight Yard"
    };

    GameObject tapeTable;
    Transform tapeLid;
    float eastGateInviteAt = -1, tapeEndsAt;
    int tapeWalkStep;

    internal static bool ValidEastGateEntry(NeonMissionJournal.Entry value) => value.id != EastGateMissionId ||
        value.metres == 0 && value.routeVersion == 0 &&
        (value.step == TapeReturned ? value.choice == CopyRoute || value.choice == KeepPrivate :
            (value.step == TapeReady || value.step == TapeHeard) && value.choice == 0);

    void UpdateEastGate(bool contact, bool inGarage)
    {
        TickQueuedLines();
        int progress = EastGateEntry?.step ?? 0;
        if (progress == TapeReturned) { UpdateSideC(contact, inGarage); return; }
        if (progress == 0 && eastGateInviteAt < 0) eastGateInviteAt = Time.time + 12;
        if (progress == 0 && eastGateInviteAt > 0 && Time.time >= eastGateInviteAt && !Tracking)
        {
            eastGateInviteAt = 0;
            NeonWorldAmbience.PlayPhone();
            Say("MIRA", "Niko hat einen Abspieler aufgetrieben. Wir sind noch auf dem Südplatz am Midnight Yard. Er wartet mit Seite B auf dich.   [" + Key + "]", 8);
        }

        if (inGarage || !Near(FinishBay, 100))
        {
            ClearActors();
            ClearTapeTable();
            if (Tracking) prompt = Key + "   Seite B · Südlicher Parkplatz am Midnight Yard";
            if (contact)
            {
                if (Tracking) Suspend(true, false);
                else TrackEastGate();
            }
            return;
        }

        var south = Quaternion.Euler(0, 180, 0);
        Show(ref leader, ref leaderName, "Niko", FinishBay, south);
        Show(ref host, ref hostName, "Mira", FinishBay + Vector3.left * 8, south);
        Drop(ref second, ref secondName);
        if (progress == 0 || !Tracking)
        {
            if (!Near(FinishBay, 23) || !Stopped)
            {
                if (contact) TrackEastGate();
                return;
            }
            prompt = Key + (progress == 0 ? "   Mit Niko über Seite B sprechen" : "   Mit Seite B weitermachen");
            if (!contact) return;
            if (progress == 0 && !StoreEastGate(TapeReady)) return;
            TrackEastGate();
            Say("NIKO", "Das ist die Rückseite von Seite A. Ich hab das Band so oft umgedreht und nie auf Wiedergabe gedrückt. Komm, hör mit mir hin.", 7);
            return;
        }

        if (tapeTable == null)
            tapeTable = NeonSceneMeeting.BuildTapeTable(NeonSaveSystem.Instance.transform, TapeTablePoint, out tapeLid);
        MoveNikoToTape();
        tapeLid.localRotation = Quaternion.RotateTowards(tapeLid.localRotation,
            Quaternion.Euler(progress >= TapeHeard || tapeEndsAt > 0 ? -88 : 0, 0, 0), 170 * Time.deltaTime);

        if (Seated)
        {
            prompt = "Steig aus und geh zu Nikos Kassettenrekorder.";
            return;
        }
        bool atTape = Near(TapeTablePoint, 1.9f);
        bool atMira = Near(MiraAtGleis, 1.9f);
        if (progress == TapeReady)
        {
            prompt = atTape && tapeWalkStep == 2 ? Key + "   Kassette abspielen" : "Geh zum Kassettenrekorder bei der Zieltafel.";
            if (tapeEndsAt > 0)
            {
                prompt = null;
                if (Time.time >= tapeEndsAt && Time.unscaledTime >= nextSave && StoreEastGate(TapeHeard))
                {
                    tapeEndsAt = 0;
                    Say("MIRA", "Martin war in der letzten Nacht bei seiner Frau im Krankenhaus? Leyla erzählt seit Jahren was anderes.", 6);
                    SayNext("NIKO", "Ich besuch Papa sonntags im Heim. Er weiß meistens nicht mehr, wer ich bin. Aber er fragt jedes Mal, ob Donnerstag ist.");
                    SayNext("MIRA", "Am Osttor hat er auf seine Kollegen gewartet. Für die Gruppe reicht der Streckenhinweis. Den Rest kann Niko behalten.");
                }
            }
            else if (atTape && tapeWalkStep == 2 && contact)
            {
                float playback = Mathf.Max(5f, NeonWorldAmbience.PlayTapeVoice("east-gate-side-b") + .25f);
                string sideB = TapeText(NeonFinalEpilogue.EastGate, SideBFallback);
                tapeEndsAt = Time.time + Mathf.Max(playback, sideB.Length / 17f + 1f);
                Say("KASSETTE · SEITE B", sideB, tapeEndsAt - Time.time);
            }
            return;
        }

        if (queuedLines > 0) { prompt = null; return; }
        prompt = atTape ? Key + "   Niko die Kassette zurückgeben" : atMira ? Key + "   Mira den Streckenhinweis mitgeben" :
            "Gib Niko die Kassette zurück oder gib Mira den Streckenhinweis für die Gruppe.";
        if (!contact || (!atTape && !atMira) || !StoreEastGate(TapeReturned, atTape ? KeepPrivate : CopyRoute)) return;
        map.ReleaseMissionWaypoint();
        Tracking = false;
        prompt = null;
        NeonWorldAmbience.PlayMoment();
        EastGateAfterword();
    }

    void EastGateAfterword()
    {
        if (EastGateEntry?.choice == CopyRoute)
            Say("MIRA", "Ich gebe nur die Tornummer und die Zeit weiter. Wenn der alte Pförtner antwortet, melde ich mich zuerst bei dir.", 8);
        else Say("NIKO", "Danke. Das Band bleibt bei mir. Zum Osttor fahr ich beim nächsten Mal selbst. Ich sag dir vorher Bescheid.", 8);
    }

    void TrackEastGate()
    {
        Tracking = true;
        map.GuideMission(NeonFirstDrive.Meeting);
    }

    bool StoreEastGate(int step, int choice = 0)
    {
        if (NeonMissionJournal.Checkpoint(EastGateMissionId, step, choice, 0))
        {
            seen = NeonMissionJournal.Current;
            return true;
        }
        Say("FAHRTENBUCH", "Der Eintrag ließ sich gerade nicht speichern. Versuche es gleich noch einmal.");
        nextSave = Time.unscaledTime + 4;
        return false;
    }

    void MoveNikoToTape()
    {
        if (!leader.Standing) return;
        if (tapeWalkStep == 0 && leader.WalkTo(FinishBay + new Vector3(1.55f, 0, -4.55f))) tapeWalkStep++;
        if (tapeWalkStep == 1 && leader.WalkTo(TapeTablePoint + new Vector3(.85f, 0, .55f))) tapeWalkStep++;
        if (tapeWalkStep == 2) leader.StandFacing(TapeTablePoint - leader.Person.position);
    }

    void ClearTapeTable()
    {
        if (tapeTable != null) Destroy(tapeTable);
        tapeTable = null;
        tapeLid = null;
        tapeEndsAt = 0;
        tapeWalkStep = 0;
    }
}
