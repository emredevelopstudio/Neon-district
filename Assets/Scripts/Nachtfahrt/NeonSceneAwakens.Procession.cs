using System;
using UnityEngine;

internal sealed partial class NeonSceneAwakens
{
    static readonly string[] DepotPair = {"Jona","Martin"};
    static readonly string[] Inviting = {"Mira","Jona"};
    static readonly string[] RaceFaces = {"Leyla","Jona"};
    static readonly string[] MiraArrival = {"Mira","Jona"};
    static readonly string[] NikoArrival = {"Niko","Jona"};
    int convoySize;
    readonly float[] movingSpeeds = new float[5];
    readonly float[] eveningGap = new float[5];
    Vector3[] eveningLane;
    float eveningArrivalAt;
    Road activeRoad;
    bool announcedGate;
    NeonNightRun originalGateVisitor;
    float viaStation, forkStation, forkHold;
    bool waitingAtFork, forkAnnounced;
    const float ForkHoldSeconds = 9f;
    float ForkHeadLimit => forkStation + Grid(convoySize, 0) + 14f;
    Vector3 ForkStop => ForkStopPosition(Convoy, forkStation);

    // Stop on the approach. At Ridge the junction itself is inside the race
    // entrance trigger, which can open the race menu on a resumed save.
    static Vector3 ForkStopPosition(NeonStoryConvoy route, float junction)
    {
        float approach = junction - 12f;
        return route.Sample(approach) + route.HeadingAt(approach) * Vector3.right * 3f;
    }
    bool ApproachingFork => waitingAtFork && Convoy.Distance >= forkStation - 95f;

    // Match a real three-way road node near the selected via to this directed lane.
    // A road crossing on a bridge has a different node and height.
    internal static float FindForkStation(NeonStoryConvoy route, NeonEuropeanRoadNetwork.Network network, float via)
    {
        var nodes = new System.Collections.Generic.Dictionary<string, int>();
        var locations = new System.Collections.Generic.Dictionary<string, Vector3>();
        Vector3 centre = route.Sample(via);
        void Add(string id, Vector3 point)
        {
            if ((point - centre).sqrMagnitude > 500f * 500f) return;
            nodes.TryGetValue(id, out int count);
            nodes[id] = count + 1;
            locations[id] = point;
        }
        foreach (var road in network.Roads)
        {
            Add(road.Start, road.Points[0]);
            Add(road.End, road.Points[road.Points.Count - 1]);
        }
        float best = float.PositiveInfinity, station = -1f;
        foreach (var node in nodes)
        {
            if (node.Value < 3) continue;
            Vector3 point = locations[node.Key];
            float fromVia = (point - centre).sqrMagnitude;
            if (fromVia > best) continue;
            float offset = 9f * 9f, closest = -1f;
            for (float m = Mathf.Max(75, via - 600); m < Mathf.Min(route.ParkingStart - 100, via + 600); m += 2f)
            {
                Vector3 delta = route.Sample(m) - point;
                if (Mathf.Abs(delta.y) > 1f || delta.sqrMagnitude >= offset) continue;
                offset = delta.sqrMagnitude;
                closest = m;
            }
            if (closest < 0) continue;
            best = fromVia;
            station = closest;
        }
        return station;
    }

    static float ParadeViaStation(NeonStoryConvoy route, bool ridgeSide)
    {
        Vector3 via = ParadeVia(ridgeSide);
        float station = 0f, closest = float.PositiveInfinity;
        for (float m = 0f; m < route.Length; m += 6f)
        {
            float error = (route.Sample(m) - via).sqrMagnitude;
            if (error >= closest) continue;
            closest = error;
            station = m;
        }
        return station;
    }

    internal static float AdvanceForkHold(float held, bool stopped, float delta) =>
        stopped ? Mathf.Min(ForkHoldSeconds, held + delta) : 0f;

    internal static bool ForkReady(float held, float tail, float station) =>
        held >= ForkHoldSeconds && tail >= station + 4f;

