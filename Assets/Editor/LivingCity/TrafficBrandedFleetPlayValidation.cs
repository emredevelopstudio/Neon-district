#if UNITY_EDITOR
using System;
using System.Collections;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Exercises every active model on a separate lane with the real NPC motor.
[InitializeOnLoad]
public static class TrafficBrandedFleetPlayValidation
{
    const string Key="LivingCity.BrandedFleetPlayValidation";
    static TrafficBrandedFleetPlayValidation(){EditorApplication.playModeStateChanged+=OnState;EditorApplication.update+=CheckTimeout;}
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var road=GameObject.CreatePrimitive(PrimitiveType.Cube);road.name="Road";
        road.transform.position=new Vector3(2000,-.025f,2000);road.transform.localScale=new Vector3(160,.1f,400);
        var world=new GameObject("Branded fleet public-road test").AddComponent<CityWorldTraffic>();world.AutomaticPopulation=false;
        SessionState.SetBool(Key,true);SessionState.SetFloat(Key+"Start",(float)EditorApplication.timeSinceStartup);EditorApplication.isPlaying=true;
    }
    static void OnState(PlayModeStateChange state)
    {if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false))new GameObject("Branded fleet physics probe").AddComponent<TrafficBrandedFleetProbe>();}
    static void CheckTimeout()
    {if(SessionState.GetBool(Key,false)&&EditorApplication.timeSinceStartup-SessionState.GetFloat(Key+"Start",0)>120)Finish(false,"timeout");}
    public static void Finish(bool ok,string detail)
    {Debug.Log("BRANDED FLEET DRIVE "+(ok?"PASS: ":"FAIL: ")+detail);SessionState.SetBool(Key,false);EditorApplication.Exit(ok?0:1);}
}
public sealed class TrafficBrandedFleetProbe:MonoBehaviour
{
    IEnumerator Start()
    {
        var world=FindAnyObjectByType<CityWorldTraffic>();
        if(world==null){TrafficBrandedFleetPlayValidation.Finish(false,"world missing");yield break;}
        world.AutomaticPopulation=false;Physics.SyncTransforms();
        var ids=CityTrafficVehicleCatalog.Ids;var cars=new CityWorldTrafficDriver[ids.Length];
        for(int i=0;i<ids.Length;i++)
        {
            float x=1960+20*i;
            var lane=new CityWorldTraffic.Lane("brand-test-"+ids[i],new[]{new Vector3(x,.025f,1850),new Vector3(x,.025f,2150)},false);
            if(!world.TrySpawnOnLane(lane,30,i)){TrafficBrandedFleetPlayValidation.Finish(false,"spawn "+ids[i]);yield break;}
            cars[i]=world.Vehicles[world.Vehicles.Count-1];
            var view=cars[i].GetComponentInChildren<CityVehiclePresentation>();
            if(view==null||!view.ModelAvailable||view.AnimatedWheelCount!=4){TrafficBrandedFleetPlayValidation.Finish(false,"presentation "+ids[i]);yield break;}
        }
        int[] grounded=new int[cars.Length];int samples=0;float deadline=Time.time+10f;
        while(Time.time<deadline)
        {
            yield return new WaitForFixedUpdate();samples++;
            for(int i=0;i<cars.Length;i++)if(cars[i].Motor.GroundedWheels>=3)grounded[i]++;
        }
        for(int i=0;i<cars.Length;i++)
        {
            var car=cars[i];Debug.Log($"BRANDED FLEET SAMPLE {ids[i]} distance={car.Travelled:F1}m grounded={grounded[i]}/{samples} collisions={car.CollisionCount} lateral={car.MaxLateralError:F2}m");
            if(car.Travelled<8f||grounded[i]<samples*.7f||car.CollisionCount>0||car.MaxLateralError>3f)
            {TrafficBrandedFleetPlayValidation.Finish(false,"driving "+ids[i]);yield break;}
        }
        TrafficBrandedFleetPlayValidation.Finish(true,ids.Length+" models drove on separate road lanes with four wheel rigs and no recorded collisions");
    }
}
#endif
