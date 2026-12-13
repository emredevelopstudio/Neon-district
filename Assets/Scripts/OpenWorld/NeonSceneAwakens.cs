using UnityEngine;
using NeonDistrict.LivingCity;

// Chapter three follows the actual Chapter Two invitation. All distances in its
// journal are metres along the shared, directed GPS route of the current leg.
[DisallowMultipleComponent]
internal sealed partial class NeonSceneAwakens : MonoBehaviour
{
    static readonly string[] Ids = { "scene-place", "scene-traces", "scene-respect" };
    static readonly string[] Titles = { "Ein Platz in der Szene", "Spuren der Vergangenheit", "Die erste Herausforderung" };
    const int Ready = 0, OnTheRoad = 1, AtTheStop = 2, Done = 3;
    static NeonSceneAwakens active;
    static bool roadBaysReady;
    static Vector3 paper, relay, finish;
    internal static Vector3 MeetingBay => NeonNightRun.Gleis + Vector3.left * 13;
    internal static Vector3 PaperBay { get { PrepareBays(); return paper; } }
    internal static Vector3 RelayBay { get { PrepareBays(); return relay; } }
    internal static Vector3 FinishBay { get { PrepareBays(); return finish; } }
    static void PrepareBays()
    {
        if (roadBaysReady) return;
        paper = RoadPoint(1626, -1891.5f);
        relay = NeonSceneMeeting.Yard(-13.7f, 2.2f);
        finish = RoadPoint(1626, -1969.5f);
        roadBaysReady = true;
    }
    static Vector3 RoadPoint(float x, float z) => new Vector3(x, NeonExactMapTerrain.RoadReferenceHeight(x, z), z);

    static NeonMissionJournal.Entry Previous => NeonMissionJournal.Find(NeonNightRun.MissionId);
    internal static bool Unlocked => Previous?.step == 5;
    internal static bool OwnsMeeting => active != null && (active.Mission > 1 || active.Step > Ready);
    static bool LeylaInvited => Previous?.choice == 1;
    static string Key => NeonInputBindings.Label(NeonInputBindings.Action.Story);
    internal static string JournalLine
    {
        get
        {
            var current = CurrentMission();
            return LegacyJourneyUnlocked ? JourneyJournalTitle : current > Ids.Length ? EastGateJournalLine :
                Key + "   Die Szene erwacht · " + Titles[current - 1];
        }
    }

    static int CurrentMission() => CurrentMission(NeonMissionJournal.Current);
    static int CurrentMission(NeonMissionJournal.State journal)
    {
        for (int i = 0; i < Ids.Length; ++i)
            if (NeonMissionJournal.Find(journal, Ids[i])?.step != Done) return i + 1;
        return Ids.Length + 1;
    }

    bool Speaking => line != null && Time.time < lineUntil;
    internal static bool HidesObjective => Unlocked && active != null &&
        (active.Speaking || active.FinalSequenceActive || active.clueWaypoint > 0 || Time.time < active.sideCFrameEnds || Time.time < active.frameUntil);
    internal static string HudPrompt => Unlocked && active != null && active.Gameplay && !active.Racing && !active.Speaking ? active.prompt : null;

    internal static NeonMissionJournal.Objective ActiveObjective(NeonWorldMap worldMap)
    {
        if (LegacyJourneyUnlocked) return JourneyObjective(worldMap);
        int mission = CurrentMission();
        if (mission <= Ids.Length)
        {
            string title = "Kapitel 3 · " + Titles[mission - 1];
            int step = NeonMissionJournal.Find(Ids[mission - 1])?.step ?? Ready;
            NeonSceneAwakens scene = active != null && active.Mission == mission ? active : null;
            if (step == OnTheRoad)
                return new NeonMissionJournal.Objective(title, scene?.prompt ?? Driver(mission) + " zum nächsten Halt folgen", EndBayFor(mission));
            if (step == AtTheStop)
                return new NeonMissionJournal.Objective(title, Interaction(mission, true), EndBayFor(mission));
            return new NeonMissionJournal.Objective(title, NavLabel(mission, false), StartBayFor(mission));
        }

        switch (EastGateEntry?.step ?? 0)
        {
            case TapeReady: return new NeonMissionJournal.Objective("Kapitel 4 · Seite B", "Zu Fuß Nikos Kassette abspielen", TapeTablePoint);
            case TapeHeard: return new NeonMissionJournal.Objective("Kapitel 4 · Seite B", "Niko die Kassette zurückgeben oder Mira den Hinweis geben", TapeTablePoint);
            case TapeReturned:
                const string title = "Kapitel 4 · Das Schichtbuch";
                switch (SideCEntry?.step ?? Ready)
                {
                    case OnTheRoad: return new NeonMissionJournal.Objective(title, SideCCompanion + " zum Osttor folgen", SideCDestination);
                    case AtTheStop: return new NeonMissionJournal.Objective(title,
                        active != null && active.sideCOpenedLog ? "Über die Namen im Schichtbuch entscheiden" : "Am Osttor das Schichtbuch öffnen", SideCLog);
                    default: return new NeonMissionJournal.Objective(title, SideCCompanion + " auf dem südlichen Parkplatz am Midnight Yard treffen", FinishBay);
                }
            default: return new NeonMissionJournal.Objective("Kapitel 4 · Seite B", "Niko auf dem südlichen Parkplatz am Midnight Yard treffen", FinishBay);
        }
    }

