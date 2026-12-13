#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class CityLifePopulationPlayValidation
{
    const string Key="LivingCity.PopulationPlayValidation";
    static CityLifePopulationPlayValidation(){EditorApplication.playModeStateChanged+=OnState;EditorApplication.update+=Timeout;}
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        SessionState.SetBool(Key,true);SessionState.SetFloat(Key+"Start",(float)EditorApplication.timeSinceStartup);
        EditorApplication.isPlaying=true;
    }
    static void OnState(PlayModeStateChange state)
    {if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))new GameObject("Living city population test").AddComponent<CityLifePopulationProbe>();}
    static void Timeout()
    {if(SessionState.GetBool(Key,false) && EditorApplication.timeSinceStartup-SessionState.GetFloat(Key+"Start",0)>120)Finish(false,"timeout");}
    public static void Finish(bool pass,string detail)
    {Debug.Log("CITY LIFE POPULATION "+(pass?"PASS: ":"FAIL: ")+detail);SessionState.SetBool(Key,false);EditorApplication.Exit(pass?0:1);}
}

public sealed class CityLifePopulationProbe : MonoBehaviour
{
    static void Density(int value)=>typeof(NeonGameSettings).GetProperty("TrafficDensity",BindingFlags.Static|BindingFlags.Public).SetValue(null,value);
    IEnumerator Start()
    {
        int[] day=new int[4],night=new int[4],parked=new int[4];
        for(int i=0;i<120;i++)
        {
            var p=new Vector3(i*17,0,i*31);
            for(int d=0;d<4;d++)
            {
                if(NeonRegionalPedestrian.AllowsDensity(d,p))day[d]++;
                if(NeonRegionalPedestrian.AllowsDensity(d,p,true))night[d]++;
                if(NeonParkedTrafficSlot.Occupied(d,p))parked[d]++;
            }
        }
        if(day[3]!=0 || night[3]!=0 || parked[3]!=0 || day[2]!=120 || parked[2]!=120 || night[1]>=day[1] || day[0]>=day[1] || parked[0]>=parked[1])
        {CityLifePopulationPlayValidation.Finish(false,"distribution");yield break;}

        if(!CityTrafficAudio.ShouldHonkTraffic(true,false,4f,0f,20f,18f,3f) ||
           CityTrafficAudio.ShouldHonkTraffic(true,true,4f,0f,20f,18f,3f) ||
           CityTrafficAudio.ShouldHonkTraffic(false,false,4f,0f,20f,18f,3f) ||
           CityTrafficAudio.ShouldHonkTraffic(true,false,4f,2f,20f,18f,3f) ||
           CityTrafficAudio.ShouldHonkTraffic(true,false,4f,0f,10f,18f,3f))
        {CityLifePopulationPlayValidation.Finish(false,"traffic queue horn conditions");yield break;}
        var nightField=typeof(NeonCityLighting).GetField("currentNight",BindingFlags.Static|BindingFlags.NonPublic);
        Density(1);nightField.SetValue(null,false);int trafficDay=CityWorldTraffic.TargetCount;
        nightField.SetValue(null,true);int trafficNight=CityWorldTraffic.TargetCount;nightField.SetValue(null,false);
        if(trafficDay!=8 || trafficNight>=trafficDay || trafficNight<=0)
        {CityLifePopulationPlayValidation.Finish(false,$"night traffic day={trafficDay} night={trafficNight}");yield break;}

        var cameraObject=new GameObject("Density test camera");cameraObject.tag="MainCamera";cameraObject.AddComponent<Camera>();
        var parent=new GameObject("Owned parking slot");var car=GameObject.CreatePrimitive(PrimitiveType.Cube);car.transform.SetParent(parent.transform);car.transform.position=new Vector3(200,1,0);
        Density(3);parent.AddComponent<NeonParkedTrafficSlot>().Configure(car,car.GetComponent<BoxCollider>());
        yield return new WaitForSeconds(1.2f);bool off=!car.activeSelf;
        var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);obstacle.transform.position=car.transform.position;Physics.SyncTransforms();
        Density(2);yield return new WaitForSeconds(1.2f);bool blocked=!car.activeSelf;
        Destroy(obstacle);yield return new WaitForSeconds(1.2f);bool restored=car.activeSelf;
        if(!off||!blocked||!restored){CityLifePopulationPlayValidation.Finish(false,$"parking off={off} blocked={blocked} restored={restored}");yield break;}

