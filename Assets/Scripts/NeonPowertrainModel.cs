using System;

// Serializable installation data, not a second save system. All component
// levels are validated together before any powertrain metrics are published.
[Serializable]
public struct PowertrainSetup
{
    public string VehicleId;
    public int Engine, ForcedInduction, Supercharger, Ecu, Exhaust, Intake, FuelSystem, Intercooler, Internals, Cooling, Transmission;
    public int CylinderHead, Camshaft, Ignition;
    public int CatalogBlock, CatalogCam, CatalogInduction, Clutch, IntakeManifold, Electrical, Headers;
    // Explicit selections, including Serie. Derived from existing save slots;
    // an unselected old slot must remain distinguishable from a stock replacement.
    public int CatalogEngineMask;
    public float InheritedTorqueNm, InheritedPowerKw;
    public bool PreserveLegacyBudget;
    public float LegacyBaselineStage;
    internal int UsedConditionPermille;

    public PowertrainSetup(string vehicleId, int uniformLevel)
    {
        VehicleId = vehicleId;
        Engine = ForcedInduction = Ecu = Exhaust = Intake = FuelSystem = Intercooler = Internals = Cooling = Transmission = uniformLevel;
        Supercharger = 0;
        CylinderHead = Camshaft = Ignition = 0;
        CatalogBlock = CatalogCam = CatalogInduction = Clutch = IntakeManifold = Electrical = Headers = 0;
        CatalogEngineMask = 0;
        InheritedTorqueNm = InheritedPowerKw = 0f;
        PreserveLegacyBudget = false; LegacyBaselineStage = 0f;
        UsedConditionPermille = 0;
    }
}

// Immutable numerical result. Retain this instance until the installation changes;
// querying torque or a ratio allocates nothing and does not alter vehicle state.
public sealed class PowertrainMetrics
{
    public string VehicleId { get; }
    public bool IsLegacy { get; }
    public float RequestedEngineStage { get; }
    public float EffectiveEngineStage { get; }
    public float PeakTorqueNm { get; }
    public float PeakPowerKw { get; }
    public float PeakPowerPS => PeakPowerKw / NeonPowertrainModel.PsToKw;
    public float RedlineRpm { get; }
    public float FinalDriveRatio { get; }
    public float DragAreaM2 { get; }
    public float ElectronicLimitKmh { get; }
    public bool UsesForcedInduction { get; }
    public bool PreserveLegacyBudget { get; }
    public bool HasLegacyBaseline => PreserveLegacyBudget;
    public float LegacyBaselineStage { get; }
    public float StockMassKg { get; }
    public float WheelRadiusM { get; }
    // The final gearbox tier includes the racing driveline loss calibration.
    // These are game parameters, not certified aftermarket efficiency figures.
    public bool UsesEliteTransmission => !IsLegacy && transmissionLevel == 4f;
    // Stock 0.86 (was 0.82 until 2026-11-23; measured 0-100 times of most cars
    // were 13-28 % above their factory figures).
    public float DrivetrainEfficiency => UsesEliteTransmission ? .92f : .86f;
    // The authored 0.25 N m s on each wheel was an additional ~27 kW loss
    // at 200 km/h (0.34 m tyre), on top of gearbox efficiency, 150 N rolling
    // resistance and aerodynamic drag. Treat bearing damping as a small,
    // positive loss at every tier. Gearbox upgrades improve it progressively;
    // Elite retains its existing 0.025 native coefficient. This calibration
    // is shared by the runtime and the explicitly theoretical menu estimate.
    public float WheelDampingRateMultiplier => .20f - .025f * transmissionLevel;
    public float ShiftDurationSeconds { get; }
    public float AirDensityKgPerM3 => 1.225f;
    public float RollingResistanceN => 150f;

    private readonly float torqueBudgetNm, powerBudgetKw;
    private readonly float legacyTorqueBudgetNm, legacyPowerBudgetKw;
    private readonly NeonPowertrainModel.CurveShape legacyShape;
    private readonly float[] stockRatios;
    private readonly float transmissionLevel, topRatioFactor;
    private readonly float outputScale;
    private readonly NeonPowertrainModel.CurveShape shape;