    internal static bool ValidEntry(NeonMissionJournal.Entry entry)
    {
        int index = System.Array.IndexOf(Ids, entry.id);
        if (index < 0) return true;
        if (entry.routeVersion < 0 || entry.routeVersion > 1 || entry.step < OnTheRoad || entry.step > Done ||
            entry.step != OnTheRoad && entry.metres != 0) return false;
        return index == 2 ? entry.choice <= 1 && (entry.step == OnTheRoad || entry.choice == 1) : entry.choice == 0;
    }

    internal int Mission { get; private set; } = 1;
    internal int Step => Mission > Ids.Length ? SideCEntry?.step ?? Ready : entry?.step ?? Ready;
    internal bool Tracking { get; private set; }
    internal NeonStoryConvoy Convoy { get; private set; }
    internal Transform LeaderVehicle => rideLive ? friends[convoySize-1]?.Car : leader?.Car;
    internal bool LeaderVisible => rideLive ? friends[convoySize-1]?.Visible == true : leader != null && leader.Visible;
    internal NeonStoryConvoy ObservedDrivePath => rideLive ? paths[convoySize-1] : Convoy;
    internal bool ObservedMoving => LegacyJourneyUnlocked ? rideLive : Step == OnTheRoad;
    NeonMissionJournal.State seen;
    NeonMissionJournal.Entry entry;
    PrototypeCarController car;
    GarageFirstPerson walker;
    VillaGarageTransition villa;
    VillaVehicleSelection selection;
    PrototypeTimeTrial trial;
    NeonRidgeSession ridge;
    NeonRingSession ring;
    VehicleTuning tuning;
    NeonDestinationDialog dealer;
    NeonWorldMap map;
    NeonCityLighting lighting;
    NeonVehicleLightingSystem vehicleLights;
    NeonSceneMeeting places;
    NeonStoryMotorist leader, host, second;
    string leaderName, hostName, secondName;
    bool invited, catchUp, announcedControl, inside, previouslyUnlocked;
    float inviteAfter, lineUntil, nextSave, placeCheck, yardCheck;
    int dialogueBeat;
    int clueWaypoint;
    float bypassDirection;
    float reachedAt;
    bool brakeReleased;
    internal bool BrakeCheckPassed { get; private set; }
    internal float EvidenceWalked { get; private set; }
    internal bool EvidenceOpened => places != null && places.CoverOpened;
    string speaker, line, prompt;
    Vector3 Player => walker != null && walker.IsOnFoot && walker.PlayerTransform != null ? walker.PlayerTransform.position : car.transform.position;
    bool Seated => walker == null || !walker.IsOnFoot;
    bool Stopped => !Seated || car.SpeedKmh < 5;
    bool Racing => selection != null && selection.RaceSelectionActive || trial != null && trial.IsModeActive ||
        ridge != null && ridge.SessionActive || ring != null && ring.SessionActive;
    bool Gameplay => car != null && map != null && NeonSaveSystem.LocalGarage != null &&
        !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive && !NeonFirstDrive.ShowingOpening &&
        !NeonPauseMenu.IsPaused && !NeonDroneMode.IsActive && !NeonWorldMap.TransitionActive && !map.IsOpen &&
        (walker == null || !walker.VehicleMenuOpen) && (tuning == null || !tuning.ShopOpen) &&
        (dealer == null || dealer.CurrentPage == NeonDestinationDialog.Page.Closed) &&
        (villa == null || !villa.IsEntrySequencePlaying) && Time.timeScale > 0;
    internal Vector3 StartBay => StartBayFor(Mission);
    Vector3 EndBay => EndBayFor(Mission);
    static Vector3 StartBayFor(int mission) => mission == 1 ? MeetingBay : mission == 2 ? PaperBay + Vector3.right * 8 :
        RelayBay + NeonSceneMeeting.North * 8;
    static Vector3 EndBayFor(int mission) => mission == 1 ? PaperBay : mission == 2 ? RelayBay : FinishBay;
    static string Driver(int mission) => mission == 1 ? "Jona" : mission == 2 ? "Niko" : "Leyla";
    static string CarFor(string who) => who switch {
        "Niko" => CityTrafficVehicleCatalog.NikoSkyline,
        "Leyla" => "traffic_bmw_e46",
        "Martin" => "traffic_fox",
        "Mira" => "traffic_vw_polo",
        _ => "traffic_toyota_yaris"
    };

