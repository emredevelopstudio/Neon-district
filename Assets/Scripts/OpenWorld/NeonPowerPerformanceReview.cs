#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

public sealed partial class NeonHandlingRoadReviewRunner
{
    [Serializable] sealed class PerformanceRow
    {
        public string vehicle, mode, drive, configuration, issue="";
        public int stage, gears, shifts, tcsSteps, espSteps, limiterSteps, samples, boostSteps;
        public bool nitroDisabled;
        public bool aids, abs, stopped100, stopped200, vmaxSettled;
        public float ps,nm,mass,limitKmh,efficiency,tireGrip;
        public float tireLongitudinalGrip;
        public float zero100=-1,zero200=-1,hundred200=-1,quarterMile=-1,quarterSpeed;
        public float vmax,elapsed,brake100=-1,brake200=-1,brakeStart100,brakeStart200;
        public float launchSlip,highSlip,peakWheelRpm,peakRoll,minContacts=4;
        public float maxCrankKw,meanWheelKw100200,meanCrankKw100200,meanTcs100200;
        public float gear2Gain,gear3Gain,torqueDelay=-1,meanShaftLoss100200;
        public int lockedWheelSteps,absModulationSteps;
    }
    [Serializable] sealed class PerformanceReport
    {
        public string method="Isolated Windows player, dry level native PhysX lane; actual workshop catalog installed/committed. WOT from standstill; threshold crossings interpolated. Vmax is observed plateau within finite duration, not an assertion of infinite-run top speed. Brake metrics measured from separate physical launches, brake pedal through bindings. No nitro.";
        public bool finished;
        public List<PerformanceRow> results=new List<PerformanceRow>();
    }
    static int PerformanceVariant(int item,int tier)
    {
        var variants=NeonWorkshopCatalog.Get(item).Variants;
        int chosen=0,bestStage=-1;float calibration=float.NegativeInfinity;
        for(int i=0;i<variants.Length;i++) {
            var v=variants[i];
            if(v.Stage>tier || (item==NeonWorkshopCatalog.Induction && v.Calibration<0f) ||
                (item==NeonWorkshopCatalog.Tires && v.Calibration<0f))continue;
            if(v.Stage>bestStage || (v.Stage==bestStage && v.Calibration>=calibration))
                {chosen=i+1;bestStage=v.Stage;calibration=v.Calibration;}
        }
        return chosen;
    }
    void QuietPerformanceScene()
    {
        // Only the isolated straight-line fixture: world traffic/audio/render
        // work must not dominate hundreds of physical measurements. Keep every
        // car dynamics module (including aero and turbo dynamics) running.
        // Stop unrelated native animators/canvases and static collision worlds
        // too. The elevated asphalt fixture has its own permanent collider.
        foreach(var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if(root.transform!=car.transform.root && root!=gameObject && root.name!="Performance dry asphalt road")root.SetActive(false);
        foreach(var script in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) {
            if(script==this)continue;
            bool onCar=script.transform==car.transform || script.transform.IsChildOf(car.transform);
            string name=script.GetType().Name;
            if(!onCar || name.Contains("Audio") || name.Contains("Fmod") || name.Contains("Effects") ||
                name.Contains("Visual") || name.Contains("Presentation") || name=="NeonDrivingSound")script.enabled=false;
        }
        foreach(var other in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            if(other!=body){other.isKinematic=true;other.detectCollisions=false;}
    }
    IEnumerator PerformanceSuite()
    {
        Require(NeonSaveSystem.IsDiagnosticRun && Application.companyName==WindowsCompany,"Unisolated performance test");
        BeginWindowsInput(); Application.runInBackground=true;yield return new WaitForSeconds(3f);
        car=FindAnyObjectByType<PrototypeCarController>();Require(car!=null,"Car missing");
        body=car.GetComponent<Rigidbody>();profile=car.GetComponent<NeonTuningProfile>();assists=car.GetComponent<VehicleAssistSystem>();
        tuning=car.GetComponent<VehicleTuning>();
        var noNitro=car.GetComponent<VehicleNitro>();Require(noNitro!=null,"Nitro adapter missing; cannot prove isolation");
        noNitro.RestoreState(default);noNitro.enabled=false;
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null && villa.InVilla)villa.LeaveVilla();
        var baked=FindAnyObjectByType<NeonBakedWorldStreamer>();if(baked!=null)baked.enabled=false;
        var weather=NeonWeatherSystem.Instance;if(weather!=null){weather.enabled=false;typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",Hidden)?.SetValue(weather,0f);}
        var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);platform.name="Performance dry asphalt road";
        platform.transform.position=new Vector3(0,499.5f,50000);platform.transform.localScale=new Vector3(300,1,140000);
        platform.GetComponent<Renderer>().sharedMaterial=NeonRoadSurface.Shared;
        platform.AddComponent<NeonTyreSurface>().kind=NeonTyreSurface.Kind.Asphalt;
        QuietPerformanceScene();
        Time.fixedDeltaTime=.01f;Time.captureDeltaTime=.02f;Time.timeScale=1f;
        Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;
        string resultFile=Path.Combine(folder,"performance.json");
        var results=Arg("-neon-review-resume","false")=="true" && File.Exists(resultFile)
            ? JsonUtility.FromJson<PerformanceReport>(File.ReadAllText(resultFile)) : new PerformanceReport();
        Require(results!=null && results.results!=null,"Invalid resume report");
        results.finished=false;
        string[] ids=Arg("-neon-review-vehicles",string.Join(",",GarageVehicleCollection.StandardFleetIds)).Split(',');
        foreach(string id in ids)
        foreach(string mode in Arg("-neon-review-modes","Arcade,Simulation").Split(','))
        foreach(string level in Arg("-neon-review-stages","0,1,2,3,4").Split(','))
        foreach(string aids in Arg("-neon-review-tcs","on,off").Split(','))
        {
            int stage=int.Parse(level);Require(stage>=0 && stage<=4,"Invalid stage");
            bool useAids=aids=="on";
            if(Arg("-neon-review-resume","false")=="true" && results.results.Exists(r=>
                r.vehicle==id && r.mode==mode && r.stage==stage && r.aids==useAids &&
                r.nitroDisabled && r.stopped100 && r.stopped200 && string.IsNullOrEmpty(r.issue)))continue;
            SetKeys();windowsGamepad=default;
            PlaceChassis(new Vector3(0,500,0),Quaternion.identity);
            var select=car.GetComponent<VillaVehicleSelection>();
            if(select.ActiveVehicleId!=id)
                Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden).Invoke(select,new object[]{id,false}),"Unavailable "+id);
            yield return null;yield return null;
            QuietPerformanceScene();
            foreach(VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade)))tuning.SetUpgradeLevel(upgrade,0);
            tuning.SetGearCount(NeonVehicleCalibration.ForVehicle(id).forwardRatios.Length);
            car.ResetDrivetrainForVehicleSelection();
            profile.Cancel();profile.BeginPreview();profile.ResetEnginePreviewToStock();
            for(int part=16;part<NeonTuningProfile.CategoryCount;part++)profile.SetPreviewLevel(part,NeonTuningProfile.DefaultLevel(id,part));
            for(int item=NeonWorkshopCatalog.First;item<=NeonWorkshopCatalog.Clutch;item++)
                profile.SetPreviewLevel(item,PerformanceVariant(item,stage==4 && item==NeonWorkshopCatalog.Clutch?5:stage));
            profile.SetPreviewLevel(19,stage); // Existing physical gearbox/ratio tier, separate from clutch kit.
            profile.SetPreviewLevel(NeonWorkshopCatalog.Nitro,1); // Explicit "Ohne Nitrosystem".
            if(Arg("-neon-review-chassis-kit","stock")=="matched") {
                profile.SetPreviewLevel(NeonWorkshopCatalog.Tires,PerformanceVariant(NeonWorkshopCatalog.Tires,stage==4?5:stage));
                profile.SetPreviewLevel(NeonWorkshopCatalog.Brakes,PerformanceVariant(NeonWorkshopCatalog.Brakes,stage==0?0:stage==4?2:1));
            }
            if(Arg("-neon-review-full-chassis","false")=="true") {
                profile.SetPreviewLevel(23,Mathf.Min(3,stage));
                foreach(int item in new[]{NeonWorkshopCatalog.Suspension,NeonWorkshopCatalog.Differential,NeonWorkshopCatalog.Sway})
                    profile.SetPreviewLevel(item,PerformanceVariant(item,stage));
            }
            string drive=Arg("-neon-review-drive",PrototypeCarController.StockDrivetrainForVehicle(id).ToString());
            profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,(int)Enum.Parse<PrototypeCarController.DrivetrainMode>(drive,true));
            profile.Commit();
            car.SetHandlingMode(Enum.Parse<PrototypeCarController.HandlingMode>(mode));
            typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,false);
            assists.SetAssists(useAids,useAids);car.absEnabled=Arg("-neon-review-abs","on")=="on";
            yield return SettleChassis();SetKeys();car.ClearDriverInput();
            Require(!car.PowertrainChangePending && !car.DrivetrainChangePending,"Install still pending");
            var motor=car.AppliedPowertrain;
            var result=new PerformanceRow {vehicle=id,mode=mode,stage=stage,aids=useAids,abs=car.absEnabled,drive=car.CurrentDrivetrain.ToString(),
                configuration=Arg("-neon-review-chassis-kit","stock"),ps=motor.PeakPowerPS,nm=motor.PeakTorqueNm,mass=body.mass,limitKmh=car.EffectiveElectronicSpeedLimitKmh,
                efficiency=car.DrivetrainEfficiency,gears=car.GearCount,tireGrip=car.RegularTyreGripMultiplier,
                tireLongitudinalGrip=car.WorkshopTireLongitudinalGrip,
                nitroDisabled=!noNitro.isActiveAndEnabled && !noNitro.IsInstalled && !noNitro.IsBoosting};
            Require(result.nitroDisabled,"Nitro isolation failed");
            results.results.Add(result);
            string tag=$"{id}-{mode}-{stage}-{aids}";
            using(var trace=new StreamWriter(Path.Combine(folder,tag+".csv"))) {
                trace.WriteLine("t,speed,metres,gear,rpm,engineKw,wheelKw,tcs,shaftLoss,slip,contacts");
                float start=Time.time,startZ=body.position.z,previousT=0,previousSpeed=0,previousDistance=0;
                float at100=-1,logAt=0,plateau=0,windowWheel=0,windowCrank=0,windowTcs=0,windowLoss=0;int windowN=0;
                string previousGear=car.GearLabel;
                float maxSeconds=Arg("-neon-review-brakes-only","false")=="true" ? 0f : float.Parse(Arg("-neon-review-accel-seconds","110"),CultureInfo.InvariantCulture);
                Keys(1,0,false);
                while(Time.time-start<maxSeconds) {
                    yield return new WaitForFixedUpdate();
                    float t=Time.time-start,speed=car.SpeedKmh,distance=body.position.z-startZ;
                    if(noNitro.IsBoosting || noNitro.TorqueMultiplier!=1f || noNitro.AccelerationBonus!=0f)result.boostSteps++;
                    Require(result.boostSteps==0,"Nitro contaminated performance measurement");
                    float slip=0,wheelKw=0,wheelTorque=0;
                    foreach(var wheel in car.wheels) {
                        wheelTorque+=Mathf.Abs(wheel.collider.motorTorque);
                        wheelKw+=wheel.collider.motorTorque*wheel.collider.rpm*(2f*Mathf.PI/60f)/1000f;
                        result.peakWheelRpm=Mathf.Max(result.peakWheelRpm,Mathf.Abs(wheel.collider.rpm));
                        if(wheel.driven && wheel.collider.GetGroundHit(out var hit))slip=Mathf.Max(slip,Mathf.Abs(hit.forwardSlip));
                    }
                    if(result.torqueDelay<0 && wheelTorque>10)result.torqueDelay=t;
                    if(at100<0 && speed>=100)at100=Mathf.Lerp(previousT,t,Mathf.InverseLerp(previousSpeed,speed,100));
                    if(result.zero100<0 && at100>=0)result.zero100=at100;
                    if(result.zero200<0 && speed>=200){result.zero200=Mathf.Lerp(previousT,t,Mathf.InverseLerp(previousSpeed,speed,200));result.hundred200=result.zero200-at100;}
                    if(result.quarterMile<0 && distance>=400){result.quarterMile=Mathf.Lerp(previousT,t,Mathf.InverseLerp(previousDistance,distance,400));result.quarterSpeed=speed;}
                    if(speed<50)result.launchSlip=Mathf.Max(result.launchSlip,slip);
                    if(speed>=100 && speed<=200){result.highSlip=Mathf.Max(result.highSlip,slip);windowWheel+=wheelKw;windowCrank+=car.CurrentEnginePowerKw;windowTcs+=assists.TcsIntervention;windowLoss+=car.DrivelineOverspeedLossW;windowN++;}
                    result.samples++;if(assists.TcsActive)result.tcsSteps++;if(assists.EspActive)result.espSteps++;if(car.IsIgnitionCutActive)result.limiterSteps++;
                    result.minContacts=Mathf.Min(result.minContacts,Contacts());result.peakRoll=Mathf.Max(result.peakRoll,Mathf.Abs(Roll()));
                    result.maxCrankKw=Mathf.Max(result.maxCrankKw,car.CurrentEnginePowerKw);
                    if(car.GearLabel!=previousGear){result.shifts++;previousGear=car.GearLabel;}
                    result.vmax=Mathf.Max(result.vmax,speed);
                    bool governed=car.IsSpeedLimiterActive && Mathf.Abs(speed-result.limitKmh)<.8f;
                    plateau=(governed || Mathf.Abs(speed-previousSpeed)/Time.fixedDeltaTime<.035f) && t>30 ? plateau+Time.fixedDeltaTime:0f;
                    if(t>=logAt){logAt=t+.1f;trace.WriteLine(FormattableString.Invariant($"{t:F3},{speed:F3},{distance:F2},{car.GearLabel},{car.EngineRpm:F1},{car.CurrentEnginePowerKw:F2},{wheelKw:F2},{assists.TcsIntervention:F3},{car.DrivelineOverspeedLossW:F1},{slip:F3},{Contacts()}"));}
                    previousT=t;previousSpeed=speed;previousDistance=distance;
                    if(plateau>=5){result.vmaxSettled=true;break;}
                    if(result.peakRoll>30 || Contacts()<2){result.issue="Unstable on level performance lane";break;}
                }
                result.elapsed=Time.time-start;
                if(windowN>0){result.meanWheelKw100200=windowWheel/windowN;result.meanCrankKw100200=windowCrank/windowN;result.meanTcs100200=windowTcs/windowN;result.meanShaftLoss100200=windowLoss/windowN;}
            }
            yield return PerformanceBrake(result,100);
            yield return PerformanceBrake(result,200);
            if(Arg("-neon-review-gears","false")=="true"){
                yield return PerformanceGear(result,2);yield return PerformanceGear(result,3);
            }
            File.WriteAllText(Path.Combine(folder,"performance.json"),JsonUtility.ToJson(results,true));
            Debug.Log("POWER PERFORMANCE "+JsonUtility.ToJson(result));
        }
        results.finished=true;File.WriteAllText(Path.Combine(folder,"performance.json"),JsonUtility.ToJson(results,true));
    }
    IEnumerator PerformanceBrake(PerformanceRow result,float target)
    {
        SetKeys();PlaceChassis(new Vector3(0,500,0),Quaternion.identity);yield return SettleChassis();SetKeys();
        float until=Time.time+60;Keys(1,0,false);
        while(car.SpeedKmh<target && Time.time<until)yield return new WaitForFixedUpdate();
        if(car.SpeedKmh<target){SetKeys();yield break;}
        float entry=car.SpeedKmh,distance=0;Vector3 previous=body.position;
        Keys(0,0,true);until=Time.time+18;
        while(car.SpeedKmh>.2f && Time.time<until){
            yield return new WaitForFixedUpdate();distance+=Vector3.Distance(previous,body.position);previous=body.position;
            foreach(var wheel in car.wheels)if(wheel.collider.GetGroundHit(out var hit)) {
                float ground=Mathf.Abs(Vector3.Dot(body.GetPointVelocity(hit.point),hit.forwardDir));
                float tread=Mathf.Abs(wheel.collider.rpm)*2f*Mathf.PI/60f*wheel.collider.radius;
                if(ground>4f && tread<.15f*ground)result.lockedWheelSteps++;
                if(wheel.AbsPressure<.95f)result.absModulationSteps++;
            }
        }
        if(target==100){result.brakeStart100=entry;result.brake100=distance;result.stopped100=car.SpeedKmh<=.2f;}
        else{result.brakeStart200=entry;result.brake200=distance;result.stopped200=car.SpeedKmh<=.2f;}
        SetKeys();
    }
    IEnumerator PerformanceGear(PerformanceRow result,int gear)
    {
        PlaceChassis(new Vector3(0,500,0),Quaternion.identity);
        typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,true);
        typeof(PrototypeCarController).GetField("displayGear",Hidden).SetValue(car,gear);
        yield return SettleChassis();
        typeof(PrototypeCarController).GetField("displayGear",Hidden).SetValue(car,gear);
        SetKeys();Keys(1,0,false);float end=Time.time+4;
        while(Time.time<end)yield return new WaitForFixedUpdate();
        if(gear==2)result.gear2Gain=car.SpeedKmh;else result.gear3Gain=car.SpeedKmh;
        SetKeys();typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,false);
    }
}
#endif
