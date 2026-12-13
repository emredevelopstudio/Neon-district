#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonMeditationVillaValidation
{
    private const string Flag="NeonMeditationVillaValidation.Running";
    static NeonMeditationVillaValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try{NeonPhase5AIsolatedPrefs.Begin(Flag);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
        catch(Exception e){Debug.LogError("MEDITATION NOT STARTED: "+e);if(SessionState.GetBool(Flag,false))NeonPhase5AIsolatedPrefs.End(Flag);if(Application.isBatchMode)EditorApplication.Exit(1);}
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP meditation validation").AddComponent<NeonMeditationVillaValidationRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool success){Time.timeScale=1f;NeonPhase5AIsolatedPrefs.Complete(Flag,success);}
}
public sealed class NeonMeditationVillaValidationRunner:MonoBehaviour
{
    private IEnumerator Start()
    {
        var test=RunTest();
        while(true)
        {
            bool more=false;Exception failure=null;try{more=test.MoveNext();}catch(Exception e){failure=e;}
            if(failure!=null){Debug.LogError("MEDITATION FAIL: "+failure);NeonMeditationVillaValidation.Finish(false);yield break;}
            if(!more)yield break;yield return test.Current;
        }
    }
    private static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    private static bool Separated(Vector3 a,Quaternion ar,Vector3 b,Quaternion br)
    {
        Vector3[] axes={ar*Vector3.right,ar*Vector3.forward,br*Vector3.right,br*Vector3.forward};
        foreach(Vector3 axis in axes)
        {
            float ra=1.15f*Mathf.Abs(Vector3.Dot(axis,ar*Vector3.right))+2.47f*Mathf.Abs(Vector3.Dot(axis,ar*Vector3.forward));
            float rb=1.15f*Mathf.Abs(Vector3.Dot(axis,br*Vector3.right))+2.47f*Mathf.Abs(Vector3.Dot(axis,br*Vector3.forward));
            if(Mathf.Abs(Vector3.Dot(b-a,axis))>=ra+rb+.35f)return true;
        }
        return false;
    }
    private IEnumerator RunTest()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"preferences not isolated");
        var building=FindFirstObjectByType<NeonMeditationVilla>();
        var car=FindFirstObjectByType<PrototypeCarController>();
        var transition=car!=null?car.GetComponent<VillaGarageTransition>():null;
        var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
        var selection=car!=null?car.GetComponent<VillaVehicleSelection>():null;
        var collection=FindFirstObjectByType<GarageVehicleCollection>();
        var menu=car!=null?car.GetComponent<GarageVehicleUI>():null;
        var body=car!=null?car.GetComponent<Rigidbody>():null;
        Check(building!=null && car!=null && transition!=null && walker!=null && selection!=null && collection!=null && menu!=null && body!=null,"missing components");
        Check(building.ParkingPlaces.Length==NeonMeditationVilla.GarageBayCount && building.ParkingRotations.Length==NeonMeditationVilla.GarageBayCount,"wrong capacity");
        Check(Resources.Load<GameObject>("MeditationVillaV2/MeditationVilla")!=null,"editable villa prefab unavailable");
        var anchors=building.transform.Find("Parking anchors");
        Check(anchors!=null && anchors.childCount==NeonMeditationVilla.GarageBayCount,"editable bay anchors missing");
        var movedAnchor=anchors.GetChild(5);Vector3 savedAnchor=movedAnchor.localPosition, before=building.ParkingPlaces[5];
        movedAnchor.localPosition+=Vector3.right*.2f;
        Check(Vector3.Distance(before,building.ParkingPlaces[5])>.19f,"authored bay position was ignored");movedAnchor.localPosition=savedAnchor;
        var bays=building.ParkingPlaces;var rotations=building.ParkingRotations;
        for(int i=0;i<bays.Length;i++)for(int j=0;j<i;j++)
            Check(Separated(bays[i],rotations[i],bays[j],rotations[j]),"vehicle envelopes or walking space overlap at "+i+" and "+j);
        body.position=NeonMeditationVilla.Point(new Vector3(0,.8f,-21f));body.rotation=NeonMeditationVilla.Rotation;
        body.transform.SetPositionAndRotation(body.position,body.rotation);body.linearVelocity=NeonMeditationVilla.Rotation*Vector3.forward*.1f;
        Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;
        Check(transition.InMeditation && walker.IsOnFoot,"automatic road approach did not enter the residence");
        yield return null;yield return new WaitForFixedUpdate();
        Check(collection.ParkingCapacity==NeonMeditationVilla.GarageBayCount,"second garage reported the wrong capacity");
        Check(selection.IsInside && selection.ParkedCount==3 && !NeonMeditationVilla.Contains(body.position),"second villa must show the three cars and leave the arrival car outside");
        Check(GameObject.Find("Villa parked - bmw_m8_f92")!=null && GameObject.Find("Villa parked - porsche_911_gt2_rs")!=null && GameObject.Find("Villa parked - mercedes_s65_w222")!=null,"new cars are not in the second villa");
        Physics.SyncTransforms();
        for(int i=0;i<bays.Length;i++)foreach(Collider hit in Physics.OverlapBox(bays[i]+Vector3.up*.75f,new Vector3(1.05f,.65f,2.2f),rotations[i],Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            if(hit==null || hit==building.GarageFloor || hit.attachedRigidbody==body || hit.transform.IsChildOf(car.transform))continue;
            if(hit.transform.root.name.StartsWith("Villa parked - "))continue;
            Check(false,"bay "+(i+1)+" intersects "+hit.name);
        }
        var character=walker.PlayerTransform.GetComponent<CharacterController>();
        Check(character!=null,"walker missing");
        // Actual continuous CharacterController movement from the living-room
        // landing down both ends of the stair into the garage.
        for(int i=0;i<152;i++)
        {
            character.Move(NeonMeditationVilla.Rotation*new Vector3(0,0,-.08f)+Vector3.down*.09f);
            if(i%20==0)yield return null;
        }
        Vector3 local=NeonMeditationVilla.Local(walker.PlayerTransform.position);
        Check(local.z<14.4f && local.y<1f,"living room to garage walk blocked at "+local);
        Vector3 garageFoot=NeonMeditationVilla.Point(new Vector3(0,.10f,6f));
        Check(walker.TryTransferFoot(garageFoot,NeonMeditationVilla.Rotation),"garage foot location unavailable");
        Check(transition.TryCaptureInteriorState(out var saved) && saved.homeId==NeonMeditationVilla.PropertyId && saved.onFoot,"garage state not captured");
        Check(walker.TryTransferFoot(building.HouseSpawn,NeonMeditationVilla.Rotation),"house location unavailable");
        Check(transition.TryRestoreInteriorState(saved),"garage position did not restore");
        Check(Vector3.Distance(walker.PlayerTransform.position,garageFoot)<.15f,"restored at wrong location");
        Check(walker.TryTransferFoot(NeonMeditationVilla.Point(new Vector3(0,NeonMeditationVilla.HouseFloor+.08f,31f)),NeonMeditationVilla.Rotation),"private wing approach unavailable");
        for(int i=0;i<65;i++) character.Move(NeonMeditationVilla.Rotation*new Vector3(0,0,.09f)+Vector3.down*.04f);
        local=NeonMeditationVilla.Local(walker.PlayerTransform.position);
        Check(local.z>36f,"private hallway blocked at "+local);
        for(int i=0;i<58;i++) character.Move(NeonMeditationVilla.Rotation*new Vector3(-.09f,0,0)+Vector3.down*.04f);
        local=NeonMeditationVilla.Local(walker.PlayerTransform.position);
        Check(local.x<-3f,"bedroom connection blocked at "+local);
        Check(walker.TryTransferFoot(NeonMeditationVilla.Point(new Vector3(10.5f,NeonMeditationVilla.HouseFloor+.08f,26.8f)),NeonMeditationVilla.Rotation),"upper stair approach unavailable");
        for(int i=0;i<110;i++) character.Move(NeonMeditationVilla.Rotation*new Vector3(0,0,-.075f)+Vector3.down*.04f);
        local=NeonMeditationVilla.Local(walker.PlayerTransform.position);
        Check(local.z<19.5f && local.y>9.2f,"upper landing blocked at "+local);
        // Legacy saves with a former inside-car pose must also restore empty.
        saved.carPosition=bays[0]+Vector3.up*.76f;
        Check(transition.TryRestoreInteriorState(saved) && !NeonMeditationVilla.Contains(body.position),"old save put the car back inside");
        Check(transition.TryLeaveMeditationOnFoot() && !transition.InVilla && walker.IsOnFoot,"could not leave empty villa on foot");
        Check(walker.TryEnterNearbyVehicle(false),"could not enter car outside the empty villa");
        Check(transition.EnterVilla() && transition.InVilla && !transition.InMeditation,"original villa no longer usable");
        yield return null;
        Check(collection.ParkingCapacity==8,"original garage capacity changed");
        var tablet=car.GetComponent<NeonVillaTablet>();
        Check(tablet!=null && tablet.Tablet!=null && Resources.Load<GameObject>("VillaVehicleTablet/VehicleTablet")!=null,"editable tablet missing");
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(-5.65f,.1f,12.3f)),VillaInteriorEnvironment.WorldRotation),"tablet approach blocked");
        Check(tablet.NearTablet() && tablet.TryOpen() && tablet.IsOpen && walker.VehicleMenuOpen,"tablet did not open");
        string chosen=null;foreach(string id in collection.OwnedVehicleIds)if(id!=selection.ActiveVehicleId){chosen=id;break;}
        Check(chosen!=null,"isolated collection has no second car");
        Check(!tablet.SelectVehicle("not_owned") && tablet.IsOpen,"tablet accepted an unowned car");
        string previousVehicle=selection.ActiveVehicleId;
        Check(tablet.SelectVehicle(chosen) && tablet.IsConfirming(chosen) && selection.ActiveVehicleId==previousVehicle,"tablet preview changed vehicle");
        tablet.CancelSelection();Check(tablet.IsOpen && tablet.PendingVehicleId==null && selection.ActiveVehicleId==previousVehicle,"tablet cancel changed vehicle");
        Check(tablet.SelectVehicle(chosen) && tablet.ConfirmSelection() && transition.IsDirectDrivePending && selection.ActiveVehicleId==chosen,"confirmed tablet drive failed");
        float deadline=Time.realtimeSinceStartup+14f;while(transition.IsDirectDrivePending && Time.realtimeSinceStartup<deadline)yield return null;
        Check(!transition.InVilla && !walker.IsOnFoot && selection.ActiveVehicleId==chosen,"tablet did not leave villa");
        Debug.Log("MEDITATION PASS: second garage cars, outside arrival car, old/new saves, walking exit and confirmed tablet selection to road; isolated simulated APIs/physics, not manual input or visual review.");
        NeonMeditationVillaValidation.Finish(true);
    }
}
#endif