    void Start()
    {
        active = this;
        car = GetComponent<PrototypeCarController>();
        walker = GetComponent<GarageFirstPerson>();
        villa = GetComponent<VillaGarageTransition>();
        selection = GetComponent<VillaVehicleSelection>();
        tuning = GetComponent<VehicleTuning>();
        dealer = GetComponent<NeonDestinationDialog>();
        trial = GetComponent<PrototypeTimeTrial>();
        ridge = FindAnyObjectByType<NeonRidgeSession>();
        ring = FindAnyObjectByType<NeonRingSession>();
        map = FindAnyObjectByType<NeonWorldMap>();
        lighting = FindAnyObjectByType<NeonCityLighting>();
        vehicleLights = GetComponent<NeonVehicleLightingSystem>();
        places = new NeonSceneMeeting(NeonSaveSystem.Instance.transform);
        ReadJournal();
        if (ridge != null) ridge.CompletedStoryLap += OnJourneyLap;
    }
    void ReadJournal()
    {
        seen = NeonMissionJournal.Current;
        Mission = CurrentMission();
        entry = Mission <= Ids.Length ? NeonMissionJournal.Find(Ids[Mission - 1]) : null;
    }
    void OnDestroy()
    {
        ClearFinalSequence();
        if (ridge != null) ridge.CompletedStoryLap -= OnJourneyLap;
        ClearJourneyActors();
        ClearActors();
        ClearTapeTable();
        places?.Dispose();
        if (active == this) active = null;
    }
    void OnApplicationQuit()
    {
        if (Tracking && seen == NeonMissionJournal.Current) SaveDistance();
    }
    void Say(string who, string words, float seconds = 6)
    {
        NeonLateShift.LogStory(who, words);
        speaker = who;
        line = words;
        lineUntil = Time.time + seconds;
    }
    bool Near(Vector3 point, float radius) => (Player - point).sqrMagnitude <= radius * radius;
    void Update()
    {
        if (car != null && Time.unscaledTime >= yardCheck)
        {
            places.StreamYard(Player);
            yardCheck = Time.unscaledTime + .2f;
        }
        if (seen != NeonMissionJournal.Current)
        {
            ClearFinalSequence();
            Suspend(false, false);
            places?.Clear();
            ReadJournal();
            invited = false;
            eastGateInviteAt = -1;
            sideCOpenedLog = false;
        }
        bool available = Unlocked && NeonSaveSystem.LocalGarage != null;
        if (!available)
        {
            if (previouslyUnlocked) { Suspend(false, false); places?.Clear(); }
            previouslyUnlocked = false;
            return;
        }
        if (!previouslyUnlocked) { inviteAfter = Time.time + 13; previouslyUnlocked = true; }
        if (Racing)
        {
            ClearFinalSequence();
            if (Tracking || leader != null) Suspend(false, true);
            return;
        }
        if (!Gameplay)
        {
            if (!NeonPauseMenu.IsPaused) ClearFinalSequence();
            return;
        }
        bool inGarage = villa != null && villa.InVilla;
        if (Tracking && (!map.MissionWaypoint || inGarage && !inside)) Suspend(false, true);
        inside = inGarage;
        prompt = null;
        if (Time.time >= placeCheck)
        {
            places.UpdatePlaces(Player, Mission);
            placeCheck = Time.time + .15f;
        }
        places.MoveCover(Mission > 2 || clueWaypoint == 4 && Time.time - reachedAt >= .32f);
        bool contact = NeonInputBindings.GetDown(NeonInputBindings.Action.Story);
        if (Tracking && Input.GetKeyDown(KeyCode.End)) { Suspend(true, true); return; }
        if (!invited && !Tracking && Time.time > inviteAfter && Mission == 1 && Step == Ready)
        {
            invited = true;
            NeonWorldAmbience.PlayPhone();
            Say("MIRA", NeonPrologueData.ChosenStarter ? NeonPrologueData.Current.gleisInvite + "   [" + Key + "]" : LeylaInvited ?
                "Leyla hat den Platz neben dem R34 freigehalten. Heute Abend, Midnight Yard. Bring den BMW mit.   [" + Key + "]" :
                "Martin hat schon Kaffee im Fox. Heute Abend, Midnight Yard. Ich stell dich den anderen vor.   [" + Key + "]", 8);
        }
        if (LegacyJourneyUnlocked) { UpdateJourney(contact, inGarage); return; }
        if (Mission > Ids.Length) { UpdateEastGate(contact, inGarage); return; }
        if (Tracking && inGarage)
        {
            prompt = Key + "   " + Titles[Mission - 1] + " zurückstellen";
            if (contact) Suspend(true, true);
            return;
        }
        if (Step == OnTheRoad && Tracking) { Drive(); return; }
        if (clueWaypoint > 0) { InspectClue(); return; }
        bool closing = Step == AtTheStop;
        Vector3 target = closing ? EndBay : StartBay;
        bool present = !inGarage && Near(target, 110);
        if (present && (Tracking || Step != OnTheRoad)) AtLocation(closing);
        else ClearActors();
        bool canTalk = present && Near(target, 23) && Stopped && (closing || Step == Ready);
        if (canTalk) prompt = Key + "   " + Interaction(Mission, closing);
        else if (Tracking) prompt = NavLabel(Mission, closing);
        if (Mission == 3 && Step == Ready && !LeylaInvited && canTalk && Seated) BrakeCheck();
        if (!contact) return;
        if (canTalk)
        {
            if (closing && Mission == 2)
            {
                if (!Tracking) Track();
                // Pass the end of the Skyline opposite the waiting player.
                bypassDirection = Vector3.Dot(Player - RelayBay, NeonSceneMeeting.North) > 1 ? -1 : 1;
                EvidenceWalked = 0;
                clueWaypoint = 1;
                Say("NIKO", "Bleib kurz hier. Das Klacken vom Band – ich probier die alte Klappe.", 4);
            }
            else if (closing) Complete();
            else if (Seated) BeginDrive();
            else Say("FAHRTENBUCH", "Die Wagen stehen bereit. Steig ein und gib von deinem Auto aus das Startzeichen.", 5);
            return;
        }
        if (Tracking) Suspend(true, true);
        else Track();
    }

