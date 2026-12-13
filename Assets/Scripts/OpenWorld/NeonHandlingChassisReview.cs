#if UNITY_EDITOR || NEON_ROAD_REVIEW_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

public sealed partial class NeonHandlingRoadReviewRunner
{
    [Serializable]
    sealed class ChassisResult
    {
        public string vehicle, mode, drive, surface, startGear, fullPedalGear;
        public int stage, rideHeight, minBumpContacts = 4, absSteps, tcsSteps, espSteps;
        public bool reachedObstacle, heldOnHill, launchedUphill, reversed, stopped;
        public float massKg, sprungMassKg, bumpReserveM, simulatedFrameRate;
        public float partThrottleKmh, partThrottleRpm, fullThrottleEntryKmh, fullThrottleGainKmh, liftTorqueNm;
        public float stopFromKmh, stopDistanceM, handbrakeBetaDeg, peakRollDeg, peakPitchDeg;
        public float maxCompressionM, peakVerticalG, hillRollbackM, hillLaunchRollbackM, hillBrakeEntryKmh;
    }

    [Serializable]
    sealed class ChassisReport
    {
        public string method = "Windows player, production vehicle and PhysX, controlled mesh with bumps, a split curb and a 15% grade. Digital bindings except injected partial pedal. Setups placed between measurements.";
        public bool finished;
        public List<ChassisResult> results = new List<ChassisResult>();
    }

