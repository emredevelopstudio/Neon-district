#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using UnityEngine;

// A derived rating, never another source of installation/save data. No writes,
// model creation, physics requests or migration take place when querying PI.
public static class NeonVehiclePerformance
{
    public const int FormulaVersion = 2;
    private const float S2Boundary = 900f, EliteRaceBuildScore = 948f;
    private const string WorkshopPrefix = "NeonDistrict.Workshop.Profile.v1.";
    private const string LegacyPrefix = "NeonDistrict.VehicleTuning.";

    public readonly struct Rating
    {
        public readonly int PI;
        public readonly float PowerKw, TorqueNm, MassKg, AccelerationSeconds, TopSpeedKmh;
        public readonly float Traction, CorneringG, BrakingG, Suspension, DragAreaM2;
        public string Class => ClassForPI(PI);
        public string Label => Class + " " + PI;
        internal Rating(int pi, PowertrainMetrics motor, float mass, float acceleration, float speed,
            float traction, float cornering, float braking, float suspension)
        {
            PI = pi; PowerKw = motor.PeakPowerKw; TorqueNm = motor.PeakTorqueNm;
            MassKg = mass; AccelerationSeconds = acceleration; TopSpeedKmh = speed;
            Traction = traction; CorneringG = cornering; BrakingG = braking;
            Suspension = suspension; DragAreaM2 = motor.DragAreaM2;
        }
    }

    // Snapshot of existing installation facts, including the historical global
    // upgrades. Copies make a future candidate safe to evaluate without Apply().
    public sealed class Build
    {
        public PowertrainSetup Motor;
        public bool ComponentMotor;
        public int LegacyEngine, LegacyTransmission, LegacyTires, GearCount;
        public int Brakes, Suspension, Tires, WeightReduction, RideHeight;
        internal float? CatalogTireGripBonus;
        internal float CatalogTireLongitudinalGrip=1f;
        public PrototypeCarController.DrivetrainMode Drivetrain;
    }

    // Factory 0-100 anchors; the remaining values are explicit handling balance
    // estimates, not claimed measurements. Sources/variant caveats are recorded
    // in Projektmaterial/Fahrzeug-PI-Integration.md. Physical stock data stay in
    // NeonVehicleCalibration. In particular: no SVJ dry-mass substitution.
    private readonly struct Reference
    {
        internal readonly float Acceleration, Cornering, Braking, Suspension;
        internal Reference(float acceleration, float cornering, float braking, float suspension)
        { Acceleration = acceleration; Cornering = cornering; Braking = braking; Suspension = suspension; }
    }
    private static Reference ReferenceFor(string id)
    {
        switch (id)
        {
            // M3 GTS factory 0-100 km/h (was the regular M3's 4.8 s).
            case "bmw": return new Reference(4.4f, 1.02f, 1.05f, 1f);
            case GarageVehicleCollection.E46Id: return new Reference(5.2f, 1.04f, 1.04f, 1.02f);
            case "bmw_m4_f82": return new Reference(4.3f, 1.06f, 1.10f, 1.04f);
            case "bmw_m4_g82": return new Reference(3.9f, 1.10f, 1.12f, 1.08f);
            case "bmw_m8_f92": return new Reference(3.3f, 1.09f, 1.12f, 1.08f);
            case "bmw_m5_f90": return new Reference(3.4f, 1.08f, 1.12f, 1.07f);
            case "nissan_skyline_rb26": return new Reference(5.2f, 1.04f, 1.05f, 1.05f);
            case "nissan_gtr_r35_nismo": return new Reference(3.0f, 1.18f, 1.16f, 1.12f);
            case "toyota_supra_a80": return new Reference(4.9f, 1.04f, 1.04f, 1.02f);
            // Mercedes-AMG: 0-100 km/h 3.2 s; handling values are game estimates.
            case MercedesAmgGt63Visuals.Id: return new Reference(3.2f, 1.10f, 1.12f, 1.08f);
            case "audi_r8_v10_gt": return new Reference(3.4f, 1.20f, 1.18f, 1.15f);
            case "c63_coupe": return new Reference(3.9f, 1.04f, 1.08f, 1.03f);
            case "bugatti_chiron": return new Reference(2.4f, 1.15f, 1.25f, 1.12f);
            case "porsche_911_turbo_s": return new Reference(2.7f, 1.20f, 1.19f, 1.12f);
            case "porsche_911_gt2_rs": return new Reference(2.8f, 1.28f, 1.25f, 1.16f);
            // Acceleration is Porsche's published figure; grip and braking
            // remain gameplay estimates until the vehicle has been driven.
            case "porsche_911_gt3_rs_992": return new Reference(3.2f, 1.30f, 1.27f, 1.19f);
            case "ferrari_laferrari": return new Reference(2.9f, 1.34f, 1.30f, 1.20f);
            case "lamborghini_svj": return new Reference(2.8f, 1.38f, 1.31f, 1.22f);
            default: throw new ArgumentException("No PI reference for vehicle", nameof(id));
        }
    }

