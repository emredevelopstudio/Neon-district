using System.Collections.Generic;

// Stock/game-calibration data only. Runtime systems continue to use the shared
// WheelCollider controller; no vehicle-specific force implementation belongs here.
// Geometry is approximate imported-model geometry, not a factory measurement.
// C63 final drive remains an approximation; actual configured variant unconfirmed.
internal sealed class NeonVehicleCalibration
{
    // Explicit road-load and brake-system game estimates. Not manufacturer
    // wind-tunnel or tyre measurements. Kept identical across power stages
    // and handling modes; body downforce/DRS remains a separate existing path.
    internal static float DragAreaForVehicle(string id)
    {
        switch(id) {
            case "bmw": return .67f;
            case GarageVehicleCollection.E46Id: return .68f;
            case "bmw_m4_f82": return .76f;
            case "bmw_m4_g82": return .70f; // was .79 (reached 280 of 290 km/h)
            case "bmw_m5_f90": return .75f;
            case "bmw_m8_f92": return .77f;
            case "c63_coupe": return .78f;
            case "nissan_skyline_rb26": return .74f;
            case "nissan_gtr_r35_nismo": return .72f;
            case "toyota_supra_a80": return .62f;
            case "porsche_911_turbo_s": return .60f; // was .69 (315 of 330 km/h)
            case "porsche_911_gt2_rs": return .66f; // was .76 (326 of 340 km/h)
            case "porsche_911_gt3_rs_992": return .82f;
            case "audi_r8_v10_gt": return .73f;
            case "lamborghini_svj": return .74f; // was .79 (342 of 350 km/h)
            case "ferrari_laferrari": return .72f;
            case MercedesAmgGt63Visuals.Id: return .74f;
            case "bugatti_chiron": return .81f;
            default: return .72f;
        }
    }
    // Stock torque interruption per upshift in seconds, by factory gearbox
    // type (2026-11-23). Manual gearboxes keep the historical 0.22 s that the
    // manual cars' factory 0-100 times were matched with. Dual-clutch boxes
    // hand over almost without interruption, torque-converter/MCT automatics
    // cut torque briefly. Game calibration, not measured shift times.
    internal static float StockShiftSeconds(string id)
    {
        switch(id) {
            case "porsche_911_turbo_s": case "porsche_911_gt2_rs": case "porsche_911_gt3_rs_992":
            case "audi_r8_v10_gt": case "ferrari_laferrari": case "nissan_gtr_r35_nismo":
                return .06f;
            case "bmw_m4_g82": case "bmw_m5_f90": case "bmw_m8_f92":
            case "c63_coupe": case MercedesAmgGt63Visuals.Id: case "lamborghini_svj":
                return .10f;
            // Chiron: 7-speed DSG; with faster pauses it beat its factory
            // 0-100/0-200 (2.4/6.1 s) by ~10 %.
            case "bugatti_chiron":
                return .16f;
            default: return .22f;
        }
    }
    internal static float BrakeReferenceG(string id)
    {
        switch(id) {
            case "bmw": return 1.08f;
            case GarageVehicleCollection.E46Id: return 1.04f;
            case "bmw_m4_f82": return 1.12f;
            case "bmw_m4_g82": return 1.15f;
            case "nissan_skyline_rb26": return 1.02f;
            case "toyota_supra_a80": return 1.03f;
            case "audi_r8_v10_gt": return 1.18f;
            case "porsche_911_gt2_rs": return 1.22f;
            case "porsche_911_gt3_rs_992": return 1.25f;
            case "lamborghini_svj": return 1.23f;
            case "ferrari_laferrari": return 1.23f;
            case MercedesAmgGt63Visuals.Id: return 1.13f;
            case "bugatti_chiron": return 1.22f;
            default: return 1.12f;
        }
    }
    internal readonly PrototypeCarController.VehiclePhysicsProfile geometry;
    internal readonly float[] forwardRatios;
    internal readonly float topSpeedKmh, massKg, finalDrive, reverseRatio, redlineRpm;
    // Per-model gearbox endpoints and speed ceilings are game balance values.
    // A raised ECU ceiling never supplies power or clamps body velocity.
    internal readonly float eliteTopSpeedKmh;
    internal readonly float eliteTopGearRatio;
    // Rotating crank/flywheel inertia and neutral ECU torque budget are game
    // calibration, not measured factory specifications. Units: kg m² and N m.
    internal readonly float engineInertiaKgM2, neutralTorqueBudgetNm;
    internal readonly float peakTorqueNm, peakPowerKw, peakFromRpm, peakUntilRpm, powerFromRpm, powerUntilRpm;
    internal readonly float absMinimumFactor, longitudinalGripScale;
    // WheelCollider curve coordinates, not road-normalized slip percentages.
    internal readonly float longitudinalPeakSlip, longitudinalSlideSlip;
    // Game calibration, not a factory value. Force height is metres above the resting wheel base.
    internal readonly float forceApplicationHeightM, frontAntiRollNPerM, rearAntiRollNPerM;
    internal readonly bool lowSpeedTractionCompensation;
    // Bounded game tuning, not claims about certified aftermarket parts.
    private readonly float[] torqueStagesNm, powerStagesKw;
    private readonly float[] componentTorqueStagesNm, componentPowerStagesKw;
    internal readonly bool usesForcedInduction;
    internal readonly float nitroExtraTorqueNm;
    // Total regular tyre-upgrade budget across both existing menus. This is a
    // dimensionless game calibration, not an asserted road friction coefficient.
    internal readonly float maxRegularTyreGripMultiplier;
    internal readonly float eliteGripTyreLongitudinalScale;
    // Steering game calibration in degrees/seconds; not factory rack data.
    internal readonly float steeringSlipReserveDeg, digitalSteeringLockSeconds;
    internal readonly float arcadeSteeringSlipReserveDeg, arcadeCombinedBrakeScale;
    internal readonly float normalFrontSideGripScale, lowSpeedFrontSideGripScale;
    internal readonly float highSpeedSidePeakSlipScale, highSpeedSideSlideSlipScale, arcadeHighSpeedSteeringScale;
    // Chassis/tyre/aero game calibrations; these are not measured factory data.
    internal readonly float steeringLateralReferenceG, aeroDownforceAt200KmhN, aeroFrontFraction;
    // Empirical sliding-tyre lateral capacity beyond the longitudinal peak.
    internal readonly float longitudinalSlideLateralFloor;
    internal readonly float rwdCombinedForwardGripFloor;
    internal readonly float rwdSlidingForwardGripFloor, rwdSlidingSlipAngleDeg;
    internal readonly float arcadeRearSlideGrip;
    // Lateral tyre curve in WheelCollider slip units (about the tangent of
    // the slip angle). The scene wheels carry Unity's default curve, whose
    // peak at 0.2 (about 11.5 degrees) made every car build cornering force
    // late and settle slowly. Game calibration per tyre class, not a tyre test.
    internal readonly float lateralPeakSlip, lateralSlideSlip;
    internal readonly float rwdCombinedSlipAngleDeg;
    internal readonly bool loadAwareCombinedBraking;
    // Existing four scene variants are RWD. AWD is a player conversion, not
    // a claim that an uncertain vehicle variant had factory all-wheel drive.
    internal readonly PrototypeCarController.DrivetrainMode stockDrivetrain;
    internal readonly float awdFrontFraction;
    // Limited-slip differential game calibration in wheel Nm and N m s/rad.
    internal readonly float frontDifferentialPreloadNm, rearDifferentialPreloadNm;
    internal readonly float differentialPowerLock, differentialCoastLock, differentialDampingNms;
    internal float TorqueAtStage(float stage) => AtStage(torqueStagesNm, stage);
    internal float PowerAtStage(float stage) => AtStage(powerStagesKw, stage);
    internal float ComponentTorqueAtStage(float stage) => AtStage(componentTorqueStagesNm, stage);
    internal float ComponentPowerAtStage(float stage) => AtStage(componentPowerStagesKw, stage);
    private static float AtStage(float[] values, float stage)
    {
        stage = UnityEngine.Mathf.Clamp(stage, 0f, values.Length - 1f);
        int lower = UnityEngine.Mathf.FloorToInt(stage);
        return UnityEngine.Mathf.Lerp(values[lower], values[UnityEngine.Mathf.Min(values.Length - 1, lower + 1)], stage - lower);
    }