    const float FinalTailHoldSeconds = 1.5f;
    const float FinalParkingSetback = 34f;
    float finalTailHold;
    bool finalTailGuided;
    bool FinalParade => !InEpilogue && Chapter == ChapterMission.Night && activeRoad == Road.Parade;
    bool WaitingForFinalTail => rideLive && FinalParade && paths[0]?.NearParking(35f) == true;
    // Leyla reserves the physical paddock crossing for the group. The original
    // race gate still controls its own animation, colliders and safe closing.
    internal static bool RidgePassageRequested
    {
        get
        {
            var story=active;
            if(story==null || story.car==null || !story.Near(NeonRidgeEntrance.Center,100))return false;
            Vector3 center=NeonRidgeEntrance.Center;
            if(story.rideLive && (story.activeRoad==Road.Parade || story.activeRoad==Road.Help))
                return (story.Convoy.Position-center).sqrMagnitude<70*70 ||
                    (story.paths[story.convoySize-1].Position-center).sqrMagnitude<70*70;
            if(story.originalGateVisitor==null)story.originalGateVisitor=story.GetComponent<NeonNightRun>();
            var visitor=story.originalGateVisitor;
            return visitor!=null && visitor.Tracking && visitor.Convoy!=null &&
                (visitor.Convoy.Position-center).sqrMagnitude<70*70;
        }
    }
    bool viaPassed;
    string[] NamesHere(Moment moment)
    {
        if (moment.place == Place.Gleis && Chapter == ChapterMission.Evening && PersonalInvites) return PersonalYard;
        if (moment.place == Place.Terrasse || moment.place == Place.Gleis &&
            (InEpilogue || journeyNumber >= (int)ChapterMission.Map)) return ParadeRoster;
        if (moment.place == Place.Gleis && Chapter == ChapterMission.Names) return MiraLeads ? MiraArrival : NikoArrival;
        if (moment.place == Place.Gleis && Chapter == ChapterMission.Invite) return HistoryPublic ? PublicShift : OldShift;
        if (moment.place == Place.Fontanelles) return Chapter == ChapterMission.Invite ? Inviting : FoxPair;
        if (moment.place == Place.Ridge) return RaceFaces;
        if (moment.place == Place.Westbogen) return DepotPair;
        solo[0]=Who(moment);
        return solo;
    }
    void ParkingPose(Place place,string who,int index,out Vector3 point,out Quaternion direction)
    {
        point = Anchor(place); direction=Quaternion.identity;
        switch (place)
        {
            case Place.Terrasse:
                int slot=Array.IndexOf(ParadeRoster,who);
                point=NeonFontanellesLookout.Bay(slot);
                direction=Quaternion.LookRotation(Vector3.left); break;
            case Place.Gleis:
                if (!InEpilogue && Chapter==ChapterMission.Names)
                {
                    point=who==SideCCompanion ? FinishBay : FinishBay+Vector3.left*7.6f;
                    direction=Quaternion.LookRotation(Vector3.back); break;
                }
                int row=Array.IndexOf(ParadeRoster,who);
                if (row<0) { point=Anchor(Place.Gleis)+new Vector3(-5,0,9); direction=Quaternion.identity; break; }
                point=ClubGrid(row);
                // The last bay sits inside the southward initial turn.
                direction=Quaternion.LookRotation(row==ParadeRoster.Length-1?Vector3.back:Vector3.right);
                break;
            case Place.Osttor: direction=Quaternion.LookRotation(Vector3.left);break;
            case Place.Westbogen:
                if (who=="Jona") point=NeonFirstDrive.Dealer.At(8,42,.03f);
                else point=NeonFirstDrive.Dealer.At(15.5f,42,.03f);
                direction=Quaternion.LookRotation(Chapter==ChapterMission.Help && who=="Jona"?Vector3.right:Vector3.left);break;
            case Place.Fontanelles:
                point=NeonFontanellesHouse.Point(who=="Jona"?new Vector3(-18.4f,.03f,-21):new Vector3(-22.5f,.03f,-28));
                break;
            case Place.Ridge:
                point=who=="Jona"?NeonNightRun.LeylaBay:NeonNightRun.RidgeBay;
                direction=Quaternion.LookRotation(Vector3.back);break;
            case Place.Aushang: point=PaperBay+Vector3.right*8;break;
        }
    }
    Moment lastStaging;
    void StageFriends(Moment moment)
    {
        string[] cast=NamesHere(moment);
        bool newStage=!staged || stagedPlace!=moment.place || lastStaging!=moment;
        if (newStage)
        {
            if (staged && stagedPlace!=moment.place) ClearJourneyActors();
            staged=true; stagedPlace=moment.place; lastStaging=moment;
            StageRouteExhibit(moment.place);
            if (!InEpilogue && Chapter==ChapterMission.Evening && journeyStep==0)
            {
                eveningLane = ClubSouthExit();
                eveningArrivalAt = Time.time;
            }
            for(int i=cast.Length;i<friends.Length;++i) { friends[i]?.Clear();friends[i]=null;friendNames[i]=null; }
        }
        if (moment.place == Place.Ridge && Chapter == ChapterMission.Race)
            paddockGuest.Show("cem", NeonNightRun.RidgeBay + new Vector3(3.5f, 0f, 1f),
                Quaternion.Euler(0, 235, 0), NeonSaveSystem.Instance.transform);
        else paddockGuest.Clear();
        for(int i=0;i<cast.Length;++i)
        {
            var actor=Friend(i,cast[i]);
            if (eveningLane != null && moment.place == Place.Gleis && Chapter == ChapterMission.Evening && i < ParadeRoster.Length)
            {
                if (newStage && journeyStep == 0 && actor.Car == null) eveningGap[i] = 3.4f;
                if (eveningGap[i] > 0 && RollIntoEveningBay(actor,i)) continue;
            }
            if (newStage || !actor.Standing)
            {
                ParkingPose(moment.place,cast[i],i,out var p,out var q);
                actor.Show(p,q,true,0,false);
            }
            // Clear the driver's own bay before walking along the pedestrian strip.
            if (moment.place == Place.Terrasse && actor.Standing)
            {
                var bay=NeonFontanellesLookout.Bay(Array.IndexOf(ParadeRoster,cast[i]));
                var aisle=bay+new Vector3(-4.7f,0,-1.55f);
                var doorSide=aisle;
                if (InEpilogue && cast[i] == "Mira")
                    doorSide = NeonFontanellesLookout.ReturnBay+new Vector3(-5.5f,0,-1.1f);
                else if (!InEpilogue && Chapter == ChapterMission.Recording && cast[i] == "Niko")
                    doorSide = RecorderPosition + new Vector3(1.05f,0,.65f);
                if(actor.Person.position.x>aisle.x+.10f)doorSide=aisle;
                if (actor.WalkTo(doorSide))
                {
                    var visitor = Player - actor.Person.position;
                    actor.StandFacing(!Seated && visitor.sqrMagnitude < 22 ?
                        Vector3.ProjectOnPlane(visitor, Vector3.up) : Vector3.ProjectOnPlane(NeonFontanellesLookout.Skyline - actor.Person.position, Vector3.up));
                }
            }
            else if (!Seated) actor.Attend(Player);
        }
    }
    bool RollIntoEveningBay(NeonStoryMotorist actor, int index)
    {
        float station = Grid(ParadeRoster.Length,index);
        float distance = station - eveningGap[index];
        Vector3 here = ClubGridPoint(eveningLane,distance);
        if (actor.Car == null && Near(here,5))
        {
            eveningGap[index] = 0;
            return false;
        }
        Quaternion heading = Quaternion.LookRotation(ClubGridPoint(eveningLane,distance+.25f)-here);
        bool rolls = Time.time >= eveningArrivalAt + .32f * index &&
            !actor.Blocked(here,heading,.95f);
        float speed = rolls ? Mathf.Lerp(.85f,2.25f,Mathf.Clamp01(eveningGap[index])) : 0;
        eveningGap[index] = Mathf.Max(0,eveningGap[index] - speed * Time.deltaTime);
        bool parked = eveningGap[index] == 0;
        Vector3 position = ClubGridPoint(eveningLane,station-eveningGap[index]);
        if (parked) ParkingPose(Place.Gleis,ParadeRoster[index],index,out position,out heading);
        actor.Show(position,heading,parked,speed,parked || !rolls,true);
        return true;
    }
    void StartJourneyRide(Road road)
    {
        var recorded=JourneyEntry?.metres ?? 0;
        string[] cast=road==Road.Parade?ParadeRoster:road==Road.Fox?FoxPair:solo;
        if (cast==solo) solo[0]=road==Road.Help?"Jona":SideCCompanion;
        int count=cast.Length;
        int headStart=Mathf.CeilToInt(Grid(count,0));
        var master=JourneyPath(map,road,LeylaInvited==PersonalInvites,Mathf.Max(headStart,recorded));
        if (master==null) { NoRoute(); return; }
        if (road == Road.Parade && (InEpilogue || Chapter == ChapterMission.Night) &&
            lighting != null && !lighting.IsNight) lighting.TransitionToNight(true);
        staged=false; ClearTapeTable();
        activeRoad=road; convoySize=count; rideLive=true; Tracking=true; announcedGate=false;
        finalTailHold = 0f;
        finalTailGuided = false;
        clearingTrafficAheadOf = -1;
        Convoy=master; paths[0]=master;
        waitingAtFork = forkAnnounced = false;
        forkHold = 0;
        viaPassed=road!=Road.Parade;
        if(!viaPassed)
        {
            viaStation = ParadeViaStation(master, LeylaInvited == PersonalInvites);
            viaPassed=recorded>viaStation+12;
            if (FinalParade)
            {
                forkStation = FindForkStation(master, NeonEuropeanRoadNetwork.Shared, viaStation);
                // Older saves already beyond the crossing continue towards the terrace.
                waitingAtFork = forkStation >= 0 && JourneyEntry?.forkCleared != true && recorded <= ForkHeadLimit + 1f;
            }
        }
        for(int i=0;i<count;++i)
        {
            float start = Mathf.Max(0, master.Distance - i * 7.6f);
            // A saved stop near the bays must restore the arrivals behind the turn-in.
            if (i > 0 && FinalParade)
                start = Mathf.Min(start, Mathf.Max(0, master.ParkingStart - FinalParkingSetback - (i - 1) * 7.6f));
            var path=i==0?master:master.WithParking(road==Road.Parade?TerraceParking(i):HomeParking(i),
                start);
            paths[i]=path;
            Friend(i,cast[i]);
            if (Near(path.Position,135)) friends[i].Show(path.Position,path.Heading,false,0,true,road==Road.Parade);
        }
        for(int i=count;i<friends.Length;++i){friends[i]?.Clear();friends[i]=null;friendNames[i]=null;paths[i]=null;}
        sideCSettleUntil=Time.time+(road==Road.Parade?1.15f:.9f);
        rideBeat=recorded>0 ? Mathf.FloorToInt(master.Distance/master.Length*4) : 0;
        // The tail check is saved as a separate checkpoint at the end. A driver
        // returning to the last few metres can perform it again without a reward.
        regrouped=false;
        waitingForPlayer=!Near(master.Position,60);
        map.GuideMission(waitingForPlayer?master.Position:CurrentJourneyRoadGoal());
        Say(friendNames[0].ToUpperInvariant(),road==Road.Parade?"Alle bereit? Martin meldet sich von hinten. Wir lassen am Ausgang eine Lücke.":
            road==Road.Fox?"Der Fox bleibt hinter mir. Ich kann seine Lampen im Spiegel sehen.":"Ich fahr voraus. Du siehst mich im Spiegel, wenn du kurz raus musst.");
    }
    Vector3 CurrentJourneyRoadGoal() => waitingAtFork ? ForkStop : viaPassed ? Waypoint(Destination(activeRoad)) : ParadeVia(LeylaInvited==PersonalInvites);
    void SaveJourneyMetres()
    {
        if (!rideLive || Convoy==null || seen!=NeonMissionJournal.Current || NeonSaveSystem.LocalGarage==null) return;
        float station = Convoy.Distance;
        if (activeRoad == Road.Parade && !Convoy.NearParking(30))
            station = Mathf.Min(station, paths[convoySize - 1].Distance + Grid(convoySize, 0));
        int metres=Mathf.FloorToInt(station);
        if (metres>(JourneyEntry?.metres??0)) CommitJourney(InEpilogue?1:journeyStep,0,metres);
    }
    readonly Collider[] apronContacts = new Collider[24];