    internal PowertrainMetrics(string id, NeonVehicleCalibration profile, bool legacy,
        float requestedStage, float effectiveStage, float torqueNm, float powerKw,
        int transmission, float electronicLimit, bool forcedInduction, NeonPowertrainModel.CurveShape curveShape,
        bool preserveLegacy = false, float legacyBaselineStage = 0f, float clutchSeconds = 0f, float outputScale = 1f)
    {
        VehicleId = id; IsLegacy = legacy;
        RequestedEngineStage = requestedStage; EffectiveEngineStage = effectiveStage;
        RedlineRpm = curveShape.Redline; FinalDriveRatio = profile.finalDrive;
        StockMassKg = profile.massKg; WheelRadiusM = profile.geometry.wheelRadius;
        DragAreaM2 = NeonVehicleCalibration.DragAreaForVehicle(id);
        ElectronicLimitKmh = electronicLimit; UsesForcedInduction = forcedInduction;
        PreserveLegacyBudget = preserveLegacy; LegacyBaselineStage = preserveLegacy ? legacyBaselineStage : 0f;
        legacyShape = NeonPowertrainModel.StockShape(profile);
        legacyTorqueBudgetNm = preserveLegacy ? profile.TorqueAtStage(legacyBaselineStage) : 0f;
        legacyPowerBudgetKw = preserveLegacy ? profile.PowerAtStage(legacyBaselineStage) : 0f;
        torqueBudgetNm = torqueNm; powerBudgetKw = powerKw; shape = curveShape;
        stockRatios = (float[])profile.forwardRatios.Clone();
        transmissionLevel = transmission;
        // Gearbox tiers shorten the stock interruption by 12.5 % each (the
        // historical .0275 s on a .22 s manual). A workshop clutch sets its own
        // pause, but never makes a quicker factory gearbox (DCT/automatic) slower.
        float stockShift = NeonVehicleCalibration.StockShiftSeconds(id);
        float tieredShift = stockShift * (1f - .125f * transmissionLevel);
        ShiftDurationSeconds = clutchSeconds > 0f ? (stockShift < .22f ? Math.Min(clutchSeconds, tieredShift) : clutchSeconds) : tieredShift;
        // Each tier progresses towards this vehicle's own high-speed ratio.
        // First gear stays unchanged; no common 380/400 km/h gearing target.
        topRatioFactor = profile.eliteTopGearRatio / stockRatios[stockRatios.Length - 1];
        NeonPowertrainModel.EvaluateCurvePeaks(shape, torqueBudgetNm, powerBudgetKw, out float peakTorque, out float peakPower);
        if (preserveLegacy)
        {
            // The envelope is max, never an additive second engine budget. Its
            // maxima are the maxima of the two individually evaluated curves.
            NeonPowertrainModel.EvaluateCurvePeaks(legacyShape, legacyTorqueBudgetNm, legacyPowerBudgetKw,
                out float inheritedTorque, out float inheritedPower);
            peakTorque = Math.Max(peakTorque, inheritedTorque);
            peakPower = Math.Max(peakPower, inheritedPower);
        }
        this.outputScale = outputScale;
        PeakTorqueNm = peakTorque * outputScale; PeakPowerKw = peakPower * outputScale;
    }

    public float TorqueNmAtRpm(float rpm)
    {
        if (float.IsNaN(rpm) || float.IsInfinity(rpm)) throw new ArgumentOutOfRangeException(nameof(rpm));
        float component = NeonPowertrainModel.CurveTorqueNm(shape, rpm, torqueBudgetNm, powerBudgetKw);
        return outputScale * (PreserveLegacyBudget ? Math.Max(component,
            NeonPowertrainModel.CurveTorqueNm(legacyShape, rpm, legacyTorqueBudgetNm, legacyPowerBudgetKw)) : component);
    }