    private NeonVehicleCalibration(PrototypeCarController.VehiclePhysicsProfile geometry, float[] ratios,
        float topSpeed, float mass, float finalDrive, float reverse, float redline,
        float torque, float power, float torqueFrom, float torqueUntil, float powerFrom, float powerUntil, float absMinimum,
        float longitudinalGrip = 1f, bool lowSpeedTraction = true, float forceHeightM = .08f,
        float frontAntiRoll = 7000f, float rearAntiRoll = 5500f, float peakSlip = .22f, float slideSlip = .5f,
        float[] tunedTorqueNm = null, float[] tunedPowerKw = null, float nitroExtraNm = 180f, float maxTyreGrip = 1.35f,
        float steeringReserveDeg = 3.2f, float steeringLockSeconds = .22f, float normalFrontSideGrip = .85f,
        PrototypeCarController.DrivetrainMode stockDrive = PrototypeCarController.DrivetrainMode.Rwd,
        float awdFront = .30f, float frontDiffPreload = 15f, float rearDiffPreload = 50f,
        float diffPowerLock = .25f, float diffCoastLock = .08f, float diffDampingNms = 18f,
        float slideLateralFloor = .55f, bool forcedInduction = false,
        float[] componentTorqueNm = null, float[] componentPowerPs = null, float eliteTopGear = 0f,
        float engineInertia = .28f, float neutralTorqueBudget = 250f, float eliteTopSpeed = 350f,
        float steeringLateralG = 1.15f, float downforceAt200N = 0f, float aeroFront = .4f,
        float rwdForwardGripFloor = .58f, float arcadeRearSlideGrip = 1f, float rwdCombinedSlipAngle = 16f,
        float arcadeSteeringReserve = -1f, float arcadeBrakeReserveScale = 1f, float downforceLimitN = 1600f,
        float eliteGripTyreLongitudinalScale = 1f, bool loadAwareCombinedBraking = false, float lowSpeedFrontSideGrip = -1f,
        float highSpeedSidePeakSlipScale = 1f, float highSpeedSideSlideSlipScale = 1f, float arcadeHighSpeedSteeringScale = .72f,
        float slidingRwdForwardGripFloor = -1f, float slidingRwdSlipAngle = -1f,
        float lateralPeak = .115f, float lateralSlide = .42f)
    {
        this.geometry = geometry; forwardRatios = ratios;
        eliteTopSpeedKmh = UnityEngine.Mathf.Max(topSpeed, eliteTopSpeed);
        engineInertiaKgM2 = UnityEngine.Mathf.Clamp(engineInertia, .1f, 1f);
        neutralTorqueBudgetNm = UnityEngine.Mathf.Clamp(neutralTorqueBudget, 50f, 400f);
        eliteTopGearRatio = eliteTopGear > 0f ? eliteTopGear : ratios[ratios.Length - 1];
        torqueStagesNm = tunedTorqueNm ?? new[] { torque, torque, torque, torque };
        powerStagesKw = tunedPowerKw ?? new[] { power, power, power, power };
        usesForcedInduction = forcedInduction;
        // Five component stages are gameplay upgrade targets, not certified
        // aftermarket specifications. Keep the original 0..3 legacy arrays.
        componentTorqueStagesNm = componentTorqueNm != null ? (float[])componentTorqueNm.Clone() :
            new[] { torque, torque, torque, torque, torque };
        if (componentTorqueStagesNm.Length != 5 || (componentPowerPs != null && componentPowerPs.Length != 5))
            throw new System.ArgumentException("Component tuning requires five stage anchors");
        componentTorqueStagesNm[0] = torque;
        componentPowerStagesKw = new float[5];
        componentPowerStagesKw[0] = power; // Exact stock kW; do not round via PS.
        for (int stage = 1; stage < 5; stage++)
            componentPowerStagesKw[stage] = componentPowerPs != null ? componentPowerPs[stage] * .73549875f : power;
        // Allow every bottle level its full additive boost budget. This is
        // game tuning; tyre grip, TCS and the gearbox still govern wheel torque.
        nitroExtraTorqueNm = UnityEngine.Mathf.Clamp(nitroExtraNm, 0f, torque * 1.20f);
        maxRegularTyreGripMultiplier = UnityEngine.Mathf.Clamp(maxTyreGrip, 1f, 1.6f);
        this.eliteGripTyreLongitudinalScale=UnityEngine.Mathf.Clamp(eliteGripTyreLongitudinalScale,1f,1.5f);
        this.loadAwareCombinedBraking=loadAwareCombinedBraking;
        steeringSlipReserveDeg = UnityEngine.Mathf.Clamp(steeringReserveDeg, 0f, 6f);
        arcadeSteeringSlipReserveDeg = arcadeSteeringReserve >= 0f
            ? UnityEngine.Mathf.Clamp(arcadeSteeringReserve, 0f, 6f) : steeringSlipReserveDeg;
        arcadeCombinedBrakeScale = UnityEngine.Mathf.Clamp01(arcadeBrakeReserveScale);
        digitalSteeringLockSeconds = UnityEngine.Mathf.Clamp(steeringLockSeconds, .12f, .4f);
        normalFrontSideGripScale = UnityEngine.Mathf.Clamp(normalFrontSideGrip, .6f, 1.2f);
        lowSpeedFrontSideGripScale=lowSpeedFrontSideGrip>=0f?UnityEngine.Mathf.Clamp(lowSpeedFrontSideGrip,.6f,1.2f):normalFrontSideGripScale;
        this.highSpeedSidePeakSlipScale=UnityEngine.Mathf.Clamp(highSpeedSidePeakSlipScale,.5f,1f);
        this.highSpeedSideSlideSlipScale=UnityEngine.Mathf.Clamp(highSpeedSideSlideSlipScale,.5f,1f);
        this.arcadeHighSpeedSteeringScale=UnityEngine.Mathf.Clamp(arcadeHighSpeedSteeringScale,.5f,1f);
        steeringLateralReferenceG = UnityEngine.Mathf.Clamp(steeringLateralG, .8f, 1.5f);
        aeroDownforceAt200KmhN = UnityEngine.Mathf.Clamp(downforceAt200N, 0f, UnityEngine.Mathf.Clamp(downforceLimitN, 1600f, 5000f));
        aeroFrontFraction = UnityEngine.Mathf.Clamp(aeroFront, .25f, .6f);
        longitudinalSlideLateralFloor = UnityEngine.Mathf.Clamp(slideLateralFloor, .35f, 1f);
        rwdCombinedForwardGripFloor = UnityEngine.Mathf.Clamp(rwdForwardGripFloor, .45f, 1f);
        this.arcadeRearSlideGrip = UnityEngine.Mathf.Clamp01(arcadeRearSlideGrip);
        rwdCombinedSlipAngleDeg = UnityEngine.Mathf.Clamp(rwdCombinedSlipAngle, 9f, 20f);
        rwdSlidingForwardGripFloor=slidingRwdForwardGripFloor>=0f?UnityEngine.Mathf.Clamp(slidingRwdForwardGripFloor,.25f,1f):UnityEngine.Mathf.Min(rwdCombinedForwardGripFloor,.36f);
        rwdSlidingSlipAngleDeg=slidingRwdSlipAngle>=0f?UnityEngine.Mathf.Clamp(slidingRwdSlipAngle,9f,20f):UnityEngine.Mathf.Min(rwdCombinedSlipAngleDeg,9f);
        lateralPeakSlip = UnityEngine.Mathf.Clamp(lateralPeak, .06f, .2f);
        lateralSlideSlip = UnityEngine.Mathf.Clamp(lateralSlide, lateralPeakSlip + .08f, .6f);
        stockDrivetrain = stockDrive;
        awdFrontFraction = UnityEngine.Mathf.Clamp(awdFront, .1f, .5f);
        frontDifferentialPreloadNm = UnityEngine.Mathf.Clamp(frontDiffPreload, 0f, 200f);
        rearDifferentialPreloadNm = UnityEngine.Mathf.Clamp(rearDiffPreload, 0f, 300f);
        differentialPowerLock = UnityEngine.Mathf.Clamp(diffPowerLock, 0f, .5f);
        differentialCoastLock = UnityEngine.Mathf.Clamp(diffCoastLock, 0f, .5f);
        differentialDampingNms = UnityEngine.Mathf.Clamp(diffDampingNms, 0f, 100f);
        if (torqueStagesNm.Length != 4 || powerStagesKw.Length != 4)
            throw new System.ArgumentException("Engine tuning requires four stage anchors");
        topSpeedKmh = topSpeed; massKg = mass; this.finalDrive = finalDrive;
        reverseRatio = reverse; redlineRpm = redline;
        peakTorqueNm = torque; peakPowerKw = power; peakFromRpm = torqueFrom;
        peakUntilRpm = torqueUntil; powerFromRpm = powerFrom; powerUntilRpm = powerUntil;
        absMinimumFactor = absMinimum; longitudinalGripScale = longitudinalGrip;
        lowSpeedTractionCompensation = lowSpeedTraction;
        forceApplicationHeightM = forceHeightM; frontAntiRollNPerM = frontAntiRoll;
        rearAntiRollNPerM = rearAntiRoll;
        longitudinalPeakSlip = UnityEngine.Mathf.Clamp(peakSlip, .05f, .5f);
        longitudinalSlideSlip = UnityEngine.Mathf.Clamp(slideSlip, longitudinalPeakSlip + .05f, 1f);
    }

