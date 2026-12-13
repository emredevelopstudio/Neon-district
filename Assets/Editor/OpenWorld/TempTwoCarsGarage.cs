#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class TempTwoCarsGarage
{
    const string Key="TempTwoCarsGarage.active";
    static TempTwoCarsGarage(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run(){NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
    static void Changed(PlayModeStateChange state){if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false))new GameObject("TEMP garage vehicle test").AddComponent<TempTwoCarsGarageRunner>();else if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);}
    public static void Finish(bool ok){NeonPhase5AIsolatedPrefs.Complete(Key,ok);}
}
public sealed class TempTwoCarsGarageRunner:MonoBehaviour
{
    static void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    IEnumerator Start(){var test=RunTest();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}if(error!=null){Debug.LogError("TWO CARS GARAGE FAIL "+error);TempTwoCarsGarage.Finish(false);yield break;}if(!more)yield break;yield return test.Current;}}
    IEnumerator RunTest()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var villa=FindFirstObjectByType<NeonMeditationVilla>();var car=FindFirstObjectByType<PrototypeCarController>();
        var body=car.GetComponent<Rigidbody>();var transition=car.GetComponent<VillaGarageTransition>();var walker=car.GetComponent<GarageFirstPerson>();var selection=car.GetComponent<VillaVehicleSelection>();var menu=car.GetComponent<GarageVehicleUI>();
        body.position=NeonMeditationVilla.Point(new Vector3(0,.8f,-21));body.rotation=NeonMeditationVilla.Rotation;body.transform.SetPositionAndRotation(body.position,body.rotation);body.linearVelocity=NeonMeditationVilla.Rotation*Vector3.forward*.1f;Physics.SyncTransforms();
        yield return new WaitForFixedUpdate();yield return null;Check(transition.InMeditation&&walker.IsOnFoot,"villa entry");
        var bays=villa.ParkingPlaces;var rotations=villa.ParkingRotations;
        for(int i=0;i<3;i++)
        {
            string id=i==0?"bmw_m8_f92":i==1?"porsche_911_gt2_rs":"mercedes_s65_w222";bool positioned=false;
            foreach(var offset in new[]{new Vector3(-2.15f,0,0),new Vector3(2.15f,0,0),new Vector3(0,0,2.7f),new Vector3(0,0,-2.7f)})
            {var point=bays[i]+rotations[i]*offset;point.y=bays[i].y+.1f;if(walker.TryTransferFoot(point,rotations[i])){positioned=true;break;}}
            Check(positioned&&selection.IsVehicleReachable(id),"cannot reach "+id);
            Check(menu.TryOpenTarget(id),"cannot open menu "+id);menu.PerformAction(0);yield return null;
            Check(selection.ActiveVehicleId==id&&!walker.IsOnFoot,"cannot select or enter "+id);
            Check(transition.TryCaptureInteriorState(out var saved)&&!saved.onFoot,"seated save "+id);
            typeof(GarageFirstPerson).GetMethod("ExitCar",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(walker,null);yield return null;
            Check(walker.IsOnFoot,"cannot exit "+id);Check(transition.TryRestoreInteriorState(saved)&&!walker.IsOnFoot,"cannot restore seated "+id);
            typeof(GarageFirstPerson).GetMethod("ExitCar",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(walker,null);yield return null;Check(walker.IsOnFoot,"cannot exit after save "+id);
            Debug.Log("TWO CARS GARAGE SELECT PASS "+id);
        }
        Check(menu.TryOpenTarget("mercedes_s65_w222"),"cannot open direct drive");menu.PerformAction(1);Check(transition.IsDirectDrivePending,"direct drive did not start");
        float deadline=Time.realtimeSinceStartup+30;while(transition.IsDirectDrivePending&&Time.realtimeSinceStartup<deadline)yield return null;
        Check(!transition.IsDirectDrivePending&&!transition.InVilla&&!walker.IsOnFoot&&selection.ActiveVehicleId=="mercedes_s65_w222","direct drive did not complete");
        Debug.Log("TWO CARS GARAGE PASS: all three reachable, entered and restored; S65 direct departure completed");TempTwoCarsGarage.Finish(true);
    }
}
#endif
