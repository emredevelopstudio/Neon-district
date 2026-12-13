using System;
using UnityEngine;

internal sealed partial class NeonSceneAwakens
{
    readonly NeonVenueCharacter paddockGuest = new NeonVenueCharacter();
    readonly NeonStoryMotorist[] friends = new NeonStoryMotorist[5];
    readonly string[] friendNames = new string[5];
    readonly NeonStoryConvoy[] paths = new NeonStoryConvoy[5];
    static readonly string[] FoxPair = {"Jona","Martin"};
    static readonly string[] OldShift = {"Niko","Martin","Mira"};
    static readonly string[] PublicShift = {"Niko","Martin","Jona","Mira"};
    string[] solo = new string[1];
    int journeyNumber, journeyStep, rideBeat, hornReply;
    float lastHorn = -10, replyAt, frameUntil, nextReminder, epilogueAfter;
    Quaternion endingView;
    bool released, waitingForPlayer, regrouped, rideLive, eveningResumed;
    NeonMissionJournal.State journalView;
    Place stagedPlace;
    bool staged;
    ChapterMission Chapter => (ChapterMission)journeyNumber;
    Episode EpisodeNow => book[journeyNumber];
    Moment NowMoment => EpisodeNow.moments[journeyStep];
    bool InEpilogue => journeyNumber == book.Length;
    NeonMissionJournal.Entry JourneyEntry => NeonMissionJournal.Find(InEpilogue ? RepeatJourneyId : EpisodeNow.id);
    static internal bool JourneyAtRaceGate => LegacyJourneyUnlocked &&
        (JourneyIndex() == (int)ChapterMission.Race || JourneyIndex() == (int)ChapterMission.Help);