    static string Interaction(int mission, bool closing)
    {
        if (closing) return mission == 1 ? "Deinen Namen auf die Mitfahrliste setzen" :
            mission == 2 ? "Den Meldekasten mit Niko öffnen" : "Die Ankunft bei Mira melden";
        return mission == 1 ? "Abendtreff beginnen · Mit Jona ausfahren" :
            mission == 2 ? "Mit Niko der Bandspur folgen" : "Leylas Schichtrunde starten";
    }
    static string NavLabel(int mission, bool closing)
    {
        if (!closing) return mission == 1 ? "Midnight Yard · Treffen am blauen Skyline" :
            mission == 2 ? "Spätschicht-Aushang · Niko wartet" : "Meldeposten 7 · Leylas Zeitkontrolle";
        return mission == 1 ? "Spätschicht-Aushang · Beim Yaris halten" :
            mission == 2 ? "Meldeposten 7 · Beim R34 halten" : "Schichtrunde · Bei der Zieltafel halten";
    }

    void InspectClue()
    {
        if (!Near(RelayBay, 32))
        {
            Suspend(true, false);
            return;
        }
        AtLocation(true);
        if (leader == null || !leader.Standing) return;
        if (clueWaypoint <= 3)
        {
            prompt = "Niko geht um den Skyline · Den Meldekasten freihalten";
            var front = NeonSceneMeeting.North * (3.45f * bypassDirection);
            Vector3 target = clueWaypoint == 1 ? RelayBay - NeonSceneMeeting.East * 1.65f + front :
                clueWaypoint == 2 ? RelayBay + NeonSceneMeeting.East * 5.1f + front :
                NeonSceneMeeting.CluePosition - NeonSceneMeeting.East * .76f - NeonSceneMeeting.North * .4f;
            Vector3 before = leader.Person.position;
            if (leader.WalkTo(target))
            {
                ++clueWaypoint;
                if (clueWaypoint == 4)
                {
                    reachedAt = Time.time;
                    NeonWorldAmbience.PlayMoment();
                }
            }
            EvidenceWalked += Vector3.Distance(before, leader.Person.position);
        }
        else
        {
            leader.StandFacing(Vector3.right);
            if (places.CoverOpened && Time.unscaledTime >= nextSave) Complete();
        }
    }
    void BrakeCheck()
    {
        if (BrakeCheckPassed || vehicleLights == null) return;
        prompt += "   ·   Zur Lichtprobe die Bremse lösen und kurz antippen";
        if (!vehicleLights.BrakeLightsOn) brakeReleased = true;
        else if (brakeReleased && car.DriverBrakeLightInput)
        {
            BrakeCheckPassed = true;
            Say("MARTIN", "Beide Rücklichter kommen sofort. Falls du die Bremsbalance abstimmst: immer nur einen Schritt. So merkst du, was sich ändert.");
        }
    }
    void LateUpdate()
    {
        FrameSideCLog();
        FrameJourneyEnding();
        FocusJourneyConversation();
        if (clueWaypoint != 4 || places.Handle == null || leader == null || !Gameplay) return;
        float elapsed = Time.time - reachedAt;
        float weight = Mathf.SmoothStep(0, 1, elapsed / .32f) * (1 - Mathf.InverseLerp(.82f, 1.12f, elapsed));
        leader.Reach(places.Handle.position, weight);
    }

