using UnityEngine;

// Property-specific integration reuses the existing vehicle, selection,
// pedestrian and central save controllers rather than creating a second fleet.
public sealed partial class VillaGarageTransition
{
    private NeonMeditationVilla meditation;
    private static readonly Vector2[] OnlineExitOffsets =
    {
        new Vector2(-1.65f, 0f), new Vector2(1.65f, 0f),
        new Vector2(-1.65f, -5.6f), new Vector2(1.65f, -5.6f)
    };
    public bool InMeditation { get; private set; }
    public Vector3[] ActiveParkingPlaces => InFontanelles && fontanelles != null ? fontanelles.ParkingPlaces : InMeditation && meditation != null ? meditation.ParkingPlaces : VillaInteriorEnvironment.ParkingPlaces;
    public Quaternion[] ActiveParkingRotations => InFontanelles && fontanelles != null ? fontanelles.ParkingRotations : InMeditation && meditation != null ? meditation.ParkingRotations : null;
    private Transform ActiveInteriorRoot => InFontanelles ? (fontanelles != null ? fontanelles.transform : null) : InMeditation ? (meditation != null ? meditation.transform : null) : (interior != null ? interior.transform : null);
    private Collider ActiveInteriorFloor => InFontanelles ? (fontanelles != null ? fontanelles.GarageFloor : null) : InMeditation ? (meditation != null ? meditation.GarageFloor : null) : (interior != null ? interior.GarageFloor : null);

    public bool EnterMeditation() => EnterMeditation(online: NeonVillaPresence.Active != null, startInHouse: false);

    internal bool EnterMeditationForHouseStart() => EnterMeditation(online: NeonVillaPresence.Active != null, startInHouse: true);

    internal bool EnterMeditationForMultiplayer() => EnterMeditation(online: true, startInHouse: true);