    IEnumerator ChassisSuite()
    {
#if UNITY_EDITOR
        NeonInputBindings.BeginValidationInput();
#else
        Require(NeonSaveSystem.IsDiagnosticRun && Application.companyName == WindowsCompany, "Unisolated Windows player");
        BeginWindowsInput();
        Debug.Log("WINDOWS CHASSIS REVIEW READY");
#endif
        Application.runInBackground = true;
        yield return new WaitForSeconds(3);
        car = FindAnyObjectByType<PrototypeCarController>();
        Require(car != null, "Player missing");
        body = car.GetComponent<Rigidbody>();
        assists = car.GetComponent<VehicleAssistSystem>();
        profile = car.GetComponent<NeonTuningProfile>();
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Could not leave villa");
        var selection = car.GetComponent<VillaVehicleSelection>();
        var applyModel = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        var pedal = typeof(PrototypeCarController).GetField("throttle", Hidden);
        var gearLimit = typeof(PrototypeCarController).GetMethod("GearLimitKmh", Hidden);
        var baked = FindAnyObjectByType<NeonBakedWorldStreamer>();
        if (baked != null) baked.enabled = false; // The fixture has its own permanent collision mesh.
        Time.fixedDeltaTime = .01f;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;

        Vector3 start = new Vector3(0f, 500f, 0f);
        Vector3 hill = start + new Vector3(110f, 4.5f, 30f);
        string surface = Arg("-neon-review-surface", "dry");
        MakeChassisLane(start, false, surface);
        MakeChassisLane(start + Vector3.right * 110f, true, surface);
        var results = new ChassisReport();
        string output = Path.Combine(folder, "chassis.json");
        string[] vehicles = Arg("-neon-review-vehicles", "bmw_m4_f82").Split(',');
        string[] stages = Arg("-neon-review-stages", "0,1,2,3,4").Split(',');
        string[] rates = Arg("-neon-review-rates", "50").Split(',');
        bool extended = Arg("-neon-review-extended", "false") == "true";
        bool useAssists = Arg("-neon-review-assists", "on") == "on";
        bool useAbs = Arg("-neon-review-abs", "on") == "on";

        foreach (string vehicle in vehicles)
        foreach (string mode in Arg("-neon-review-modes", "Arcade,Simulation").Split(','))
        foreach (string level in stages)
        foreach (string rate in rates)
        {
            int stage = int.Parse(level, CultureInfo.InvariantCulture);
            Require(stage >= 0 && stage <= 4, "Invalid chassis stage");
            float fps = float.Parse(rate, CultureInfo.InvariantCulture);
            Time.captureDeltaTime = 1f / fps;
            PlaceChassis(start, Quaternion.identity);
            Require((bool)applyModel.Invoke(selection, new object[] { vehicle, false }), "Unavailable model " + vehicle);
            yield return null;
            yield return null;
            car.ResetDrivetrainForVehicleSelection();
            car.SetHandlingMode(Enum.Parse<PrototypeCarController.HandlingMode>(mode));
            typeof(PrototypeCarController).GetField("manualTransmission", Hidden).SetValue(car, false);
            profile.BeginPreview();
            profile.ResetEnginePreviewToStock();
            for(int part=16;part<NeonTuningProfile.CategoryCount;part++)profile.SetPreviewLevel(part,NeonTuningProfile.DefaultLevel(vehicle,part));
            profile.SetPreviewLevel(NeonWorkshopCatalog.Nitro,1);
            int rideHeight = stage == 0 ? NeonTuningProfile.DefaultRideHeightLevel : stage == 4 ? 5 : stage;
            profile.SetPreviewLevel(NeonTuningProfile.RideHeightCategory, rideHeight);
            foreach (int part in new[] { 20, 21, 22, 23, NeonTuningProfile.DamperCategory, NeonTuningProfile.AntiRollCategory })
                profile.SetPreviewLevel(part, Mathf.Min(3, stage));
            var stock = PrototypeCarController.StockDrivetrainForVehicle(vehicle);
            var drivetrain = Enum.Parse<PrototypeCarController.DrivetrainMode>(Arg("-neon-review-drive", stock.ToString()), true);
            car.RequestDrivetrain(drivetrain);
            Require(car.RequestPowertrainSetup(new PowertrainSetup(vehicle, stage)), "Powertrain request rejected " + vehicle);
            assists.SetAssists(useAssists, useAssists);
            car.absEnabled = useAbs;

            var result = new ChassisResult { vehicle = vehicle, mode = mode, stage = stage, surface = surface,
                rideHeight = rideHeight, drive = drivetrain.ToString(), simulatedFrameRate = fps };
            yield return SettleChassis();
            Require(!car.PowertrainChangePending && Contacts() >= 3, "Unsettled chassis " + vehicle);
            result.massKg = body.mass;
            result.bumpReserveM = float.PositiveInfinity;
            foreach (var wheel in car.wheels)
            {
                var collider = wheel.collider;
                result.sprungMassKg += collider.sprungMass;
                result.bumpReserveM = Mathf.Min(result.bumpReserveM,
                    (1f - collider.suspensionSpring.targetPosition) * collider.suspensionDistance);
            }

            if (extended)
            {
                // At partial pedal the automatic can cruise in a higher gear.
                // Press the real full-pedal binding from that operating point.
                SetKeys();
                float until = Time.time + 8f;
                while (Time.time < until && body.position.z < 145f)
                {
                    pedal.SetValue(car, .42f);
                    yield return null;
                }
                result.partThrottleKmh = car.SpeedKmh;
                result.partThrottleRpm = car.EngineRpm;
                int gear = int.Parse(car.GearLabel, CultureInfo.InvariantCulture);
                if (gear > 1)
                {
                    float entry = (float)gearLimit.Invoke(car, new object[] { gear - 1 }) * .70f;
                    until = Time.time + 8f;
                    while (car.SpeedKmh > entry && Time.time < until && body.position.z < 410f) yield return null;
                }
                result.startGear = car.GearLabel;
                result.fullThrottleEntryKmh = car.SpeedKmh;
                Keys(1f, 0f, false);
                yield return new WaitForSeconds(.34f);
                result.fullPedalGear = car.GearLabel;
                yield return new WaitForSeconds(.46f);
                result.fullThrottleGainKmh = car.SpeedKmh - result.fullThrottleEntryKmh;
                SetKeys();
                yield return new WaitForSeconds(.07f);
                foreach (var wheel in car.wheels) result.liftTorqueNm += wheel.collider.motorTorque;
                PlaceChassis(start, Quaternion.identity);
                yield return SettleChassis();
            }

            // Roll from rest over a crest, a dip and an 8 cm split curb.
            float end = Time.time + 10f;
            Vector3 velocity = body.linearVelocity;
            while (body.position.z < 42f && Time.time < end)
            {
                Keys(car.SpeedKmh < 58f ? 1f : 0f, 0f, false);
                yield return new WaitForFixedUpdate();
                if (body.position.z > 16f)
                {
                    SampleChassis(result);
                    result.peakVerticalG = Mathf.Max(result.peakVerticalG,
                        Mathf.Abs(body.linearVelocity.y - velocity.y) / (Time.fixedDeltaTime * Physics.gravity.magnitude));
                }
                velocity = body.linearVelocity;
            }
            result.reachedObstacle = body.position.z >= 42f;
            if (extended)
            {
                SetKeys(NeonInputBindings.Key(NeonInputBindings.Action.Handbrake), NeonInputBindings.Key(NeonInputBindings.Action.SteerRight));
                end = Time.time + .32f;
                while (Time.time < end)
                {
                    yield return new WaitForFixedUpdate();
                    result.handbrakeBetaDeg = Mathf.Max(result.handbrakeBetaDeg, Mathf.Abs(Beta()));
                }
            }
            result.stopFromKmh = car.SpeedKmh;
            Vector3 brakingPosition = body.position;
            end = Time.time + 6f;
            Keys(0f, 0f, true);
            while (car.SpeedKmh > .2f && Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                result.stopDistanceM += Vector3.Distance(brakingPosition, body.position);
                brakingPosition = body.position;
                if (Array.Exists(car.wheels, wheel => wheel.AbsPressure < .95f)) result.absSteps++;
            }
            result.stopped = car.SpeedKmh < .2f;

            PlaceChassis(hill, Quaternion.Euler(-Mathf.Atan(.15f) * Mathf.Rad2Deg, 0f, 0f));
            yield return SettleChassis();
            float hillStartZ = body.position.z;
            Keys(1f, 0f, false);
            end = Time.time + 1.1f;
            while (Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                result.hillLaunchRollbackM = Mathf.Max(result.hillLaunchRollbackM, hillStartZ - body.position.z);
            }
            result.launchedUphill = body.position.z > hillStartZ + .5f;
            result.hillBrakeEntryKmh = car.SpeedKmh;
            Keys(0f, 0f, true);
            yield return new WaitForSeconds(1.2f);
            float stoppedAt = body.position.z;
            yield return new WaitForSeconds(.8f);
            result.hillRollbackM = Mathf.Max(0f, stoppedAt - body.position.z);
            result.heldOnHill = car.SpeedKmh < .3f && result.hillRollbackM < .12f && car.GearLabel != "R";
            SetKeys();
            yield return new WaitForSeconds(.12f);
            Keys(0f, 0f, true);
            yield return new WaitForSeconds(.7f);
            result.reversed = car.GearLabel == "R" && Vector3.Dot(body.linearVelocity, car.transform.forward) < -.35f;
            results.results.Add(result);
            File.WriteAllText(output, JsonUtility.ToJson(results, true));
            Debug.Log("CHASSIS REVIEW RESULT " + JsonUtility.ToJson(result));
        }

        results.finished = true;
        File.WriteAllText(output, JsonUtility.ToJson(results, true));
    }