    // PhysX can resolve the road and either Fontanelles slab sideways at a
    // triangle seam. Keep checking the full swept box for cars and obstacles.
    bool OnlyArrivalPavement(NeonStoryMotorist actor, NeonStoryConvoy path)
    {
        bool terrace = activeRoad == Road.Parade;
        if ((!terrace && activeRoad != Road.Fox) || !path.NearParking(3.5f) || actor.Car == null ||
            !actor.Car.TryGetComponent<BoxCollider>(out var chassis)) return false;
        Vector3 extent = chassis.size * .5f + new Vector3(.14f, .01f, .32f);
        float end = Mathf.Min(path.Distance + 3.5f, path.Length);
        bool pavement = false;
        for (float at = path.Distance; ; at = Mathf.Min(end, at + .5f))
        {
            Vector3 surface = path.Sample(at);
            Quaternion pose = path.HeadingAt(at);
            Vector3 center = surface + Vector3.up * .67f + pose * chassis.center;
            int count = Physics.OverlapBoxNonAlloc(center, extent, apronContacts, pose,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == apronContacts.Length) return false;
            for (int i = 0; i < count; ++i)
            {
                Collider contact = apronContacts[i];
                if (contact.transform.IsChildOf(actor.Car)) continue;
                if (contact.attachedRigidbody != null) return false;
                if (terrace)
                {
                    if (!TerraceApproachSupport(contact, surface)) return false;
                }
                else if (contact.bounds.max.y > surface.y + .025f ||
                    (contact.name != "Wohnhof Fontanelles" && contact.name != "Fontanelles private access")) return false;
                pavement = true;
            }
            if (at >= end) return pavement;
        }
    }