    bool Store(int step, int stamp, int metres)
    {
        if (!NeonMissionJournal.Checkpoint(Ids[Mission - 1], step, stamp, metres, 1))
        {
            Say("FAHRTENBUCH", "Der Eintrag ließ sich gerade nicht speichern. Der letzte bestätigte Abschnitt ist gesichert.");
            nextSave = Time.unscaledTime + 4;
            return false;
        }
        ReadJournal();
        return true;
    }
    void SaveDistance()
    {
        if (LegacyJourneyUnlocked) { SaveJourneyMetres(); return; }
        if (Convoy == null || Step != OnTheRoad || seen != NeonMissionJournal.Current ||
            NeonSaveSystem.LocalGarage == null) return;
        int metres = Mathf.FloorToInt(Convoy.Distance);
        if (Mission > Ids.Length)
        {
            if (metres > SideCEntry.metres) SaveSideC(OnTheRoad, 0, metres);
            return;
        }
        if (metres > entry.metres) Store(OnTheRoad, entry.choice, metres);
    }
    NeonStoryConvoy Plan(int metres)
    {
        Vector3 clubIn = RoadPoint(1678, -1953);
        Vector3 clubOut = RoadPoint(1682.5f, -1948);
        Vector3 oldPaper = RoadPoint(1787, -1783.6f);
        Vector3 oldRelay = RoadPoint(1923.6f, -1646);
        Vector3 relayIn = NeonSceneMeeting.GateIn;
        Vector3 relayOut = NeonSceneMeeting.GateOut;
        bool legacy = entry != null && Step == OnTheRoad && entry.routeVersion == 0;
        if (Mission == 1)
            return map.PlanConvoy(new[] { MeetingBay }, new[] { NeonFirstDrive.Meeting, oldPaper, clubIn },
                Points((1672,-1952),(1667,-1951),(1661,-1948),(1656,-1945),(1653,-1941),(1652,-1936),
                    (1652,-1916),(1651,-1909),(1648,-1904),(1644,-1901),(1633,-1900),(1629.5f,-1899),
                    (1627.3f,-1897),(1626.3f,-1894.8f),(1626,-1891.5f)), metres);
        if (Mission == 2)
        {
            Vector3 prior = RoadPoint(1796, -1787.6f);
            var exit = legacy ? new[] { prior } : Points((1634,-1891.5f),(1634.4f,-1889),(1635.6f,-1887.3f),
                (1638,-1886),(1641,-1885.5f),(1646,-1885.5f),(1649,-1886.4f),(1651,-1888.5f),
                (1652,-1892),(1652,-1934),(1653,-1940),(1656,-1944),(1661,-1947),(1673,-1948));
            var roads = legacy ? new[] {prior,oldRelay,relayIn} : new[] {clubOut,oldRelay,relayIn};
            return map.PlanConvoy(exit, roads, YardPoints((-2,2),(-3.8f,1),(-5.3f,-.6f),(-6.7f,-2),
                (-8.4f,-2.9f),(-10.3f,-3),(-11.8f,-2.4f),(-13,-1.15f),(-13.6f,.4f),(-13.7f,2.2f)), metres);
        }
        Vector3 oldStart = RoadPoint(1927.6f, -1637);
        var fromRelay = legacy ? new[] { oldStart } : YardPoints((-13.7f,10.2f),(-13.55f,11.6f),(-12.8f,12.8f),
            (-11.5f,13.6f),(-9.9f,13.8f),(-8.2f,13.4f),(-6.7f,12.4f),(-5.8f,11),(-5.6f,8.5f),
            (-5.6f,5),(-5.3f,1.8f),(-4.5f,-.3f),(-3.1f,-1.5f),(-.7f,-1.7f));
        var returnRoad = legacy ? new[] {oldStart,RoadPoint(1616.4f,-1751),clubIn} : new[] {relayOut,clubIn};
        return map.PlanConvoy(fromRelay, returnRoad, Points((1672,-1953.5f),(1666,-1954),(1658,-1954.5f),
            (1640,-1955),(1634,-1955.5f),(1630.5f,-1957),(1628,-1959.5f),(1626.5f,-1963),
            (1626,-1966),(1626,-1969.5f)), metres);
    }