    void PlaceChassis(Vector3 position, Quaternion rotation)
    {
        car.EngineRunning = false;
        car.ClearDriverInput();
        body.isKinematic = false;
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = position + Vector3.up * .85f;
        body.rotation = rotation;
        car.transform.SetPositionAndRotation(body.position, rotation);
        Physics.SyncTransforms();
        SetKeys(NeonInputBindings.Key(NeonInputBindings.Action.Handbrake));
    }

    IEnumerator SettleChassis()
    {
        typeof(PrototypeCarController).GetField("displayReverse", Hidden).SetValue(car, false);
        typeof(PrototypeCarController).GetField("displayGear", Hidden).SetValue(car, 1);
        body.constraints = RigidbodyConstraints.None;
        yield return new WaitForSeconds(1.1f);
        car.EngineRunning = true;
        yield return new WaitForSeconds(.7f);
    }

    void SampleChassis(ChassisResult result)
    {
        result.minBumpContacts = Mathf.Min(result.minBumpContacts, Contacts());
        result.peakRollDeg = Mathf.Max(result.peakRollDeg, Mathf.Abs(Roll()));
        result.peakPitchDeg = Mathf.Max(result.peakPitchDeg, Mathf.Abs(Mathf.DeltaAngle(0f, body.rotation.eulerAngles.x)));
        if (assists.TcsActive) result.tcsSteps++;
        if (assists.EspActive) result.espSteps++;
        foreach (var wheel in car.wheels)
        {
            var collider = wheel.collider;
            collider.GetWorldPose(out Vector3 position, out _);
            float extension = Vector3.Dot(collider.transform.TransformPoint(collider.center) - position, collider.transform.up);
            result.maxCompressionM = Mathf.Max(result.maxCompressionM, collider.suspensionDistance - extension);
        }
    }

    void MakeChassisLane(Vector3 origin, bool slope, string surface)
    {
        int length = slope ? 160 : 1060;
        const int cross = 4;
        var vertices = new Vector3[(length + 1) * cross];
        var triangles = new int[length * (cross - 1) * 6];
        float[] x = { -36f, -.30f, .30f, 36f };
        int face = 0;
        for (int i = 0; i <= length; i++)
        for (int j = 0; j < cross; j++)
        {
            float z = -12f + .5f * i;
            float y = slope ? .15f * z : Bump(z, 19f, .06f) + Bump(z, 25f, -.055f);
            if (!slope && j >= 2 && z >= 33.5f && z <= 35f) y += .08f;
            int vertex = i * cross + j;
            vertices[vertex] = new Vector3(x[j], y, z);
            if (i == length || j == cross - 1) continue;
            triangles[face++] = vertex;
            triangles[face++] = vertex + cross;
            triangles[face++] = vertex + 1;
            triangles[face++] = vertex + 1;
            triangles[face++] = vertex + cross;
            triangles[face++] = vertex + cross + 1;
        }
        var lane = new GameObject(slope ? "Chassis QA grade" : "Chassis QA bumps and curb");
        if (surface == "ground") lane.name = "Ground";
        if (surface == "wet") lane.AddComponent<NeonTyreSurface>().wetness = 1f;
        lane.transform.position = origin;
        var mesh = new Mesh { vertices = vertices, triangles = triangles };
        lane.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    static float Bump(float position, float centre, float height)
    {
        float distance = Mathf.Abs(position - centre);
        return distance < 1.5f ? (.5f + .5f * Mathf.Cos(distance * Mathf.PI / 1.5f)) * height : 0f;
    }
}
#endif