    static bool TerraceApproachSupport(Collider contact, Vector3 surface)
    {
        if (contact.name == NeonExactRoadWorld.AsphaltName &&
            contact.bounds.max.y <= surface.y + .025f &&
            contact.TryGetComponent<NeonExpansionSurface>(out var road) && road.PublicRoad) return true;

        if(contact is BoxCollider && contact.name=="Haltebucht am Boulevard" &&
            contact.GetComponentInParent<NeonFontanellesLookout>() &&
            contact.bounds.max.y<=NeonFontanellesLookout.ReturnBay.y+.025f)return true;
        // Only the public curb and pavement at the six actual bay entrances.
        Vector3 approach = surface - NeonFontanellesLookout.ReturnEntrance;
        return approach.x >= -12f && approach.x <= 2 && approach.z>=-2 &&
            surface.z<=NeonFontanellesLookout.ReturnBay.z+2 && contact is MeshCollider &&
            contact.bounds.max.y <= .16f &&
            (contact.name == NeonExactRoadWorld.PavementName || contact.name == NeonExactRoadWorld.EdgeSupportName);
    }

    readonly RaycastHit[] convoyTrafficHits = new RaycastHit[12];
    int clearingTrafficAheadOf = -1;

    bool CivilianBetween(NeonStoryMotorist follower, NeonStoryConvoy rear, NeonStoryConvoy front)
    {
        Vector3 heading = rear.Heading * Vector3.forward;
        Vector3 nose = rear.Position + Vector3.up * .8f + heading * 2.25f;
        int count = Physics.SphereCastNonAlloc(nose, .48f, heading, convoyTrafficHits, 4.5f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == convoyTrafficHits.Length) return false;

        Collider nearest = null;
        float distance = float.PositiveInfinity;
        for (int i = 0; i < count; ++i)
        {
            var hit = convoyTrafficHits[i];
            if (hit.normal.y >= .65f || hit.distance >= distance || hit.transform.IsChildOf(follower.Car)) continue;
            nearest = hit.collider;
            distance = hit.distance;
        }
        if (nearest == null) return false;
        var traffic = nearest.GetComponentInParent<NeonDistrict.LivingCity.CityWorldTrafficDriver>();
        if (traffic == null || Vector3.Dot(heading, traffic.transform.forward) <= .4f) return false;
        // The preceding convoy car may already be around a bend. Compare
        // against the shared route station instead of the follower's tangent.
        return front.Distance - rear.Distance > distance + 7f;
    }