    public float ForwardRatioFor(int gear, int gearCount)
    {
        if (gearCount < 3 || gearCount > 9) throw new ArgumentOutOfRangeException(nameof(gearCount));
        if (gear < 1 || gear > gearCount) throw new ArgumentOutOfRangeException(nameof(gear));
        // Preserve the legacy geometric resampling and float intermediates.
        float position = (gear - 1f) * (stockRatios.Length - 1) / (gearCount - 1f);
        int lower = (int)Math.Floor(position), upper = Math.Min(lower + 1, stockRatios.Length - 1);
        float ratio = (float)Math.Exp(NeonPowertrainModel.Lerp((float)Math.Log(stockRatios[lower]),
            (float)Math.Log(stockRatios[upper]), position - lower));
        if (IsLegacy || transmissionLevel == 0f || gear == 1) return ratio;
        float fraction = (gear - 1f) / (gearCount - 1f);
        float tier = transmissionLevel / 4f;
        float blend = tier * fraction * fraction;
        // A closer middle gear keeps more revs after an upshift, including
        // on vehicles whose longest gear already suits the speed ceiling.
        float closeRatio = gear == gearCount ? 1f : 1f + .07f * tier * (float)Math.Sin(Math.PI * fraction);
        return ratio * closeRatio * NeonPowertrainModel.Lerp(1f, topRatioFactor, blend);
    }
}

internal static class NeonPowertrainModel
{
    internal const float PsToKw = .73549875f;
    internal const float FloatPi = (float)Math.PI;
    private const float RadiansPerRpm = 2f * FloatPi / 60f;
    private const float IdleRpm = 850f;

    internal readonly struct CurveShape
    {
        internal readonly float PeakFrom, PeakUntil, PowerFrom, PowerUntil, Redline;
        internal CurveShape(float peakFrom, float peakUntil, float powerFrom, float powerUntil, float redline)
        { PeakFrom = peakFrom; PeakUntil = peakUntil; PowerFrom = powerFrom; PowerUntil = powerUntil; Redline = redline; }
    }

