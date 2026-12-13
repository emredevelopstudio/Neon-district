#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public sealed class NeonVehicleTopSpeedRunner : MonoBehaviour
{
    const string Folder = "Projektmaterial/Endgeschwindigkeit-20261104";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string[] Vehicles = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "bmw_m8_f92",
        "porsche_911_turbo_s", "porsche_911_gt2_rs", "lamborghini_svj", "bugatti_chiron" };
    static readonly int[] MotorParts = { 17, 16, 18, 24, 26, 27, 28, 29, 30, 19 };
    [Serializable] sealed class Row
    {
        public string vehicle, configuration;
        public float ceilingKmh, reachedKmh, finalKmh, plateauKmh, elapsedSeconds, maxTiltDeg, brakeEndKmh;
        public float minFinalKmh = float.MaxValue, maxFinalKmh, powerPS, torqueNm;
        public int gear, speedCutSamples, samples;
        public bool passed;
    }
    [Serializable] sealed class Report
    {
        public string mode = "Editor automated gameplay bindings -> Controller.Update -> native physics; no OS/human input";
        public int numericalConfigurations;
        public List<Row> results = new List<Row>();
    }
    readonly Report report = new Report();
    PrototypeCarController car; Rigidbody body; VehicleTuning tuning; NeonTuningProfile profile;
    Row row; bool done; float deadline;
    void Update() { if (!done && deadline > 0 && Time.realtimeSinceStartup > deadline) Finish(false, "Watchdog"); }

    IEnumerator Start()
    {
        deadline = Time.realtimeSinceStartup + 1200;
        var stack = new Stack<IEnumerator>(); stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            bool moved = false; object current = null; Exception failure = null;
            try { if (stack.Peek().MoveNext()) { moved = true; current = stack.Peek().Current; } else stack.Pop(); }
            catch (Exception e) { failure = e; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!moved) continue;
            if (current is IEnumerator nested) { stack.Push(nested); continue; }
            yield return current;
        }
        if (!done) Finish(true, "Nine models, stock and Elite, differentiated ceilings and actual road speeds");
    }

    void NumericalChecks()
    {
        var ceilings = new HashSet<float>();
        foreach (string id in Vehicles)
        {
            var stock = NeonVehicleCalibration.ForVehicle(id);
            Require(ceilings.Add(stock.eliteTopSpeedKmh), "Duplicate Elite ceiling " + id);
            float previous = 0;
            for (int tier = 0; tier <= 4; tier++)
            {
                Require(NeonPowertrainModel.TryResolve(new PowertrainSetup(id, tier), out var motor), "Resolve " + id);
                Require(motor.ElectronicLimitKmh >= stock.topSpeedKmh && motor.ElectronicLimitKmh >= previous &&
                    motor.ElectronicLimitKmh <= stock.eliteTopSpeedKmh, "Non-monotonic speed progression " + id);
                previous = motor.ElectronicLimitKmh;
                for (int gears = 3; gears <= 9; gears++)
                {
                    float ratio = float.MaxValue;
                    for (int gear = 1; gear <= gears; gear++)
                    {
                        float next = motor.ForwardRatioFor(gear, gears);
                        Require(next > 0 && next < ratio, "Invalid gear spacing " + id); ratio = next;
                    }
                    report.numericalConfigurations++;
                }
            }
            for (int old = 0; old <= 3; old++) for (int workshop = 0; workshop <= 3; workshop++)
                Require(stock.LegacySpeedLimit(old, workshop) <= stock.eliteTopSpeedKmh, "Legacy bypass " + id);
            var cut = new PrototypeCarController.IgnitionLimiterState();
            cut.Step(3000, stock.redlineRpm, stock.eliteTopSpeedKmh + 1, stock.eliteTopSpeedKmh, true, .01f);
            Require(cut.SpeedActive && cut.Cutting, "Speed ignition cut missing " + id);
            cut.Step(3000, stock.redlineRpm, stock.eliteTopSpeedKmh - 1, stock.eliteTopSpeedKmh, true, .01f);
            Require(!cut.Cutting && !cut.SpeedActive, "Speed ignition recovery missing " + id);
        }
    }

    IEnumerator Suite()
    {
        NumericalChecks();
        Require(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "Preferences not isolated");
        yield return new WaitForSeconds(4);
        car = FindFirstObjectByType<PrototypeCarController>(); Require(car != null, "No production player");
        body = car.GetComponent<Rigidbody>(); tuning = car.GetComponent<VehicleTuning>(); profile = car.GetComponent<NeonTuningProfile>();
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null && villa.InVilla) villa.LeaveVilla();
        var streamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        if (streamer != null) { Require(!streamer.SafetyHeld, "Initial streamer hold"); streamer.enabled = false; }
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube); pad.name = "Temporary flat top-speed runway";
        pad.transform.position = new Vector3(0, 499.5f, 18000); pad.transform.localScale = new Vector3(4000, 1, 40000);
        Time.fixedDeltaTime = .01f; Time.timeScale = 1; Time.captureDeltaTime = .05f;
        Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
        NeonInputBindings.BeginValidationInput();
        foreach (string id in Vehicles) foreach (int level in new[] { 0, 4 })
        {
            row = null; NeonInputBindings.SetValidationKeys(); car.ClearDriverInput(); car.EngineRunning = false;
            profile.Cancel();
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = new Vector3(0, 500.83f, 0); body.rotation = Quaternion.identity; Physics.SyncTransforms();
            var selection = car.GetComponent<VillaVehicleSelection>();
            Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selection, new object[] { id, false }), "Model " + id);
            yield return null; yield return null;
            foreach (VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(upgrade, 0);
            tuning.SetGearCount(NeonVehicleCalibration.ForVehicle(id).forwardRatios.Length);
            profile.BeginPreview();
            foreach (int part in MotorParts) profile.SetPreviewLevel(part, level);
            // A stock component request exercises the same metrics as workshop stock;
            // the separate numerical matrix also verifies the legacy ceiling path.
            if (level == 0) Require(car.RequestPowertrainSetup(new PowertrainSetup(id, 0)), "Stock request");
            typeof(PrototypeCarController).GetField("manualTransmission", Hidden).SetValue(car, false);
            car.GetComponent<VehicleAssistSystem>().SetAssists(true, true);
            car.ResetDrivetrainForVehicleSelection();
            // Reset clears transient motor state; re-request the current installation.
            Require(car.RequestPowertrainSetup(level == 0 ? new PowertrainSetup(id, 0) : profile.BuildPowertrainSetup(false)), "Motor request");
            yield return new WaitForSeconds(1.5f);
            Require(!car.PowertrainChangePending && car.AppliedPowertrainSetup.HasValue, "Unapplied powertrain");
            Require(Mathf.Abs(tuning.MaxSpeedKmh - car.EffectiveElectronicSpeedLimitKmh) < .001f, "Display/physics mismatch");
            car.EngineRunning = true;
            row = new Row { vehicle = id, configuration = level == 0 ? "Stock" : "Elite",
                ceilingKmh = car.EffectiveElectronicSpeedLimitKmh, powerPS = car.AppliedPowertrain.PeakPowerPS,
                torqueNm = car.AppliedPowertrain.PeakTorqueNm };
            report.results.Add(row);
            float start = Time.time, lastReport = start, stableSince = -1;
            var window = new Queue<Vector2>();
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
            while (Time.time - start < 150)
            {
                Require(!body.isKinematic && car.EngineRunning && !tuning.ShopOpen, "Driving interrupted");
                Require(!car.GetComponent<VehicleNitro>().IsBoosting, "Unexpected nitro");
                float speed = car.SpeedKmh;
                row.samples++; row.reachedKmh = Mathf.Max(row.reachedKmh, speed);
                row.maxTiltDeg = Mathf.Max(row.maxTiltDeg, Vector3.Angle(car.transform.up, Vector3.up));
                if (car.IsSpeedLimiterActive) row.speedCutSamples++;
                window.Enqueue(new Vector2(Time.time, speed));
                while (window.Count > 1 && Time.time - window.Peek().x > 8) window.Dequeue();
                float slope = (speed - window.Peek().y) / Mathf.Max(.01f, Time.time - window.Peek().x);
                bool steady = Time.time - start > 25 && Mathf.Abs(slope) < .08f;
                if (!steady) stableSince = -1; else if (stableSince < 0) stableSince = Time.time;
                if (stableSince >= 0 && Time.time - stableSince > 8) break;
                if (Time.time - lastReport > 30) { lastReport = Time.time; Debug.Log($"TOP SPEED PROGRESS {id} {level} t={Time.time-start:F0}s v={speed:F1} gear={car.GearLabel}"); }
                yield return null;
            }
            row.elapsedSeconds = Time.time - start; row.finalKmh = car.SpeedKmh;
            foreach (var sample in window) { row.minFinalKmh = Mathf.Min(row.minFinalKmh, sample.y); row.maxFinalKmh = Mathf.Max(row.maxFinalKmh, sample.y); row.plateauKmh += sample.y; }
            row.plateauKmh /= window.Count; int.TryParse(car.GearLabel, out row.gear);
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
            start = Time.time;
            while (car.SpeedKmh > 2 && Time.time - start < 22) yield return null;
            row.brakeEndKmh = car.SpeedKmh; NeonInputBindings.SetValidationKeys();
            row.passed = row.samples > 200 && row.plateauKmh >= row.ceilingKmh * .90f &&
                row.reachedKmh <= row.ceilingKmh + 3 && row.maxTiltDeg < 15 && row.brakeEndKmh < 3;
            Debug.Log("TOP SPEED RESULT " + JsonUtility.ToJson(row));
            Save(); Require(row.passed, "Driving acceptance failed " + id + " " + level);
        }
        for (int i = 1; i < report.results.Count; i += 2)
            Require(report.results[i].plateauKmh > report.results[i-1].plateauKmh + 15, "Elite improvement missing");
    }
    void Save() { Directory.CreateDirectory(Folder); File.WriteAllText(Folder + "/gameplay.json", JsonUtility.ToJson(report, true)); }
    void Finish(bool ok, string detail)
    {
        if (done) return; done = true; Time.captureDeltaTime = 0; NeonInputBindings.EndValidationInput(); Save();
        Debug.Log("TOP SPEED ACCEPTANCE " + (ok ? "PASS " : "FAIL ") + detail); EditorApplication.Exit(ok ? 0 : 1);
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
#endif
