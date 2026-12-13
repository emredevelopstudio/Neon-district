using UnityEngine;

public sealed partial class VillaGarageTransition
{
    NeonFontanellesHouse fontanelles;
    public bool InFontanelles { get; private set; }
    public bool EnterFontanelles(bool startInHouse = false) => EnterFontanelles(startInHouse,false);
    private bool EnterFontanelles(bool startInHouse, bool parkedOnArrival)
    {
        if (NeonPrologueData.Pending || InVilla || walker == null || body == null || car == null ||
            Time.timeScale <= 0 || NeonPauseMenu.IsPaused || Time.time < nextTransition || NeonVillaPresence.Active != null ||
            !NeonVillaGarageStorage.IsOwned(NeonFontanellesHouse.PropertyId)) return false;
        fontanelles = FindFirstObjectByType<NeonFontanellesHouse>();
        if (fontanelles == null || fontanelles.GarageFloor == null) return false;
        if (collection == null) collection = FindFirstObjectByType<GarageVehicleCollection>();
        var selection = GetComponent<VillaVehicleSelection>();
        if (collection == null || selection == null) return false;
        selection.EnterInterior(collection, fontanelles.ParkingPlaces, fontanelles.ParkingRotations,
            new[] { "bmw_m4_f82", "c63_coupe" }, NeonFontanellesHouse.PropertyId);
        if (!selection.TryGetActiveParkingPose(out Vector3 bay, out Quaternion rotation)) { selection.LeaveInterior(); return false; }
        if (parkedOnArrival && (Vector3.Distance(bay,body.position)>.08f || Quaternion.Angle(rotation,body.rotation)>1f))
        { selection.LeaveInterior(); return false; }
        Vector3 previous = body.position; Quaternion previousRotation = body.rotation; bool engine = car.EngineRunning;
        if (streamer == null) streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer != null) oldStreamTarget = streamer.player;
        InVilla = true; InFontanelles = true;
        walker.SetGarageFloor(fontanelles.GarageFloor);
        // Face the two bays, so the arriving player looks at the parked cars.
        if(!parkedOnArrival) MoveCar(fontanelles.GarageEntry, fontanelles.GarageEntryRotation);
        LockCarInGarage();
        bool droveIn = !walker.IsOnFoot && !startInHouse;
        bool started = walker.IsOnFoot ? (startInHouse ? walker.TryTransferFoot(fontanelles.HouseSpawn, fontanelles.HouseFacing) : walker.CanSaveVillaFootPose(fontanelles.transform)) :
            startInHouse ? walker.StartInsideVilla(fontanelles.HouseSpawn, fontanelles.HouseFacing) : walker.TryStartInGarage();
        if (!started)
        {
            selection.LeaveInterior(); InVilla = false; InFontanelles = false;
            walker.SetGarageFloor(exteriorFloor); RestoreCarConstraints(); MoveCar(previous, previousRotation); car.EngineRunning = engine;
            return false;
        }
        if(!parkedOnArrival) MoveCar(bay, rotation);
        if (streamer != null) streamer.player = walker.PlayerTransform;
        nextTransition = Time.time + 1;
        // Driving in closes the shutter behind the car: the garage becomes its
        // own room. Direct drive and the on-foot switch reopen it as before.
        if (droveIn) fontanelles.RestoreGateRequest(false);
        selection.CommitGarageArrival();
        NeonMissionJournal.CompleteIntro();
        NeonSaveSystem.SaveGarageArrival();
        if (fontanelles.IsCaravan)
        {
            Say(startInHouse ? "Mira · Siehst du die Garage hinter dem Pool? Der BMW gehört dir." : "Wohnhof Fontanelles · Dein Stellplatz");
            return true;
        }
        Say(startInHouse ? "Willkommen zu Hause · Fontanelles House · Die Wohnungstür führt direkt in die Garage"
                         : droveIn ? "Fontanelles-Garage · Zu einem Fahrzeug gehen und TAB drücken · Tür hinten links zur Wohnung"
                                   : "Fontanelles House · Zwei Stellplätze · Wohnungstür direkt zur Garage");
        return true;
    }

    // Same presentation as Sa Cala: the real chassis rolls through the open
    // shutter, the image fades and the player stands in the garage room.
    internal bool TryStartFontanellesEntrySequence(NeonFontanellesHouse house)
    {
        if (NeonPrologueData.Pending || house == null || house.GarageFloor == null || !isActiveAndEnabled || Time.timeScale <= 0f || NeonPauseMenu.IsPaused ||
            InVilla || IsEntrySequencePlaying || IsDirectDrivePending || Time.time < nextTransition ||
            car == null || !car.isActiveAndEnabled || body == null || walker == null || !walker.isActiveAndEnabled ||
            walker.IsOnFoot || walker.VehicleMenuOpen || NeonVillaPresence.Active != null ||
            !NeonVillaGarageStorage.IsOwned(NeonFontanellesHouse.PropertyId)) return false;
        var tuning = GetComponent<VehicleTuning>();
        if (tuning != null && tuning.ShopOpen) return false;
        var map = FindFirstObjectByType<NeonWorldMap>();
        if (map != null && map.IsOpen) return false;
        fontanelles = house;
        Vector3 local = NeonFontanellesHouse.Local(body.position);
        Vector3 end = NeonFontanellesHouse.Point(new Vector3(NeonFontanellesHouse.GarageEntryLocal.x, local.y, NeonFontanellesHouse.GarageEntryLocal.z));
        if (!FontanellesEntryPathClear(body.position, end, true))
        {
            if (Time.time >= nextBlockedEntryNotice) { Say("Einfahrt blockiert · Bereich vor dem Garagentor freimachen"); nextBlockedEntryNotice = Time.time + 3f; }
            return false;
        }
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        Camera view = follow != null ? follow.GetComponent<Camera>() : Camera.main;
        if (view == null) { house.RequestGateOpen(); return house.GateOpen && EnterFontanelles(); }
        if (entrySequence == null) entrySequence = GetComponent<NeonVillaGarageEntrySequence>();
        if (entrySequence == null) entrySequence = gameObject.AddComponent<NeonVillaGarageEntrySequence>();
        var route = new NeonVillaGarageEntrySequence.Route
        {
            EndRotation = house.GarageEntryRotation,
            ShotOffset = NeonFontanellesHouse.Rotation * new Vector3(-6.2f, 2.65f, -5.2f),
            ShotDrift = NeonFontanellesHouse.Rotation * new Vector3(2f, .12f, .65f),
            DoorOpen = () => house != null && house.GateOpen,
            RequestDoor = () => { if (house != null) house.RequestGateOpen(); },
            PathClear = FontanellesEntryPathClear,
            Complete = () => EnterFontanelles()
        };
        var garage = NeonSaveSystem.LocalGarage;
        if (NeonFirstDrive.Active != null && garage != null && garage.OwnedVehicleIds.Count==1 &&
            GetComponent<VillaVehicleSelection>()?.ActiveVehicleId==NeonMissionJournal.IntroVehicle)
        {
            var start=new Pose(body.position,body.rotation);
            var bay=new Pose(house.ParkingPlaces[0]+Vector3.up*.76f,house.ParkingRotations[0]);
            route.Duration=10f;
            route.ParkingPose=seconds=>FirstParkingPose(start,bay,seconds);
            route.ParkingClear=FontanellesParkingClear;
            route.ParkingCamera=seconds=>seconds<3.4f ? start.position+route.ShotOffset+route.ShotDrift*Mathf.Clamp01(seconds/3.4f) :
                NeonFontanellesHouse.Point(new Vector3(-4.7f,2.05f,4.9f));
            route.Complete=()=>EnterFontanelles(false,true);
        }
        bool begun = entrySequence.BeginRoute(this, car, body, walker, follow, view, end, route);
        if (begun) Say(house.IsCaravan ? "Wohnhof Fontanelles · Einparken" : "Fontanelles House · Einfahrt in die Garage");
        return begun;
    }
    float nextBlockedEntryNotice;

    // Pull past the first bay, stop, then reverse around a quarter-circle.
    // The last pose is the actual storage anchor used by the walking garage.
    static Pose FirstParkingPose(Pose start,Pose bay,float seconds)
    {
        const float radius=4.1f, straight=1.4f;
        Vector3 east=NeonFontanellesHouse.Rotation*Vector3.right;
        Vector3 north=NeonFontanellesHouse.Rotation*Vector3.forward;
        Vector3 turnEnd=bay.position-north*straight;
        Vector3 turnStart=turnEnd+east*radius-north*radius;
        var eastFacing=Quaternion.LookRotation(east);
        if(seconds<5.5f)
        {
            float t=Mathf.SmoothStep(0,1,seconds/5.5f);
            return new Pose(Vector3.Lerp(start.position,turnStart,t),Quaternion.Slerp(start.rotation,eastFacing,Mathf.Clamp01(t*4)));
        }
        float distance=(.5f*Mathf.PI*radius+straight)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(5.8f,10f,seconds));
        float angle=Mathf.Min(Mathf.PI*.5f,distance/radius);
        Vector3 p=turnStart-east*(radius*Mathf.Sin(angle))+north*(radius*(1-Mathf.Cos(angle))+
            Mathf.Max(0,distance-.5f*Mathf.PI*radius));
        return new Pose(p,Quaternion.Slerp(eastFacing,bay.rotation,angle/(.5f*Mathf.PI)));
    }
    bool FontanellesParkingClear(Pose pose)
    {
        int count=Physics.OverlapBoxNonAlloc(pose.position+Vector3.up*.52f,new Vector3(.97f,.65f,2.18f),
            entryHits,pose.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==entryHits.Length) return false;
        for(int i=0;i<count;i++)
        {
            var c=entryHits[i];
            if(c!=null && c.attachedRigidbody!=body && !c.transform.IsChildOf(transform) &&
                c!=fontanelles.GarageFloor && !(c is TerrainCollider))
            {
                if(NeonSaveSystem.IsDiagnosticRun) Debug.Log("Fontanelles · Parkweg belegt: "+c.name+" bei "+pose.position);
                return false;
            }
        }
        return true;
    }

    // Conservative volume between the car and the garage arrival point, in
    // the property's own frame. The car, the shutter (while it opens) and the
    // ground surfaces are not obstacles; everything else stops the entry.
    bool FontanellesEntryPathClear(Vector3 from, Vector3 to, bool ignoreGate)
    {
        if (fontanelles == null) return false;
        Vector3 a = NeonFontanellesHouse.Local(from), b = NeonFontanellesHouse.Local(to);
        var center = new Vector3((a.x + b.x) * .5f, a.y + .7f, (a.z + b.z) * .5f);
        var half = new Vector3(Mathf.Abs(a.x - b.x) * .5f + 2.3f, 1f, Mathf.Abs(a.z - b.z) * .5f + 1.1f);
        int count = Physics.OverlapBoxNonAlloc(NeonFontanellesHouse.Point(center), half, entryHits, NeonFontanellesHouse.Rotation,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == entryHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var item = entryHits[i];
            if (item == null || item.attachedRigidbody == body || item.transform == transform || item.transform.IsChildOf(transform)) continue;
            if (item == fontanelles.GarageFloor || item is TerrainCollider) continue;
            if (ignoreGate && fontanelles.IsGateCollider(item)) continue;
            return false;
        }
        return true;
    }
    public bool TryFontanellesApartmentToGarage()
    {
        if(!InFontanelles || fontanelles==null || fontanelles.IsCaravan || walker==null || !walker.IsOnFoot || walker.VehicleMenuOpen || Time.timeScale<=0 || NeonPauseMenu.IsPaused)return false;
        foreach(var offset in new[]{Vector3.zero,new Vector3(-2,0,0),new Vector3(0,0,-2)})
            if(walker.TryTransferFoot(fontanelles.GarageFootSpawn+NeonFontanellesHouse.Rotation*offset,fontanelles.GarageFootFacing))
            {Say("Fontanelles · Garage");NeonSaveSystem.RequestAutosave();return true;}
        Say("Kein freier Platz am Garagenzugang");return false;
    }
    public bool TryFontanellesGarageToApartment()
    {
        if(!InFontanelles || fontanelles==null || fontanelles.IsCaravan || walker==null || !walker.IsOnFoot || walker.VehicleMenuOpen || Time.timeScale<=0 || NeonPauseMenu.IsPaused)return false;
        if(!walker.TryTransferFoot(fontanelles.HouseSpawn,fontanelles.HouseFacing))return false;
        Say("Fontanelles · Wohnung");NeonSaveSystem.RequestAutosave();return true;
    }
    bool FontanellesExitClear()
    {
        if (fontanelles == null) return false;
        int count = Physics.OverlapBoxNonAlloc(fontanelles.ExitPosition + Vector3.up * .75f,
            new Vector3(1.6f, 1.2f, 3f), exitHits, fontanelles.ExitRotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == exitHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var hit = exitHits[i];
            if (hit == null || hit.attachedRigidbody == body || hit.transform.IsChildOf(transform)) continue;
            return false;
        }
        return Physics.Raycast(fontanelles.ExitPosition + Vector3.up, Vector3.down, out var ground, 3,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && ground.normal.y > .85f;
    }
    void AdvanceFontanellesDeparture()
    {
        if (Time.timeScale <= 0 || NeonPauseMenu.IsPaused) return;
        if (!InFontanelles || fontanelles == null || walker == null || walker.IsOnFoot || !FontanellesExitClear())
        { EndDirectDrive("Ausfahrt ist belegt · Bereich freimachen"); return; }
        if (Time.time - directDriveStarted > 10) { EndDirectDrive("Garagentor öffnet nicht"); return; }
        if (!fontanelles.GateOpen) { directDoorOpenFrame = -1; return; }
        if (directDoorOpenFrame < 0) { directDoorOpenFrame = Time.frameCount; return; }
        directCompleting = true; bool done = LeaveFontanelles(); directCompleting = false;
        if (done) car.EngineRunning = true;
        EndDirectDrive(done ? null : "Ausfahrt nicht möglich");
    }
    bool LeaveFontanelles()
    {
        if (!InFontanelles || walker == null || walker.IsOnFoot || !FontanellesExitClear()) return false;
        selectionLeave();
        MoveCar(fontanelles.ExitPosition, fontanelles.ExitRotation);
        Say(fontanelles.IsCaravan ? "Wohnhof Fontanelles · Gute Fahrt" : "Fontanelles House verlassen"); NeonSaveSystem.RequestAutosave(); return true;
    }
    internal void WalkOutOfCaravanLot()
    {
        if (!InFontanelles || fontanelles == null || !fontanelles.IsCaravan || walker == null || !walker.IsOnFoot) return;
        selectionLeave();
        NeonSaveSystem.RequestAutosave();
    }
    void selectionLeave()
    {
        if (collection != null) collection.LeaveInterior();
        InVilla = false; InFontanelles = false;
        walker.SetGarageFloor(exteriorFloor); RestoreCarConstraints(); RestoreStreaming(); nextTransition = Time.time + 1;
    }
    public bool TryLeaveFontanellesOnFoot()
    {
        if (!InFontanelles || walker == null || !walker.IsOnFoot || walker.VehicleMenuOpen || !FontanellesExitClear()) return false;
        if (fontanelles.IsCaravan) { WalkOutOfCaravanLot(); return true; }
        if (!walker.TryTransferFoot(NeonFontanellesHouse.Point(new Vector3(.7f, .1f, -10)), NeonFontanellesHouse.Rotation)) return false;
        MoveCar(fontanelles.ExitPosition, fontanelles.ExitRotation); selectionLeave();
        Say("Fontanelles House verlassen · Fahrzeug in der Einfahrt"); NeonSaveSystem.RequestAutosave(); return true;
    }
    bool RestoreFontanellesState(SavedInteriorState saved)
    {
        if (fontanelles == null || saved.homeId != NeonFontanellesHouse.PropertyId) return false;
        var selection = GetComponent<VillaVehicleSelection>();
        if (selection == null || !selection.TryGetActiveParkingPose(out var bay, out var rotation)) return false;
        MoveCar(bay, rotation);
        if (saved.hasPropertyGateState) fontanelles.RestoreGateRequest(saved.propertyGateOpen);
        return saved.onFoot ? (NeonFontanellesHouse.AccessibleFootPosition(saved.playerPosition) && walker.TryRestoreVillaFootPose(saved.playerPosition, Quaternion.Euler(0, saved.playerYaw, 0), fontanelles.transform)) ||
            walker.TryRestoreVillaFootPose(fontanelles.HouseSpawn, fontanelles.HouseFacing, fontanelles.transform) : walker.TryRestoreSeatedInGarage();
    }
}
