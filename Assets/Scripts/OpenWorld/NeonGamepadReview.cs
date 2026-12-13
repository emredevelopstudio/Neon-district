#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed partial class NeonHandlingRoadReviewRunner
{
    [Serializable]
    sealed class GamepadRow
    {
        public string mode;
        public float targetKmh, entryKmh, pedal, partThrottle, peakSmallSteering, stopDistanceM, peakBrakeNm;
        public bool reached, stopped, held, reversed;
    }

    [Serializable]
    sealed class GamepadReport
    {
        public string method = "Raw synthetic XInput controls through the Windows gameplay input path. Actual vehicle, WheelColliders and ABS on a level fixture.";
        public bool finished;
        public List<GamepadRow> results = new List<GamepadRow>();
    }

    IEnumerator GamepadSuite()
    {
        Require(NeonSaveSystem.IsDiagnosticRun && Application.companyName == WindowsCompany, "Unisolated player");
        BeginWindowsInput();
        Application.runInBackground = true;
        yield return new WaitForSeconds(3f);
        car = FindAnyObjectByType<PrototypeCarController>();
        Require(car != null, "Player missing");
        body = car.GetComponent<Rigidbody>();
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Could not leave villa");
        var baked = FindAnyObjectByType<NeonBakedWorldStreamer>();
        if (baked != null) baked.enabled = false;
        var pad = new GameObject("Level gamepad test surface");
        pad.transform.position = new Vector3(0f, 499.5f, 400f);
        pad.AddComponent<BoxCollider>().size = new Vector3(150f, 1f, 1300f);
        Time.fixedDeltaTime = .01f;
        Time.captureDeltaTime = .02f;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;

        const string id = "bmw_m4_f82";
        PlaceChassis(new Vector3(0f, 500f, 0f), Quaternion.identity);
        var selection = car.GetComponent<VillaVehicleSelection>();
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selection, new object[] { id, false }), "F82 unavailable");
        yield return null;
        yield return null;
        profile=car.GetComponent<NeonTuningProfile>();
        profile.Cancel();profile.BeginPreview();profile.ResetEnginePreviewToStock();
        for(int part=16;part<NeonTuningProfile.CategoryCount;part++)profile.SetPreviewLevel(part,NeonTuningProfile.DefaultLevel(id,part));
        profile.SetPreviewLevel(NeonWorkshopCatalog.Nitro,1);profile.Commit();
        car.ResetDrivetrainForVehicleSelection();
        typeof(PrototypeCarController).GetField("manualTransmission", Hidden).SetValue(car, false);
        car.RequestDrivetrain(PrototypeCarController.StockDrivetrainForVehicle(id));
        Require(car.RequestPowertrainSetup(new PowertrainSetup(id, 0)), "F82 powertrain rejected");
        car.GetComponent<VehicleAssistSystem>().SetAssists(true, true);
        car.absEnabled = true;

        var measurements = new GamepadReport();
        string output = Path.Combine(folder, "gamepad.json");
        foreach (var mode in new[] { PrototypeCarController.HandlingMode.Arcade, PrototypeCarController.HandlingMode.Simulation })
        foreach (float speed in new[] { 35f, 85f, 145f })
        foreach (byte trigger in new byte[] { 86, 142, 255 })
        {
            car.SetHandlingMode(mode);
            windowsGamepad = default;
            PlaceChassis(new Vector3(0f, 500f, 0f), Quaternion.identity);
            yield return SettleChassis();
            SetKeys();
            windowsGamepad = new NeonGamepad.DriveInput(0, 103, 0, false);
            yield return new WaitForSeconds(.7f);
            var result = new GamepadRow { mode = mode.ToString(), targetKmh = speed,
                partThrottle = car.ThrottleInput, pedal = new NeonGamepad.DriveInput(0, 0, trigger, false).brake };
            windowsGamepad = new NeonGamepad.DriveInput(0, 255, 0, false);
            float end = Time.time + 20f;
            while (car.SpeedKmh < speed - 7f && Time.time < end) yield return null;
            foreach (short stick in new short[] { 10650, -10650 })
            {
                windowsGamepad = new NeonGamepad.DriveInput(stick, 255, 0, false);
                yield return new WaitForSeconds(.12f);
                result.peakSmallSteering = Mathf.Max(result.peakSmallSteering, Mathf.Abs(car.SteeringAngle));
            }
            windowsGamepad = new NeonGamepad.DriveInput(0, 255, 0, false);
            while (car.SpeedKmh < speed && Time.time < end) yield return null;
            result.entryKmh = car.SpeedKmh;
            result.reached = car.SpeedKmh >= speed;
            windowsGamepad = new NeonGamepad.DriveInput(0, 0, trigger, false);
            end = Time.time + 20f;
            Vector3 previous = body.position;
            while (car.SpeedKmh > .2f && Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                result.stopDistanceM += Vector3.Distance(previous, body.position);
                previous = body.position;
                result.peakBrakeNm = Mathf.Max(result.peakBrakeNm, car.wheels.Sum(wheel => wheel.BrakeBeforeAbsNm));
            }
            result.stopped = car.SpeedKmh <= .2f;
            yield return new WaitForSeconds(.5f);
            result.held = car.GearLabel != "R" && car.SpeedKmh < .3f;
            windowsGamepad = default;
            yield return new WaitForSeconds(.12f);
            windowsGamepad = new NeonGamepad.DriveInput(0, 0, 255, false);
            yield return new WaitForSeconds(.65f);
            result.reversed = car.GearLabel == "R" && Vector3.Dot(body.linearVelocity, car.transform.forward) < -.35f;
            measurements.results.Add(result);
            File.WriteAllText(output, JsonUtility.ToJson(measurements, true));
            Debug.Log("GAMEPAD REVIEW " + JsonUtility.ToJson(result));
        }
        windowsGamepad = default;
        measurements.finished = true;
        File.WriteAllText(output, JsonUtility.ToJson(measurements, true));
    }
}
#endif