    int TrafficSplit()
    {
        if (activeRoad != Road.Parade || !Seated) return -1;
        for (int i = convoySize - 1; i > 0; --i)
        {
            var waiting = paths[i];
            var preceding = paths[i - 1];
            if (!waiting.Arrived && !waiting.NearParking(30) && Near(waiting.Position,32) &&
                preceding.Distance - waiting.Distance > 25 &&
                CivilianBetween(friends[i],waiting,preceding))
                return i;
        }
        return -1;
    }

    void DriveJourney()
    {
        var head=paths[0];
        if (head==null) return;
        if (Time.time<sideCSettleUntil)
        {
            if (activeRoad==Road.Parade)
                for (int i=0; i<convoySize; ++i)
                    if (friends[i].Car!=null) friends[i].Show(paths[i].Position,paths[i].Heading,false,0,true,true);
            return;
        }
        bool nearby=Near(head.Position,135);
        bool stopForTail=activeRoad==Road.Fox && !regrouped && head.Distance>=head.Length*.70f;
        if (stopForTail && Seated && Near(paths[1].Position,25) && car.SpeedKmh<12)
        {
            regrouped=true; stopForTail=false;
            Say("MARTIN","Da bist du wieder. Ich bin noch da, Jona. Jetzt können wir weiter.",5);
            friends[1].Honk();
        }
        if(!announcedGate && RidgePassageRequested)
        {
            announcedGate=true;
            Say("LEYLA · FUNK",activeRoad==Road.Parade ?
                "Der Streckenposten hat uns gesehen. Die Schranke bleibt oben, bis Martins Fox durch ist." :
                "Hab den Kollegen an der Schranke Bescheid gesagt. Gute Fahrt, Jona.");
        }
        if (ApproachingFork && !forkAnnounced)
        {
            forkAnnounced = true;
            Say("NIKO · FUNK", NeonJourneyData.Current.forkApproach, 5);
        }
        int split = TrafficSplit();
        if (split >= 0 && clearingTrafficAheadOf != split)
            Debug.Log($"NACHTFAHRT · Öffentlichen Verkehr an {friendNames[split]} vorbeilassen · {paths[split].Distance:F1} m");
        clearingTrafficAheadOf = split;
        Vector3 clearanceReference = Player;
        if (split >= 0)
        {
            var waiting = paths[split];
            // A front group that slows down inside the junction can trap the
            // circulating car and the queue behind it. Give the front group
            // room to finish the crossing while keeping it near the player.
            clearanceReference = waiting.Sample(waiting.Distance + 45f);
        }
        bool allHere=true;
        bool parkingInOrder = FinalParade && head.NearParking(FinalParkingSetback + 10f);
        for(int i=0;i<convoySize;++i)
        {
            var path=paths[i];var actor=friends[i];
            if (!Near(path.Position,145)) {movingSpeeds[i]=0;allHere=false;continue;}
            var preceding = i > 0 ? paths[i-1] : null;
            Transform paceCar = null;
            if (preceding != null && !preceding.Arrived && !path.NearParking(30))
            {
                // On the same road, the cursor distance below is already a
                // braking constraint. The nose probe sees the preceding car
                // at about 8.4 m and used to stop a correctly spaced follower.
                var forward = path.Heading * Vector3.forward;
                var offset = preceding.Position - path.Position;
                if (Vector3.Dot(forward,offset) >= 6.6f &&
                    Vector3.Dot(forward,preceding.Heading * Vector3.forward) >= .88f)
                    paceCar = friends[i-1].Car;
            }
            bool blocked=!Seated || stopForTail && i==0 || (actor.Blocked(path,3.5f,paceCar) && !OnlyArrivalPavement(actor,path));
            if (i+1 < convoySize && !paths[i+1].Arrived && !(parkingInOrder && path.NearParking(FinalParkingSetback + 10f)))
            {
                var rear = paths[i+1];
                float gap = path.Distance - rear.Distance;
                // A convoy section must be able to clear the next junction
                // before the civilian car and the rest of the group can follow.
                float limitForRear = i + 1 == split ? 102f : 25f;
                if (activeRoad != Road.Parade && gap > 25f && gap <= 48f &&
                    CivilianBetween(friends[i+1], rear, path))
                    limitForRear = 48f;
                if (gap > limitForRear) blocked = true;
            }
            float dt=Time.deltaTime;
            // The entry and the parking aisle cross. Only one car can use that turn at a time.
            float limit = parkingInOrder && preceding != null && !preceding.Arrived
                ? path.ParkingStart - FinalParkingSetback : float.PositiveInfinity;
            if (i == 0 && waitingAtFork) limit = Mathf.Min(limit, ForkHeadLimit);
            if(preceding != null && !preceding.Arrived && !path.NearParking(30))
            {
                // The preceding car keeps moving while braking. Its measured stopping
                // distance belongs in the pace target. Treating it as a stationary
                // obstacle made every additional participant slow the whole group.
                float available=Mathf.Max(0,preceding.Distance-7.5f-path.Distance);
                float ahead=movingSpeeds[i-1];
                limit=Mathf.Min(limit,path.Distance+available+ahead*ahead/5f);
                // Advance caps its road pace at 15 m/s. This time bound also covers
                // a sudden stop and keeps at least the physical seven-and-a-half metres.
                dt=Mathf.Min(dt,available/15f);
            }
            float previous=path.Distance;
            // The waiting section remains within sight of the player. The
            // section ahead briefly follows the gap to that section instead.
            Vector3 paceReference = split > i ? clearanceReference : Player;
            path.Advance(dt,paceReference,blocked,limit);
            float speed=(path.Distance-previous)/Mathf.Max(.0001f,Time.deltaTime);
            movingSpeeds[i]=speed;
            actor.Show(path.Position,path.Heading,path.Arrived,speed,speed<.4f,activeRoad==Road.Parade);
            allHere &= path.Arrived;
        }
        if(!viaPassed && paths[convoySize-1].Distance>=viaStation-15)
        {
            viaPassed=true;
            if(!waitingForPlayer)map.GuideMission(CurrentJourneyRoadGoal());
        }
        if (!waitingForPlayer && split < 0 && !Near(head.Position,82)) { waitingForPlayer=true; map.GuideMission(head.Position); }
        else if (waitingForPlayer && (split >= 0 || Near(head.Position,43))) { waitingForPlayer=false; map.GuideMission(CurrentJourneyRoadGoal()); }
        prompt=stopForTail?"Tempo herausnehmen · Beim Fox auf Jonas Rückmeldung warten":split>=0?
            "Verkehr durchlassen · Bei der Gruppe bleiben":waitingForPlayer?"Deine Gruppe wartet · Zum Konvoi zurückkehren":
            PlaceName(Destination(activeRoad))+" · Gemeinsam ankommen";
        if (ApproachingFork)
        {
            bool parked = Seated && Mathf.Abs(car.SpeedKmh) < 1f && Near(ForkStop, 20f);
            forkHold = AdvanceForkHold(forkHold, parked && head.Distance >= forkStation - 4f, Time.deltaTime);
            prompt = parked ? NeonJourneyData.Current.forkWait : NeonJourneyData.Current.forkStop;
            if (Time.unscaledTime >= nextSave && ForkReady(forkHold, paths[convoySize - 1].Distance, forkStation) &&
                CommitJourney(journeyStep, metres: Mathf.Max(JourneyEntry.metres, Mathf.FloorToInt(head.Distance)), forkCleared: true))
            {
                waitingAtFork = false;
                viaPassed = true;
                if (!waitingForPlayer) map.GuideMission(CurrentJourneyRoadGoal());
                friends[convoySize - 1].Honk();
                Say("MARTIN · FUNK", NeonJourneyData.Current.forkClear, 6);
            }
        }
        bool waitForMartin = WaitingForFinalTail;
        if (waitForMartin)
        {
            bool parked = Seated && Stopped && Near(head.Position, 48);
            finalTailHold = AdvanceFinalTailHold(finalTailHold, allHere, parked, Time.deltaTime);
            if (!waitingForPlayer)
            {
                if (!finalTailGuided) map.GuideMission(NeonFontanellesLookout.ReturnBay);
                finalTailGuided = true;
                prompt = !parked ? "In der Haltebucht anhalten · Auf Martin warten" :
                    !allHere ? "Warte auf Martin im letzten Wagen" : "Angehalten bleiben · Martins Rückmeldung abwarten";
            }
            else finalTailGuided = false;
        }
        if (nearby && !ApproachingFork && !stopForTail && !waitForMartin && Time.time>lineUntil && rideBeat<3 && head.Distance/head.Length>(rideBeat+1)*.23f)
            RideDialogue(activeRoad,rideBeat++);
        if (Time.unscaledTime<nextSave) return;
        if (allHere && Near(head.Position,48) && Stopped && (!waitForMartin || finalTailHold >= FinalTailHoldSeconds))
        {
            bool repeat=InEpilogue;
            if (!CommitJourney(repeat?2:journeyStep+1)) return;
            rideLive=false; Convoy=null; staged=false;
            if (repeat) { map.ReleaseMissionWaypoint();Tracking=false;epilogueAfter=Time.time+10; }
            else NextJourneyObjective();
            if (waitForMartin)
            {
                friends[convoySize - 1]?.Honk();
                Say("MARTIN · FUNK", "Der Fox steht. Jetzt sind alle da. Macht ruhig die Motoren aus.", 6);
            }
            else Say(activeRoad==Road.Help?"JONA":"MARTIN",activeRoad==Road.Help?"Jetzt geht das Telefon ganz aus. Kommst du kurz zu meiner Fahrertür?":
                "Hier ist der Schlusswagen. Alle da. Ihr könnt die Motoren ausmachen.",6);
        }
        else if(head.Distance>=(JourneyEntry?.metres??0)+120) SaveJourneyMetres();
    }
    internal static float AdvanceFinalTailHold(float held, bool convoyParked, bool playerStopped, float dt) =>
        convoyParked && playerStopped ? Mathf.Min(FinalTailHoldSeconds, held + dt) : 0f;

