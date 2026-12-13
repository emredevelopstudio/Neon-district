using UnityEngine;

// Chapter two. Only this component interprets the entries of forgotten-night-drive.
[DisallowMultipleComponent]
internal sealed class NeonNightRun : MonoBehaviour
{
    internal const string MissionId = "forgotten-night-drive";
    enum Beat { Invitation, ToCircuit, AtCircuit, SecondLeg, LastSignal, Complete }
    internal const int CompletedStep = (int)Beat.Complete;
    const int Leyla = 1, Martin = 2;
    internal static Vector3 Gleis => NeonDestinations.Meeting.At(-5.7f, 51, NeonDestinations.RoadY);
    internal static Vector3 RidgeBay => NeonRidgeEntrance.Center + new Vector3(-2, .025f, -10);
    internal static Vector3 LeylaBay => NeonRidgeEntrance.Center + new Vector3(-2, .025f, 10);
    internal static Vector3 RidgeIn => NeonRidgeEntrance.Center + new Vector3(-3.5f, .025f, -3);
    internal static Vector3 RidgeOut => NeonRidgeEntrance.Center + new Vector3(-3.5f, .025f, 3);
    internal static Vector3 EndBay(int choice) => choice == Leyla
        ? NeonFontanellesHouse.Point(new Vector3(-18f, .03f, -30f))
        : NeonFirstDrive.Dealer.At(8f, 42f, NeonDestinations.RoadY);
    internal static Vector3 EndAccess(int choice) => choice == Leyla ? NeonFirstDrive.Home :
        NeonFirstDrive.Dealer.At(2.5f, NeonFirstDrive.Dealer.EntryEnd - 5, NeonDestinations.RoadY);
    static NeonMissionJournal.Entry Record => NeonMissionJournal.Find(MissionId);
    static Beat Stage => (Beat)(Record?.step ?? 0);
    static int Choice => Record?.choice ?? 0;
    internal static bool MeetingAtRaceGate => NeonSaveSystem.LocalGarage != null &&
        (Stage == Beat.ToCircuit || Stage == Beat.AtCircuit || Stage == Beat.SecondLeg);
    static string Key => NeonInputBindings.Label(NeonInputBindings.Action.Story);
    internal static string JournalLine => NeonSceneAwakens.Unlocked ? NeonSceneAwakens.JournalLine : Stage == Beat.Complete
        ? (Choice == Leyla ? "Nachtfahrt · Leyla ist am Midnight Yard dabei" : "Nachtfahrt · Martin bringt den Schlusswagen zum Midnight Yard")
        : Key + (Stage == Beat.Invitation ? "   Nikos Einladung · Die vergessene Nachtfahrt" : "   Nikos Fahrtenbuch · Fahrt fortsetzen");
    NeonWorldMap map;
    PrototypeCarController car;
    GarageFirstPerson walker;
    VillaGarageTransition villa;
    VillaVehicleSelection selection;
    PrototypeTimeTrial trial;
    NeonRidgeSession ridge;
    NeonRingSession ring;
    VehicleTuning tuning;
    NeonVehicleOdometer odometer;
    NeonStoryMotorist niko, guest;
    string guestName;
    NeonStoryConvoy leg;
    NeonMissionJournal.State seen;
    bool tracking, invited, catchUp, inGarage, spokeOnLeg, returningSignal;
    float invitationClock, until, nextSave, firstHorn = -10, echoTime;
    int echoCount;
    string speaker, line, prompt;
    internal NeonStoryConvoy Convoy => leg;
    internal bool Tracking => tracking;
    internal bool Speaking => line != null && Time.time < until;
    internal string HudPrompt => Gameplay && !Race && !Speaking ? prompt : null;
    internal Transform NikoCar => niko?.Car;
    internal bool NikoVisible => niko != null && niko.Visible;
    internal bool GuestVisible => guest != null && guest.Visible && guest.Standing;
    internal string GuestName => guestName;
    Vector3 Player => walker != null && walker.IsOnFoot && walker.PlayerTransform != null ? walker.PlayerTransform.position : car.transform.position;
    bool Stopped => walker != null && walker.IsOnFoot || car.SpeedKmh < 5;
    bool Race => selection != null && selection.RaceSelectionActive || trial != null && trial.IsModeActive ||
        ridge != null && ridge.SessionActive || ring != null && ring.SessionActive;
    bool Gameplay => NeonSaveSystem.LocalGarage != null && !NeonFirstDrive.ShowingOpening && map != null &&
        !NeonPauseMenu.IsPaused && !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive &&
        !NeonDroneMode.IsActive && !map.IsOpen && !NeonWorldMap.TransitionActive && Time.timeScale > 0 &&
        (walker == null || !walker.VehicleMenuOpen) && (tuning == null || !tuning.ShopOpen) &&
        (villa == null || !villa.IsEntrySequencePlaying);

