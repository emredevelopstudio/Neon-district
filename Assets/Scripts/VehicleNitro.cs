using UnityEngine;

// A rechargeable, time-limited boost. The installed upgrade is owned by the
// tuning shop; reading it live also handles either component's Awake order.
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class VehicleNitro : MonoBehaviour
{
    [Header("Nitro supply")]
    [Min(0.1f)] public float standardDuration = 8f;
    [Min(0.1f)] public float levelOneDuration = 12f;
    [Min(0.1f)] public float levelTwoDuration = 16f;
    [Min(0.1f)] public float levelThreeDuration = 20f;
    [Min(0.1f)] public float rechargeDuration = 35f;
    [Min(0f)] public float rechargeDelay = 2f;
    [Min(0f)] public float baseTorqueBonus = 0.60f;
    [Min(0f)] public float torqueBonusPerLevel = 0.20f;
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private NeonTuningProfile profile;
    private VillaGarageTransition villa;
    private GarageWorkshopInteractions workshop;
    private float charge = 1f;
    private float rechargeDelayRemaining;
    private bool mustRelease;
    // One AMG-style jet per tailpipe: the core (this array) with its soft
    // envelope as child particle system, plus one blue glow light.
    private ParticleSystem[] exhaustSparks;
    private NeonExhaustFx.NitroRig[] nitroRigs;
    private Light nitroGlow;
    private float nitroLevel, nitroOnset;
    private bool sparksWereBoosting;
    private string exhaustVehicleId;

    public bool IsBoosting { get; private set; }
    public float Charge01 => charge;
    // Every vehicle has a standard bottle; the stored level only represents
    // purchased upgrades and is never changed to create that baseline.
    public bool IsInstalled => profile == null || profile.GetSavedLevel(NeonWorkshopCatalog.Nitro) != 1;
    private int Level => profile != null && profile.GetSavedLevel(NeonWorkshopCatalog.Nitro) > 0
        ? profile.CatalogStage(NeonWorkshopCatalog.Nitro, true) : tuning == null ? 0 : Mathf.Clamp(tuning.NitroLevel, 0, 3);
    public float DurationForLevel(int level) =>
        Mathf.Max(.1f, level <= 0 ? standardDuration : level == 1 ? levelOneDuration : level == 2 ? levelTwoDuration : levelThreeDuration);
    public float TorqueMultiplier => IsBoosting ? 1f + baseTorqueBonus + Level * torqueBonusPerLevel : 1f;
    // Arcade thrust gives the bottle an immediate, noticeable kick even when
    // tyre grip or a heavily upgraded engine masks the extra crank torque.
    public float AccelerationBonus => IsBoosting ? ThrustForLevel(Level) : 0f;
    internal static float ThrustForLevel(int level) => 8f + 1.8f * Mathf.Clamp(level, 0, 3);
    public float SpeedBonusKmh => !IsBoosting ? 0f : Level == 0 ? 25f : Level == 1 ? 40f : Level == 2 ? 55f : 65f;

    public struct NitroState { internal float charge, rechargeDelayRemaining; internal bool mustRelease, boosting; }
    public NitroState CaptureState() => new NitroState { charge = charge, rechargeDelayRemaining = rechargeDelayRemaining, mustRelease = mustRelease, boosting = IsBoosting };
    public void RestoreState(NitroState state) { charge = state.charge; rechargeDelayRemaining = state.rechargeDelayRemaining; mustRelease = state.mustRelease; IsBoosting = state.boosting; }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        profile = GetComponent<NeonTuningProfile>();
    }

    private void Update()
    {
        UpdateBoost(NeonInputBindings.Get(NeonInputBindings.Action.Nitro) || NitroButtonHeld(), Time.deltaTime);
        UpdateExhaustSparks();
    }

    private void UpdateBoost(bool held, float deltaTime)
    {
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (profile == null) profile = GetComponent<NeonTuningProfile>();
        int level = Level;
        bool shopOpen = tuning != null && tuning.ShopOpen;
        if (workshop == null) workshop = GetComponent<GarageWorkshopInteractions>();
        if (villa == null) villa = GetComponent<VillaGarageTransition>();
        bool liftRaised = workshop != null && workshop.LiftRaised;
        bool inGarage = villa != null && villa.InVilla;
        if (!held) mustRelease = false;

        IsBoosting = IsInstalled && !shopOpen && !liftRaised && !inGarage && held && !mustRelease && charge > 0f
            && car != null && car.EngineRunning && car.CanApplyNitro && car.ThrottleInput > 0.05f && !car.BrakeInput && !car.HandbrakeInput
            && (car.EffectiveElectronicSpeedLimitKmh <= 0f || car.SpeedKmh < car.EffectiveElectronicSpeedLimitKmh);

        if (IsBoosting)
        {
            rechargeDelayRemaining = Mathf.Max(0f, rechargeDelay);
            float duration = DurationForLevel(level);
            charge = Mathf.Max(0f, charge - deltaTime / duration);
            if (charge <= 0f)
            {
                IsBoosting = false;
                mustRelease = true;
            }
        }
        else
        {
            // The cooldown runs after each use, even if the button remains held.
            // Only the part of this frame after the cooldown may refill charge.
            float rechargeTime = Mathf.Max(0f, deltaTime - rechargeDelayRemaining);
            rechargeDelayRemaining = Mathf.Max(0f, rechargeDelayRemaining - deltaTime);
            bool actionRefill = profile != null && profile.CatalogPart(NeonWorkshopCatalog.Nitro, true).Calibration < 0f;
            if (!held && !shopOpen && (!actionRefill || IsDrifting()))
                charge = Mathf.Min(1f, charge + rechargeTime / Mathf.Max(0.1f, rechargeDuration));
        }
    }

    private bool IsDrifting()
    {
        if (car == null || car.wheels == null || car.SpeedKmh < 25f) return false;
        foreach (var wheel in car.wheels)
            if (wheel != null && !wheel.steering && wheel.collider != null && wheel.collider.GetGroundHit(out WheelHit hit) &&
                Mathf.Abs(hit.sidewaysSlip) > Mathf.Max(.15f, wheel.collider.sidewaysFriction.extremumSlip))
                return true;
        return false;
    }

    private bool NitroButtonHeld()
    {
        Rect button = NitroRect();
        Vector2 mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        if (Input.GetMouseButton(0) && button.Contains(mouse)) return true;
        if (!Input.touchSupported) return false;
        foreach (Touch touch in Input.touches)
        {
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) continue;
            Vector2 point = new Vector2(touch.position.x, Screen.height - touch.position.y);
            if (button.Contains(point)) return true;
        }
        return false;
    }

    private Rect NitroRect()
    {
        return PrototypeDrivingHUD.NitroTouchRect(car);
    }

    private void UpdateExhaustSparks()
    {
        var selection = GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        if (exhaustSparks == null || exhaustVehicleId != id)
        {
            DestroyExhaustSparks();
            exhaustVehicleId = id;
            CreateExhaustSparks(id);
        }
        if (exhaustSparks.Length == 0) return;
        // Same response as MercedesAmgGt63Exhaust: an ignition burst, then a
        // level from throttle and revs. The jet lights at once and stops
        // emitting on release; the short-lived particles form the fade-out.
        bool started = IsBoosting && !sparksWereBoosting;
        sparksWereBoosting = IsBoosting;
        float throttle = car != null ? Mathf.Clamp01(car.ThrottleInput) : 1f;
        float rpm01 = car != null ? Mathf.InverseLerp(1500f, Mathf.Max(2000f, car.MaxEngineRpm), car.EngineRpm) : 1f;
        if (started) nitroOnset = Time.time;
        float onset = IsBoosting ? Mathf.Clamp01(1f - (Time.time - nitroOnset) / .35f) : 0f;
        float target = IsBoosting ? Mathf.Lerp(.65f, 1f, throttle) * Mathf.Lerp(.85f, 1.05f, rpm01) + .35f * onset : 0f;
        nitroLevel = Mathf.MoveTowards(nitroLevel, target, Time.deltaTime * (target > nitroLevel ? 12f : 6f));
        if (IsBoosting) nitroLevel = Mathf.Max(nitroLevel, .6f * target);
        float flicker = .82f + .18f * Mathf.PerlinNoise(Time.time * 23f, .37f);
        float speed = car != null ? car.SpeedKmh : 0f;
        for (int i = 0; i < exhaustSparks.Length; i++)
        {
            var sparks = exhaustSparks[i];
            if (sparks == null) continue;
            if (IsBoosting)
            {
                NeonExhaustFx.DriveNitro(nitroRigs[i], nitroLevel, flicker, speed);
                if (!sparks.isPlaying) sparks.Play(true);
                if (started) NeonExhaustFx.IgniteNitro(nitroRigs[i]);
            }
            else if (sparks.isPlaying) NeonExhaustFx.StopNitro(nitroRigs[i]);
        }
        if (nitroGlow != null)
        {
            nitroGlow.intensity = nitroLevel * (1.1f + .6f * flicker);
            nitroGlow.enabled = nitroLevel > .02f;
        }
    }

    private void CreateExhaustSparks(string id)
    {
        // The AMG GT 63 S draws its own jets on the model's outlet markers
        // (MercedesAmgGt63Exhaust, driven by this same IsBoosting); the extra
        // layers come from NeonExhaustFxAmgLayers.
        if (id == MercedesAmgGt63Visuals.Id)
        {
            exhaustSparks = new ParticleSystem[0]; nitroRigs = new NeonExhaustFx.NitroRig[0];
            NeonExhaustFxAmgLayers.Ensure(gameObject);
            return;
        }
        // Every other car: layered jet (NeonExhaustFx) on its own tailpipes,
        // sized to their diameter. exhaustSparks holds each jet's core.
        Vector3[] outlets = ExhaustOutletPositions(id);
        float scale = NeonExhaustFx.PipeScale(id);
        exhaustSparks = new ParticleSystem[outlets.Length];
        nitroRigs = new NeonExhaustFx.NitroRig[outlets.Length];
        for (int i = 0; i < outlets.Length; i++)
        {
            nitroRigs[i] = NeonExhaustFx.BuildNitro(transform, outlets[i], NeonExhaustFx.Rearward, "Nitro exhaust sparks " + (i + 1), scale, true);
            exhaustSparks[i] = nitroRigs[i].core;
        }
        nitroGlow = NeonExhaustFx.Glow(transform, "Nitro exhaust glow", NeonExhaustFx.GlowPosition(outlets, .30f),
            NeonExhaustFx.NitroGlowColour, NeonExhaustFx.NitroGlowRange);
        nitroLevel = 0f; sparksWereBoosting = false;
    }

    // Common attachment points for nitro and normal exhaust flames.
    public static Vector3[] ExhaustOutletPositions(string id)
    {
        float[] offsets;
        float rear = -2.24f;
        float height;
        switch (id)
        {
            case "bmw":
                offsets = new[] { -.325f, -.242f, .242f, .325f };
                rear = -2.27f; height = -.47f; break;
            case "bmw_m4_f82":
                // The active Vorsteiner body sits below the chassis after its
                // wheel/body alignment; its four outlets are correspondingly lower.
                offsets = new[] { -.357f, -.259f, .259f, .357f };
                rear = -2.27f; height = -.512f; break;
            case "bmw_m4_g82":
                offsets = new[] { -.37f, -.26f, .26f, .37f };
                height = -.38f; break;
            case "bugatti_chiron":
                // Four central tailpipes measured on the normalized Chiron model.
                offsets = new[] { -.144f, -.067f, .067f, .144f };
                rear = -2.095f; height = -.432f; break;
            case "c63_coupe":
                // Follow the selected C63 body's 6 cm visual lowering.
                offsets = new[] { -.569f, -.442f, .442f, .569f };
                rear = -2.27f; height = -.43f; break;
            case "lamborghini_svj":
                // Central high-mounted pipes, measured on the converted SVJ
                // at 4.94 m and bottom Y=-0.70 m. Verify on the live model.
                offsets = new[] { -.312f, .250f };
                rear = -2.38f; height = -.09f; break;
            case "audi_r8_v10_gt":
                offsets = new[] { -.65f, .65f };
                rear = -2.10f; height = -.37f; break;
            case "bmw_m5_f90":
                offsets = new[] { -.63f, -.52f, .52f, .63f };
                rear = -2.40f; height = -.44f; break;
            case "bmw_m8_f92":
                offsets = new[] { -.63f, -.52f, .52f, .63f };
                rear = -2.40f; height = -.40f; break;
            case "nissan_skyline_rb26":
                // This model has a single large left-hand tailpipe.
                offsets = new[] { -.42f };
                rear = -2.30f; height = -.36f; break;
            case "porsche_911_gt2_rs":
                offsets = new[] { -.55f, .55f };
                rear = -2.30f; height = -.33f; break;
            case "porsche_911_turbo_s":
                offsets = new[] { -.48f, -.36f, .36f, .48f };
                rear = -2.30f; height = -.46f; break;
            case "ferrari_laferrari":
                offsets = new[] { -.75f, -.64f, .64f, .75f };
                rear = -2.30f; height = -.44f; break;
            case "porsche_911_gt3_rs_992":
                offsets = new[] { -.06f, .06f };
                rear = -2.20f; height = -.33f; break;
            case "nissan_gtr_r35_nismo":
                // The titanium tubes sit deep in their housing plate (rear-most
                // edge -2.28 m); start just behind it like the AMG outlets.
                // Tube centres measured on the mesh and checked on captures.
                offsets = new[] { -.665f, -.53f, .53f, .665f };
                rear = -2.31f; height = -.325f; break;
            case MercedesAmgGt63Visuals.Id:
                // Four measured tailpipe centres (outer pair 2.4 cm forward).
                return MercedesAmgGt63Visuals.OutletPositions(MercedesAmgGt63Visuals.DefaultBodyOffset);
            case "toyota_supra_a80":
                offsets = new[] { -.55f };
                rear = -2.20f; height = -.40f; break;
            default:
                offsets = new[] { -.52f, .52f };
                height = -.46f; break;
        }
        var positions = new Vector3[offsets.Length];
        for (int i = 0; i < offsets.Length; i++) positions[i] = new Vector3(offsets[i], height, rear);
        return positions;
    }

    private void DestroyExhaustSparks()
    {
        if (exhaustSparks != null)
            foreach (var sparks in exhaustSparks)
                if (sparks != null) Destroy(sparks.gameObject);
        // Materials and textures are shared (NeonExhaustFx) and stay alive.
        if (nitroGlow != null) Destroy(nitroGlow.gameObject);
        nitroGlow = null;
        exhaustSparks = null;
        nitroRigs = null;
        nitroLevel = 0f;
        sparksWereBoosting = false;
    }

    private void OnDisable()
    {
        IsBoosting = false;
        DestroyExhaustSparks();
    }
}