    public static string ClassForPI(int pi)
    {
        pi = Mathf.Clamp(pi, 100, 999);
        return pi <= 500 ? "D" : pi <= 600 ? "C" : pi <= 700 ? "B" : pi <= 800 ? "A" :
            pi <= 900 ? "S1" : pi <= 998 ? "S2" : "X";
    }

    public static Build StockBuild(string id)
    {
        if (!NeonVehicleCalibration.TryForVehicle(id, out var stock))
            throw new ArgumentException("Unsupported PI vehicle ID", nameof(id));
        return new Build { Motor = new PowertrainSetup(id, 0), ComponentMotor = true,
            GearCount = stock.forwardRatios.Length, Drivetrain = stock.stockDrivetrain };
    }

    public static Build SavedBuild(string id)
    {
        if (NeonPrologueData.IsLoan(id)) return NeonPrologueData.LoanBuild();
        Build build = StockBuild(id);
        int[] levels = NeonTuningProfile.ReadSavedLevels(id);
        string key = WorkshopPrefix + id + NeonTuningProfile.PowertrainBaselineSuffix;
        int units = PlayerPrefs.GetInt(key, 0);
        build.ComponentMotor = PlayerPrefs.HasKey(key) && units >= 0 && units <= NeonTuningProfile.MaxPowertrainBaselineUnits;
        build.Motor = NeonTuningProfile.PowertrainFromLevels(id, levels, build.ComponentMotor, units,
            GarageVehicleCollection.SavedUsedCondition(id));
        build.LegacyEngine = Mathf.Clamp(PlayerPrefs.GetInt(LegacyPrefix + "Engine", 0), 0, 3);
        build.LegacyTransmission = Mathf.Clamp(PlayerPrefs.GetInt(LegacyPrefix + "Transmission", 0), 0, 3);
        build.LegacyTires = build.Motor.UsedConditionPermille > 0 ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(LegacyPrefix + "Tires", 0), 0, 3);
        build.GearCount = Mathf.Clamp(PlayerPrefs.GetInt(LegacyPrefix + "GearCount." + id, build.GearCount), 3, 9);
        SetChassis(build, levels);
        return build;
    }

    internal static void SetChassis(Build build, int[] levels)
    {
        build.RideHeight = levels[9]; build.Brakes = levels[20]; build.Suspension = levels[21];
        build.Tires = levels[22]; build.WeightReduction = levels[23];
        build.CatalogTireGripBonus = NeonTuningProfile.TireGripBonus(levels);
        build.CatalogTireLongitudinalGrip=NeonTuningProfile.TireLongitudinalGrip(levels,build.Motor.VehicleId);
        build.Drivetrain = (PrototypeCarController.DrivetrainMode)levels[NeonTuningProfile.DrivetrainCategory];
    }

    public static Rating Saved(string id) => Evaluate(SavedBuild(id));

    internal static bool TrySaved(string id, out Rating rating)
    {
        rating = default;
        if (!NeonVehicleCalibration.TryForVehicle(id, out _)) return false;
        rating = Saved(id);
        return true;
    }

    public static Rating Evaluate(Build build)
    {
        if (build == null) throw new ArgumentNullException(nameof(build));
        string id = build.Motor.VehicleId;
        if (!NeonVehicleCalibration.TryForVehicle(id, out var stock))
            throw new ArgumentException("Unsupported PI vehicle ID");
        Reference reference = ReferenceFor(id);
        PowertrainMetrics motor;
        if (build.ComponentMotor)
        {
            if (!NeonPowertrainModel.TryResolve(build.Motor, out motor))
                throw new ArgumentException("Invalid PI powertrain configuration");
        }
        else
        {
            // Exact historical arithmetic used by PrototypeCarController.
            float stage = .35f * Mathf.Clamp(build.LegacyEngine, 0, 3);
            stage += .12f * build.Motor.Engine + .08f * build.Motor.ForcedInduction +
                .05f * build.Motor.Ecu + .03f * build.Motor.Exhaust;
            float limit = stock.LegacySpeedLimit(build.LegacyTransmission, build.Motor.Transmission);
            motor = NeonPowertrainModel.Legacy(id, Mathf.Clamp(stage / .63f, 0f, 3f), limit);
        }
        float mass = stock.massKg * (1f - .05f * Mathf.Clamp(build.WeightReduction, 0, 3));
        float grip = Mathf.Clamp(1f + .1f * Mathf.Clamp(build.LegacyTires, 0, 3) +
            (build.CatalogTireGripBonus ?? .08f * Mathf.Clamp(build.Tires, 0, 3)), 1f, stock.maxRegularTyreGripMultiplier);
        float suspension = reference.Suspension * (1f + .035f * Mathf.Clamp(build.Suspension, 0, 3) +
            .008f * Mathf.Clamp(build.RideHeight, 0, 3));
        float cornering = reference.Cornering * grip * Mathf.Sqrt(suspension / reference.Suspension);
        // More brake torque helps only until the tyre-limited stopping budget.
        float longitudinalGrip=grip*build.CatalogTireLongitudinalGrip;
        float braking = reference.Braking * Mathf.Min(longitudinalGrip * 1.12f,
            (1f + .15f * Mathf.Clamp(build.Brakes, 0, 3)) * Mathf.Sqrt(stock.massKg / mass));
        bool awd = build.Drivetrain == PrototypeCarController.DrivetrainMode.Awd;
        float driveFactor = awd == (stock.stockDrivetrain == PrototypeCarController.DrivetrainMode.Awd) ? 1f : awd ? .90f : 1.14f;
        float powerRatio = (motor.PeakPowerKw / mass) / (stock.peakPowerKw / stock.massKg);
        float efficiencyRatio = motor.DrivetrainEfficiency / .86f; // stock efficiency since 2026-11-23
        float acceleration = Mathf.Max(1.65f, reference.Acceleration * driveFactor /
            (Mathf.Pow(powerRatio * efficiencyRatio, .65f) * Mathf.Pow(longitudinalGrip, .35f)));
        // Reachable speed: aero + rolling losses, gearing/redline and limiter.
        // Cosmetic wings are unsupported by existing physics and earn no bonus.
        float low = 0f, high = 200f;
        for (int i = 0; i < 24; i++)
        {
            float speed = (low + high) * .5f;
            float required = (.5f * motor.AirDensityKgPerM3 * motor.DragAreaM2 * speed * speed + motor.RollingResistanceN) * speed;
            if (required < motor.PeakPowerKw * 1000f * motor.DrivetrainEfficiency) low = speed; else high = speed;
        }
        int gears = Mathf.Clamp(build.GearCount, 3, 9);
        float geared = motor.RedlineRpm * 2f * Mathf.PI * motor.WheelRadiusM * 3.6f /
            (60f * motor.ForwardRatioFor(gears, gears) * motor.FinalDriveRatio);
        float top = Mathf.Min(low * 3.6f, Mathf.Min(geared, motor.ElectronicLimitKmh));
        // Logarithms provide diminishing returns. One shared scale, anchored at
        // E92 A 740; each car is rated from its own numbers, not a fixed class.
        float score = 740f + 85f * Mathf.Log((motor.PeakPowerKw / mass) / (309f / 1655f)) +
            18f * Mathf.Log((motor.PeakTorqueNm / mass) / (400f / 1655f)) +
            50f * Mathf.Log(4.8f / acceleration) + 44f * Mathf.Log(top / 260f) +
            78f * Mathf.Log(cornering / 1.02f) + 54f * Mathf.Log(braking / 1.05f) +
            18f * Mathf.Log(suspension) - 18f * Mathf.Log(motor.DragAreaM2 / (.42f / (.5f * 1.225f)));
        // Spread the upper end of the measured performance scale over S2/X.
        // The existing B, A and S1 scores stay on their original scale.
        if (score > S2Boundary)
            score = S2Boundary + (score - S2Boundary) * ((999f - S2Boundary) / (EliteRaceBuildScore - S2Boundary));
        int pi = Mathf.Clamp(Mathf.RoundToInt(score), 100, 999);
        return new Rating(pi, motor, mass, acceleration, top, grip, cornering, braking, suspension);
    }
}