    static NeonMissionJournal.Objective JourneyObjective(NeonWorldMap worldMap)
    {
        int index = JourneyIndex();
        if (index < book.Length)
        {
            Episode episode = book[index];
            var entry = NeonMissionJournal.Find(episode.id);
            Moment moment = episode.moments[entry?.step ?? 0];
            bool legacyRehearsal = IsLegacyRehearsalDrive(entry);
            string title = legacyRehearsal ? "Kapitel 7.2 · Die Probefahrt" : "Kapitel " + episode.title;
            if (active != null && active.journeyNumber == index && active.rideLive)
                return new NeonMissionJournal.Objective(title, active.prompt ?? "Beim Konvoi bleiben",
                    active.waitingAtFork ? active.ForkStop : active.WaitingForFinalTail ? NeonFontanellesLookout.ReturnBay : Waypoint(Destination(active.activeRoad)));
            if (legacyRehearsal)
                return new NeonMissionJournal.Objective(title, "Die angefangene Probefahrt fortsetzen", Waypoint(Place.Gleis));
            return new NeonMissionJournal.Objective(title, moment.instruction, Waypoint(moment.place));
        }

        const string epilogue = "Kapitel 9 · Deine Stadt";
        var finale = FinaleObjective(worldMap, true);
        if (finale.HasValue) return finale.Value;
        string freeTarget = worldMap?.PersonalWaypointName;
        if (freeTarget != null)
        {
            Vector2 point = worldMap.Waypoint;
            return new NeonMissionJournal.Objective(epilogue, freeTarget, new Vector3(point.x, 0f, point.y));
        }
        int repeatStep = NeonMissionJournal.Find(RepeatJourneyId)?.step ?? 0;
        if (repeatStep == 1)
            return new NeonMissionJournal.Objective(epilogue, "Freiwillige Nachtfahrt fortsetzen", Waypoint(Place.Gleis));
        if (NeonLateShift.HanaKeysPending(NeonLateShift.Saved))
            return new NeonMissionJournal.Objective(NeonLateShiftData.Current.titel, NeonLateShiftData.Current.schluessel.ziel, FinaleWaypoint);
        finale = FinaleObjective(worldMap, false);
        if (finale.HasValue) return finale.Value;
        if (NewcomerWaiting)
            return new NeonMissionJournal.Objective(epilogue, "Am Midnight Yard steht jemand Neues an der Einfahrt", Waypoint(Place.Gleis));
        var milestone = NeonLateShift.EpilogueMilestone();
        if (milestone.HasValue) return milestone.Value;
        if (repeatStep == 2)
        {
            if (!NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId))
                return new NeonMissionJournal.Objective(epilogue, "Bei Lea die Villa Stadtblick ansehen", NeonPropertyBroker.Position);
            if (!NeonVillaGarageStorage.IsOwned(NeonVillaGarageStorage.PrimaryHomeId))
                return new NeonMissionJournal.Objective(epilogue, "Bei Lea Sa Cala ansehen", NeonPropertyBroker.Position);
        }
        return new NeonMissionJournal.Objective(epilogue, "Am Midnight Yard zur freiwilligen Nachtfahrt aufbrechen", Waypoint(Place.Gleis));
    }

    void SyncJourney()
    {
        if (journalView == NeonMissionJournal.Current) return;
        journalView = NeonMissionJournal.Current;
        journeyNumber = JourneyIndex();
        journeyStep = JourneyEntry?.step ?? 0;
    }
    string Who(Moment moment)
    {
        if (Chapter == ChapterMission.Evening && journeyStep == 1 && PersonalInvites) return "Jona";
        return moment.who == "Begleitung" ? SideCCompanion : moment.who;
    }
    bool CommitJourney(int step, int choice = 0, int metres = 0, string vehicle = null, bool repeat = false, bool forkCleared = false)
    {
        var old = JourneyEntry;
        int stamp = old != null && old.choice != 0 ? old.choice : choice;
        if (!NeonMissionJournal.Checkpoint(InEpilogue ? RepeatJourneyId : EpisodeNow.id,step,stamp,metres,1,vehicle,repeat,forkCleared))
        {
            nextSave = Time.unscaledTime + 3;
            Say("FAHRTENBUCH","Der Eintrag ist noch offen. Versuch es nach dem Anhalten erneut.",4);
            return false;
        }
        seen = NeonMissionJournal.Current;
        SyncJourney();
        return true;
    }
    void ClearJourneyActors()
    {
        for (int i=0; i<friends.Length; ++i)
        {
            friends[i]?.Clear();
            friends[i]=null; friendNames[i]=null; paths[i]=null;
        }
        paddockGuest.Clear();
        newcomer?.Clear();
        DropFatherWindow();
        if (routeExhibit!=null) Destroy(routeExhibit);
        routeExhibit=null;
        eveningLane = null;
        Array.Clear(eveningGap,0,eveningGap.Length);
        rideLive = staged = waitingForPlayer = false;
        hornReply = 0; frameUntil = 0; lastHorn = -10;
        ClearTapeTable();
    }
    NeonStoryMotorist Friend(int index,string who)
    {
        if (friendNames[index] != who)
        {
            friends[index]?.Clear();
            friends[index] = new NeonStoryMotorist(NeonSaveSystem.Instance.transform,who,CarFor(who));
            friendNames[index] = who;
        }
        return friends[index];
    }
    void UpdateJourney(bool contact, bool indoors)
    {
        SyncJourney();
        TickJourneySound();
        TickQueuedLines();
        if (leader != null || host != null) ClearActors();
        if (InEpilogue)
        {
            UpdateFinalEpilogue(indoors);
            if (!FinalSequenceActive) Epilogue(contact && !FinaleUsesInteract, indoors);
            if (finalPrompt && rideLive) ClearFinalSequence();
            return;
        }
        var moment = NowMoment;
        bool garageVisit = moment.place == Place.Garage;
        if (rideLive) { DriveJourney(); return; }
        bool present = garageVisit ? indoors : !indoors && Near(Anchor(moment.place),105);
        if (present && moment.place == Place.Terrasse) ShowFatherWindow(Chapter == ChapterMission.Tradition);
        if (present && !eveningResumed && journeyNumber >= (int)ChapterMission.Evening && lighting != null)
        {
            eveningResumed = true;
            if (!lighting.IsNight) lighting.TransitionToNight(true);
        }
        if (!present && staged) ClearJourneyActors();
        if (Time.time >= nextReminder && !Tracking && !invited && !Speaking && queuedLines == 0)
        {
            invited = true;
            if (Chapter==ChapterMission.Evening && lighting!=null && !lighting.IsNight) lighting.TransitionToNight(true);
            NeonWorldAmbience.PlayPhone();
            Say("MIRA", Chapter == ChapterMission.Evening ? "Heute ist es so weit. Wir warten am Midnight Yard." :
                Chapter == ChapterMission.Names ? (HistoryPublic ? "Die erste Antwort ist da. Komm noch mal zur Schichtablage." :
                "Niko hat die Liste zugelassen. Jona kennt jemanden, der reden möchte. Wir treffen uns am Osttor.") :
                JourneyTitle + " · " + PlaceName(moment.place) + "   [" + Key + "]",6);
        }
        bool legacyRehearsal = IsLegacyRehearsalDrive(JourneyEntry);
        if (moment.kind == ActionKind.Ride || legacyRehearsal)
        {
            if (present) StageFriends(moment);
            bool canLeave = Seated && !indoors && (journeyStep > 0 && (JourneyEntry?.metres ?? 0) > 0 ||
                Near(Anchor(moment.place),60) && Stopped);
            if (canLeave && (contact || Tracking && !released && present))
            {
                StartJourneyRide(legacyRehearsal ? Road.Parade : moment.road);
                return;
            }
            string instruction = legacyRehearsal ? "Angefangene Probefahrt fortsetzen" : moment.instruction;
            prompt = Tracking || present ? canLeave ? Key + "   " + instruction : "Steig in deinen Wagen · " + PlaceName(moment.place) : null;
            if (contact) ToggleJourneyGuide(moment.place);
            return;
        }
        if (present && !indoors) StageFriends(moment);

        string who = Who(moment);
        int whoIndex = Array.IndexOf(friendNames,who);
        Vector3 person = whoIndex >= 0 && friends[whoIndex]?.Person != null ? friends[whoIndex].Person.position : Anchor(moment.place);
        bool beside = !Seated && whoIndex >= 0 && friends[whoIndex].Standing && Near(person,3.6f);
        bool nearGroup = present && !indoors && Near(Anchor(moment.place),48);
        if (!present || !nearGroup && !garageVisit)
        {
            if (contact) ToggleJourneyGuide(moment.place);
            if (Tracking) prompt = PlaceName(moment.place) + " · " + moment.instruction;
            return;
        }
        bool interact = false;
        int choice = 0;
        string vehicle = null;
        string words = moment.words;
        switch (moment.kind)
        {
            case ActionKind.Decide:
                for (int i=0; i<2; ++i)
                    if (!Seated && friends[i]?.Person != null && Near(friends[i].Person.position,3.3f)) choice=i+1;
                prompt = choice == 0 ? "Zu Jona für den offenen Aufruf oder zu Mira für persönliche Einladungen gehen." :
                    Key + (choice == 1 ? "   Mira die persönlichen Einladungen geben" : "   Mit Jona die heutige Szene einladen");
                interact = choice != 0 && contact;
                who = choice == 1 ? "Mira" : "Jona";
                words = choice == 1 ? (HistoryPublic ? "Ich rufe die Schicht einzeln an. Jeder entscheidet selbst." : "Keine Namen am Brett. Ich gebe jedem seine Karte selbst.") :
                    (HistoryPublic ? "Ich hänge die Uhrzeit aus. Wer von früher mitfahren will, bringt jemanden mit." : "Nur Uhrzeit und Treffpunkt. Kein Name von der Kassette. Versprochen.");
                break;
            case ActionKind.Race:
                prompt = Key + "   Im eigenen Wagen die gezeitete Runde starten";
                if (contact && Seated && Stopped && HasCurrentCar() && ridge != null)
                {
                    if (Tracking) map.ReleaseMissionWaypoint();
                    Tracking=false;
                    if (!ridge.StartDirect(selection.ActiveVehicleId,true)) Say("LEYLA","Fahr auf den Vorplatz und halte kurz an.");
                }
                return;
            case ActionKind.Car:
                vehicle = selection?.ActiveVehicleId;
                interact = contact && (garageVisit || Seated && Stopped) && HasCurrentCar();
                prompt = garageVisit || Seated ? Key + "   " + VillaVehicleSelection.DisplayName(vehicle ?? "bmw") + " bestätigen" :
                    "Steig in deinen Wagen. Du kannst ihn vorher in deiner Garage wechseln.";
                words = garageVisit ? GarageMemory(vehicle) : NeonPrologueData.ChosenStarter ? NeonPrologueData.Current.nightCar : vehicle == "bmw" ?
                    "Der BMW von der Terrasse. Diesmal kennen alle den Fahrer." :
                    vehicle == NeonMissionJournal.Find("night-home")?.vehicle ? "Du hast deinen Lieblingswagen mitgebracht. Genau für diesen Abend." :
                    "Gute Wahl. Wenn ich im Spiegel dieses Auto sehe, weiß ich jetzt, wer hinter mir fährt.";
                break;
            case ActionKind.Signal:
                bool doubleHorn = Chapter == ChapterMission.Signal || Chapter == ChapterMission.Recording;
                prompt = Chapter == ChapterMission.Rehearsal ?
                    (Seated && Stopped ? Key + "   Funkprobe" : "Im eigenen Wagen am Südplatz anhalten · Funkprobe") :
                    Chapter == ChapterMission.Recording && !Seated ? "Steig in deinen Wagen und hupe zweimal kurz · " + NeonInputBindings.Label(NeonInputBindings.Action.Horn) :
                    doubleHorn ? "Im eigenen Auto zweimal kurz hupen · " + NeonInputBindings.Label(NeonInputBindings.Action.Horn) :
                    Key + "   Mit dem Konvoi aufbrechen";
                if (!Seated || !Stopped || !HasCurrentCar()) break;
                if (doubleHorn && NeonInputBindings.GetDown(NeonInputBindings.Action.Horn))
                {
                    interact = Time.time-lastHorn < 2.5f && Time.time-lastHorn > .12f;
                    lastHorn=Time.time;
                }
                else if (Chapter == ChapterMission.Night) interact=contact || hornReply==0 && Tracking;
                else if (Chapter == ChapterMission.Rehearsal) interact = contact;
                break;
            case ActionKind.Tape:
                var deck = RecorderPosition;
                if (tapeTable == null) PrepareLastTape(deck);
                prompt = !Seated && Near(deck,3.0f) ? Key + "   Wiedergabe" : "Geh zum Rekorder am westlichen Geländer.";
                interact = !Seated && contact && Near(deck,3);
                break;
            default:
                prompt = beside ? Key + "   " + moment.instruction : "Zu Fuß zu " + who + " · " + PlaceName(moment.place);
                interact = beside && contact;
                break;
        }
        if (moment.kind==ActionKind.Signal && Chapter==ChapterMission.Night && !Seated) prompt="Steig in deinen Wagen und bestätige die Abfahrt.";
        if (Chapter==ChapterMission.Night && moment.kind==ActionKind.Signal && HasCurrentCar())
        {
            vehicle=selection.ActiveVehicleId;
            if (vehicle!=NeonMissionJournal.Find("night-car")?.vehicle)
            {
                prompt=Key+"   Mit "+VillaVehicleSelection.DisplayName(vehicle)+" aufbrechen";
                interact=Seated && Stopped && contact;
            }
        }
        if (!interact)
        {
            if (!Tracking && contact && !beside && moment.kind == ActionKind.Speak) ToggleJourneyGuide(moment.place);
            return;
        }
        if (moment.kind == ActionKind.ReadRoute && !CheckRouteCard()) { NoRoute(); return; }
        if (Chapter == ChapterMission.Names && journeyStep == 0)
            words = HistoryPublic ? "Der Nachtpförtner hat geantwortet. Seine Schwester hat damals die Tourenzettel am Midnight Yard geschrieben." :
                "Die Liste bleibt zu. Jona erkennt die Handschrift seiner Mutter auch ohne Namen. Wir fragen ihn am Midnight Yard.";
        if (Chapter == ChapterMission.Race && journeyStep == 0)
            words += " " + NeonLateShiftData.Current.fahrerlager;
        if (Chapter == ChapterMission.Race && journeyStep == 2)
            words = (JourneyEntry.choice == 1 ? "Mein Kaffee geht auf mich. Die letzte Kurve hast du sauberer erwischt als ich." :
                "Du hast die Runde zu Ende gefahren. Weißt du, was ich gesehen hab? Du hast am Ausgang noch Platz gelassen.") +
                " Martin hätte jetzt gesagt, hinten war alles gut. Als ob er das wüsste.";
        if (Chapter == ChapterMission.Evening && journeyStep == 1)
            words = PersonalInvites ? NeonJourneyData.Current.jonaYard :
                "Jona hat die Uhrzeit herumgeschickt. Da drüben parkt sein Yaris. Er fährt heute mit.";
        var completed = Chapter;
        int beat=journeyStep;
        if (!CommitJourney(journeyStep+1,choice,0,vehicle)) return;
        if (moment.kind == ActionKind.Signal && (completed == ChapterMission.Signal || completed == ChapterMission.Recording))
        { hornReply=4; replyAt=Time.time+.32f; }
        if (moment.kind == ActionKind.Signal && completed == ChapterMission.Recording) ShowFatherWindow(true);
        if (moment.kind == ActionKind.Signal && completed == ChapterMission.Rehearsal)
            NeonWorldAmbience.PlayMoment();
        if (moment.kind == ActionKind.Tape && tapeLid) tapeLid.localRotation=Quaternion.Euler(-85,0,0);
        if (moment.kind == ActionKind.Toast)
        {
            var lens=Camera.main;
            if(lens!=null){endingView=lens.transform.rotation;frameUntil=Time.time+3.4f;}
            NeonWorldAmbience.PlayFinale();epilogueAfter=Time.time+12;
        }
        if (completed == ChapterMission.Lookout && beat == 1)
        {
            invited=false; nextReminder=Time.time+11;
        }
        if (completed == ChapterMission.Evening && beat == 0 && lighting != null && !lighting.IsNight) lighting.TransitionToNight(true);
        if (moment.kind == ActionKind.ReadRoute) words += LeylaInvited == PersonalInvites ? " Wir nehmen den Bogen am Ridge." : " Wir kommen am Westbogen vorbei.";
        // Existing recordings of the previous terrace visit or Martin's greeting have different speakers or words.
        float recordedSeconds = completed == ChapterMission.Lookout || completed == ChapterMission.Rehearsal && beat == 1 ||
            completed == ChapterMission.Evening && beat == 1 && PersonalInvites ? 0f : NeonWorldAmbience.PlayStoryVoice(book[(int)completed].id,beat,choice,moment.kind == ActionKind.Tape);
        float readingSeconds = Mathf.Clamp((words?.Length ?? 0) / 19f + 1f,4.5f,11f);
        if (completed == ChapterMission.Lookout && beat == 1)
        {
            string sideB = TapeText(NeonFinalEpilogue.EastGate, SideBFallback);
            float tape = NeonWorldAmbience.PlayTapeVoice(NeonFinalEpilogue.EastGate);
            Say("KASSETTE · SEITE B", sideB, Mathf.Max(sideB.Length / 17f + 1f, tape + .25f));
            SayNext("LEYLA", words);
            SayNext("MIRA", NeonJourneyData.Current.dismiss);
        }
        else Say(who.ToUpperInvariant(),words,Mathf.Max(readingSeconds,recordedSeconds+.25f));
        if (completed == ChapterMission.Signal && beat == 0)
        {
            SayNext("MARTIN", "Danke, Leyla. Sie heißt Emma. Sie ist zwölf.");
            SayNext("NIKO", "Ich hab das Fenster einen Spalt offen. Für den Fall, dass die alte Hupe vom Fox wieder nur flüstert.");
        }
        if (completed == ChapterMission.Recording && beat == 0)
        {
            SayNext("LEYLA", "Da.");
            SayNext("MARTIN", "Da.");
            SayNext("NIKO", "Siehst du das Haus Richtung Innenstadt? Da wohnt er jetzt. Er weiß meistens nicht mehr, wer ich bin. Steig ein und hup zweimal. Wie früher.");
        }
        if (completed == ChapterMission.Recording && beat == 1)
        {
            SayNext("NIKO", "Er hat gewunken. Ich weiß nicht, ob er uns erkannt hat. Aber er hat gewunken.");
            SayNext("MARTIN", "Alle zu Hause.");
        }
        NextJourneyObjective();
    }
    bool HasCurrentCar() => selection != null && NeonSaveSystem.LocalGarage?.GetOwnedVehicle(selection.ActiveVehicleId) != null;
    string GarageMemory(string vehicle)
    {
        var garage=NeonSaveSystem.LocalGarage;
        int homes=0;
        foreach(var home in NeonPlayerPropertyCatalog.All) if (NeonVillaGarageStorage.IsOwned(home.Id)) ++homes;
        double km=GetComponent<NeonVehicleOdometer>()?.KilometresFor(vehicle) ?? 0;
        string memory=NeonPrologueData.ChosenStarter ? NeonPrologueData.Current.garageMemory :
            garage.GetOwnedVehicle("bmw") != null ? "Den ersten BMW hast du noch." : "Ich erinnere mich an deinen BMW oben auf der Terrasse.";
        string setting=tuning != null && (tuning.EngineLevel+tuning.TransmissionLevel+tuning.TireLevel)>0 ? " Man hört, dass du daran gearbeitet hast." : "";
        return memory+" "+garage.OwnedVehicleIds.Count+" Wagen, "+homes+" Zuhause. Dein Favorit hat "+km.ToString("0")+" km auf der Uhr."+setting;
    }
    void OnJourneyLap(string vehicle,double seconds)
    {
        SyncJourney();
        if (!LegacyJourneyUnlocked || Chapter != ChapterMission.Race || journeyStep!=1 || !HasCurrentCar() ||
            vehicle!=selection.ActiveVehicleId || !double.IsFinite(seconds) || seconds<=0) return;
        if (CommitJourney(2,seconds<=180 ? 1 : 2)) Debug.Log("NACHTFAHRT · Leylas Runde "+seconds.ToString("F2")+" s · "+vehicle);
    }
    void NextJourneyObjective()
    {
        released=false;
        if (InEpilogue)
        {
            if (Tracking) map.ReleaseMissionWaypoint();
            Tracking=false; prompt=null; return;
        }
        if (Tracking) GuideJourney(NowMoment.place);
        if (Chapter!=ChapterMission.Evening || journeyStep!=0) invited=true;
        prompt=null;
    }
    void ToggleJourneyGuide(Place place)
    {
        if (Tracking) { Suspend(true,true); released=true; return; }
        Tracking=true; released=false;
        GuideJourney(place);
        Say("FAHRTENBUCH",JourneyTitle+" · "+PlaceName(place),4);
    }
    static Vector3 RecorderPosition => NeonFontanellesLookout.RecordingCorner;

    // Short conversations: further lines follow once the current subtitle has run out.
    string[] queuedWho, queuedWords;
    int queuedLines;
    float queueReadyAt;
    void SayNext(string who, string words)
    {
        if (string.IsNullOrEmpty(words)) return;
        if (queuedWho == null) { queuedWho = new string[8]; queuedWords = new string[8]; }
        if (queuedLines >= queuedWho.Length) return;
        queuedWho[queuedLines] = who;
        queuedWords[queuedLines] = words;
        ++queuedLines;
    }
    void TickQueuedLines()
    {
        if (queuedLines == 0) return;
        if (Speaking) { queueReadyAt = Time.time + .35f; return; }
        if (Time.time < queueReadyAt) return;
        string who = queuedWho[0], words = queuedWords[0];
        for (int i = 1; i < queuedLines; ++i) { queuedWho[i - 1] = queuedWho[i]; queuedWords[i - 1] = queuedWords[i]; }
        --queuedLines;
        Say(who, words, Mathf.Clamp(words.Length / 19f + 1f, 2.4f, 11f));
    }

    const string SideBFallback = "Wenn keiner mehr am Tor steht, nimm den Schlüssel. Martins Kleine kommt heute Nacht, ich hab ihn heimgeschickt. " +
        "Und Niko, falls du das irgendwann hörst: Heute war ich der Letzte. Das war so abgemacht.";
    static string TapeText(string id, string fallback)
    {
        var tapes = NeonFinalEpilogue.Current?.tapes;
        if (tapes != null)
            foreach (var tape in tapes)
                if (tape != null && tape.id == id && !string.IsNullOrEmpty(tape.text)) return tape.text;
        return fallback;
    }

    // Niko's father lives in a house below the Fontanelles terrace, towards the city. The window sits on the first
    // building wall seen from the terrace bays; without one the scene works through the dialogue alone.
    GameObject fatherWindow;
    Renderer fatherPane, fatherGlow;
    bool fatherWindowSearched, fatherWindowLit;
    void ShowFatherWindow(bool lit)
    {
        if (fatherWindow == null)
        {
            if (fatherWindowSearched) return;
            fatherWindowSearched = true;
            if (!FindFatherWall(out Vector3 point, out Vector3 normal))
            {
                Debug.Log("NACHTFAHRT · Fenster von Nikos Vater: keine Hauswand in Sicht");
                return;
            }
            fatherWindow = new GameObject("Nachtfahrt · Fenster von Nikos Vater");
            fatherWindow.transform.SetPositionAndRotation(point + normal * .12f, Quaternion.LookRotation(-normal, Vector3.up));
            fatherPane = WindowQuad("Scheibe", Vector3.zero, new Vector3(1.6f, 1.8f, 1f));
            var frame = WindowQuad("Rahmen", new Vector3(0, 0, .02f), new Vector3(1.85f, 2.05f, 1f));
            frame.sharedMaterial = Resources.Load<Material>("NeonCity50/MetalDark");
            fatherGlow = WindowQuad("Schein", new Vector3(0, 0, -.2f), new Vector3(2.9f, 2.9f, 1f));
            fatherGlow.sharedMaterial = NeonExhaustFx.GlowMaterial;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", new Color(1.1f, .75f, .42f, .32f));
            fatherGlow.SetPropertyBlock(tint);
            fatherWindowLit = !lit;
            Debug.Log("NACHTFAHRT · Fenster von Nikos Vater bei " + point.ToString("F1"));
        }
        if (fatherWindowLit == lit) return;
        fatherWindowLit = lit;
        fatherPane.sharedMaterial = lit ? LitPane() : Resources.Load<Material>("NeonCity50/GlassSlate");
        fatherGlow.enabled = lit && fatherGlow.sharedMaterial != null;
    }
    // The city's lit glass needs its own interior mapping; a plain warm unlit pane reads as a lamp behind the curtain.
    Material fatherLitPane;
    Material LitPane()
    {
        if (fatherLitPane != null) return fatherLitPane;
        var glow = NeonExhaustFx.GlowMaterial;
        if (glow == null) return Resources.Load<Material>("NeonCity50/GlassWarmLit");
        fatherLitPane = new Material(glow) { name = "Fenster von Nikos Vater" };
        fatherLitPane.SetTexture("_BaseMap", Texture2D.whiteTexture);
        fatherLitPane.SetTexture("_MainTex", Texture2D.whiteTexture);
        var warm = new Color(1.25f, .86f, .5f, 1f);
        fatherLitPane.SetColor("_BaseColor", warm);
        fatherLitPane.SetColor("_Color", warm);
        return fatherLitPane;
    }
    Renderer WindowQuad(string name, Vector3 local, Vector3 size)
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = name;
        var collider = quad.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        quad.transform.SetParent(fatherWindow.transform, false);
        quad.transform.localPosition = local;
        quad.transform.localScale = size;
        var renderer = quad.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }
    void DropFatherWindow()
    {
        if (fatherWindow != null) Destroy(fatherWindow);
        fatherWindow = null; fatherPane = null; fatherGlow = null;
        fatherWindowSearched = false;
    }
    static bool FindFatherWall(out Vector3 point, out Vector3 normal)
    {
        point = normal = Vector3.zero;
        Vector3 eye = NeonFontanellesLookout.ReturnBay + new Vector3(-2.5f, 2.2f, 0f);
        Vector3 toward = NeonFontanellesLookout.Skyline - eye;
        toward.y = 0;
        var facing = Quaternion.LookRotation(toward.normalized, Vector3.up);
        float best = float.MaxValue;
        // Fan out from the city direction: 0, -6, 6, -12, 12 ... 30 degrees, rising pitches so the window sits on an
        // upper floor of a near multi-storey house (35-140 m), where it reads as one lit window from the terrace.
        for (int a = 0; a < 13; ++a)
            for (int p = 0; p < 3; ++p)
            {
                float yaw = (a % 2 == 1 ? -6f : 6f) * ((a + 1) / 2);
                Vector3 direction = facing * Quaternion.Euler(-(3f + p * 3.5f), yaw, 0) * Vector3.forward;
                // Trees, hedges and lamp posts stand in front of the houses: look past them to the first building.
                var hits = Physics.RaycastAll(eye, direction, 170f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                RaycastHit hit = default;
                float nearest = float.MaxValue;
                for (int h = 0; h < hits.Length; ++h)
                {
                    var candidate = hits[h].collider;
                    if (hits[h].distance >= nearest || candidate.attachedRigidbody != null || candidate is TerrainCollider) continue;
                    Vector3 extent = candidate.bounds.size;
                    if (extent.y < 8f || extent.x < 6f && extent.z < 6f) continue;
                    nearest = hits[h].distance;
                    hit = hits[h];
                }
                if (nearest == float.MaxValue) continue;
                var wall = hit.collider;
                if (hit.distance < 30f || hit.distance > 160f || Mathf.Abs(hit.normal.y) > .2f || hit.point.y > wall.bounds.max.y - 2.5f) continue;
                float score = Mathf.Abs(yaw) * 2f + Mathf.Abs(hit.distance - 70f) * .08f + p * .5f;
                // A home, not an office: residential blocks of the map architecture win over towers and offices.
                string kind = wall.name.ToLowerInvariant();
                if (kind.Contains("apartment") || kind.Contains("residential") || kind.Contains("maison")) score -= 20f;
                if (score >= best) continue;
                best = score;
                point = hit.point;
                normal = hit.normal;
            }
        return best < float.MaxValue;
    }

    // Chapter 9: the owner of the SVJ from the prologue waits at the yard entrance after Seite D.
    internal const string NewcomerId = "final_neuling_willkommen";
    NeonVenueCharacter newcomer;
    static bool NewcomerWaiting => NeonFinalEpilogue.Completed &&
        NeonLateShift.Saved?.reactionIds?.Contains(NewcomerId) != true;
    static Vector3 NewcomerSpot => Vector3.MoveTowards(RoadPoint(1626.5f, -1963f), Anchor(Place.Gleis), 4f) + new Vector3(2.2f, 0f, 0f);
    bool UpdateNewcomer(bool contact)
    {
        Vector3 spot = NewcomerSpot;
        Vector3 look = Anchor(Place.Gleis) - spot;
        look.y = 0;
        if (newcomer == null) newcomer = new NeonVenueCharacter();
        newcomer.Show("leon", spot, Quaternion.LookRotation(look.sqrMagnitude > .01f ? look : Vector3.forward), NeonSaveSystem.Instance.transform);
        if (Seated || !Near(spot, 3.4f)) return false;
        prompt = Key + "   Den Neuen rüberwinken";
        if (!contact || Speaking) return true;
        const string welcome = "Ich bin mit dem SVJ da. Den hast du mir damals zu Martin gebracht, oder? Ich kenn hier noch niemanden.";
        var state = NeonMissionJournal.Current.lateShift ??= new NeonLateShift.State();
        NeonLateShift.AddOneTimeMessage(state, NewcomerId, "Leon", welcome);
        NeonSaveSystem.RequestAutosave();
        NeonWorldAmbience.PlayMoment();
        Say("LEON", welcome, 7f);
        SayNext("NIKO", "Dann kennst du jetzt uns. Ich hol noch einen Stuhl.");
        SayNext("MIRA", "Donnerstags ab zehn. Der Kaffee ist umsonst, die Rundenzeiten nicht.");
        prompt = null;
        return true;
    }
}