    internal static bool TryResolve(PowertrainSetup setup, out PowertrainMetrics metrics)
    {
        metrics = null;
        if (!NeonVehicleCalibration.TryForVehicle(setup.VehicleId, out NeonVehicleCalibration profile) ||
            !Level(setup.Engine) || !Level(setup.ForcedInduction) || !Level(setup.Ecu) || !Level(setup.Exhaust) ||
            !Level(setup.Intake) || !Level(setup.FuelSystem) || !Level(setup.Intercooler) ||
            !Level(setup.Internals) || !Level(setup.Cooling) || !Level(setup.Transmission) ||
            !Level(setup.CylinderHead) || !Level(setup.Camshaft) || !Level(setup.Ignition) ||
            !Level(setup.IntakeManifold) || !Level(setup.Electrical) || !Level(setup.Headers) ||
            !ValidPart(NeonWorkshopCatalog.Block, setup.CatalogBlock) || !ValidPart(NeonWorkshopCatalog.Cam, setup.CatalogCam) ||
            !ValidPart(NeonWorkshopCatalog.Induction, setup.CatalogInduction) || !ValidPart(NeonWorkshopCatalog.Clutch, setup.Clutch) ||
            setup.Supercharger < 0 || setup.Supercharger > 3 || (setup.Supercharger > 0 && setup.ForcedInduction > 0) ||
            !Finite(setup.LegacyBaselineStage) || setup.LegacyBaselineStage < 0f || setup.LegacyBaselineStage > 3f ||
            (!setup.PreserveLegacyBudget && setup.LegacyBaselineStage != 0f) ||
            setup.CatalogEngineMask < 0 || setup.CatalogEngineMask >= (1 << 13) ||
            !Finite(setup.InheritedTorqueNm) || setup.InheritedTorqueNm < 0f ||
            !Finite(setup.InheritedPowerKw) || setup.InheritedPowerKw < 0f ||
            (setup.UsedConditionPermille != 0 && (setup.UsedConditionPermille < NeonUsedCarMarket.MinimumCondition ||
                setup.UsedConditionPermille > NeonUsedCarMarket.MaximumCondition))) return false;
        // Integer percentage weights make uniform installations exactly 0..4,
        // rather than letting accumulated float error lower an anchor stage.
        int induction = InductionStage(setup);
        float block = setup.CatalogBlock > 0 ? NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Block, setup.CatalogBlock).Calibration : setup.Engine;
        float cam = setup.CatalogCam > 0 ? NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Cam, setup.CatalogCam).Calibration : setup.Camshaft;
        float turboResponse = setup.CatalogInduction > 0 && setup.ForcedInduction > 0
            ? NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Induction, setup.CatalogInduction).Calibration : 0f;
        float requested = (35 * block + 25 * induction + 10 * setup.Ecu +
            5 * (setup.Exhaust + setup.Intake + setup.FuelSystem + setup.Intercooler + setup.Internals + setup.Cooling)) / 100f;
        requested = Math.Min(4f, requested + (6 * setup.CylinderHead + 7 * cam + 4 * setup.Ignition +
            5 * setup.IntakeManifold + 3 * setup.Electrical + 6 * setup.Headers) / 100f);
        float effective = Math.Min(requested, Math.Min(setup.FuelSystem + .5f,
            Math.Min(setup.Internals + .5f, Math.Min(setup.Cooling + .75f, induction + .5f))));
        if (!profile.usesForcedInduction && induction == 0) effective = Math.Min(effective, .45f);
        bool catalogMotor = setup.CatalogEngineMask != 0;
        float torque = profile.ComponentTorqueAtStage(effective), power = profile.ComponentPowerAtStage(effective);
        if (catalogMotor)
        {
            // Neon District balance, not NFS performance figures. Every engine
            // slot owns a finite share of the vehicle's existing 0..4 envelope.
            // No minimum across unrelated support parts, and no clipping an
            // oversized sum that makes later upgrades silently ineffective.
            requested = effective = CatalogEngineStage(setup, profile, block, cam, induction, out torque, out power);
        }
        float redline=profile.redlineRpm;
        CurveShape shape = StockShape(profile);
        if (effective > 0f)
        {
            // Both requested peaks must fit under the same crankshaft curve.
            // Raising power never exceeds the declared torque ceiling. The
            // turbo reaches that ceiling later. A crank-driven compressor
            // makes its extra torque available earlier in the same rev range.
            float powerFrom = Math.Max(profile.powerFromRpm + 45f * cam - 30f * setup.CylinderHead + 20f * setup.Headers,
                power * 1000f / (torque * RadiansPerRpm));
            powerFrom = Math.Min(powerFrom, redline - 1f);
            float powerUntil = Math.Min(redline,
                Math.Max(profile.powerUntilRpm + 80f * cam + 45f * setup.CylinderHead + 28f * setup.IntakeManifold + 30f * turboResponse, powerFrom));
            float peakFrom = profile.peakFromRpm;
            if (setup.Supercharger > 0)
                peakFrom = Math.Max(1050f, peakFrom - 450f - 175f * (setup.CatalogInduction > 0 ? induction : setup.Supercharger));
            else if (setup.ForcedInduction > 0)
                peakFrom = Math.Min(powerFrom - 150f, peakFrom + 200f + 115f * setup.ForcedInduction + 52f * turboResponse);
            peakFrom = Math.Max(1000f, Math.Min(powerFrom - 100f,
                peakFrom + 80f * cam - 80f * setup.Ignition - 30f * setup.Electrical));
            float peakUntil = Math.Max(peakFrom, Math.Min(profile.peakUntilRpm + 65f * setup.CylinderHead, powerFrom));
            shape = new CurveShape(peakFrom, peakUntil,
                powerFrom, powerUntil, redline);
        }
        // A stronger motor can use more of the vehicle's speed range with the
        // existing gears. A gearbox upgrade still changes the physical ratios
        // and can open up the rest of that range up to the vehicle's own ceiling.
        float speedProgress = Math.Max(setup.Transmission, effective);
        float speedLimit = Lerp(profile.topSpeedKmh, profile.eliteTopSpeedKmh, speedProgress / 4f);
        metrics = new PowertrainMetrics(setup.VehicleId, profile, false, requested, effective, torque, power,
            setup.Transmission, speedLimit,
            profile.usesForcedInduction || induction > 0, shape,
            setup.PreserveLegacyBudget && !catalogMotor, catalogMotor ? 0f : setup.LegacyBaselineStage,
            NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Clutch, setup.Clutch).Calibration, UsedOutputScale(setup, induction));
        return true;
    }

    private static float UsedOutputScale(PowertrainSetup s, int induction)
    {
        if (s.UsedConditionPermille == 0) return 1f;
        // The strongest installed engine upgrade recovers a quarter of the
        // lost output per stage. Elite restores the normal performance envelope.
        float stage = Math.Max(s.Engine, induction);
        stage = Math.Max(stage, Math.Max(s.Ecu, Math.Max(s.Exhaust, s.Intake)));
        stage = Math.Max(stage, Math.Max(s.FuelSystem, Math.Max(s.Intercooler, s.Internals)));
        stage = Math.Max(stage, Math.Max(s.Cooling, Math.Max(s.CylinderHead, s.Camshaft)));
        stage = Math.Max(stage, Math.Max(s.Ignition, Math.Max(s.IntakeManifold, Math.Max(s.Electrical, s.Headers))));
        stage = Math.Max(stage, NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Block, s.CatalogBlock).Stage);
        stage = Math.Max(stage, NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Cam, s.CatalogCam).Stage);
        return Lerp(s.UsedConditionPermille / 1000f, 1f, stage / 4f);
    }

    private static float CatalogEngineStage(PowertrainSetup s, NeonVehicleCalibration profile, float block, float cam, int induction,
        out float torque, out float power)
    {
        float boost = induction;
        if (s.CatalogInduction > 0 && s.ForcedInduction > 0 && induction > 1)
        {
            // A..C / A..E / A..G have distinct throughput as well as response.
            float letter = NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Induction, s.CatalogInduction).Calibration;
            int letters = 2 * induction - 1;
            boost = induction - .75f + .75f * letter / (letters - 1);
        }
        float inheritedTorque = Clamp(s.InheritedTorqueNm, profile.ComponentTorqueAtStage(0f), profile.ComponentTorqueAtStage(4f));
        float inheritedPower = Clamp(s.InheritedPowerKw, profile.ComponentPowerAtStage(0f), profile.ComponentPowerAtStage(4f));
        float totalTorque = inheritedTorque, totalPower = inheritedPower;
        float inheritedProgress = Math.Max(InverseLerp(profile.ComponentTorqueAtStage(0f), profile.ComponentTorqueAtStage(4f), inheritedTorque),
            InverseLerp(profile.ComponentPowerAtStage(0f), profile.ComponentPowerAtStage(4f), inheritedPower));
        float stage = 4f * inheritedProgress;
        void Replace(int item, float weight, float selectedStage)
        {
            if ((s.CatalogEngineMask & (1 << (item - NeonWorkshopCatalog.First))) == 0) return;
            selectedStage = Clamp(selectedStage, 0f, 4f);
            totalTorque += weight * (profile.ComponentTorqueAtStage(selectedStage) - inheritedTorque);
            totalPower += weight * (profile.ComponentPowerAtStage(selectedStage) - inheritedPower);
            stage += weight * (selectedStage - 4f * inheritedProgress);
        }
        // Existing, unchanged legacy output occupies only the shares whose
        // parts have not been explicitly replaced. Serie releases its share.
        Replace(NeonWorkshopCatalog.Block, .24f, block);
        Replace(NeonWorkshopCatalog.Induction, .20f, boost);
        Replace(NeonWorkshopCatalog.Ecu, .07f, s.Ecu);
        Replace(NeonWorkshopCatalog.Air, .03f, s.Intake);
        Replace(NeonWorkshopCatalog.Cooling, .04f, s.Intercooler);
        Replace(NeonWorkshopCatalog.Fuel, .06f, s.FuelSystem);
        Replace(NeonWorkshopCatalog.Electric, .03f, s.Electrical * 2f);
        Replace(NeonWorkshopCatalog.Ignition, .05f, s.Ignition);
        Replace(NeonWorkshopCatalog.Intake, .05f, s.IntakeManifold * 4f / 3f);
        Replace(NeonWorkshopCatalog.Cam, .07f, cam);
        Replace(NeonWorkshopCatalog.Head, .06f, s.CylinderHead);
        Replace(NeonWorkshopCatalog.Headers, .05f, s.Headers);
        Replace(NeonWorkshopCatalog.Exhaust, .05f, s.Exhaust);
        torque = Clamp(totalTorque, profile.ComponentTorqueAtStage(0f), profile.ComponentTorqueAtStage(4f));
        power = Clamp(totalPower, profile.ComponentPowerAtStage(0f), profile.ComponentPowerAtStage(4f));
        return Clamp(stage, 0f, 4f);
    }

    // Call once on the saved old build BEFORE applying its first component edit.
    // Reapplying to an already migrated installation cannot ratchet its baseline.
    internal static PowertrainSetup MigrateLegacy(PowertrainSetup savedSetup, int legacyEngineUpgradeLevel)
    {
        if (legacyEngineUpgradeLevel < 0 || legacyEngineUpgradeLevel > 3)
            throw new ArgumentOutOfRangeException(nameof(legacyEngineUpgradeLevel));
        if (!TryResolve(savedSetup, out _)) throw new ArgumentException("Invalid saved powertrain setup", nameof(savedSetup));
        if (savedSetup.PreserveLegacyBudget) return savedSetup;
        if (savedSetup.Engine > 3 || savedSetup.ForcedInduction > 3 || savedSetup.Ecu > 3 ||
            savedSetup.Exhaust > 3 || savedSetup.Transmission > 3 || savedSetup.Intake != 0 || savedSetup.FuelSystem != 0 ||
            savedSetup.Supercharger != 0 || savedSetup.CylinderHead != 0 || savedSetup.Camshaft != 0 || savedSetup.Ignition != 0 ||
            savedSetup.Intercooler != 0 || savedSetup.Internals != 0 || savedSetup.Cooling != 0)
            throw new ArgumentException("Migration requires the saved legacy build with new engine parts at zero", nameof(savedSetup));
        savedSetup.LegacyBaselineStage = LegacyStageFromParts(savedSetup, legacyEngineUpgradeLevel);
        savedSetup.PreserveLegacyBudget = true;
        return savedSetup;
    }

    // Preserve the original short return-method calculation and its operand
    // grouping, independently of the migration's validation/allocation path.
    internal static int InductionStage(PowertrainSetup setup) => setup.CatalogInduction > 0
        ? NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Induction, setup.CatalogInduction).Stage
        : setup.Supercharger == 3 ? 4 : setup.Supercharger > 0 ? setup.Supercharger : setup.ForcedInduction;

    private static bool ValidPart(int item, int selected) => selected >= 0 && selected <= NeonWorkshopCatalog.Get(item).Variants.Length;

    private static float LegacyStageFromParts(PowertrainSetup s, int global)
    {
        float stage = .35f * global;
        stage += .12f * s.Engine + .08f * s.ForcedInduction + .05f * s.Ecu + .03f * s.Exhaust;
        return UnityEngine.Mathf.Clamp(stage / .63f, 0f, 3f);
    }

    internal static PowertrainMetrics Legacy(string vehicleId, float legacyStage)
    {
        NeonVehicleCalibration profile = RequireProfile(vehicleId);
        return BuildLegacy(vehicleId, profile, legacyStage, profile.topSpeedKmh);
    }

    internal static PowertrainMetrics Legacy(string vehicleId, float legacyStage, float electronicLimitKmh)
    {
        return BuildLegacy(vehicleId, RequireProfile(vehicleId), legacyStage, electronicLimitKmh);
    }

    private static PowertrainMetrics BuildLegacy(string id, NeonVehicleCalibration profile, float stage, float electronicLimit)
    {
        if (!Finite(stage) || stage < 0f || stage > 3f) throw new ArgumentOutOfRangeException(nameof(stage));
        if (!Finite(electronicLimit) || electronicLimit < 0f) throw new ArgumentOutOfRangeException(nameof(electronicLimit));
        return new PowertrainMetrics(id, profile, true, stage, stage, profile.TorqueAtStage(stage),
            profile.PowerAtStage(stage), 0, electronicLimit, profile.usesForcedInduction, StockShape(profile));
    }

    private static NeonVehicleCalibration RequireProfile(string id)
    {
        if (!NeonVehicleCalibration.TryForVehicle(id, out NeonVehicleCalibration profile))
            throw new ArgumentException("Unsupported powertrain vehicle ID", nameof(id));
        return profile;
    }

    private static bool Level(int value) => value >= 0 && value <= 4;
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    internal static CurveShape StockShape(NeonVehicleCalibration profile) => new CurveShape(
        profile.peakFromRpm, profile.peakUntilRpm, profile.powerFromRpm, profile.powerUntilRpm, profile.redlineRpm);

    internal static float LegacyCurveTorqueNm(NeonVehicleCalibration profile, float rpm, float peakNm, float peakKw)
    {
        if (profile == null) throw new ArgumentNullException(nameof(profile));
        return CurveTorqueNm(StockShape(profile), rpm, peakNm, peakKw);
    }

    // Exact arithmetic/branches of the R4 controller curve, using its float PI
    // and the same clamped Lerp/InverseLerp. Only the shape data is parameterized.
    internal static float CurveTorqueNm(CurveShape shape, float rpm, float peakNm, float peakKw)
    {
        float peakFrom = shape.PeakFrom, peakUntil = shape.PeakUntil;
        float powerFrom = shape.PowerFrom, powerUntil = shape.PowerUntil;
        rpm = Clamp(rpm, 0f, shape.Redline);
        if (rpm <= 0f) return 0f;
        float idleNm = peakNm * .5f;
        float torque;
        if (rpm < IdleRpm) torque = idleNm * (rpm / IdleRpm);
        else if (rpm < peakFrom) torque = Lerp(idleNm, peakNm, InverseLerp(IdleRpm, peakFrom, rpm));
        else if (rpm <= peakUntil) torque = peakNm;
        else if (rpm < powerFrom)
        {
            float atPowerFrom = peakKw * 1000f / (powerFrom * RadiansPerRpm);
            torque = Lerp(peakNm, atPowerFrom, InverseLerp(peakUntil, powerFrom, rpm));
        }
        else
        {
            float power = peakKw * 1000f;
            if (rpm > powerUntil && shape.Redline > powerUntil)
                power *= Lerp(1f, .9f, InverseLerp(powerUntil, shape.Redline, rpm));
            torque = power / (rpm * RadiansPerRpm);
        }
        float powerCapTorque = peakKw * 1000f / (rpm * RadiansPerRpm);
        return Math.Min(Math.Max(0f, torque), Math.Min(peakNm, powerCapTorque));
    }

    internal static void EvaluateCurvePeaks(CurveShape shape, float peakNm, float peakKw, out float torqueNm, out float powerKw)
    {
        // Piecewise linear torque and piecewise linear power have extrema at
        // their boundaries; the torque-ramp power quadratic also has a vertex.
        // Include cap intersections instead of reporting unattained anchor labels.
        float capRpm = peakKw * 1000f / (peakNm * RadiansPerRpm);
        float rampEndTorque = peakKw * 1000f / (shape.PowerFrom * RadiansPerRpm);
        float rampSpan = shape.PowerFrom - shape.PeakUntil;
        float slope = rampSpan > 0f ? (rampEndTorque - peakNm) / rampSpan : 0f;
        float intercept = peakNm - slope * shape.PeakUntil;
        float vertex = slope < 0f ? -intercept / (2f * slope) : shape.PowerFrom;
        float[] candidates = { 0f, IdleRpm, shape.PeakFrom, shape.PeakUntil, shape.PowerFrom,
            shape.PowerUntil, shape.Redline, capRpm, Clamp(vertex, shape.PeakUntil, shape.PowerFrom) };
        torqueNm = powerKw = 0f;
        foreach (float candidate in candidates)
        {
            float rpm = Clamp(candidate, 0f, shape.Redline);
            float torque = CurveTorqueNm(shape, rpm, peakNm, peakKw);
            torqueNm = Math.Max(torqueNm, torque);
            powerKw = Math.Max(powerKw, torque * (rpm * RadiansPerRpm) / 1000f);
        }
    }

    private static float Clamp(float value, float min, float max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
    internal static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);
    private static float InverseLerp(float a, float b, float value) => a != b ? Clamp((value - a) / (b - a), 0f, 1f) : 0f;
}