    void RideDialogue(Road road,int beat)
    {
        if (road==Road.Archive)
            Say(SideCCompanion.ToUpperInvariant(),beat==0?(HistoryPublic?"Der Pförtner hat sogar die Schichtnummer gewusst.":"Keine einzige Telefonnummer aufgeschrieben. Das gefällt mir."):
                beat==1?"In der Frühschicht hielten sie uns für einen Rennclub. Dabei war oft nur noch ein Kaffee im Automaten.":"Da drüben ist schon der Midnight Yard. Jona hat Feierabend.");
        else if (road==Road.Fox)
            Say(beat==1?"JONA":"MARTIN",beat==0?"Früher habe ich im Fox die Heizung voll aufgedreht. In der letzten Reihe merkt keiner die beschlagenen Scheiben.":
                beat==1?"An der letzten Ecke war ich mir nicht sicher. Könnt ihr kurz langsamer machen?":"Zwei Lichter im Spiegel. Gut. Fahr ruhig weiter.");
        else if (road==Road.Help)
            Say(beat==1?"MIRA · FUNK":"JONA",beat==0?"Ein Prozent Akku. Gut, dass du da bist.":(beat==1?"Martin ist noch am Westbogen. Er hat die kleinen Sicherungen im Fach unter der Kasse.":"Das Display ist aus. Ich bleib bei euch."));
        else
            Say(beat==0?"NIKO":beat==1?"LEYLA":"MARTIN",beat==0?(Chapter==ChapterMission.Rehearsal?"Die Einfahrt fühlt sich enger an als damals vom Rücksitz.":"Papa hat hier immer das Radio leiser gemacht. Ich verstehe jetzt, weshalb."):
                beat==1?(NeonMissionJournal.Find("night-ridge")?.choice==1?"Die Kurve kennst du. Heute hab ich Zeit, dabei aus dem Fenster zu sehen.":"Früher habe ich mich hier auf den Bremspunkt konzentriert. Heute schaue ich in den Spiegel.") :
                (PersonalInvites?"Die alten Kennzeichen sind alle noch da. Schlusswagen meldet vollständig.":"Der Yaris ist durch. Ich bleib noch hinter Jona."));
    }
    void TickJourneySound()
    {
        if (hornReply<=0 || Time.time<replyAt) return;
        int index=hornReply>2?0:Math.Max(0,Array.IndexOf(friendNames,"Martin"));
        friends[index]?.Honk(); --hornReply;replyAt=Time.time+(hornReply==2?.65f:.31f);
    }
    static readonly Moment ReturnMeet=Talk(Place.Gleis,"Niko","","");
    static readonly Moment TerraceMeet=Talk(Place.Terrasse,"Mira","","");
    bool terraceRemembered;
    void Epilogue(bool contact,bool indoors)
    {
        if (rideLive) {DriveJourney();return;}
        if (indoors) {if(staged)ClearJourneyActors();return;}
        bool terrace=Near(Anchor(Place.Terrasse),80),club=Near(Anchor(Place.Gleis),100);
        if (!terrace && !club && staged) ClearJourneyActors();
        if (!terrace) terraceRemembered=false;
        if (terrace || club) StageFriends(terrace?TerraceMeet:ReturnMeet);
        if (terrace && lighting != null && lighting.IsNight) ShowFatherWindow(true); else if (!terrace) DropFatherWindow();
        if (Time.time<epilogueAfter) return;
        if (club && NewcomerWaiting) { if (UpdateNewcomer(contact)) return; }
        else if (!club) newcomer?.Clear();
        if (terrace && !terraceRemembered && !Seated && Near(Anchor(Place.Terrasse),14) && Time.time>nextReminder)
        {
            terraceRemembered=true; nextReminder=Time.time+900;
            Say("MIRA", NeonPrologueData.ChosenStarter ? NeonPrologueData.Current.terraceMemory :
                "Weißt du noch? Hier oben stand dein BMW. Ich wusste damals nicht mal, wie du deinen Kaffee trinkst."); return;
        }
        if ((club||terrace) && !Seated)
        {
            int closest = -1;
            float closestDistance = 9f;
            Vector3 visitor = Player;
            for (int i = 0; i < friends.Length; i++)
            {
                var actor = friends[i];
                if (actor?.Person == null || !actor.Standing) continue;
                float distance = (visitor - actor.Person.position).sqrMagnitude;
                if (distance >= closestDistance) continue;
                closest = i;
                closestDistance = distance;
            }
            if (closest >= 0)
            {
                string participant = friendNames[closest];
                prompt = Key + "   Mit " + participant + " sprechen";
                if (contact) Say(participant.ToUpperInvariant(), participant switch {
                    "Niko"=>"Ich war heute bei Papa. Er hat gefragt, ob Donnerstag ist. Diesmal konnte ich ja sagen.",
                    "Leyla"=>"Martin hat mir ein Foto von Emma gezeigt. Zwölf Jahre. Donnerstag lass ich die Uhr zu Hause.",
                    "Martin"=>"Die Spiegel sind sauber. Wenn ihr wieder fahrt, weiß ich, wo ich hingehöre.",
                    "Jona"=>"Auf meinem Tourenzettel steht jetzt auch Donnerstag.",_=>"Den nächsten Abend kannst du aussuchen. Ich komme mit."});
                return;
            }
        }
        bool resume=JourneyEntry?.step==1;
        if (club && Seated && Stopped || resume)
        {
            prompt=Key+(resume?"   Freiwillige Nachtfahrt fortsetzen":"   Zur freiwilligen Nachtfahrt aufbrechen");
            if (contact && Seated)
            {
                if (!resume && !CommitJourney(1,repeat:true)) return;
                if (lighting!=null && !lighting.IsNight) lighting.TransitionToNight(true);
                StartJourneyRide(Road.Parade);
            }
        }
        else if(contact) ToggleJourneyGuide(Place.Gleis);
    }
    void FrameJourneyEnding()
    {
        float left=frameUntil-Time.time;
        if (left<=0 || !Gameplay || Seated) return;
        if (Mathf.Abs(Input.GetAxisRaw("Mouse X"))+Mathf.Abs(Input.GetAxisRaw("Mouse Y"))>.05f ||
            NeonInputBindings.Get(NeonInputBindings.Action.DriveForward) || NeonInputBindings.Get(NeonInputBindings.Action.DriveReverse) ||
            NeonInputBindings.Get(NeonInputBindings.Action.SteerLeft) || NeonInputBindings.Get(NeonInputBindings.Action.SteerRight))
        {frameUntil=0;return;}
        var lens=Camera.main;
        if(lens==null)return;
        float t=1-left/3.4f;
        // The closing pan ends on the lit window of Niko's father when the terrace scene placed one.
        Vector3 view=fatherWindow!=null?fatherWindow.transform.position:NeonFontanellesLookout.Skyline;
        Vector3 focus=Vector3.Lerp(Anchor(Place.Terrasse)+Vector3.up,view,Mathf.SmoothStep(0,1,t));
        float weight=Mathf.SmoothStep(0,1,Mathf.Min(t/.48f,(1-t)/.22f));
        lens.transform.rotation=Quaternion.Slerp(endingView,Quaternion.LookRotation(focus-lens.transform.position),weight);
    }
    void FocusJourneyConversation()
    {
        if (!staged || Seated || !Gameplay || line == null || lineUntil <= Time.time ||
            stagedPlace != Place.Gleis && stagedPlace != Place.Terrasse) return;
        NeonStoryMotorist speakerActor = null;
        for (int i = 0; i < friends.Length; i++)
            if (string.Equals(friendNames[i], speaker, StringComparison.OrdinalIgnoreCase)) speakerActor = friends[i];
        if (speakerActor?.Person == null) return;
        float weight = Mathf.SmoothStep(0, 1, (lineUntil - Time.time) / .45f);
        Vector3 eye = Player + Vector3.up * 1.62f;
        Vector3 voice = speakerActor.Person.position + Vector3.up * 1.63f;
        foreach (var actor in friends) actor?.LookAtSpeaker(actor == speakerActor ? eye : voice, weight);
    }
}