    private bool EnterMeditation(bool online, bool startInHouse)
    {
        if (!online && !NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId))
        {
            Say(NeonVillaGarageStorage.UsesStarterCaravan ? "Villa Stadtblick · Besichtigung bei Lea auf dem Vorplatz" :
                $"Villa Stadtblick · Freischaltung bei {NeonGarageInventory.VillaThreshold:N0} verdienten District-Credits");
            return false;
        }
        if (InVilla || walker == null || walker.IsOnFoot || body == null || car == null ||
            Time.timeScale <= 0f || NeonPauseMenu.IsPaused || Time.time < nextTransition) return false;
        meditation=FindFirstObjectByType<NeonMeditationVilla>();
        if(meditation==null || meditation.GarageFloor==null || !MeditationExitClear()) return false;
        if(collection==null)collection=FindFirstObjectByType<GarageVehicleCollection>();
        var selection=GetComponent<VillaVehicleSelection>();
        if(collection==null || selection==null)return false;
        // This garage houses the M8 and GT2 RS; retain a separate reserved
        // place for an arriving vehicle without duplicating the active car.
        selection.EnterInterior(collection,meditation.ParkingPlaces,meditation.ParkingRotations,
            new[] { "toyota_supra_a80", "nissan_gtr_r35_nismo", "porsche_911_gt3_rs_992", "ferrari_laferrari", "audi_r8_v10_gt", "bmw_m8_f92", "porsche_911_gt2_rs", "bmw_m5_f90", "nissan_skyline_rb26" },NeonMeditationVilla.PropertyId);
        if(!selection.TryGetActiveParkingPose(out Vector3 parkingPosition,out Quaternion parkingRotation))
        { selection.LeaveInterior(); Say("Kein Stellplatz für das ausgewählte Fahrzeug verfügbar"); return false; }
        Vector3 previousPosition=body.position; Quaternion previousRotation=body.rotation;bool previousEngineRunning=car.EngineRunning;
        if(streamer==null)streamer=FindFirstObjectByType<NeonWorldStreamer>();
        if(streamer!=null)
        {
            oldStreamTarget=streamer.player;
            streamingAnchor=new GameObject("Meditation villa streaming anchor");
            streamingAnchor.transform.position=previousPosition;streamer.player=streamingAnchor.transform;
        }
        InMeditation=true; InVilla=true;
        walker.SetGarageFloor(meditation.GarageFloor);
        MoveCar(meditation.GarageEntry,NeonMeditationVilla.Rotation); LockCarInGarage();
        Physics.SyncTransforms();
        bool started = startInHouse
            ? walker.StartInsideVilla(meditation.HouseSpawn, NeonMeditationVilla.Rotation)
            : walker.TryStartInGarage();
        if (!started)
        {
            selection.LeaveInterior();InMeditation=false;InVilla=false;walker.SetGarageFloor(exteriorFloor);
            RestoreCarConstraints();MoveCar(previousPosition,previousRotation);car.EngineRunning=previousEngineRunning;RestoreStreaming();
            Say("Kein freier Platz zum Aussteigen");return false;
        }
        if(streamer!=null && walker.PlayerTransform!=null)streamer.player=walker.PlayerTransform;
        MoveCar(parkingPosition,parkingRotation);nextTransition=Time.time+3f;
        if (!online)
        {
            selection.CommitGarageArrival();
            Say(startInHouse ? "Aquarium-Villa · Fahrzeugwahl am FAHRZEUGE-Tablet im Wohnzimmer"
                             : "Garage · Zu einem Fahrzeug gehen und TAB drücken");
            NeonSaveSystem.SaveGarageArrival();
        }
        return true;
    }

    // Leave the empty house on foot and return to the car parked outside.
    public bool TryLeaveMeditationOnFoot()
    {
        if(!InVilla || !InMeditation || meditation==null || walker==null || !walker.IsOnFoot ||
           walker.VehicleMenuOpen || Time.timeScale<=0f || NeonPauseMenu.IsPaused) return false;
        Physics.SyncTransforms();
        if(!MeditationExitClear()){Say("Ausfahrt ist belegt");return false;}
        foreach(float side in new[]{-2.4f,2.4f})
        {
            Vector3 candidate=meditation.ExitPosition+meditation.ExitRotation*new Vector3(side,0f,0f);
            if(!Physics.Raycast(candidate+Vector3.up*2f,Vector3.down,out RaycastHit hit,5f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider==null ||
                hit.collider.attachedRigidbody!=null || hit.normal.y<.85f) continue;
            candidate.y=hit.point.y+.06f;
            if(!walker.TryTransferFoot(candidate,meditation.ExitRotation))continue;
            MoveCar(meditation.ExitPosition,meditation.ExitRotation);
            if(collection!=null)collection.LeaveInterior();
            InVilla=false;InMeditation=false;walker.SetGarageFloor(exteriorFloor);
            RestoreCarConstraints();RestoreStreaming();nextTransition=Time.time+3f;
            Say("Villa verlassen · Dein Fahrzeug steht draußen");NeonSaveSystem.RequestAutosave();return true;
        }
        Say("Ausgang belegt · Bereich freimachen");return false;
    }

    private bool MeditationDoorwayClear()
    {
        if(meditation==null)return false;
        int count=Physics.OverlapBoxNonAlloc(NeonMeditationVilla.Point(new Vector3(0,1.55f,-14)),
            new Vector3(3.65f,1.25f,2.3f),directDoorHits,NeonMeditationVilla.Rotation,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==directDoorHits.Length)return false;
        for(int i=0;i<count;i++)
        {
            var hit=directDoorHits[i];
            if(hit==null || hit==meditation.GarageFloor || meditation.IsGateCollider(hit) ||
               hit.attachedRigidbody==body || hit.transform==transform || hit.transform.IsChildOf(transform))continue;
            return false;
        }
        return true;
    }
    private bool MeditationExitClear()
    {
        if(meditation==null)return false;
        return MeditationExitSpaceClear(meditation.ExitPosition, 1.55f);
    }

    private bool MeditationExitSpaceClear(Vector3 position, float halfWidth)
    {
        int count=Physics.OverlapBoxNonAlloc(position + Vector3.up * .75f,
            new Vector3(halfWidth,1.2f,2.55f),exitHits,NeonMeditationVilla.Rotation,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==exitHits.Length)return false;
        for(int i=0;i<count;i++)
        {
            var hit=exitHits[i];
            if(hit==null || hit==meditation.GarageFloor || meditation.IsGateCollider(hit) ||
               hit.attachedRigidbody==body || hit.transform==transform || hit.transform.IsChildOf(transform))continue;
            // The driveway is the support surface, below this box.
            return false;
        }
        return true;
    }

    private bool TryGetOnlineDepartureSpace(NeonVillaPresence online, out Vector3 position)
    {
        int start = online.PreferredDepartureSpace(OnlineExitOffsets.Length);
        for (int i = 0; i < OnlineExitOffsets.Length; i++)
        {
            Vector2 offset = OnlineExitOffsets[(start + i) % OnlineExitOffsets.Length];
            Vector3 candidate = meditation.ExitPosition + NeonMeditationVilla.Rotation * new Vector3(offset.x, 0f, offset.y);
            if (online.DepartureSpaceOccupied(candidate) || !MeditationExitSpaceClear(candidate, 1.15f)) continue;
            position = candidate;
            return true;
        }
        position = default;
        return false;
    }

    private void AdvanceMeditationDeparture()
    {
        if(Time.timeScale<=0f || NeonPauseMenu.IsPaused)return;
        if(!InVilla || !InMeditation || meditation==null || walker==null || walker.IsOnFoot || car==null || body==null)
        {EndDirectDrive("Direktausfahrt unterbrochen");return;}
        if(directWorkshop!=null && (directWorkshop.LiftRaised || directWorkshop.LiftMoving))
        {EndDirectDrive("Zuerst die Hebebühne vollständig absenken");return;}
        Physics.SyncTransforms();
        if(!MeditationDoorwayClear() || !MeditationExitClear())
        {EndDirectDrive("Ausfahrt ist belegt · Bereich freimachen");return;}
        if(Time.time-directDriveStarted>10f){EndDirectDrive("Garagentor öffnet nicht");return;}
        if(!meditation.GateOpen){directDoorOpenFrame=-1;return;}
        if(directDoorOpenFrame<0){directDoorOpenFrame=Time.frameCount;return;}
        if(Time.frameCount<=directDoorOpenFrame)return;
        directCompleting=true;bool departed=LeaveVilla();directCompleting=false;
        if(!departed)
        {
            if (NeonVillaPresence.Active == null) EndDirectDrive("Ausfahrt nicht möglich");
            return;
        }
        car.EngineRunning=true;EndDirectDrive(null);
    }
}