        var pavement=GameObject.CreatePrimitive(PrimitiveType.Cube);pavement.name="Test pavement";pavement.transform.position=new Vector3(0,0,8);pavement.transform.localScale=new Vector3(8,.2f,24);
        var walker=CityPedestrian.Create(transform,null,new[]{new Vector3(0,.1f,0),new Vector3(0,.1f,16)},0,pavement.GetComponent<Collider>());
        var approaching=new GameObject("Approaching test vehicle");approaching.transform.position=new Vector3(8,.6f,0);approaching.AddComponent<BoxCollider>();approaching.AddComponent<CityNpcMotor>();var body=approaching.AddComponent<Rigidbody>();body.useGravity=false;body.linearVelocity=Vector3.left*4f;
        Physics.SyncTransforms();yield return new WaitForSeconds(.5f);bool reacted=walker.State=="Vehicle approaching";
        body.linearVelocity=Vector3.right*4f;yield return new WaitForSeconds(1.2f);bool resumed=walker.State=="Walking" && walker.Travelled>.1f;
        if(!reacted||!resumed){CityLifePopulationPlayValidation.Finish(false,$"pedestrian reaction={reacted} resumed={resumed} state={walker.State} travelled={walker.Travelled:F3} walkerPosition={walker.transform.position} vehiclePosition={body.position} vehicleVelocity={body.linearVelocity}");yield break;}
        // Exercise the short lateral reposition as well as normal walking: a
        // horn must pause it and movement must resume after the pause expires.
        var pedestrianType=typeof(CityPedestrian);
        pedestrianType.GetField("repositioning",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(walker,true);
        pedestrianType.GetField("repositionTarget",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(walker,walker.transform.position+Vector3.forward*3f);
        Vector3 beforeReposition=walker.transform.position;
        CityPedestrian.ReactToHorn(beforeReposition,2f);
        yield return new WaitForSeconds(.5f);
        bool repositionPaused=Vector3.Distance(beforeReposition,walker.transform.position)<.02f;
        yield return new WaitForSeconds(2.5f);
        bool repositionResumed=Vector3.Distance(beforeReposition,walker.transform.position)>.1f;
        if(!repositionPaused||!repositionResumed)
        {CityLifePopulationPlayValidation.Finish(false,$"reposition horn paused={repositionPaused} resumed={repositionResumed} state={walker.State} pos={walker.transform.position}");yield break;}
        Destroy(walker.gameObject);Destroy(approaching);yield return null;
        yield return CityPedestrian.PrepareVisualResources();
        if(!CityPedestrian.VisualResourcesReady){CityLifePopulationPlayValidation.Finish(false,"pedestrian source unavailable");yield break;}
        cameraObject.transform.SetPositionAndRotation(new Vector3(500,2,-40),Quaternion.LookRotation(Vector3.forward));
        var frontage=new GameObject("Test regional frontage");var walk=GameObject.CreatePrimitive(PrimitiveType.Cube);walk.transform.SetParent(frontage.transform);walk.transform.position=new Vector3(500,0,8);walk.transform.localScale=new Vector3(8,.2f,24);
        var start=new Vector3(500,.1f,0);frontage.AddComponent<NeonRegionalPedestrian>().Configure(walk.GetComponent<Collider>(),new[]{start,new Vector3(500,.1f,16)},0);
        Density(2);Physics.SyncTransforms();yield return new WaitForSeconds(1f);
        bool noVisibleSpawn=frontage.GetComponentInChildren<CityPedestrian>()==null;
        var spawnBlock=GameObject.CreatePrimitive(PrimitiveType.Cube);spawnBlock.transform.position=start+Vector3.up;
        cameraObject.transform.rotation=Quaternion.LookRotation(Vector3.back);Physics.SyncTransforms();yield return new WaitForSeconds(1f);
        bool noBlockedSpawn=frontage.GetComponentInChildren<CityPedestrian>()==null;
        Destroy(spawnBlock);yield return new WaitForSeconds(1.2f);bool hiddenSpawn=frontage.GetComponentInChildren<CityPedestrian>()!=null;
        cameraObject.transform.SetPositionAndRotation(new Vector3(500,2,-140),Quaternion.LookRotation(Vector3.forward));
        yield return new WaitForSeconds(1f);bool visibleDistantRetained=frontage.GetComponentInChildren<CityPedestrian>()!=null;
        Density(3);yield return new WaitForSeconds(.8f);bool regionalOff=frontage.GetComponentInChildren<CityPedestrian>()==null;
        Debug.Log($"CITY LIFE POPULATION SAMPLES parkingOff={off} occupiedBlocked={blocked} parkingRestored={restored} pedestrianReacted={reacted} pedestrianResumed={resumed} visibleSpawnPrevented={noVisibleSpawn} blockedSpawnPrevented={noBlockedSpawn} hiddenSpawn={hiddenSpawn} visibleDistantRetained={visibleDistantRetained} regionalOff={regionalOff} day={string.Join(",",day)} night={string.Join(",",night)} parked={string.Join(",",parked)}");
        CityLifePopulationPlayValidation.Finish(noVisibleSpawn&&noBlockedSpawn&&hiddenSpawn&&visibleDistantRetained&&regionalOff,"parking density and occupied-space guard; day/night population; pedestrian vehicle reaction; hidden and safe pedestrian spawning");
    }
}
#endif




