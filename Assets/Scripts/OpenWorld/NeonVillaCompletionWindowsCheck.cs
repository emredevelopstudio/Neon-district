using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in production-scene diagnostics. Uses central diagnostic save isolation.
public sealed class NeonVillaCompletionWindowsCheck : MonoBehaviour
{
    string output;bool before;PrototypeCarController car;GarageFirstPerson walker;VillaGarageTransition transition;NeonMeditationVilla second;
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(!Application.isEditor && SceneManager.GetActiveScene().path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity" && Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-villa-completion-check")>=0)
            new GameObject("Villa completion Windows acceptance").AddComponent<NeonVillaCompletionWindowsCheck>();
    }
    IEnumerator Start()
    {
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            var current=stack.Peek();bool more=false;Exception error=null;try{more=current.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("VILLA COMPLETION FAIL: "+error);Application.Quit(1);yield break;}
            if(!more){stack.Pop();continue;}if(current.Current is IEnumerator nested)stack.Push(nested);else yield return current.Current;
        }
    }
    static void Check(bool good,string message){if(!good)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        Application.runInBackground=true;var args=Environment.GetCommandLineArgs();before=Array.IndexOf(args,"-neon-villa-completion-before")>=0;
        int at=Array.IndexOf(args,"-neon-villa-completion-output");Check(at>=0 && at+1<args.Length,"absolute output required");output=Path.GetFullPath(args[at+1]);Directory.CreateDirectory(output);
        // Before comparison keeps the original production objects and omits
        // only this new overlay, before its legacy replacements have run.
        for(int i=0;i<4;i++)yield return null;
        if(before)foreach(var finish in FindObjectsByType<NeonVillaCompletionFinish>(FindObjectsSortMode.None))finish.gameObject.SetActive(false);
        for(int i=0;i<22;i++)yield return null;
        Screen.SetResolution(1280,720,false);yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"real save isolation missing");
        if(NeonExactPoiLayout.Enabled)yield return WaitForExactWorld();
        car=FindFirstObjectByType<PrototypeCarController>();walker=car.GetComponent<GarageFirstPerson>();transition=car.GetComponent<VillaGarageTransition>();second=FindFirstObjectByType<NeonMeditationVilla>();
        if (Array.IndexOf(args, "-neon-villa-eight-bay-check") >= 0)
        {
            yield return CheckBothEighthBays();
            Debug.Log("VILLA EIGHT BAYS PASS: both garages fully occupied, eighth bay selectable and retained in the temporary central save.");
            Application.Quit(0);
            yield break;
        }
        if(!before)Check(FindObjectsByType<NeonVillaCompletionFinish>(FindObjectsSortMode.None).Length==2,"two saved completion overlays missing");
        if(Array.IndexOf(args,"-neon-villa-surface-check")>=0)
        {
            var finishes=FindObjectsByType<NeonVillaSurfaceRefresh>(FindObjectsSortMode.None);Check(finishes.Length==2,"two PBR finish profiles missing");
            foreach(var finish in finishes)
            {
                Check(finish.AppliedSurfaceCount>50 && finish.MeterMeshCount>30,"PBR/meter mapping incomplete: "+finish.name);
                foreach(var rule in finish.rules)
                {
                    var mat=rule.material;Check(mat!=null && mat.shader.isSupported && mat.GetTexture("_BaseMap")!=null && mat.GetTexture("_BumpMap")!=null && mat.GetTexture("_MetallicGlossMap")!=null && mat.GetTexture("_OcclusionMap")!=null,"incomplete/unsupported PBR material: "+(mat!=null?mat.name:"null"));
                }
                Debug.Log("VILLA PBR CHECK PASS: "+finish.name+" slots="+finish.AppliedSurfaceCount+" meterMeshes="+finish.MeterMeshCount);
            }
        }
        car.EngineRunning=true;typeof(PrototypeCarController).GetField("throttle",Hidden).SetValue(car,.9f);
        Check(transition.EnterVilla(),"first house entry failed");yield return new WaitForFixedUpdate();CheckArrivalEngine("first");
        float h=VillaInteriorEnvironment.HouseElevation;
        yield return Photo("01-Erste-Villa-Wohnen",VillaInteriorEnvironment.LocalToWorld(new Vector3(-.8f,h+1.7f,21)),VillaInteriorEnvironment.LocalToWorld(new Vector3(-4,h+1.2f,28.3f)));
        yield return Photo("02-Erste-Villa-Kueche",VillaInteriorEnvironment.LocalToWorld(new Vector3(10.6f,h+1.7f,25.3f)),VillaInteriorEnvironment.LocalToWorld(new Vector3(11.3f,h+1.35f,20.4f)));
        yield return Photo("03-Erste-Villa-Bad",VillaInteriorEnvironment.LocalToWorld(new Vector3(4.5f,h+1.7f,37)),VillaInteriorEnvironment.LocalToWorld(new Vector3(8.2f,h+1.4f,40.5f)));
        yield return Photo("15-Erste-Villa-Essbereich",VillaInteriorEnvironment.LocalToWorld(new Vector3(0,h+1.7f,29)),VillaInteriorEnvironment.LocalToWorld(new Vector3(6.5f,h+1.1f,26.5f)));
        yield return Photo("28-Erste-Garage-zu-Fuss", VillaInteriorEnvironment.LocalToWorld(new Vector3(13f,1.68f,-11.8f)),
            VillaInteriorEnvironment.LocalToWorld(new Vector3(-3f,1.2f,2f)));
        yield return Photo("29-Erste-Garage-Layout", VillaInteriorEnvironment.LocalToWorld(new Vector3(12.8f,4.95f,-10.5f)),
            VillaInteriorEnvironment.LocalToWorld(new Vector3(-1f,.55f,2.5f)), true);
        yield return Photo("30-Erster-Balkon-Stadtblick", VillaInteriorEnvironment.LocalToWorld(new Vector3(19.2f,h+1.68f,27.2f)),
            VillaInteriorEnvironment.LocalToWorld(new Vector3(55f,h+7f,12f)),true);
        if(!before)yield return TabletCatalogue();
        typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);
        float deadline=Time.realtimeSinceStartup+8;while(!transition.LeaveVilla() && Time.realtimeSinceStartup<deadline)yield return null;
        Check(!transition.InVilla,"first departure failed");yield return new WaitForSeconds(.4f);car.EngineRunning=true;typeof(PrototypeCarController).GetField("throttle",Hidden).SetValue(car,.9f);Check(transition.EnterMeditation(),"second house entry failed");yield return new WaitForFixedUpdate();CheckArrivalEngine("second");
        if(!before)yield return WalkAndSave();
        h=NeonMeditationVilla.HouseFloor;
        yield return Photo("04-Zweite-Villa-Wohnen",NeonMeditationVilla.Point(new Vector3(-9.8f,h+1.7f,25.1f)),NeonMeditationVilla.Point(new Vector3(4,h+1.8f,30.8f)));
        yield return Photo("05-Zweite-Villa-Kueche",NeonMeditationVilla.Point(new Vector3(5.1f,h+1.7f,25.6f)),NeonMeditationVilla.Point(new Vector3(8.8f,h+1.4f,30.7f)));
        yield return Photo("06-Zweite-Villa-Bad",NeonMeditationVilla.Point(new Vector3(4.5f,h+1.7f,37)),NeonMeditationVilla.Point(new Vector3(8.2f,h+1.4f,40.5f)));
        yield return Photo("31-Aquarium-vom-Wohnraum", NeonMeditationVilla.Point(new Vector3(-5.6f,h+1.68f,25.2f)),
            NeonMeditationVilla.Point(new Vector3(0f,h+2.15f,15.25f)));
        yield return Photo("07-Treppe-mit-Vorraum",NeonMeditationVilla.Point(new Vector3(-9.8f,h+1.7f,24.6f)),NeonMeditationVilla.Point(new Vector3(-10,1.1f,11.5f)));
        yield return Photo("08-Vorraum-von-Garage",NeonMeditationVilla.Point(new Vector3(-10,1.72f,8.5f)),NeonMeditationVilla.Point(new Vector3(-10,1.5f,15.2f)));
        yield return Photo("09-Zweite-Garage-Gesamt",NeonMeditationVilla.Point(new Vector3(13.9f,1.72f,-11.5f)),NeonMeditationVilla.Point(new Vector3(-4,2f,3)));
        yield return Photo("10-Zweite-Garage-Fahrzeuge",NeonMeditationVilla.Point(new Vector3(3,1.72f,2f)),NeonMeditationVilla.Point(new Vector3(-8,1.2f,-2.0f)));
        yield return Photo("12-Vorraum-zur-Treppe",NeonMeditationVilla.Point(new Vector3(-10,1.72f,11.2f)),NeonMeditationVilla.Point(new Vector3(-10,2.5f,17.8f)));
        yield return Photo("13-Erste-Villa-Fassade",new Vector3(10,14,-23),new Vector3(-28,4,4),true);
        yield return Photo("14-Zweite-Villa-Fassade",NeonMeditationVilla.Point(new Vector3(-29,12,-29)),NeonMeditationVilla.Point(new Vector3(0,5,11)),true);
        if(!before){yield return VehicleAccess();yield return TabletDeparture();if(Array.IndexOf(args,"-neon-villa-garage-check")>=0){yield return GarageStorageAndTwinTablets();yield return ReloadAndVerifyTablets();}}
        Check(!NeonSaveSystem.Instance.TrySave(out _),"diagnostic save suppression failed");
        Debug.Log("VILLA COMPLETION PASS: "+(before?"same production scene before comparison, new overlay disabled before replacement":"continuous stair/vestibule/automatic-door walk both ways, open-door central state restore, legacy footprint migration, eight bay collision envelopes and aimed vehicle menus")+". Real Windows captures: "+output+". API/physics setup simulated; no physical input, full driving or hearing acceptance; real saves and ownership untouched.");Application.Quit(0);
    }
    IEnumerator CheckBothEighthBays()
    {
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        string active = selection.ActiveVehicleId;
        var seven = new List<string>();
        foreach (string id in collection.OwnedVehicleIds)
        {
            if (id != active && selection.CanSelectRaceVehicle(id, collection)) seven.Add(id);
            if (seven.Count == 7) break;
        }
        Check(seven.Count == 7, "eight owned vehicle models required for this test");
        // Exercise an arrival into a previous seven-car roster. Both test
        // rosters exist only in the diagnostic process.
        NeonVillaGarageStorage.Restore(new NeonVillaGarageStorage.State
        {
            skylineAndM5Added = true,
            audiRs6AndR8Added = true,
            homes = new List<NeonVillaGarageStorage.Home>
            {
                new NeonVillaGarageStorage.Home { homeId = NeonVillaGarageStorage.PrimaryHomeId, vehicles = seven },
                new NeonVillaGarageStorage.Home { homeId = NeonMeditationVilla.PropertyId, vehicles = new List<string>(seven) }
            }
        }, collection.OwnedVehicleIds);
        var body = car.GetComponent<Rigidbody>();
        PositionForArrival(body, ExactHomeFixture(new Vector3(-10.8f, .8f, 2f)), VillaInteriorEnvironment.WorldRotation);
        Check(transition.TryStartEntrySequence() || transition.IsEntrySequencePlaying, "Sa Cala road approach did not start");
        float arrivalDeadline = Time.realtimeSinceStartup + 12f;
        while ((!transition.InVilla || transition.IsEntrySequencePlaying) && Time.realtimeSinceStartup < arrivalDeadline)
            yield return null;
        Check(transition.InVilla && !transition.InMeditation, "Sa Cala road arrival failed");
        var first = FindFirstObjectByType<VillaInteriorEnvironment>();
        var firstArrival = CheckArrivalOnGarageFloor(first.GarageFloor);
        yield return Capture("Sa-Cala-Ankunft-in-der-Garage");
        yield return CheckEighthBay(first.transform, first.GarageFloor, selection, active, false);
        Check(transition.TryRestoreInteriorState(firstArrival) &&
              Vector3.Distance(walker.PlayerTransform.position, firstArrival.playerPosition) < .15f,
              "Sa Cala garage arrival pose did not restore");
        typeof(GarageFirstPerson).GetMethod("EnterCar", Hidden).Invoke(walker, null);
        float deadline = Time.realtimeSinceStartup + 8;
        while (!transition.LeaveVilla() && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!transition.InVilla, "Sa Cala departure failed");
        yield return new WaitForSeconds(.4f);
        PositionForArrival(body, NeonMeditationVilla.Point(new Vector3(0f, .8f, -21f)), NeonMeditationVilla.Rotation);
        arrivalDeadline = Time.realtimeSinceStartup + 8f;
        while (!transition.InMeditation && Time.realtimeSinceStartup < arrivalDeadline) yield return null;
        Check(transition.InMeditation, "Meditation road arrival failed");
        var secondArrival = CheckArrivalOnGarageFloor(second.GarageFloor);
        yield return Capture("Meditation-Ankunft-in-der-Garage");
        Check(second.transform.Find("Parking anchors/Stellplatz 8") != null, "editable eighth Meditation anchor missing");
        yield return CheckEighthBay(second.transform, second.GarageFloor, selection, active, true);
        Check(transition.TryRestoreInteriorState(secondArrival) &&
              Vector3.Distance(walker.PlayerTransform.position, secondArrival.playerPosition) < .15f,
              "Meditation garage arrival pose did not restore");
        CentralGarageRoundtrip(collection.OwnedVehicleIds, active);
        foreach (var home in NeonVillaGarageStorage.Capture().homes)
            Check(home.vehicles.Count >= 8 && home.vehicles[7] == active, home.homeId + " lost the eighth bay in the saved roster");
        Check(!NeonSaveSystem.Instance.TrySave(out _), "diagnostic save suppression failed");
    }

    static void PositionForArrival(Rigidbody body, Vector3 position, Quaternion rotation)
    {
        body.position = position;
        body.rotation = rotation;
        body.transform.SetPositionAndRotation(position, rotation);
        body.linearVelocity = rotation * Vector3.forward * .1f;
        body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
    }

    VillaGarageTransition.SavedInteriorState CheckArrivalOnGarageFloor(Collider floor)
    {
        Check(walker.IsOnFoot && walker.PlayerTransform != null, "arrival did not start on foot");
        Vector3 foot = walker.PlayerTransform.position;
        Check(Physics.Raycast(foot + Vector3.up * .25f, Vector3.down, out RaycastHit hit, .75f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider == floor,
            "arrival did not start on the garage floor: " + foot);
        Check(!car.EngineRunning && car.ThrottleInput < .001f, "arrival did not stop the engine");
        Check(transition.TryCaptureInteriorState(out var saved) && saved.onFoot,
            "garage arrival pose could not be captured");
        Debug.Log("GARAGE ARRIVAL PASS: " + (transition.InMeditation ? "Meditation " : "Sa Cala ") + foot);
        return saved;
    }

    IEnumerator CheckEighthBay(Transform root, Collider floor, VillaVehicleSelection selection, string active, bool meditation)
    {
        var bays = transition.ActiveParkingPlaces;
        var rotations = transition.ActiveParkingRotations;
        string house = meditation ? "Meditation" : "Sa-Cala";
        Check(bays.Length == 8 && selection.ParkedCount == 7, house + " is not fully occupied");
        Check(selection.TryGetActiveParkingPose(out Vector3 assigned, out _) &&
            Vector2.Distance(new Vector2(assigned.x, assigned.z), new Vector2(bays[7].x, bays[7].z)) < .05f,
            house + " arrival is not on bay eight");
        Physics.SyncTransforms();
        for (int i = 0; i < bays.Length; i++)
        {
            var rotation = meditation ? rotations[i] : VillaInteriorEnvironment.ParkingRotation(i);
            foreach (var hit in Physics.OverlapBox(bays[i] + Vector3.up * .90f, new Vector3(1.20f, .75f, 2.60f),
                rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit == floor || hit.transform.IsChildOf(car.transform) ||
                    hit.transform.root.name.StartsWith("Villa parked - ", StringComparison.Ordinal)) continue;
                Check(false, house + " bay " + (i + 1) + " intersects " + hit.name);
            }
        }
        var yaw = meditation ? rotations[7] : VillaInteriorEnvironment.ParkingRotation(7);
        Vector3 foot = bays[7] + yaw * Vector3.left * 1.90f + Vector3.up * .08f;
        Vector3 target = bays[7] + Vector3.up * .85f;
        Check(walker.TryRestoreVillaFootPose(foot, Quaternion.LookRotation(Vector3.ProjectOnPlane(target - foot, Vector3.up)), root),
            house + " cannot stand beside bay eight");
        yield return null;
        var view = (Camera)typeof(GarageFirstPerson).GetField("view", Hidden).GetValue(walker);
        view.transform.rotation = Quaternion.LookRotation(target - view.transform.position);
        Physics.SyncTransforms();
        var ui = car.GetComponent<GarageVehicleUI>();
        Check(walker.TryGetAimedVehicle(out string aimed) && aimed == active && walker.TryOpenAimedVehicle() && ui.SelectedVehicleId == active,
            house + " eighth bay does not open the aimed vehicle menu");
        yield return Capture(house + "-Stellplatz-8-TAB");
        ui.Close();
        yield return Photo(house + "-Acht-Stellplaetze", root.TransformPoint(new Vector3(13.8f,4.85f,-11.4f)),
            root.TransformPoint(new Vector3(-1f,.65f,3.5f)), true);
        Debug.Log(house + " EIGHT BAY PASS: eight occupied slots and free shell envelopes; bay eight TAB opened.");
    }

    void CheckArrivalEngine(string home)
    {
        Check(!car.EngineRunning && car.EngineRpm==0 && Mathf.Abs(car.ThrottleInput)<.001f && car.GetComponent<Rigidbody>().linearVelocity.magnitude<.01f,"engine/throttle held on garage arrival: "+home);
        var tuning=car.GetComponent<VehicleTuning>();Check(tuning==null || !tuning.AudioRunning && Mathf.Abs(tuning.AudioThrottle)<.001f,"audio throttle held on garage arrival");
        foreach(var wheel in car.wheels)if(wheel!=null && wheel.collider!=null)Check(Mathf.Abs(wheel.collider.motorTorque)<.001f,"arrival wheel torque retained");
        car.EngineRunning=true;Check(car.EngineRpm<1200 && (tuning==null||tuning.AudioRunning),"manual stationary restart did not reset to idle");car.EngineRunning=false;
        Debug.Log("GARAGE ENGINE STOP PASS: "+home+"; held throttle released, engine/audio off, wheel torque zero, deliberate parked restart remains available. Muted parameter check; no hearing acceptance.");
    }
    IEnumerator WalkAndSave()
    {
        var root=second.transform;var door=root.GetComponentInChildren<NeonVillaDoor>();Check(door!=null,"second automatic passage door missing");
        Check(walker.TryRestoreVillaFootPose(second.HouseSpawn,NeonMeditationVilla.Rotation,root),"house start blocked");
        var capsule=walker.PlayerTransform.GetComponent<CharacterController>();
        for(int i=0;i<300;i++){capsule.Move(NeonMeditationVilla.Rotation*new Vector3(0,0,-.06f)+Vector3.down*.08f);yield return new WaitForFixedUpdate();}
        Vector3 p=NeonMeditationVilla.Local(walker.PlayerTransform.position);Check(p.z<9.0f && p.y<.5f,"descent/vestibule/door blocked at "+p);
        for(int i=0;i<300;i++){capsule.Move(NeonMeditationVilla.Rotation*new Vector3(0,0,.06f)+Vector3.down*.06f);yield return new WaitForFixedUpdate();}
        p=NeonMeditationVilla.Local(walker.PlayerTransform.position);Check(p.z>24f && p.y>5.5f,"ascent blocked at "+p);
        Check(walker.TryRestoreVillaFootPose(NeonMeditationVilla.Point(new Vector3(-10,.10f,12.4f)),NeonMeditationVilla.Rotation,root),"clear flat vestibule floor unavailable");
        float timeout=Time.realtimeSinceStartup+4;while(!door.FullyOpen && Time.realtimeSinceStartup<timeout)yield return null;Check(door.FullyOpen,"door did not open automatically");
        Check(walker.TryRestoreVillaFootPose(NeonMeditationVilla.Point(new Vector3(-10,.10f,10.45f)),NeonMeditationVilla.Rotation,root),"open portal not walkable");
        Check(transition.TryCaptureInteriorState(out var state) && state.hasPassageDoorState && state.passageDoorOpen,"new door not captured centrally");
        Check(walker.TryRestoreVillaFootPose(second.HouseSpawn,NeonMeditationVilla.Rotation,root),"return to upper safe point blocked");
        Check(door.RestoreSavedPose(false,0) && transition.TryRestoreInteriorState(state),"saved open door/portal state failed to restore");
        Check(Vector3.Distance(walker.PlayerTransform.position,state.playerPosition)<.15f,"restored portal position moved");
        var old=JsonUtility.FromJson<VillaGarageTransition.SavedInteriorState>(JsonUtility.ToJson(state));old.hasPassageDoorState=false;old.passageDoorOpen=false;old.passageDoorAngle=0;
        Check(walker.TryRestoreVillaFootPose(second.HouseSpawn,NeonMeditationVilla.Rotation,root) && door.RestoreSavedPose(false,0),"old state setup failed");
        Check(transition.TryRestoreInteriorState(old) && Vector3.Distance(walker.PlayerTransform.position,NeonMeditationVilla.Point(new Vector3(-10,.10f,12.4f)))<.15f,"legacy door-footprint state did not move safely");
        old.playerPosition=NeonMeditationVilla.Point(new Vector3(11.7f,.10f,12.8f));
        Check(transition.TryRestoreInteriorState(old) && Vector3.Distance(walker.PlayerTransform.position,NeonMeditationVilla.Point(new Vector3(11.7f,.10f,11.4f)))<.15f,"legacy new-storage footprint did not restore to the garage");
        old.hasPassageDoorState=true;old.passageDoorOpen=true;old.passageDoorAngle=45;Check(!VillaGarageTransition.IsValidInteriorState(old),"invalid second door angle accepted");
        var bays = second.ParkingPlaces;
        var rotations = second.ParkingRotations;
        Check(bays.Length == NeonMeditationVilla.GarageBayCount && rotations.Length == bays.Length &&
            second.transform.Find("Parking anchors/Stellplatz 8") != null, "eight editable bay anchors required");
        // Two 1.05 m x 2.25 m rectangular half-extents fit inside these circles.
        const float minBaySeparation = 4.97f;
        for (int i = 0; i < bays.Length; i++)
            for (int j = 0; j < i; j++)
                Check(Vector3.Distance(bays[i], bays[j]) > minBaySeparation, "parking envelopes are too close");
        for(int i=0;i<bays.Length;i++)foreach(var hit in Physics.OverlapBox(bays[i]+Vector3.up*.8f,new Vector3(1.05f,.65f,2.25f),rotations[i],Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            if(hit==second.GarageFloor || hit.attachedRigidbody==car.GetComponent<Rigidbody>() || hit.transform.IsChildOf(car.transform) || hit.transform.root.name.StartsWith("Villa parked - "))continue;
            Check(false,"bay envelope "+i+" overlaps "+hit.name);
        }
    }
    IEnumerator Capture(string name)
    {yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return new WaitForSecondsRealtime(.2f);}
    IEnumerator TabletCatalogue()
    {
        var tablet=car.GetComponent<NeonVillaTablet>();var selection=car.GetComponent<VillaVehicleSelection>();
        float h=VillaInteriorEnvironment.HouseElevation;var house=FindFirstObjectByType<VillaInteriorEnvironment>();
        Vector3 device=VillaInteriorEnvironment.WorldToLocal(tablet.Tablet.position);
        Check(device.y>h+1 && device.z>24,"vehicle tablet is still downstairs instead of in the apartment");
        Check(walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.LocalToWorld(new Vector3(-5.65f,.1f,12.3f)),VillaInteriorEnvironment.WorldRotation,house.transform),"old garage check pose unavailable");
        Check(!tablet.NearTablet() && !tablet.TryOpen(),"living-room device usable from old garage position");
        Check(walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,h+.1f,33)),VillaInteriorEnvironment.WorldRotation,house.transform),"rear wall check pose unavailable");
        Check(!tablet.NearTablet() && !tablet.TryOpen(),"living-room device usable through rear wall");
        Vector3 target=VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,h+.1f,30.25f));
        Quaternion heading=Quaternion.LookRotation(Vector3.ProjectOnPlane(target-VillaInteriorEnvironment.HouseSpawn,Vector3.up));
        Check(walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.HouseSpawn,heading,house.transform),"house start unavailable");
        var capsule=walker.PlayerTransform.GetComponent<CharacterController>();
        for(int i=0;i<240 && Vector3.ProjectOnPlane(target-walker.PlayerTransform.position,Vector3.up).magnitude>.12f;i++)
        {capsule.Move(Vector3.ProjectOnPlane(target-walker.PlayerTransform.position,Vector3.up).normalized*.055f+Vector3.down*.07f);yield return new WaitForFixedUpdate();}
        Check(Vector3.ProjectOnPlane(target-walker.PlayerTransform.position,Vector3.up).magnitude<.18f,"walking path from house start to tablet is blocked");
        yield return Photo("21-Fahrzeugtablet-im-Wohnzimmer",VillaInteriorEnvironment.LocalToWorld(new Vector3(0,h+1.7f,24.5f)),VillaInteriorEnvironment.LocalToWorld(new Vector3(3,h+1.55f,31.65f)));
        yield return Photo("16-Premium-Wandtablet",VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,h+1.72f,30.25f)),tablet.Tablet.position);
        // Photo temporarily swaps MainCamera; allow the real walker camera to
        // reacquire its tag and aim before testing sight-dependent interaction.
        yield return null;var view=(Camera)typeof(GarageFirstPerson).GetField("view",Hidden).GetValue(walker);
        view.transform.rotation=Quaternion.LookRotation(tablet.Tablet.position-view.transform.position);Physics.SyncTransforms();
        Check(tablet!=null && tablet.TryOpen() && tablet.IsLoading,"tablet neon loading did not begin");
        Check(tablet.Tablet.GetComponentInChildren<NeonVillaTabletDeviceView>()!=null,"premium physical tablet missing");
        yield return Capture("17-Tablet-Neon-Ladebalken");
        float deadline=Time.realtimeSinceStartup+30;while(tablet.IsLoading && Time.realtimeSinceStartup<deadline)yield return null;
        Check(!tablet.IsLoading && tablet.LoadProgress==1 && tablet.Presentation.Entries.Count>0,"tablet loading did not finish");
        foreach(var item in tablet.Presentation.Entries)
        {
            var rating=NeonVehiclePerformance.Saved(item.Id);Check(tablet.CanUseVehicle(item.Id) && item.Model==VillaVehicleSelection.DisplayName(item.Id) && item.Rating.PI==rating.PI && item.PowerPs==Mathf.RoundToInt(rating.PowerKw/.73549875f),"tablet values do not match owned saved car "+item.Id);
            Check(item.Preview!=null && item.Preview.width==640,"actual model preview unavailable: "+item.Id);
            var pixels=item.Preview.GetPixels32();int different=0;var first=pixels[0];foreach(var pixel in pixels)if(Math.Abs(pixel.r-first.r)+Math.Abs(pixel.g-first.g)+Math.Abs(pixel.b-first.b)>35)different++;
            Check(different>1000,"blank model preview: "+item.Id);Debug.Log("TABLET VEHICLE PASS: "+item.Id+" | "+item.Model+" | "+item.Rating.Label+" | "+item.PowerPs+" PS | real preview pixels="+different);
        }
        yield return Capture("18-Tablet-Fahrzeugsammlung");string previous=selection.ActiveVehicleId,chosen=tablet.Presentation.Entries[0].Id;
        Check(tablet.SelectVehicle(chosen) && tablet.IsConfirming(chosen) && selection.ActiveVehicleId==previous,"preview changed active car");
        yield return Capture("19-Tablet-Bestaetigung");tablet.CancelSelection();Check(tablet.PendingVehicleId==null && selection.ActiveVehicleId==previous,"cancel changed car");tablet.Close();
    }
    IEnumerator TabletDeparture()
    {
        Check(transition.TryLeaveMeditationOnFoot() && walker.TryEnterNearbyVehicle(false) && transition.EnterVilla(),"return to first tablet failed");yield return null;
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,VillaInteriorEnvironment.HouseElevation+.1f,30.25f)),VillaInteriorEnvironment.WorldRotation),"living-room tablet return blocked");
        var tablet=car.GetComponent<NeonVillaTablet>();var selection=car.GetComponent<VillaVehicleSelection>();Check(tablet.TryOpen(),"tablet reopen failed");
        float limit=Time.realtimeSinceStartup+30;while(tablet.IsLoading && Time.realtimeSinceStartup<limit)yield return null;
        string chosen=null;foreach(var item in tablet.Presentation.Entries)if(item.Id!=selection.ActiveVehicleId){chosen=item.Id;break;}
        if(chosen==null)chosen=selection.ActiveVehicleId;
        Check(tablet.SelectVehicle(chosen) && tablet.ConfirmSelection() && transition.IsDirectDrivePending,"confirmed tablet drive did not start");
        limit=Time.realtimeSinceStartup+15;while(transition.IsDirectDrivePending && Time.realtimeSinceStartup<limit)yield return null;
        Check(!transition.InVilla && !walker.IsOnFoot && selection.ActiveVehicleId==chosen && Vector3.Distance(car.transform.position,new Vector3(-8.3f,.8f,2))<2,"tablet departure did not reach safe street point");
        yield return Capture("20-Tablet-Ausfahrt-Strasse");Debug.Log("PREMIUM TABLET PASS: neon loading, actual previews, saved ranks/PS, cancel, confirmation and selected vehicle on street.");
    }
    IEnumerator GarageStorageAndTwinTablets()
    {
        const string turbo="porsche_911_turbo_s";var selection=car.GetComponent<VillaVehicleSelection>();var tablet=car.GetComponent<NeonVillaTablet>();
        var owned=FindFirstObjectByType<GarageVehicleCollection>().OwnedVehicleIds;string ownership=string.Join("|",owned);
        Check(tablet.CanUseVehicle(turbo)==false,"tablet should be unavailable outside");
        Check(transition.EnterVilla(),"first garage reentry failed");yield return null;
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,VillaInteriorEnvironment.HouseElevation+.1f,30.25f)),VillaInteriorEnvironment.WorldRotation) && tablet.TryOpen(),"first living-room device unavailable");
        while(tablet.IsLoading)yield return null;
        Check(tablet.SelectVehicle(turbo) && tablet.ConfirmSelection(),"owned Turbo S cannot be recovered through tablet");
        float end=Time.realtimeSinceStartup+15;while(transition.IsDirectDrivePending && Time.realtimeSinceStartup<end)yield return null;
        Check(!transition.InVilla && selection.ActiveVehicleId==turbo,"Turbo S road selection failed");
        Check(transition.EnterVilla(),"Turbo S garage arrival failed");yield return new WaitForFixedUpdate();
        Check(selection.TryGetActiveParkingPose(out Vector3 bay,out _) && Vector3.Distance(car.transform.position,bay)<.2f,"arriving Turbo S not in its bay");
        int slot=NeonVillaGarageStorage.Capture().homes.Find(h=>h.homeId==NeonVillaGarageStorage.PrimaryHomeId).vehicles.IndexOf(turbo);
        Check(slot>=0 && slot<VillaInteriorEnvironment.ParkingPlaces.Length,"arriving Turbo S not recorded in first garage");
        CentralGarageRoundtrip(owned,turbo);
        typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);Check(transition.LeaveVilla(),"Turbo S first departure failed");
        yield return new WaitForSeconds(.4f);Check(transition.EnterVilla(),"saved Turbo S first reentry failed");
        Check(selection.ActiveVehicleId==turbo && selection.TryGetActiveParkingPose(out Vector3 restoredBay,out _) && Vector3.Distance(restoredBay,bay)<.1f,"saved first bay changed");
        typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);Check(transition.LeaveVilla(),"departure before second property failed");
        yield return new WaitForSeconds(.4f);Check(transition.EnterMeditation(),"Turbo S second garage arrival failed");yield return null;
        Check(NeonMeditationVilla.Contains(car.transform.position),"arrival car hidden outside second garage");
        Check(tablet.Tablet!=null && tablet.Tablet.IsChildOf(second.transform),"second villa has no vehicle tablet");
        yield return Photo("22-Zweites-Fahrzeugtablet-im-Wohnzimmer",NeonMeditationVilla.Point(new Vector3(0,NeonMeditationVilla.HouseFloor+1.7f,25.2f)),NeonMeditationVilla.Point(new Vector3(2.5f,NeonMeditationVilla.HouseFloor+1.55f,32.72f)));
        yield return Photo("23-Zweites-Fahrzeugtablet-Nah",NeonMeditationVilla.Point(new Vector3(2.5f,NeonMeditationVilla.HouseFloor+1.72f,31.2f)),tablet.Tablet.position);
        Check(tablet.TryOpen(),"second living-room tablet cannot open");while(tablet.IsLoading)yield return null;
        Check(tablet.Presentation.Entries.Count==owned.Count && tablet.CanUseVehicle(turbo),"second tablet lost owned cars");
        yield return Capture("24-Zweites-Tablet-Fahrzeugsammlung");
        Check(tablet.SelectVehicle(turbo) && tablet.ConfirmSelection(),"second tablet confirmed drive failed");
        end=Time.realtimeSinceStartup+15;while(transition.IsDirectDrivePending && Time.realtimeSinceStartup<end)yield return null;
        Check(!transition.InVilla && !walker.IsOnFoot && selection.ActiveVehicleId==turbo && Vector3.Distance(car.transform.position,second.ExitPosition)<2,"second tablet did not reach its safe street point");
        Check(string.Join("|",owned)==ownership,"ownership changed during garage retention test");
        var state=NeonVillaGarageStorage.Capture();Check(state.homes.Count==2 && state.homes.Find(h=>h.homeId==NeonVillaGarageStorage.PrimaryHomeId).vehicles.IndexOf(turbo)==slot,"second property overwrote first roster");
        yield return Capture("25-Turbo-S-Ausfahrt-zweite-Villa");
        Debug.Log("GARAGE STORAGE AND TWIN TABLETS PASS: owned Turbo S, actual bay arrival, central verified temporary save roundtrip, retained first bay on reentry, independent second roster, both living-room devices and both safe street departures. Real ownership/save files untouched.");
    }
    IEnumerator ReloadAndVerifyTablets()
    {
        DontDestroyOnLoad(gameObject);SceneManager.LoadScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        for(int i=0;i<35;i++)yield return null;
        car=FindFirstObjectByType<PrototypeCarController>();walker=car.GetComponent<GarageFirstPerson>();transition=car.GetComponent<VillaGarageTransition>();second=FindFirstObjectByType<NeonMeditationVilla>();
        var tablet=car.GetComponent<NeonVillaTablet>();Check(tablet!=null,"tablet controller missing after real scene reload");
        Check(transition.EnterVilla(),"first house entry after reload failed");yield return null;
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,VillaInteriorEnvironment.HouseElevation+.1f,30.25f)),VillaInteriorEnvironment.WorldRotation) && tablet.TryOpen(),"first tablet missing/unusable after reload");
        while(tablet.IsLoading)yield return null;yield return Capture("26-Erstes-Tablet-nach-Szenenladen");tablet.Close();
        typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);Check(transition.LeaveVilla(),"first exit after reload failed");
        yield return new WaitForSeconds(.4f);Check(transition.EnterMeditation(),"second house entry after reload failed");yield return null;
        Check(walker.TryTransferFoot(NeonMeditationVilla.Point(new Vector3(2.5f,NeonMeditationVilla.HouseFloor+.1f,31.2f)),NeonMeditationVilla.Rotation) && tablet.TryOpen(),"second tablet missing/unusable after reload");
        while(tablet.IsLoading)yield return null;yield return Capture("27-Zweites-Tablet-nach-Szenenladen");tablet.Close();
        Check(NeonVillaGarageStorage.Capture().homes.Find(h=>h.homeId==NeonVillaGarageStorage.PrimaryHomeId).vehicles.Contains("porsche_911_turbo_s"),"scene reload lost recorded Turbo S");
        Debug.Log("SCENE RELOAD TABLETS PASS: both real living-room devices/controllers recreated and usable; central garage roster retained.");
    }
    void CentralGarageRoundtrip(IReadOnlyList<string> owned,string turbo)
    {
        var save=NeonSaveSystem.Instance;var type=typeof(NeonSaveSystem);var snapshot=type.GetMethod("Capture",Hidden).Invoke(save,null);
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        Check((bool)type.GetMethod("Validate",flags).Invoke(null,new[]{snapshot}),
            "central garage snapshot invalid (live ownership, interior pose, garage roster, waypoint or tuning values)");
        string path=Path.Combine(output,"temporary-central-garage-save.json"),json=JsonUtility.ToJson(snapshot);
        type.GetMethod("WriteVerified",flags).Invoke(null,new object[]{path,path+".bak",json});
        object[] read={path,null};Check((bool)type.GetMethod("TryRead",flags).Invoke(null,read),"central garage file checksum/read failed");
        var storage=(NeonVillaGarageStorage.State)read[1].GetType().GetField("garageStorage").GetValue(read[1]);
        NeonVillaGarageStorage.Restore(null,owned);NeonVillaGarageStorage.Restore(storage,owned);
        int capacity = VillaInteriorEnvironment.ParkingPlaces.Length;
        int restoredSlot = NeonVillaGarageStorage.Plan(NeonVillaGarageStorage.PrimaryHomeId, owned, turbo, capacity).IndexOf(turbo);
        Check(restoredSlot >= 0 && restoredSlot < capacity, "vehicle not restored from central file");
        Check(NeonVillaGarageStorage.Validate(null,owned),"old saves without garage roster rejected");
        var invalid=JsonUtility.FromJson<NeonVillaGarageStorage.State>(JsonUtility.ToJson(storage));invalid.homes[0].vehicles.Add("not_owned_vehicle");
        Check(!NeonVillaGarageStorage.Validate(invalid,owned),"unowned garage record accepted");
        Debug.Log("CENTRAL GARAGE SAVE PASS: additive legacy-compatible field, real central serializer/checksum/reader on a temporary file; no parallel save implementation.");
    }
    IEnumerator VehicleAccess()
    {
        var ui=car.GetComponent<GarageVehicleUI>();int checkedCars=0;
        foreach(string id in new[]{"bmw_m8_f92","porsche_911_gt2_rs"})
        {
            var model=GameObject.Find("Villa parked - "+id);if(model==null)continue;
            Vector3 foot=model.transform.position+model.transform.right*1.9f;foot.y=NeonMeditationVilla.Point(new Vector3(0,.10f,0)).y;
            Vector3 target=model.transform.position+Vector3.up*.85f;
            Check(walker.TryRestoreVillaFootPose(foot,Quaternion.LookRotation(Vector3.ProjectOnPlane(target-foot,Vector3.up)),second.transform),"vehicle approach blocked: "+id);
            var camera=(Camera)typeof(GarageFirstPerson).GetField("view",Hidden).GetValue(walker);Vector3 look=target-camera.transform.position;float pitch=Quaternion.LookRotation(look).eulerAngles.x;if(pitch>180)pitch-=360;
            typeof(GarageFirstPerson).GetField("pitch",Hidden).SetValue(walker,pitch);yield return null;yield return null;
            camera.transform.rotation=Quaternion.LookRotation(target-camera.transform.position);Physics.SyncTransforms();
            bool found=walker.TryGetAimedVehicle(out string aimed);
            Check(found && aimed==id && walker.TryOpenAimedVehicle() && ui.SelectedVehicleId==id,"aimed TAB route failed: "+id+" actual="+aimed+" camera="+camera.transform.position+" direction="+camera.transform.forward);
            if(checkedCars==0){yield return new WaitForSecondsRealtime(1);yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,"11-Fahrzeug-TAB-Menue.png"));yield return new WaitForSecondsRealtime(.3f);}
            ui.Close();checkedCars++;
        }
        Check(checkedCars>0,"no actual collection cars tested");Debug.Log("VILLA COMPLETION AIMED MENUS PASS: "+checkedCars+" actual cars; no synthetic ownership.");
    }
    IEnumerator Photo(string name,Vector3 from,Vector3 to,bool aerial=false)
    {
        Transform root=transition.InMeditation?second.transform:FindFirstObjectByType<VillaInteriorEnvironment>().transform;
        Vector3 direction=Vector3.ProjectOnPlane(to-from,Vector3.up);if(!aerial)Check(walker.TryRestoreVillaFootPose(from-Vector3.up*1.62f,Quaternion.LookRotation(direction),root),"photo walking pose blocked: "+name);
        var source=Camera.main;var camera=new GameObject("TEMP completion photo").AddComponent<Camera>();camera.CopyFrom(source);source.enabled=false;source.tag="Untagged";camera.enabled=true;camera.tag="MainCamera";camera.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from));
        yield return new WaitForSecondsRealtime(2);yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return new WaitForSecondsRealtime(.3f);
        camera.enabled=false;camera.tag="Untagged";source.tag="MainCamera";source.enabled=true;Destroy(camera.gameObject);
    }
    // Test fixture coordinates only. Legacy tests retain their exact input.
    static Vector3 ExactHomeFixture(Vector3 source)=>NeonExactPoiLayout.Enabled?NeonExactPoiLayout.Home(source):source;
    // This flag-only diagnostic can start before the streamed world is ready.
    // Readiness adds no pose/menu/physics override and times out like WindowsQA.
    IEnumerator WaitForExactWorld()
    {
        float deadline=Time.realtimeSinceStartup+180f;
        while(true)
        {
            car=FindFirstObjectByType<PrototypeCarController>();
            walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
            transition=car!=null?car.GetComponent<VillaGarageTransition>():null;
            second=FindFirstObjectByType<NeonMeditationVilla>();
            var first=FindFirstObjectByType<VillaInteriorEnvironment>();
            if(!NeonWorldLoading.IsLoading&&car!=null&&car.enabled&&Time.timeScale>0f&&walker!=null&&transition!=null&&
               second!=null&&second.GarageFloor!=null&&first!=null&&first.GarageFloor!=null)yield break;
            Check(Time.realtimeSinceStartup<deadline,"Exact-map entry fixture startup timeout: loading="+NeonWorldLoading.IsLoading+", car="+(car!=null)+", enabled="+(car!=null&&car.enabled)+", timeScale="+Time.timeScale+", homes="+(first!=null&&second!=null));
            yield return null;
        }
    }
}
