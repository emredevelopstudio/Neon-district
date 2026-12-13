#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Automated keyboard-backend integration check, not an OS-keyboard/human test.
// Setup selects/spawns cars, then input passes through the real bindings/Update.
[InitializeOnLoad]
public static class NeonVehicleStabilityGameplay
{
    const string Key = "NeonVehicleStabilityGameplay.Active";
    static NeonVehicleStabilityGameplay()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            SessionState.SetBool(Key,false);
            new GameObject("Stability gameplay regression").AddComponent<NeonVehicleStabilityGameplayRunner>();
        };
    }
    public static void Run()
    {
        // Reuse the existing fail-closed audit of every runtime PlayerPrefs user.
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.Exit(1); return; }
        SessionState.SetBool(Key,true);
    }
}

public sealed class NeonVehicleStabilityGameplayRunner : MonoBehaviour
{
    [Serializable] class Result { public string vehicle; public float topSpeed, maxTilt, brakeEndSpeed, steeringPeak, finalYaw; public bool passed; }
    [Serializable] class Report { public List<Result> results=new List<Result>(); }
    const string Folder="Projektmaterial/Fahrstabilitaet-20261104";
    PrototypeCarController car; Rigidbody body;
    readonly Report report=new Report();
    float deadline;
    void Update() { if(Time.realtimeSinceStartup>deadline && deadline>0)Finish(false,"Watchdog timeout"); }
    IEnumerator Start()
    {
        deadline=Time.realtimeSinceStartup+300;
        yield return new WaitForSeconds(4);
        car=FindFirstObjectByType<PrototypeCarController>();
        if(car==null){Finish(false,"No production car");yield break;}
        body=car.GetComponent<Rigidbody>();
        if(car.GetComponent<NeonVehicleContactStability>()==null){Finish(false,"Player hook missing");yield break;}
        var villa=car.GetComponent<VillaGarageTransition>(); if(villa!=null && villa.InVilla)villa.LeaveVilla();
        var surface=GameObject.CreatePrimitive(PrimitiveType.Cube);surface.name="Isolated contact regression pad";
        surface.transform.position=new Vector3(25000,-.5f,0);surface.transform.localScale=new Vector3(500,1,4000);
        NeonInputBindings.BeginValidationInput();
        var selection=car.GetComponent<VillaVehicleSelection>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",BindingFlags.Instance|BindingFlags.NonPublic);
        foreach(string id in new[]{"bmw","bmw_m4_f82","bmw_m4_g82","c63_coupe","bugatti_chiron","lamborghini_svj","porsche_911_turbo_s"})
        {
            NeonInputBindings.SetValidationKeys();
            if(!(bool)apply.Invoke(selection,new object[]{id,false})){Finish(false,"Model selection failed "+id);yield break;}
            car.ResetDrivetrainForVehicleSelection(); car.EngineRunning=true;
            car.GetComponent<VehicleAssistSystem>().SetAssists(false,false);
            body.position=new Vector3(25000,.83f,0);body.rotation=Quaternion.identity;
            body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
            yield return new WaitForSeconds(1);
            var r=new Result {vehicle=id}; float start=Time.time;
            while(Time.time-start<10)
            {
                float t=Time.time-start;
                // Two modest opposite taps; steering actuator and tyres remain production code.
                if(t>4 && t<4.12f)NeonInputBindings.SetValidationKeys(KeyCode.W,KeyCode.D);
                else if(t>5 && t<5.12f)NeonInputBindings.SetValidationKeys(KeyCode.W,KeyCode.A);
                else NeonInputBindings.SetValidationKeys(KeyCode.W);
                r.topSpeed=Mathf.Max(r.topSpeed,car.SpeedKmh);
                r.maxTilt=Mathf.Max(r.maxTilt,Vector3.Angle(body.rotation*Vector3.up,Vector3.up));
                r.steeringPeak=Mathf.Max(r.steeringPeak,Mathf.Abs(car.RequestedSteeringAngle));
                yield return null;
            }
            start=Time.time;
            while(Time.time-start<9 && car.SpeedKmh>2)
            {NeonInputBindings.SetValidationKeys(KeyCode.S);yield return null;}
            NeonInputBindings.SetValidationKeys();
            r.brakeEndSpeed=car.SpeedKmh;r.finalYaw=body.rotation.eulerAngles.y;
            r.passed=r.topSpeed>60 && r.maxTilt<35 && r.brakeEndSpeed<3 && r.steeringPeak>.2f;
            report.results.Add(r);Debug.Log("STABILITY GAMEPLAY "+JsonUtility.ToJson(r));
            if(!r.passed){Finish(false,"Driving regression "+id);yield break;}
        }
        Finish(true,"Seven production profiles; bindings -> Update -> WheelColliders; acceleration, opposing steering taps, braking; ESP/TCS OFF");
    }
    void Finish(bool ok,string detail)
    {
        deadline=0;NeonInputBindings.EndValidationInput();
        Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/gameplay.json",JsonUtility.ToJson(report,true));
        Debug.Log("STABILITY GAMEPLAY "+(ok?"PASS ":"FAIL ")+detail);
        EditorApplication.Exit(ok?0:1);
    }
}
#endif