    static Vector3[] Points(params (float x, float z)[] coordinates)
    {
        var points = new Vector3[coordinates.Length];
        for (int i = 0; i < points.Length; ++i) points[i] = RoadPoint(coordinates[i].x, coordinates[i].z);
        return points;
    }

    static Vector3[] YardPoints(params (float x, float z)[] coordinates)
    {
        var points = new Vector3[coordinates.Length];
        for (int i = 0; i < points.Length; ++i) points[i] = NeonSceneMeeting.Yard(coordinates[i].x, coordinates[i].z);
        return points;
    }
    void Track()
    {
        invited = Tracking = true;
        if (Step == OnTheRoad)
        {
            Convoy = Plan(entry.metres);
            if (Convoy == null) { NoRoute(); return; }
            dialogueBeat = entry.metres > Convoy.Length * .4f ? 1 : 0;
            PointDrive(!Near(Convoy.Position, 48));
        }
        else map.GuideMission(Step == AtTheStop ? EndBay : StartBay);
    }
    void NoRoute()
    {
        Suspend(false, false);
        Say("MIRA", "Mir fehlt gerade die Strecke im Navi. Ruf mich über das Fahrtenbuch noch einmal an.");
    }
    void BeginDrive()
    {
        var planned = Plan(0);
        if (planned == null) { NoRoute(); return; }
        if (!Store(OnTheRoad, 0, 0)) return;
        invited = Tracking = true;
        catchUp = announcedControl = false;
        dialogueBeat = 0;
        Convoy = planned;
        PointDrive(false);
        if (Mission == 1)
        {
            if (lighting != null && !lighting.IsNight) lighting.TransitionToNight(true);
            Say("JONA", "Der Yaris gehört eigentlich meiner Mutter. Mira meint, ich darf vorne fahren. Bleibst du hinter mir?");
        }
        else if (Mission == 2)
        {
            NeonWorldAmbience.PlayNightTape();
            Say("NIKO", "Hör mal hinter den beiden Hupen. Das Klappern ist kein Motor. Papa hat das Fenster runtergekurbelt, um es aufzunehmen.");
        }
        else Say("LEYLA", LeylaInvited ?
            "Du hast mir den Platz am Start freigehalten. Heute hältst du meine Gruppe zusammen. An der Kontrolle unter fünfundzwanzig." :
            "Martin hat deinen Namen auf meine Liste gesetzt. Fahr hinter mir. Die Kontrolle nehmen wir gemeinsam, unter fünfundzwanzig.", 7);
    }
    void PointDrive(bool rendezvous)
    {
        catchUp = rendezvous;
        map.GuideMission(rendezvous ? Convoy.Position : EndBay);
    }
    void Suspend(bool acknowledge, bool save)
    {
        clueWaypoint = 0;
        if (save && Tracking) SaveDistance();
        ClearJourneyActors();
        if (Tracking) map?.ReleaseMissionWaypoint();
        Tracking = false;
        Convoy = null;
        sideCSettleUntil = 0;
        sideCWalkedToLog = false;
        sideCFrameEnds = 0;
        announcedControl = catchUp = false;
        prompt = line = null;
        ClearActors();
        ClearTapeTable();
        if (acknowledge) Say("MIRA", Mission > Ids.Length ? "Ich halte dir den Platz am Midnight Yard frei." :
            "Ich halte den letzten Standort im Fahrtenbuch fest. Ruf durch, wenn du wieder mitfährst.", 5);
    }
    void Drive()
    {
        if (Convoy == null) return;
        Vector3 point = Convoy.Position;
        if (!Near(StartBay, 105))
        {
            Drop(ref host, ref hostName);
            Drop(ref second, ref secondName);
        }
        bool near = Near(point, 130);
        bool control = Mission == 3 && entry.choice == 0 && Convoy.Distance >= Convoy.Length * .55f;
        if (control && near && Near(point, 23) && Seated && car.SpeedKmh <= 25 && Time.unscaledTime >= nextSave)
        {
            if (Store(OnTheRoad, 1, Mathf.FloorToInt(Convoy.Distance)))
            {
                control = false;
                NeonWorldAmbience.PlayMoment();
                Say("LEYLA", "Stempel sitzt. Genau so. Wer hinten fährt, sieht unsere Rücklichter noch.");
            }
        }
        if (near)
        {
            Ensure(ref leader, ref leaderName, Driver(Mission));
            bool blocked = !Seated || control || leader.Blocked(Convoy, 4);
            float speed = Convoy.Advance(Time.deltaTime, Player, blocked);
            leader.Show(Convoy.Position, Convoy.Heading, false, speed, speed < 1);
        }
        else Drop(ref leader, ref leaderName);
        if (!catchUp && !Near(Convoy.Position, 85)) PointDrive(true);
        else if (catchUp && Near(Convoy.Position, 40)) PointDrive(false);
        if (control)
        {
            prompt = "Zeitkontrolle · Bei Leyla auf unter 25 km/h abbremsen";
            if (!announcedControl) { announcedControl = true; Say("LEYLA", "Da ist unser Posten. Komm in Sichtweite und nimm das Tempo raus."); }
        }
        else prompt = catchUp ? Driver(Mission) + " wartet · Zum Konvoi zurückkehren" :
            Mission == 1 ? "Den Yaris bis zur Mitfahrliste begleiten" : Mission == 2 ? "Mit dem R34 zum alten Meldeposten" : "Leylas BMW bis zur Zeitkontrolle begleiten";
        if (near && !control) DriveDialogue();
        if (Time.unscaledTime < nextSave) return;
        if (Convoy.Arrived && Near(Convoy.Position, 23) && Stopped)
        {
            if (!Store(AtTheStop, entry.choice, 0)) return;
            Convoy = null;
            map.GuideMission(EndBay);
            if (Mission == 1) Say("MIRA", "Der Aushang hat mal die Schichten zusammengebracht. Jona, rück ein Stück. Unten ist noch Platz für einen Namen.");
            else if (Mission == 2) Say("MIRA", "Genau das Klackern. Schau mal im Kasten unter dem Emailledeckel. Ich zeichne es auf.");
            else Say("LEYLA", "Wir sind zusammen angekommen. Mira hat das Fahrtenbuch. Der letzte Eintrag gehört dir.");
        }
        else if (Convoy.Distance >= entry.metres + 90) SaveDistance();
    }
    void DriveDialogue()
    {
        if (Time.time < lineUntil || dialogueBeat > 1 || Convoy.Distance < Convoy.Length * (dialogueBeat == 0 ? .21f : .64f)) return;
        ++dialogueBeat;
        if (Mission == 1)
        {
            if (dialogueBeat == 1) Say("MIRA", "Jona kommt direkt vom Paketdienst. Letztes Mal stand er draußen vor dem Zaun. Heute gehört die erste Reihe ihm.");
            else Say("JONA", "Danke, dass du hinter mir bleibst. Ich dachte, ich müsste erst ein schnelleres Auto haben.");
        }
        else if (Mission == 2)
        {
            if (dialogueBeat == 1) Say("MIRA", "Im Stadtarchiv nennen sie das einen Meldeposten. Da hing der Schlüssel für den Nachtpförtner. Hör noch mal hin.");
            else Say("NIKO", "Auf Seite B steht seine Handschrift. Ich dachte, das wäre unsere Hausnummer. Das ist eine Tornummer.");
        }
        else if (dialogueBeat == 1) Say("MARTIN", LeylaInvited ?
            "Der Schlusswagen ist da. Wenn eure Bremslichter kurz aufblitzen, weiß ich, dass der Hintermann auch durch ist." :
            "Die Masse am Rücklicht vom Fox sitzt wieder. Vom Schlusswagen aus sehe ich, ob alle durch die Kurve sind.");
        else Say("MIRA", "Die Liste hat früher nur Ankunftszeiten gezählt. Heute schreibe ich die Namen daneben.");
    }
    void Complete()
    {
        int number = Mission;
        if (!Store(Done, entry.choice, 0)) return;
        clueWaypoint = 0;
        map.ReleaseMissionWaypoint();
        Tracking = false;
        Convoy = null;
        prompt = null;
        // The waiting car becomes the next leader at its actual parking place.
        (leader, host) = (host, leader);
        (leaderName, hostName) = (hostName, leaderName);
        if (number == 1)
        {
            NeonWorldAmbience.PlayMoment();
            Say("JONA", "Neben deiner Unterschrift ist noch die alte Durchschrift. Da steht »Meldeposten 7«. Niko, war das nicht auf deinem Band?");
        }
        else if (number == 2)
        {
            NeonWorldAmbience.PlayNightTape();
            Say("NIKO", "»Seite B, Tor Ost, Schlüssel beim Letzten.« Das ist Papas Schrift. Mira, nimm das mit auf. Die Rückseite hören wir zusammen.", 8);
        }
        else
        {
            NeonWorldAmbience.PlayMoment();
            Say("MIRA", LeylaInvited ? "Leyla hat deinen Namen als Streckenpatin eingetragen. Die nächste Schicht vertraut uns den Schlüssel an. Die Kassette bleibt bei Niko." :
                "Martin überlässt dir das Fahrtenbuch vom Schlusswagen. Zum Schlüssel am Osttor hören wir erst Niko. Heute fahren alle nach Hause.", 9);
        }
    }
    void AtLocation(bool closing)
    {
        Vector3 bay = closing ? EndBay : StartBay;
        Quaternion heading = Quaternion.Euler(0, closing ? Mission == 3 ? 180 : 0 : Mission == 1 ? 180 : 0, 0);
        if (closing && Mission == 2 || !closing && Mission == 3)
            heading = Quaternion.LookRotation(NeonSceneMeeting.North, Vector3.up);
        // At the first meet the returning Chapter Two characters keep their
        // original positions until the player contacts the new hosts.
        Show(ref leader, ref leaderName, Driver(Mission), bay, heading);
        bool street = Mission > 1 || closing;
        Vector3 along = heading * Vector3.forward;
        if (!street)
        {
            Show(ref host, ref hostName, "Mira", bay + Vector3.left * 6, heading);
        }
        else
        {
            string who = closing ? Mission == 1 ? "Niko" : Mission == 2 ? "Leyla" : "Mira" : Mission == 2 ? "Jona" : "Niko";
            Vector3 hostBay = closing ? bay + (Mission == 1 ? Vector3.right : Mission == 2 ? along : Vector3.left) * 8 :
                Mission == 2 ? PaperBay : RelayBay;
            Show(ref host, ref hostName, who, hostBay, heading);
            if (Mission == 2 && closing || Mission == 3 && !closing)
                Show(ref second, ref secondName, LeylaInvited ? "Mira" : "Martin",
                    RelayBay + NeonSceneMeeting.East - NeonSceneMeeting.North * 7.8f, heading);
            else Drop(ref second, ref secondName);
        }
        if (!Seated && clueWaypoint == 0)
        {
            leader?.Attend(Player);
            host?.Attend(Player);
            second?.Attend(Player);
        }
    }
    void Ensure(ref NeonStoryMotorist actor, ref string oldName, string who)
    {
        if (actor != null && oldName == who) return;
        Drop(ref actor, ref oldName);
        actor = new NeonStoryMotorist(NeonSaveSystem.Instance.transform, who, CarFor(who));
        oldName = who;
    }
    void Show(ref NeonStoryMotorist actor, ref string oldName, string who, Vector3 point, Quaternion heading)
    {
        Ensure(ref actor, ref oldName, who);
        actor.Show(point, heading, true, 0, false);
    }
    static void Drop(ref NeonStoryMotorist actor, ref string who)
    {
        actor?.Clear();
        actor = null;
        who = null;
    }
    void ClearActors()
    {
        Drop(ref leader, ref leaderName);
        Drop(ref host, ref hostName);
        Drop(ref second, ref secondName);
    }
    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !Unlocked || !Gameplay || Racing) return;
        if (FinalCanInteract && !Speaking) { DrawFinalEpilogue(); return; }
        bool speaking = Speaking;
        if (!speaking && string.IsNullOrEmpty(prompt)) return;
        NeonCareerCaption.Draw(speaking ? speaker : LegacyJourneyUnlocked ? JourneyTitle : Mission <= Ids.Length ? Titles[Mission - 1].ToUpperInvariant() :
            EastGateEntry?.step == TapeReturned ? "DAS SCHICHTBUCH" : "SEITE B",
            speaking ? line : prompt, Tracking ? "Ende · Vertagen" : null);
    }
}