    // Unknown IDs intentionally fall back to the E92, matching the controller's
    // pre-extraction behavior. Ratio resampling for tuned gear counts remains a
    // game approximation; the arrays preserve the existing assumed variants.
    // Shared sports-tyre game baseline, calibrated around the existing F82;
    // this multiplier is not a documented factory friction coefficient.
    // Starter car = the imported M3 GTS (E92) model. Factory GTS engine and
    // mass (BMW 2010: S65 4.4 l, 331 kW/450 PS @ 8300 rpm, 440 Nm @ 3750 rpm,
    // 1530 kg DIN = ~1605 kg EU with driver, 305 km/h, 0-100 4.4 s). The
    // Pilot Sport Cup tyres use the shared F82 longitudinal tyre scale. The
    // six-speed ratios of the former M3 calibration are kept (the real GTS has
    // a 7-speed M DCT) so saved gear-count builds stay valid. 2026-11-23.
    private static readonly NeonVehicleCalibration Default = new NeonVehicleCalibration(
        new PrototypeCarController.VehiclePhysicsProfile(2.739f, 1.478f, 1.506f, .35f, .118f, 0f, 1.06f, 1.06f, 1f, 1f, .59f, 1f, 1f),
        new[] { 4.055f, 2.369f, 1.582f, 1.192f, 1.000f, .872f },
        305f, 1605f, 3.846f, 3.678f, 8400f, 440f, 331f, 3750f, 3750f, 8300f, 8300f, .1f, 1.47f, tunedTorqueNm: new[] {440f,480f,530f,600f}, tunedPowerKw: new[] {331f,360f,400f,450f}, nitroExtraNm: 480f, steeringReserveDeg: 3.2f, steeringLockSeconds: .19f, normalFrontSideGrip: .90f, lowSpeedFrontSideGrip: .85f, frontAntiRoll: 9000f, rearAntiRoll: 7000f,
        componentTorqueNm: new[] {400f,520f,650f,740f,860f}, componentPowerPs: new[] {0f,550f,675f,800f,1000f}, eliteTopGear: .743f, eliteTopSpeed: 350f,
        rwdForwardGripFloor: .52f, arcadeRearSlideGrip: .52f);
    private static readonly Dictionary<string, NeonVehicleCalibration> Profiles = new Dictionary<string, NeonVehicleCalibration>
    {
        { "bmw", Default },
        // S54 3.2-litre straight-six: 343 PS at 7900 rpm, 365 Nm at 4900 rpm.
        // Wheel geometry follows the supplied GLB. Upgrade anchors are gameplay targets.
        { GarageVehicleCollection.E46Id, new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.744f, 1.527f, 1.548f, .334f, .117f, 0f, 1.13f, 1.09f, 1.02f, 1.02f, .59f, 1.01f, 1f),
            new[] { 4.23f, 2.52f, 1.66f, 1.23f, 1f, .83f },
            250f, 1549f, 3.62f, 3.75f, 8000f, 365f, 343f * .73549875f, 4900f, 4900f, 7900f, 7900f, .10f, 1.32f,
            stockDrive: PrototypeCarController.DrivetrainMode.Rwd,
            tunedTorqueNm: new[] { 365f, 410f, 475f, 600f }, tunedPowerKw: new[] { 252.28f, 292f, 350f, 440f },
            componentTorqueNm: new[] { 365f, 510f, 640f, 790f, 935f },
            componentPowerPs: new[] { 0f, 440f, 570f, 720f, 945f },
            nitroExtraNm: 410f, engineInertia: .24f, neutralTorqueBudget: 230f, eliteTopGear: .73f, eliteTopSpeed: 340f,
            normalFrontSideGrip: .90f, lowSpeedFrontSideGrip: .87f, frontAntiRoll: 10500f, rearAntiRoll: 8000f,
            steeringLateralG: 1.08f, arcadeRearSlideGrip: .56f, eliteGripTyreLongitudinalScale: 1.30f) },
        // 1990s export Supra Turbo baseline; torque and power are factory-range
        // anchors. Tracks and ride geometry match the supplied GLB; tyre,
        // suspension and upgrade stages are gameplay calibrations.
        { "toyota_supra_a80", new NeonVehicleCalibration(
            // Handling and tyres (2026-11-16, owner's request): the Supra drives
            // on the F82 set that the steering/brake/drift work was tuned on -
            // springs, grip, anti-roll, steering, braking, slide values and the
            // lighter engine inertia. Both weigh ~1.57 t and are rear-driven, so
            // the set carries over; engine, gears, mass and geometry stay A80.
            // Limiter 8000 rpm (owner's request, 2026-11-16; was 7500).
            new PrototypeCarController.VehiclePhysicsProfile(2.56f, 1.55f, 1.55f, .312f, .04f, -.04f, 1.20f, 1.16f, 1.04f, 1.04f, .60f, 1f, 1f),
            new[] {3.827f, 2.360f, 1.685f, 1.312f, 1f, .793f},
            250f, 1570f, 3.133f, 3.28f, 8000f, 441f, 239f, 3600f, 5000f, 5600f, 6800f, .1f, 1.32f, true,
            tunedTorqueNm: new[] {441f, 540f, 680f, 820f}, tunedPowerKw: new[] {239f, 310f, 400f, 520f},
            nitroExtraNm: 450f, stockDrive: PrototypeCarController.DrivetrainMode.Rwd, forcedInduction: true,
            componentTorqueNm: new[] {441f, 580f, 720f, 900f, 1050f}, componentPowerPs: new[] {0f, 440f, 580f, 720f, 900f},
            eliteTopSpeed: 330f, engineInertia: .24f, neutralTorqueBudget: 230f,
            steeringReserveDeg: 3.5f, steeringLockSeconds: .17f, normalFrontSideGrip: .90f, lowSpeedFrontSideGrip: .88f,
            downforceAt200N: 100f, frontAntiRoll: 12000f, rearAntiRoll: 9500f,
            arcadeRearSlideGrip: .57f, slidingRwdForwardGripFloor: .34f, slidingRwdSlipAngle: 9f,
            eliteGripTyreLongitudinalScale: 1.30f, loadAwareCombinedBraking: true, arcadeHighSpeedSteeringScale: .84f) },
        // Mercedes-AMG GT 63 S 4MATIC+ 4-door (X290, M177 DEH LA): 470 kW (639 PS)
        // at 5500-6500 rpm, 900 Nm at 2500-4500 rpm, AMG SPEEDSHIFT MCT 9G
        // (5.35/3.24/2.25/1.64/1.21/1.00/0.87/0.72/0.60, R 4.80, axle 3.27),
        // 315 km/h, 2045 kg (DIN), 0-100 km/h 3.2 s. Wheelbase, tracks and the
        // 0.361 m rolling radius are measured on the prepared model (275/35 R21
        // front). 4MATIC+ is fully variable and rear-biased; one front share is
        // used by the shared drivetrain. Springs scale with the 2.0 t mass;
        // grip, aero, anti-roll and upgrade stages are gameplay calibrations.
        { MercedesAmgGt63Visuals.Id, new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.957f, 1.644f, 1.657f, .361f, .117f, .06f, 1.40f, 1.34f, 1.09f, 1.11f, .60f, 1f, 1f),
            new[] {5.35f, 3.24f, 2.25f, 1.64f, 1.21f, 1f, .87f, .72f, .60f},
            315f, 2045f, 3.27f, 4.80f, 7000f, 900f, 470f, 2500f, 4500f, 5500f, 6500f, .1f, 1.10f,
            tunedTorqueNm: new[] {900f, 980f, 1060f, 1150f}, tunedPowerKw: new[] {470f, 530f, 600f, 680f},
            nitroExtraNm: 820f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .32f, forcedInduction: true,
            componentTorqueNm: new[] {900f, 1000f, 1100f, 1200f, 1300f}, componentPowerPs: new[] {0f, 720f, 820f, 920f, 1000f},
            engineInertia: .26f, neutralTorqueBudget: 260f, eliteTopSpeed: 340f,
            steeringLockSeconds: .19f, normalFrontSideGrip: .92f, lowSpeedFrontSideGrip: .94f, steeringLateralG: 1.12f,
            downforceAt200N: 220f, frontAntiRoll: 15000f, rearAntiRoll: 12500f,
            rwdForwardGripFloor: .53f, arcadeRearSlideGrip: .55f) },
        // R35 NISMO VR38DETT: Nissan reference 441 kW, 652 Nm and six-speed
        // dual clutch. Chassis balance and upgrade values are preliminary
        // gameplay estimates pending a drive test; one rear final drive is
        // used by the shared simulation rather than separate axle ratios.
        { "nissan_gtr_r35_nismo", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.77f, 1.67f, 1.70f, .370f, 0f, -.04f, 1.22f, 1.22f, 1.08f, 1.08f, .58f, 1f, 1f),
            new[] {4.056f, 2.301f, 1.595f, 1.248f, 1.001f, .796f},
            315f, 1760f, 3.7f, 3.383f, 7100f, 652f, 441f, 3600f, 5600f, 6800f, 6800f, .1f, 1.25f,
            tunedTorqueNm: new[] {652f, 730f, 830f, 950f}, tunedPowerKw: new[] {441f, 510f, 600f, 700f},
            nitroExtraNm: 500f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .30f, forcedInduction: true,
            componentTorqueNm: new[] {652f, 740f, 850f, 970f, 1100f}, componentPowerPs: new[] {0f, 700f, 800f, 900f, 1000f},
            eliteTopSpeed: 350f, steeringLockSeconds: .18f, normalFrontSideGrip: .92f, lowSpeedFrontSideGrip: .95f, steeringLateralG: 1.18f,
            frontAntiRoll: 14000f, rearAntiRoll: 12000f) },
        // Porsche factory EU data, August 2022 (S22_3515_en): drivetrain,
        // power, RPM, mass, wheelbase and PDK ratios. The visual model's
        // measured 1.54 m tracks keep tyre contacts aligned to the imported
        // hubs; the real factory tracks (1.630/1.582 m) are wider. The shared
        // chassis uses one tyre radius; 0.359 m is an interim compromise
        // between the factory front and rear tyre sizes. Grip, suspension,
        // tuning stages and downforce are preliminary game calibrations, not
        // factory measurements, and require both handling modes to be tested.
        { "porsche_911_gt3_rs_992", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.457f, 1.54f, 1.54f, .359f, .01f, -.10f, 1.30f, 1.40f, 1.18f, 1.24f, .68f, 1f, 1f),
            new[] {3.75f, 2.38f, 1.72f, 1.34f, 1.11f, .96f, .84f},
            296f, 1450f, 4.27f, 3.42f, 9000f, 465f, 386f, 6300f, 6300f, 8500f, 8500f, .1f, 1.33f,
            stockDrive: PrototypeCarController.DrivetrainMode.Rwd, forcedInduction: false,
            // Modest naturally aspirated game-upgrade targets, not measured
            // factory or aftermarket results. Stage zero remains 465 Nm/386 kW.
            tunedTorqueNm: new[] {465f, 475f, 485f, 495f}, tunedPowerKw: new[] {386f, 395f, 404f, 413f},
            componentTorqueNm: new[] {465f, 473f, 481f, 489f, 497f}, componentPowerPs: new[] {0f, 535f, 545f, 555f, 565f},
            nitroExtraNm: 300f, steeringReserveDeg: 1.85f, steeringLockSeconds: .15f,
            normalFrontSideGrip: .98f, steeringLateralG: 1.35f, downforceAt200N: 4011f,
            frontAntiRoll: 18000f, rearAntiRoll: 15000f,
            slideLateralFloor: .4f, rwdForwardGripFloor: .5f, arcadeRearSlideGrip: .6f, downforceLimitN: 4011f,
            lateralPeak: .095f, lateralSlide: .36f, peakSlip: .16f) },
        // Factory powertrain references; tyre and gearbox calibrations are gameplay approximations.
        { "audi_r8_v10_gt", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.650f,1.64f,1.60f,.345f,0f,-.04f,1.25f,1.25f,1.05f,1.05f,.57f,1f,1f),
            new[]{3.13f,2.10f,1.52f,1.14f,.89f,.71f,.59f},
            320f,1570f,3.59f,3.25f,8700f,565f,456f,6400f,6400f,8000f,8000f,.1f,1.47f,
            tunedTorqueNm:new[]{565f,610f,660f,720f},tunedPowerKw:new[]{456f,500f,550f,600f},
            nitroExtraNm:600f,stockDrive:PrototypeCarController.DrivetrainMode.Rwd,
            componentTorqueNm:new[]{565f,610f,660f,720f,780f},componentPowerPs:new[]{0f,680f,750f,820f,900f},eliteTopSpeed:380f,
            steeringReserveDeg:1.70f,steeringLockSeconds:.16f,normalFrontSideGrip:.95f,steeringLateralG:1.25f,frontAntiRoll:16000f,rearAntiRoll:14000f,
            slideLateralFloor:.48f,rwdForwardGripFloor:.52f,arcadeRearSlideGrip:.64f,
            arcadeSteeringReserve:3.2f,lateralPeak:.105f,lateralSlide:.38f) },
        // R34 GT-R V-spec II road-car reference: Nissan RB26DETT and AWD.
        // Handling and tuned stages are game calibrations.
        { "nissan_skyline_rb26", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.665f, 1.48f, 1.49f, .327f, 0f, -.04f, 1.14f, 1.13f, 1.02f, 1.02f, .58f, 1f, 1f),
            new[] {3.827f,2.360f,1.685f,1.312f,1.000f,.793f},
            250f, 1560f, 3.545f, 3.28f, 8000f, 392f, 243f, 4400f, 4400f, 6800f, 6800f, .1f, 1.2f,
            tunedTorqueNm: new[] {392f,480f,570f,680f}, tunedPowerKw: new[] {243f,290f,350f,430f},
            nitroExtraNm: 470f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .30f, forcedInduction: true,
            // Neon District RB26 upgrade balance: 1,000 PS / 1,000 Nm at full
            // catalogue build. Stock and historical save calibration stay intact.
            componentTorqueNm: new[] {392f,550f,700f,850f,1000f}, componentPowerPs: new[] {0f,450f,625f,825f,1000f}, engineInertia: .30f, neutralTorqueBudget: 260f, eliteTopSpeed: 350f,
            steeringLockSeconds: .20f, normalFrontSideGrip: .90f, lowSpeedFrontSideGrip: .87f, steeringLateralG: 1.12f,
            frontAntiRoll: 10000f, rearAntiRoll: 8000f) },
        // F90 wheelbase and track use the supplied OUTPISTON model's wheel
        // centres; the matching centreZ offset keeps the old centre of mass.
        // F90 M5 S63 biturbo V8: factory output and drivetrain references;
        // suspension, upgrade stages and some gearing are game calibrations.
        { "bmw_m5_f90", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.975f, 1.6235f, 1.6235f, .35f, .12f, -.13f, 1.23f, 1.20f, 1.04f, 1.04f, .59f, 1f, 1f),
            new[] {5.000f,3.200f,2.143f,1.720f,1.313f,1.000f,.823f,.640f},
            305f, 1940f, 3.154f, 3.478f, 7200f, 750f, 441f, 1800f, 5600f, 6000f, 6000f, .1f, 1.25f,
            tunedTorqueNm: new[] {750f,850f,950f,1050f}, tunedPowerKw: new[] {441f,500f,560f,620f},
            nitroExtraNm: 900f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .30f, forcedInduction: true,
            componentTorqueNm: new[] {750f,850f,950f,1050f,1150f}, componentPowerPs: new[] {0f,680f,760f,850f,950f}, engineInertia: .34f, neutralTorqueBudget: 290f, eliteTopSpeed: 390f,
            steeringLockSeconds: .20f, normalFrontSideGrip: .90f, lowSpeedFrontSideGrip: .87f, steeringLateralG: 1.12f, downforceAt200N: 140f,
            frontAntiRoll: 11000f, rearAntiRoll: 8500f) },
        // Factory output and drivetrain references; suspension and gearing are game calibrations.
        { "bmw_m8_f92", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.826f, 1.618f, 1.598f, .35f, .065f, -.05f, 1.23f, 1.20f, 1.04f, 1.04f, .59f, 1f, 1f),
            new[] {5.000f,3.200f,2.143f,1.720f,1.313f,1.000f,.823f,.640f},
            305f, 1885f, 3.154f, 3.478f, 7200f, 750f, 441f, 1800f, 5600f, 6000f, 6000f, .1f, 1.25f,
            tunedTorqueNm: new[] {750f,850f,950f,1050f}, tunedPowerKw: new[] {441f,500f,560f,620f},
            nitroExtraNm: 900f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .30f, forcedInduction: true,
            componentTorqueNm: new[] {750f,850f,950f,1050f,1150f}, componentPowerPs: new[] {0f,680f,760f,850f,950f}, engineInertia: .34f, neutralTorqueBudget: 290f, eliteTopSpeed: 390f,
            steeringLockSeconds: .20f, normalFrontSideGrip: .90f, lowSpeedFrontSideGrip: .87f, steeringLateralG: 1.12f, downforceAt200N: 140f,
            frontAntiRoll: 11000f, rearAntiRoll: 8500f) },
        // Suzuka braking under lateral load: retain rear tyre guidance as load moves forward.
        { "porsche_911_gt2_rs", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.453f, 1.55f, 1.59f, .345f, 0f, -.10f, 1.30f, 1.40f, 1.18f, 1.24f, .68f, 1.04f, 1.04f),
            new[] {4.89f,3.17f,2.15f,1.56f,1.18f,.94f,.76f},
            340f, 1470f, 3.02f, 3.99f, 7200f, 750f, 515f, 2500f, 4500f, 7000f, 7000f, .1f, 1.47f,
            tunedTorqueNm: new[] {750f,850f,950f,1050f}, tunedPowerKw: new[] {515f,570f,625f,680f},
            nitroExtraNm: 900f, stockDrive: PrototypeCarController.DrivetrainMode.Rwd, forcedInduction: true,
            componentTorqueNm: new[] {750f,850f,950f,1050f,1150f}, componentPowerPs: new[] {0f,775f,850f,925f,1000f}, engineInertia: .30f, neutralTorqueBudget: 290f, eliteTopGear: .720f, eliteTopSpeed: 410f,
            steeringReserveDeg: 1.85f, steeringLockSeconds: .13f, normalFrontSideGrip: .98f, steeringLateralG: 1.35f, downforceAt200N: 1000f,
            frontAntiRoll: 19000f, rearAntiRoll: 16000f,
            slideLateralFloor: .37f, rwdForwardGripFloor: .46f, arcadeRearSlideGrip: .56f, rwdCombinedSlipAngle: 11.5f,
            lateralPeak: .095f, lateralSlide: .36f) },
        // Porsche 911 Turbo S: 992-era production powertrain figures are used
        // as a reasonable reference; the supplied model does not state a year.
        // Source: Porsche 2021 technical data. Geometry and handling are game
        // calibrations, and the shared drivetrain has one final-drive ratio.
        { "porsche_911_turbo_s", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.45f, 1.583f, 1.600f, .345f, 0f, -.10f, 1.16f, 1.25f, 1.08f, 1.14f, .60f, 1.04f, 1.04f),
            new[] {4.89f, 3.17f, 2.15f, 1.56f, 1.18f, .94f, .76f, .61f},
            330f, 1649f, 3.02f, 3.99f, 7200f, 800f, 478f, 2500f, 4000f, 6750f, 6750f, .1f, 1.3f,
            tunedTorqueNm: new[] {800f,900f,1000f,1100f}, tunedPowerKw: new[] {478f,540f,600f,660f},
            nitroExtraNm: 960f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .30f,
            componentTorqueNm: new[] {800f,900f,1000f,1100f,1200f}, componentPowerPs: new[] {0f,735f,820f,900f,1000f},
            engineInertia: .30f, neutralTorqueBudget: 290f, forcedInduction: true, eliteTopGear: .680f, eliteTopSpeed: 400f,
            steeringLockSeconds: .16f, normalFrontSideGrip: .94f, lowSpeedFrontSideGrip: .91f, steeringLateralG: 1.22f, downforceAt200N: 350f,
            frontAntiRoll: 13000f, rearAntiRoll: 11000f) },
        // Chiron stock output/mass/speed from Bugatti. Ratios and handling are game calibrations.
        { "bugatti_chiron", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.711f, 1.707f, 1.667f, .345f, -.021f, -.12f, 1.32f, 1.46f, 1.12f, 1.18f, .60f, 1f, 1f),
            new[] {3.18f, 2.26f, 1.69f, 1.29f, 1.06f, .90f, .78f},
            420f, 2070f, 2.65f, 3.1f, 7100f, 1600f, 1103f, 2000f, 6000f, 6700f, 6700f, .1f, 1.15f,
            tunedTorqueNm: new[] {1600f,1700f,1850f,2000f}, tunedPowerKw: new[] {1103f,1177f,1287f,1397f},
            nitroExtraNm: 1920f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .32f,
            componentTorqueNm: new[] {1600f,1700f,1850f,2000f,2200f}, componentPowerPs: new[] {0f,1600f,1750f,1900f,2100f},
            engineInertia: .45f, neutralTorqueBudget: 320f, forcedInduction: true, eliteTopGear: .650f, eliteTopSpeed: 480f,
            steeringLockSeconds: .19f, normalFrontSideGrip: .94f, lowSpeedFrontSideGrip: .90f, steeringLateralG: 1.22f, downforceAt200N: 650f,
            frontAntiRoll: 14000f, rearAntiRoll: 11500f) },
        { "c63_coupe", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.742f, 1.515f, 1.485f, .339f, .100f, .10f, 1.24f, 1.08f, 1.01f, .98f, .62f, 1.08f, .94f),
            new[] { 5.350f, 3.240f, 2.250f, 1.640f, 1.210f, 1.000f, .860f, .720f, .600f },
            290f, 1800f, 3.06f, 4.800f, 7000f, 700f, 375f, 2000f, 4500f, 5500f, 6250f, .1f, 1.6f, tunedTorqueNm: new[] {700f,780f,870f,950f}, tunedPowerKw: new[] {375f,420f,470f,520f}, nitroExtraNm: 840f, steeringReserveDeg: 3.0f, steeringLockSeconds: .21f, normalFrontSideGrip: .87f, lowSpeedFrontSideGrip: .82f, steeringLateralG: 1.05f, frontAntiRoll: 10000f, rearAntiRoll: 7500f, forcedInduction: true,
            componentTorqueNm: new[] {700f,825f,950f,1050f,1100f}, componentPowerPs: new[] {0f,625f,750f,875f,1000f}, eliteTopGear: .689f, engineInertia: .34f, neutralTorqueBudget: 290f, eliteTopSpeed: 360f, rwdForwardGripFloor: .55f) },
        // Shared dry-road game tyre calibration, not a factory tyre measurement.
        // The 1.47 longitudinal scale is independent of engine PS and both
        // handling modes; lateral grip, surface loss and TCS stay separate.
        { "bmw_m4_f82", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.753f, 1.567f, 1.601f, .320f, .115f, .05f, 1.20f, 1.16f, 1.04f, 1.04f, .60f, 1.04f, 1.01f),
            new[] { 4.110f, 2.315f, 1.542f, 1.179f, 1.000f, .846f },
            280f, 1572f, 3.462f, 3.727f, 7600f, 550f, 317f, 1850f, 5500f, 5500f, 7300f, 0f, 1.40f, true, tunedTorqueNm: new[] {550f,650f,780f,900f}, tunedPowerKw: new[] {317f,365f,430f,500f}, nitroExtraNm: 660f, steeringReserveDeg: 3.5f, steeringLockSeconds: .17f, normalFrontSideGrip: .90f, downforceAt200N: 100f, frontAntiRoll: 12000f, rearAntiRoll: 9500f, forcedInduction: true,
            componentTorqueNm: new[] {550f,700f,850f,950f,1000f}, componentPowerPs: new[] {0f,550f,700f,850f,1000f}, eliteTopGear: .622f, engineInertia: .24f, neutralTorqueBudget: 230f, eliteTopSpeed: 370f, arcadeRearSlideGrip: .57f, slidingRwdForwardGripFloor: .34f, slidingRwdSlipAngle: 9f,
            eliteGripTyreLongitudinalScale: 1.30f, loadAwareCombinedBraking: true, lowSpeedFrontSideGrip: .88f,
            arcadeHighSpeedSteeringScale: .84f) },
        // SVJ figures: 566 kW @ 8500 rpm, 720 Nm @ 6750 rpm, 7 gears, AWD.
        // Geometry, gear/final-drive ratios and mass initially follow the supplied
        // F1 mod configuration; tuning and tyre behavior are game approximations.
        // The original 50/50 brake split overloaded the rear tyres in Suzuka trail braking.
        { "ferrari_laferrari", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.64f, 1.66f, 1.65f, .335f, -.17f, 0f, 1.28f, 1.32f, 1.14f, 1.19f, .66f, 1.06f, 1.06f),
            new[] { 3.08f, 2.19f, 1.57f, 1.19f, .94f, .78f, .65f },
            350f, 1585f, 4.30f, 3.0f, 9250f, 900f, 708f, 6750f, 6750f, 9000f, 9000f, .1f, 1.47f,
            tunedTorqueNm: new[] {900f,940f,990f,1040f}, tunedPowerKw: new[] {708f,735f,765f,800f},
            componentTorqueNm: new[] {900f,940f,990f,1040f,1100f}, componentPowerPs: new[] {0f,1000f,1040f,1088f,1150f},
            engineInertia: .30f, neutralTorqueBudget: 300f, eliteTopSpeed: 400f,
            steeringLockSeconds: .16f, normalFrontSideGrip: .96f, steeringLateralG: 1.32f, downforceAt200N: 850f,
            frontAntiRoll: 16000f, rearAntiRoll: 14000f,
            slideLateralFloor: .47f, rwdForwardGripFloor: .49f, arcadeRearSlideGrip: .61f, rwdCombinedSlipAngle: 13f,
            lateralPeak: .10f, lateralSlide: .37f) },
        { "lamborghini_svj", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.71f, 1.72f, 1.68f, .345f, .11f, 0f, 1.28f, 1.32f, 1.14f, 1.19f, .66f, 1.06f, 1.06f),
            new[] { 3.91f, 2.44f, 1.81f, 1.46f, 1.19f, .97f, .84f },
            350f, 1700f, 3.273f, 2.93f, 8750f, 720f, 566f, 6750f, 6750f, 8500f, 8500f, .1f, 1.25f,
            tunedTorqueNm: new[] {720f,760f,810f,870f}, tunedPowerKw: new[] {566f,600f,640f,690f},
            nitroExtraNm: 864f, stockDrive: PrototypeCarController.DrivetrainMode.Awd, awdFront: .30f,
            componentTorqueNm: new[] {720f,760f,810f,870f,930f}, componentPowerPs: new[] {0f,815f,870f,940f,1010f},
            engineInertia: .30f, neutralTorqueBudget: 300f, eliteTopGear: .790f, eliteTopSpeed: 420f,
            steeringReserveDeg: 1.80f, steeringLockSeconds: .14f, normalFrontSideGrip: .96f, steeringLateralG: 1.32f, downforceAt200N: 950f,
            frontAntiRoll: 17000f, rearAntiRoll: 14500f, lateralPeak: .10f, lateralSlide: .37f) },
        { "bmw_m4_g82", new NeonVehicleCalibration(
            new PrototypeCarController.VehiclePhysicsProfile(2.730f, 1.506f, 1.486f, .35f, .102f, .06f, 1.24f, 1.18f, 1.06f, 1.07f, .60f, 1.07f, 1.02f),
            new[] { 5.000f, 3.200f, 2.143f, 1.720f, 1.313f, 1.000f, .823f, .640f },
            290f, 1800f, 3.154f, 3.478f, 7200f, 650f, 375f, 2750f, 5500f, 6250f, 6250f, .1f, 1.47f, tunedTorqueNm: new[] {650f,750f,850f,950f}, tunedPowerKw: new[] {375f,430f,490f,550f}, nitroExtraNm: 780f, steeringReserveDeg: 3.4f, steeringLockSeconds: .18f, normalFrontSideGrip: .91f, lowSpeedFrontSideGrip: .89f, downforceAt200N: 140f, frontAntiRoll: 13000f, rearAntiRoll: 10000f, forcedInduction: true,
            componentTorqueNm: new[] {650f,800f,950f,1075f,1150f}, componentPowerPs: new[] {0f,650f,800f,950f,1100f}, eliteTopGear: .684f, engineInertia: .27f, neutralTorqueBudget: 250f, eliteTopSpeed: 380f, rwdForwardGripFloor: .53f) }
    };

    internal float SpeedLimitAtTransmission(int level) => UnityEngine.Mathf.Lerp(
        topSpeedKmh, eliteTopSpeedKmh, UnityEngine.Mathf.Clamp(level, 0, 4) / 4f);

    // Historical additive upgrades remain readable, within the same model ceiling.
    internal float LegacySpeedLimit(int gearbox, int workshopGearbox) => UnityEngine.Mathf.Min(
        eliteTopSpeedKmh, topSpeedKmh + 30f * UnityEngine.Mathf.Clamp(gearbox, 0, 3) +
        15f * UnityEngine.Mathf.Clamp(workshopGearbox, 0, 3));

    // The configured C63 remains the existing 375 kW/700 Nm turbo/9-speed
    // variant. Its exact real-world model year/variant is still unconfirmed.
    internal static bool TryForVehicle(string id, out NeonVehicleCalibration profile)
    {
        profile = null;
        return id != null && Profiles.TryGetValue(id, out profile);
    }

    // Drift reference: the F82's slide tyre values (rear lateral floor and
    // slide grip, forward-grip floors, combined-slip angles).
    internal static NeonVehicleCalibration DriftReference => ForVehicle("bmw_m4_f82");

    // Cars that drive the full F82 handling path (drift support with ESP on,
    // corner-aware TCS, two-axle ESP brake selection). The Supra A80 joined
    // on 2026-11-16 together with the F82 tyre and chassis values.
    internal static bool UsesF82Handling(string id) => id == "bmw_m4_f82" || id == "toyota_supra_a80";

    internal static NeonVehicleCalibration ForVehicle(string id) =>
        id != null && Profiles.TryGetValue(id, out var profile) ? profile : Default;
}
