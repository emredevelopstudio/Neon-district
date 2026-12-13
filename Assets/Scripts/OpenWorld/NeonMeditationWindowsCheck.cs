using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicitly requested Windows-player diagnostic. It is inert in normal play
// and uses the existing save system's diagnostic isolation, never a user save.
public sealed class NeonMeditationWindowsCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Application.isEditor || SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" ||
           Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-meditation-check")<0)return;
        new GameObject("Meditation Windows diagnostic").AddComponent<NeonMeditationWindowsCheck>();
    }
    private IEnumerator Start()
    {
        var test=Run();
        while(true)
        {
            bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("MEDITATION WINDOWS FAIL: "+error);Application.Quit(1);yield break;}
            if(!more)yield break;yield return test.Current;
        }
    }
    private static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    private IEnumerator Run()
    {
        for(int i=0;i<8;i++)yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"save isolation missing");
        var building=FindFirstObjectByType<NeonMeditationVilla>();
        var car=FindFirstObjectByType<PrototypeCarController>();
        var transition=car!=null?car.GetComponent<VillaGarageTransition>():null;
        var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
        var selection=car!=null?car.GetComponent<VillaVehicleSelection>():null;
        var menu=car!=null?car.GetComponent<GarageVehicleUI>():null;
        var body=car!=null?car.GetComponent<Rigidbody>():null;
        Check(building!=null && car!=null && transition!=null && walker!=null && selection!=null && menu!=null && body!=null,"required components unavailable");
        Check(Resources.Load<GameObject>("MeditationVillaV2/MeditationVilla")!=null && building.ParkingPlaces.Length==NeonMeditationVilla.GarageBayCount,"authored eight-space prefab missing");
        body.position=NeonMeditationVilla.Point(new Vector3(0,.8f,-21f));body.rotation=NeonMeditationVilla.Rotation;
        body.transform.SetPositionAndRotation(body.position,body.rotation);body.linearVelocity=NeonMeditationVilla.Rotation*Vector3.forward*.1f;
        Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;
        Check(transition.InMeditation && walker.IsOnFoot,"automatic road entry failed");
        Vector3 garage=NeonMeditationVilla.Point(new Vector3(0,.1f,6));
        Check(walker.TryTransferFoot(garage,NeonMeditationVilla.Rotation),"garage foot pose unavailable");
        Check(transition.TryCaptureInteriorState(out var state) && state.homeId==NeonMeditationVilla.PropertyId,"home identity not captured");
        Check(walker.TryTransferFoot(building.HouseSpawn,NeonMeditationVilla.Rotation) && transition.TryRestoreInteriorState(state),"garage pose restore failed");
        Check(Vector3.Distance(walker.PlayerTransform.position,garage)<.15f,"garage pose moved");
        Check(selection.ParkedCount>=2 && NeonMeditationVilla.Contains(body.position),"second garage arrival car missing");
        var old=state; old.carPosition=building.ExitPosition;
        Check(transition.TryRestoreInteriorState(old) && NeonMeditationVilla.Contains(body.position),"old outside-car save did not migrate to recorded bay");
        Check(transition.TryLeaveMeditationOnFoot() && !transition.InVilla && walker.IsOnFoot,"pedestrian exit failed");
        Check(walker.TryEnterNearbyVehicle(false),"outside car inaccessible");
        Check(transition.EnterVilla() && !transition.InMeditation,"first villa entry failed");yield return null;
        var tablet=car.GetComponent<NeonVillaTablet>();var collection=FindFirstObjectByType<GarageVehicleCollection>();
        Check(tablet!=null && tablet.Tablet!=null && collection!=null,"tablet missing");
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,VillaInteriorEnvironment.HouseElevation+.1f,30.25f)),VillaInteriorEnvironment.WorldRotation),"living-room tablet approach failed");
        Check(tablet.NearTablet() && tablet.TryOpen(),"tablet menu failed to open");
        string chosen=null;foreach(string id in collection.OwnedVehicleIds)if(id!=selection.ActiveVehicleId && selection.CanSelectFromTablet(id)){chosen=id;break;}
        if(chosen==null)chosen=selection.ActiveVehicleId;
        string previous=selection.ActiveVehicleId;
        Check(tablet.SelectVehicle(chosen) && tablet.IsConfirming(chosen) && selection.ActiveVehicleId==previous,"tablet preview changed vehicle");
        tablet.CancelSelection();Check(tablet.PendingVehicleId==null && selection.ActiveVehicleId==previous,"cancel changed vehicle");
        Check(tablet.SelectVehicle(chosen) && tablet.ConfirmSelection() && transition.IsDirectDrivePending && selection.ActiveVehicleId==chosen,"confirmed tablet drive failed");
        float end=Time.realtimeSinceStartup+14f;while(transition.IsDirectDrivePending && Time.realtimeSinceStartup<end)yield return null;
        Check(!transition.InVilla && !walker.IsOnFoot && selection.ActiveVehicleId==chosen && Vector3.Distance(body.position,new Vector3(-8.3f,.8f,2f))<2f,"tablet departure failed");
        Debug.Log("MEDITATION WINDOWS PASS: second-garage vehicles, outside car, old/new save restoration, pedestrian exit and confirmed tablet selection to the road. Isolated simulated APIs/physics; no manual input or real save access.");
        Application.Quit(0);
    }
}