    internal static NeonMissionJournal.Objective DescribeObjective(NeonNightRun story)
    {
        const string title = "Kapitel 2 · Die vergessene Nachtfahrt";
        return Stage switch
        {
            Beat.ToCircuit => new NeonMissionJournal.Objective(title,
                story != null && story.catchUp ? "Zum R34 zurückkehren" : "Niko zum Neon Ridge Raceway folgen", RidgeIn),
            Beat.AtCircuit => new NeonMissionJournal.Objective(title, "Am Tor Leyla einladen oder Martins Spur wählen", RidgeBay),
            Beat.SecondLeg => new NeonMissionJournal.Objective(title, story != null && story.catchUp ? "Zum R34 zurückkehren" :
                Choice == Leyla ? "Niko nach Fontanelles folgen" : "Niko zum Westbogen folgen", EndAccess(Choice)),
            Beat.LastSignal => new NeonMissionJournal.Objective(title, "Beim R34 anhalten und zweimal kurz hupen", EndBay(Choice)),
            _ => new NeonMissionJournal.Objective(title, "Niko am Midnight Yard treffen", NeonFirstDrive.Meeting)
        };
    }
    void Start()
    {
        car = GetComponent<PrototypeCarController>(); walker = GetComponent<GarageFirstPerson>();
        selection = GetComponent<VillaVehicleSelection>(); villa = GetComponent<VillaGarageTransition>();
        trial = GetComponent<PrototypeTimeTrial>(); tuning = GetComponent<VehicleTuning>();
        odometer = GetComponent<NeonVehicleOdometer>();
        map = FindAnyObjectByType<NeonWorldMap>();
        ridge = FindAnyObjectByType<NeonRidgeSession>(); ring = FindAnyObjectByType<NeonRingSession>();
        niko = new NeonStoryMotorist(NeonSaveSystem.Instance.transform, "Niko", NeonDistrict.LivingCity.CityTrafficVehicleCatalog.NikoSkyline);
        seen = NeonMissionJournal.Current;
    }
    void OnDestroy() { niko?.Clear(); guest?.Clear(); }
    void Say(string who, string words, float seconds = 8)
    { NeonLateShift.LogStory(who, words); speaker = who; line = words; until = Time.time + seconds; }
    void Update()
    {
        if (car == null || niko == null) return;
        if (seen != NeonMissionJournal.Current || NeonSaveSystem.LocalGarage == null || Race)
        {
            if (tracking || niko.Visible || guest != null) Suspend(false);
            seen = NeonMissionJournal.Current;
            if (NeonSaveSystem.LocalGarage == null || Race) return;
        }
        if (!Gameplay) return;
        bool inside = villa != null && villa.InVilla;
        if (tracking && (!map.MissionWaypoint || inside && !inGarage)) Suspend(false);
        inGarage = inside;
        prompt = null;
        bool continued = Stage == Beat.Complete && NeonSceneAwakens.Unlocked;
        if (continued && NeonSceneAwakens.OwnsMeeting)
        {
            if (niko.Visible || guest != null) ClearActors();
            return;
        }
        bool contact = !continued && NeonInputBindings.GetDown(NeonInputBindings.Action.Story);
        if (tracking && Input.GetKeyDown(KeyCode.End)) { Suspend(true); return; }
        if (Stage == Beat.Invitation && !NeonFirstDrive.BlocksInvitation)
        {
            string starter = NeonMissionJournal.IntroVehicle;
            if (NeonMissionJournal.Current.introPending && odometer != null &&
                (!NeonPrologueData.ChosenStarter || selection?.ActiveVehicleId == starter) &&
                NeonMissionJournal.IntroDistanceReached(odometer.KilometresFor(starter)))
            {
                NeonMissionJournal.CompleteIntro();
                NeonFirstDrive.FinishAfterDistance();
            }
            if (!invited && !tracking && !NeonMissionJournal.Current.introPending)
            {
                invited = true;
                var story = NeonJourneyData.Current;
                var invitation = story.invitation;
                float voice = NeonWorldAmbience.PlayRadioVoice(invitation.id);
                Say(invitation.speaker.ToUpperInvariant(), invitation.text + "   [" + Key + "] " + story.invitePrompt,
                    Mathf.Max(10f, voice + .25f));
            }
        }
        else if (Stage != Beat.Invitation && Stage != Beat.Complete && !invited)
        {
            invitationClock += Time.unscaledDeltaTime;
            if (invitationClock >= 7)
            {
                invited = true;
                if (!tracking) Say("FAHRTENBUCH", JournalLine, 6);
            }
        }
        if (Stage == Beat.Invitation && NeonPrologueData.ChosenStarter && NeonMissionJournal.Current.introPending) return;
        if (returningSignal && Time.time >= echoTime)
        {
            niko.Honk();
            if (++echoCount >= 2) returningSignal = false; else echoTime = Time.time + .66f;
        }
        if (Stage == Beat.Complete && !tracking && Near(EndBay(Choice), 40) && Time.time < until && niko.Visible) return;
        if (!tracking)
        {
            bool meet = !inside && Vector3.Distance(Player, Gleis) < 125 && (Stage == Beat.Invitation || Stage == Beat.Complete);
            if (meet) ShowMeet(); else ClearActors();
            if (!continued && meet && Near(Gleis, 16) && Stopped)
                prompt = Stage == Beat.Complete ? Key + "   Am Treff zuhören" : Key + "   Mit Niko sprechen";
            if (!contact) return;
            if (Stage == Beat.Complete && meet && Near(Gleis, 16))
            {
                Say(Choice == Leyla ? "LEYLA" : "MARTIN", Choice == Leyla
                    ? "Den BMW hast du erkannt. Ich bin diesmal vor Schichtende hier. Haltet mir am Start den Platz neben dem R34 frei."
                    : "Hab Werkzeug und eine Thermoskanne im Fox. Ihr vorne, ich hinten. Heute bleibt keiner liegen.");
                return;
            }
            if (Stage == Beat.Invitation && meet && Near(Gleis, 16) && Stopped) { Accept(); return; }
            tracking = true; invited = true;
            Activate();
            return;
        }
        if (inside) { prompt = "Nikos Fahrt ist vorgemerkt · " + Key + " zurückstellen"; if (contact) Suspend(true); return; }
        if (Stage == Beat.Invitation || Stage == Beat.Complete)
        {
            if (Near(Gleis, 125)) ShowMeet(); else ClearActors();
            bool atMeet = Near(Gleis, 16) && Stopped;
            prompt = atMeet ? Key + "   " + (Stage == Beat.Complete ? "Am Treff zuhören" : "Mit Niko sprechen") : "Midnight Yard · Nikos blauer Skyline R34 am Hallenvorplatz";
            if (contact && atMeet)
            {
                if (Stage == Beat.Invitation) Accept();
                else { Suspend(false); Say(Choice == Leyla ? "LEYLA" : "MARTIN", Choice == Leyla ? "Ich bin dabei. Für die Spätschicht lassen wir am Start einen Platz frei." : "Der Schlusswagen ist gepackt. Ihr fahrt voraus."); }
            }
            else if (contact) Suspend(true);
        }
        else if (Stage == Beat.AtCircuit) AtCircuit(contact);
        else if (Stage == Beat.LastSignal) AtEnd();
        else Drive();
    }
    bool Near(Vector3 point, float radius) => (Player - point).sqrMagnitude < radius * radius;
    void ClearActors() { niko?.Clear(); guest?.Clear(); guest = null; guestName = null; }
    void Guest(string who, string model, Vector3 position, Quaternion rotation)
    {
        if (guestName != who) { guest?.Clear(); guest = new NeonStoryMotorist(NeonSaveSystem.Instance.transform, who, model); guestName = who; }
        guest.Show(position, rotation, true, 0, false);
    }
    static Quaternion South => Quaternion.Euler(0, 180, 0);
    void ShowMeet()
    {
        niko.Show(Gleis, South, true, 0, false);
        if (Stage == Beat.Complete)
            Guest(Choice == Leyla ? "Leyla" : "Martin", Choice == Leyla ? "traffic_bmw_e46" : "traffic_fox", Gleis + Vector3.left * 6, South);
    }
    bool Store(Beat beat, int choice = 0, int metres = 0)
    {
        if (!NeonMissionJournal.Checkpoint(MissionId, (int)beat, choice, metres))
        {
            Say("FAHRTENBUCH", "Der letzte bestätigte Abschnitt ist gesichert. Eintrag konnte gerade nicht gespeichert werden.");
            nextSave = Time.unscaledTime + 6;
            return false;
        }
        seen = NeonMissionJournal.Current;
        return true;
    }
    void Accept()
    {
        if (!Store(Beat.ToCircuit)) return;
        tracking = invited = true;
        Activate();
        if (tracking)
        {
            NeonWorldAmbience.PlayNightTape();
            Say("NIKO", "Hörst du das Klacken? Papas Kassettendeck. Auf dem Etikett steht nur »nach der letzten Schicht«. Fahr hinter mir, ich zeig dir das Tor.");
        }
    }
    void Activate()
    {
        leg = null; catchUp = spokeOnLeg = false; firstHorn = -10;
        switch (Stage)
        {
            case Beat.ToCircuit:
                leg = map.PlanConvoy(Gleis, NeonFirstDrive.Meeting, RidgeIn, RidgeBay, Record.metres);
                break;
            case Beat.SecondLeg:
                leg = map.PlanConvoy(RidgeBay, RidgeOut, EndAccess(Choice), EndBay(Choice), Record.metres);
                break;
            case Beat.AtCircuit: map.GuideMission(RidgeIn); return;
            case Beat.LastSignal: map.GuideMission(EndAccess(Choice)); return;
            default: map.GuideMission(NeonFirstDrive.Meeting); return;
        }
        if (leg == null)
        {
            Suspend(false);
            Say("NIKO", "Das Navi hat gerade keine Verbindung. Ruf mich über das Fahrtenbuch noch mal an.");
            return;
        }
        SetDriveTarget(!Near(leg.Position, 95));
    }
    void SetDriveTarget(bool rendezvous)
    {
        catchUp = rendezvous;
        map.GuideMission(rendezvous ? leg.Position : Stage == Beat.ToCircuit ? RidgeIn : EndAccess(Choice));
    }
    void Suspend(bool acknowledge)
    {
        if (leg != null && (Stage == Beat.ToCircuit || Stage == Beat.SecondLeg) && NeonSaveSystem.LocalGarage != null &&
            Mathf.FloorToInt(leg.Distance) > Record.metres && seen == NeonMissionJournal.Current)
            Store(Stage, Choice, Mathf.FloorToInt(leg.Distance));
        // Parked reunion guests also withdraw on a journal change. Only the
        // chapter that was guiding the player owns a mission waypoint to release.
        if (tracking) map?.ReleaseMissionWaypoint();
        tracking = false; leg = null; firstHorn = -10;
        ClearActors(); line = prompt = null;
        if (acknowledge) Say("NIKO", "Mach in Ruhe. Ich warte hier. Meld dich über das Fahrtenbuch.", 5);
    }
    void Drive()
    {
        if (leg == null) return;
        if (Near(leg.Position, 145))
        {
            bool seated = walker == null || !walker.IsOnFoot;
            bool blocked = !seated || niko.Blocked(leg.Position, leg.Heading, 5);
            float speed = leg.Advance(Time.deltaTime, Player, blocked);
            niko.Show(leg.Position, leg.Heading, false, speed, speed < 1);
        }
        else niko.Clear();
        if (!catchUp && !Near(leg.Position, 95)) SetDriveTarget(true);
        else if (catchUp && Near(leg.Position, 40)) SetDriveTarget(false);
        prompt = catchUp ? "Niko wartet · Zum R34 zurückkehren" : "Beim R34 bleiben · " + (Stage == Beat.ToCircuit ? "Neon Ridge Raceway" : Choice == Leyla ? "Fontanelles" : "Westbogen");
        if (!spokeOnLeg && leg.Distance > Mathf.Min(280, leg.Length * .35f) && Near(leg.Position, 70))
        {
            spokeOnLeg = true;
            Say("NIKO", Stage == Beat.ToCircuit ? "Alle erzählen von der schnellen Runde. Auf dem Band hör ich vor allem Leute, die warten. Wieso hat er das aufgehoben?" :
                Choice == Leyla ? "Leyla hat an der Box Reifen gezählt, bis die Spätschicht Schluss hatte. Mein Vater stand dann vor ihren Fenstern in Fontanelles." :
                "Martin hat immer gesagt, sein Fox sei zu langsam gewesen. Vielleicht ist er aus einem anderen Grund als Letzter gefahren.");
        }
        if (Time.unscaledTime < nextSave) return;
        if (leg.Arrived && Near(leg.Position, 22) && Stopped)
        {
            bool circuit = Stage == Beat.ToCircuit;
            if (!Store(circuit ? Beat.AtCircuit : Beat.LastSignal, Choice)) return;
            Activate();
            if (circuit) Say("LEYLA", "Das war unsere Schichtrunde. Dein Vater hat uns in Fontanelles eingesammelt, Martin hat hinten aufgepasst. Bis auf die letzte Nacht. Frag ihn mal, wo er da war. Wessen Spur wollt ihr aufnehmen?", 11);
            else Say(Choice == Leyla ? "NIKO" : "MARTIN", Choice == Leyla ? "Hier, vor den Fenstern. Zwei kurze Hupzeichen, dann kam Leyla runter. Probier es mal." :
                "Eine Hupe fürs Losfahren? Nee. Zweimal kurz hieß: Der Letzte ist da. Gib dem R34 das Zeichen.");
        }
        else if (leg.Distance >= Record.metres + 350)
            Store(Stage, Choice, Mathf.FloorToInt(leg.Distance));
    }
    void AtCircuit(bool contact)
    {
        if (!Near(RidgeBay, 145)) { ClearActors(); prompt = "Wiedersehen am Tor der Neon Ridge Raceway"; return; }
        niko.Show(RidgeBay, South, true, 0, false);
        Guest("Leyla", "traffic_bmw_e46", LeylaBay, South);
        int picked = Near(LeylaBay, 10) ? Leyla : Near(RidgeBay, 10) ? Martin : 0;
        prompt = picked == 0 || !Stopped ? "Am Tor halten · Leylas BMW oder Nikos R34 aufsuchen" :
            Key + (picked == Leyla ? "   Leyla zur Nachtfahrt einladen · nach Fontanelles" : "   Martins Schlusswagen suchen · zum Westbogen");
        if (!contact || !Stopped || picked == 0 || !Store(Beat.SecondLeg, picked)) return;
        guest?.Clear(); guest = null; guestName = null;
        Activate();
        if (tracking) Say(picked == Leyla ? "LEYLA" : "NIKO", picked == Leyla ? "Ich bring den BMW zum Midnight Yard. Fahrt schon mal zu den Wohnungen. Am Ende der Einfahrt hat er immer gewartet." :
            "Dann fahren wir zu Martin. Wenn jemand weiß, was ganz am Ende auf dem Band fehlt, dann der im letzten Wagen.");
    }
    void AtEnd()
    {
        Vector3 end = EndBay(Choice);
        if (!Near(end, 140)) { ClearActors(); prompt = "Niko wartet am letzten Halt"; return; }
        niko.Show(end, South, true, 0, false);
        if (Choice == Martin) Guest("Martin", "traffic_fox", end + Vector3.right * 7, South);
        prompt = "Beim R34 anhalten · zweimal kurz hupen [" + NeonInputBindings.Label(NeonInputBindings.Action.Horn) + "]";
        if (!Near(end, 22) || !Stopped || walker != null && walker.IsOnFoot) { firstHorn = -10; return; }
        if (!NeonInputBindings.GetDown(NeonInputBindings.Action.Horn)) return;
        float now = Time.time;
        if (now - firstHorn > 3) { firstHorn = now; return; }
        firstHorn = -10;
        if (!Store(Beat.Complete, Choice)) return;
        map.ReleaseMissionWaypoint(); tracking = false;
        niko.Honk(); returningSignal = true; echoCount = 1; echoTime = now + .66f;
        Say("NIKO", Choice == Leyla ? "Da ist die Antwort. Er hat die Runde für die Spätschicht gefahren. Leylas Name kommt als Erster ins neue Heft. Wir sehen uns am Midnight Yard." :
            "Jetzt versteh ich, warum das Band so lange weiterläuft. Er wollte alle wieder zu Hause wissen. Martin fährt bei uns den Schlusswagen.", 11);
    }
    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || car == null || !Gameplay || Race) return;
        bool speaking = Speaking;
        if (!speaking && string.IsNullOrEmpty(prompt)) return;
        NeonCareerCaption.Draw(speaking?speaker:"DIE VERGESSENE NACHTFAHRT",speaking?line:prompt,tracking?"Ende · Vertagen":null);
    }
}
