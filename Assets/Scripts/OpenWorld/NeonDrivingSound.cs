using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Surface loops use the reviewed recordings where available; the generated
// fallbacks keep the vehicle audible if a resource is missing. All loops are
// driven by actual vehicle speed and grounded WheelCollider slip.
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class NeonDrivingSound : MonoBehaviour
{
    public static float TyreGain { get; set; } = 1f;
    public static float EnvironmentGain { get; set; } = 1f;
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleNitro nitro;
    private VillaVehicleSelection selection;
    private Porsche992EngineAudio porscheEngine;
    private PrototypeFollowCamera follow;
    private VillaGarageTransition villa;
    private AudioSource wind, rolling, tyre, nitroSound, nitroHiss, fallbackEngine;
    // Tyre layers (Effekte, CC0 recordings): tyre = sideways drift squeal,
    // spin = driven wheels overspinning, burnout = heavy spin near standstill,
    // lockSource = braking past the grip limit, chirp = short bite on a sudden slip onset.
    private AudioSource spin, burnout, lockSource, chirp;
    private AudioLowPassFilter tyreSurfaceFilter, spinSurfaceFilter, burnoutSurfaceFilter, lockSurfaceFilter;
    private AudioClip windClip, rollingClip, tyreClip, nitroClip, nitroHissClip, engineClip;
    private AudioClip spinClip, burnoutClip, chirpClip;
    private bool nitroWasBoosting;
    private bool ownsRollingClip, ownsTyreClip, ownsNitroClip, ownsNitroHissClip;
    private float slipLevel, groundedFraction, surfaceMix;
    private float sideLevel, spinLevel, lockLevel, spinScrub, onsetLevel, nextChirp;
    private float targetWind, targetRolling, targetTyre, targetNitro, targetEngine;
    private float targetSpin, targetBurnout, targetLock;
    public float SideLevel => sideLevel;
    public float SpinLevel => spinLevel;
    public float LockLevel => lockLevel;
    public float SpinTarget => targetSpin;
    public float BurnoutTarget => targetBurnout;
    public float LockTarget => targetLock;
    public static int ChirpCount { get; private set; }
    public float WindTarget => targetWind;
    public float RollingTarget => targetRolling;
    public float TyreTarget => targetTyre;
    public float NitroTarget => targetNitro;
    public float EngineTarget => targetEngine;
    public float GroundedFraction => groundedFraction;
    public float SlipLevel => slipLevel;
    public AudioSource WindSource => wind;
    public AudioSource RollingSource => rolling;
    public AudioSource TyreSource => tyre;
    public AudioSource NitroSource => nitroSound;
    public AudioSource NitroHissSource => nitroHiss;
    public AudioSource EngineSource => fallbackEngine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetGains() { TyreGain = EnvironmentGain = 1f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() { Install(SceneManager.GetActiveScene(), LoadSceneMode.Single); }

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var vehicle in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (vehicle.gameObject.scene == scene && vehicle.GetComponent<NeonDrivingSound>() == null)
                vehicle.gameObject.AddComponent<NeonDrivingSound>();
        NeonTrafficPassBy.Ensure(scene);
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        nitro = GetComponent<VehicleNitro>();
        windClip = GenerateLoop("Generated wind placeholder", 0);
        rollingClip = Resources.Load<AudioClip>("VehicleAudio/TyreRollRecorded");
        tyreClip = NeonSoundBank.Get("TyreDrift");
        if (tyreClip == null) tyreClip = Resources.Load<AudioClip>("VehicleAudio/TyreSkidRecorded");
        if (rollingClip == null) { rollingClip = GenerateLoop("Generated tyre rolling placeholder", 1); ownsRollingClip = true; }
        if (tyreClip == null) { tyreClip = GenerateLoop("Generated tyre slip placeholder", 2); ownsTyreClip = true; }
        spinClip = NeonSoundBank.Get("TyreSpin");
        if (spinClip == null) spinClip = tyreClip;
        burnoutClip = NeonSoundBank.Get("TyreBurnout");
        chirpClip = NeonSoundBank.Get("TyreChirp");
        nitroClip = NeonSoundBank.Get("NitroFlow");
        if (nitroClip == null) { nitroClip = GenerateLoop("Generated nitro flow", 3); ownsNitroClip = true; }
        nitroHissClip = NeonSoundBank.Get("NitroStart");
        if (nitroHissClip == null) { nitroHissClip = GenerateNitroHiss(); ownsNitroHissClip = true; }
        engineClip = GenerateLoop("Generated engine placeholder", 4);
        wind = CreateSource("Driving wind", windClip);
        rolling = CreateSource("Tyre rolling", rollingClip);
        tyre = CreateSource("Tyre slip", tyreClip);
        tyreSurfaceFilter = tyre.gameObject.AddComponent<AudioLowPassFilter>();
        spin = CreateSource("Tyre wheelspin", spinClip);
        spinSurfaceFilter = spin.gameObject.AddComponent<AudioLowPassFilter>();
        burnout = CreateSource("Tyre burnout", burnoutClip);
        burnoutSurfaceFilter = burnout.gameObject.AddComponent<AudioLowPassFilter>();
        lockSource = CreateSource("Tyre brake lock", tyreClip);
        lockSurfaceFilter = lockSource.gameObject.AddComponent<AudioLowPassFilter>();
        chirp = CreateSource("Tyre chirp", chirpClip);
        chirp.loop = false;
        // Loopback test 03.12.: the tyre layers sat 14-16 dB under the engine. Own tyres stay
        // full-volume out to the chase camera (min 6 m) and lean more 2D, like racing games do.
        foreach (var close in new[] { tyre, spin, burnout, lockSource, chirp }) { close.spatialBlend = .35f; close.minDistance = 6f; }
        nitroSound = CreateSource("Nitro flow", nitroClip);
        nitroHiss = CreateSource("Nitro activation hiss", nitroHissClip);
        nitroHiss.loop = false;
        fallbackEngine = CreateSource("Synthetic fallback engine", engineClip);
        fallbackEngine.spatialBlend = 0f;
    }

    private AudioSource CreateSource(string label, AudioClip clip)
    {
        var child = new GameObject(label);
        child.transform.SetParent(transform, false);
        var source = child.AddComponent<AudioSource>();
        source.clip = clip; source.loop = true; source.playOnAwake = false;
        source.spatialBlend = .55f; source.minDistance = 3f; source.maxDistance = 45f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.volume = 0f;
        return source;
    }

    private void FixedUpdate()
    {
        if (car == null || car.wheels == null) { slipLevel = groundedFraction = 0f; return; }
        int total = 0, grounded = 0, paved = 0;
        float maximumSlip = 0f, summedSlip = 0f;
        float maxSide = 0f, sumSide = 0f, maxSpin = 0f, sumSpin = 0f, maxLock = 0f, sumLock = 0f, sumSpinScrub = 0f;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null || !wheel.collider.enabled) continue;
            total++;
            if (!wheel.collider.GetGroundHit(out WheelHit hit) || hit.force <= 1f) continue;
            grounded++;
            var surface = NeonTyreSurface.Sample(hit.collider);
            if (surface.kind == NeonTyreSurface.Kind.Asphalt || surface.kind == NeonTyreSurface.Kind.Unknown) paved++;
            Vector3 velocity = body.GetPointVelocity(hit.point);
            float tread = wheel.collider.rpm * (2f * Mathf.PI / 60f) * wheel.collider.radius;
            float scrub = Mathf.Abs(tread - Vector3.Dot(velocity, hit.forwardDir));
            float lateral = Mathf.Abs(Vector3.Dot(velocity, hit.sidewaysDir));
            float wheelSlip = NeonTyreEffects.FrictionResponse(hit.forwardSlip, hit.sidewaysSlip,
                scrub, lateral, velocity.magnitude, wheel.driven,
                wheel.collider.brakeTorque > 10f || car.BrakeInput || car.HandbrakeInput, wheel.collider.motorTorque);
            float wetness = Mathf.Max(surface.wetness, NeonWeatherSystem.ContactWetness(hit.collider, hit.point));
            float wet = Mathf.Lerp(1f, .65f, wetness);
            wheelSlip *= wet;
            maximumSlip = Mathf.Max(maximumSlip, wheelSlip);
            summedSlip += wheelSlip;
            // Split the same measured contact slip by its direction, so each
            // kind of slide gets its own recording (as racing games layer them).
            bool braking = wheel.collider.brakeTorque > 10f || car.BrakeInput || car.HandbrakeInput;
            float ground = Vector3.Dot(velocity, hit.forwardDir);
            float side = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.38f, 1.25f, Mathf.Abs(hit.sidewaysSlip))) *
                         Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 5f, lateral)) * wet;
            float overspin = Mathf.Abs(tread) - Mathf.Abs(ground);
            float spinning = wheel.driven && overspin > 1.3f
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.46f, 1.5f, Mathf.Abs(hit.forwardSlip))) *
                  Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.3f, 8f, scrub)) * wet : 0f;
            // Lower onset than a full lock: hard ABS braking at the limit is audible too.
            float locking = braking && velocity.magnitude > 1.5f && -overspin > .8f
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.26f, 1.2f, Mathf.Abs(hit.forwardSlip))) *
                  Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 7f, scrub)) * wet : 0f;
            maxSide = Mathf.Max(maxSide, side); sumSide += side;
            maxSpin = Mathf.Max(maxSpin, spinning); sumSpin += spinning;
            maxLock = Mathf.Max(maxLock, locking); sumLock += locking;
            if (spinning > 0f) sumSpinScrub += scrub;
        }
        groundedFraction = total > 0 ? grounded / (float)total : 0f;
        surfaceMix = grounded > 0 ? paved / (float)grounded : 0f;
        // A single noisy contact should not make four tyres squeal. Retain some
        // peak contribution so a locked rear wheel remains audible.
        float target = grounded > 0 ? .35f * maximumSlip + .65f * summedSlip / grounded : 0f;
        slipLevel = Mathf.MoveTowards(slipLevel, target, (target > slipLevel ? 3.5f : 2f) * Time.fixedDeltaTime);
        float dt = Time.fixedDeltaTime;
        float sideTarget = grounded > 0 ? .35f * maxSide + .65f * sumSide / grounded : 0f;
        float spinTarget = grounded > 0 ? .45f * maxSpin + .55f * sumSpin / grounded : 0f;
        float lockTarget = grounded > 0 ? .40f * maxLock + .60f * sumLock / grounded : 0f;
        float onsetBefore = Mathf.Max(spinLevel, lockLevel);
        sideLevel = Mathf.MoveTowards(sideLevel, sideTarget, (sideTarget > sideLevel ? 3.5f : 2f) * dt);
        spinLevel = Mathf.MoveTowards(spinLevel, spinTarget, (spinTarget > spinLevel ? 5f : 2.5f) * dt);
        lockLevel = Mathf.MoveTowards(lockLevel, lockTarget, (lockTarget > lockLevel ? 5f : 3f) * dt);
        spinScrub = Mathf.Lerp(spinScrub, sumSpin > 0f ? sumSpinScrub / Mathf.Max(1, grounded) : 0f, 1f - Mathf.Exp(-dt / .2f));
        // A slip that jumps from grip to slide within a few steps gets a chirp.
        float onset = Mathf.Max(spinTarget, lockTarget);
        onsetLevel = Mathf.Max(onsetLevel - dt * 4f, onsetBefore);
        if (onset > .30f && onsetLevel < .06f) pendingChirp = true;
    }
    private bool pendingChirp;

    private void Update()
    {
        if (car == null) return;
        if (villa == null) villa = GetComponent<VillaGarageTransition>();
        if (nitro == null) nitro = GetComponent<VehicleNitro>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
        bool inside = follow != null && follow.isActiveAndEnabled && follow.IsFirstPerson;
        bool simulationPaused = Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        bool paused = simulationPaused || (villa != null && villa.InVilla);
        float speed = Mathf.Max(0f, car.SpeedKmh);
        float speed01 = Mathf.InverseLerp(12f, 230f, speed);
        float roll01 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, 125f, speed));
        float cockpit = inside ? .58f : 1f;
        float env = Mathf.Clamp01(EnvironmentGain), tyres = Mathf.Clamp01(TyreGain);
        string vehicleId = selection != null ? selection.ActiveVehicleId : "bmw";
        bool porsche = vehicleId == "porsche_911_turbo_s" || vehicleId == "porsche_911_gt2_rs";
        targetWind = paused ? 0f : (porsche ? .10f : .28f) * speed01 * cockpit * env;
        targetRolling = paused ? 0f : .15f * roll01 * groundedFraction * cockpit * NeonGameSettings.EngineVolume;
        // Loose surfaces favour low rolling/scrub texture over asphalt squeal.
        // Both layers still follow measured contact slip, never a throttle flag.
        if (!paused) targetRolling += .06f * slipLevel * (1f-surfaceMix) * groundedFraction * cockpit * tyres * NeonGameSettings.EngineVolume;
        float tyreMix = paused ? 0f : groundedFraction * Mathf.Lerp(.20f, 1f, surfaceMix) * cockpit * tyres * NeonGameSettings.EngineVolume;
        float burnMix = Mathf.InverseLerp(45f, 12f, speed);
        targetTyre = .62f * sideLevel * tyreMix;
        targetSpin = .55f * spinLevel * Mathf.Lerp(1f, .55f, burnMix) * tyreMix;
        targetBurnout = burnoutClip != null ? .62f * spinLevel * burnMix * tyreMix : 0f;
        targetLock = .62f * lockLevel * tyreMix;
        float cutoff = Mathf.Lerp(1600f, 22000f, surfaceMix);
        tyreSurfaceFilter.cutoffFrequency = cutoff; spinSurfaceFilter.cutoffFrequency = cutoff;
        burnoutSurfaceFilter.cutoffFrequency = cutoff; lockSurfaceFilter.cutoffFrequency = cutoff;
        bool nitroActive = !paused && nitro != null && nitro.isActiveAndEnabled && nitro.IsBoosting;
        targetNitro = nitroActive ? (porsche ? .045f : .075f) * cockpit * NeonGameSettings.NitroVolume : 0f;
        // Do not substitute a generated engine for the chosen SVJ recording
        // while its FMOD events are loading or if they fail to initialize.
        bool hasRecordedEngine = vehicleId == "bmw" || vehicleId == "bmw_m4_f82" ||
            vehicleId == "bmw_m4_g82" || vehicleId == "lamborghini_svj" || vehicleId == "ferrari_laferrari" || vehicleId == "bugatti_chiron";
        if (porsche)
        {
            if (porscheEngine == null) porscheEngine = GetComponent<Porsche992EngineAudio>();
            hasRecordedEngine = porscheEngine != null && porscheEngine.Ready;
        }
        // The selected M8 sound is the original mod; do not overlay a
        // generated fallback during bank loading or after a loading error.
        if (vehicleId == "bmw_m8_f92" || vehicleId == "bmw_m5_f90" || vehicleId == "porsche_911_gt3_rs_992") hasRecordedEngine = true;
        if (vehicleId == "audi_r8_v10_gt")
        {
            var r8Engine = GetComponent<AudiR8V10FmodEngine>();
            hasRecordedEngine = r8Engine != null && r8Engine.ShouldReplaceLegacy;
        }
        if (vehicleId == "nissan_skyline_rb26")
        {
            var skylineEngine = GetComponent<SkylineRB26FmodEngine>();
            hasRecordedEngine = skylineEngine != null && skylineEngine.ShouldReplaceLegacy;
        }
        if (vehicleId == "nissan_gtr_r35_nismo") hasRecordedEngine = true;
        if (vehicleId == "toyota_supra_a80")
        {
            var supraAudio = GetComponent<SupraTurboRecordedAudio>();
            hasRecordedEngine = supraAudio != null && supraAudio.Ready;
        }
        if (vehicleId == MercedesAmgGt63Visuals.Id)
        {
            var amgEngine = GetComponent<MercedesAmgGt63EngineAudio>();
            hasRecordedEngine = amgEngine != null && amgEngine.Ready;
        }
        float revs = Mathf.InverseLerp(850f, car.MaxEngineRpm, car.EngineRpm);
        float engineLoad = Mathf.Clamp01(Mathf.Abs(car.ThrottleInput));
        // Recorded/FMOD M4 sounds remain the only engine sources on those cars.
        // This non-recorded fallback ensures the remaining vehicles are not silent.
        targetEngine = !simulationPaused && !hasRecordedEngine && !(GetComponent<VehicleAudioController>()?.HasEngineAudio ?? false) && car.EngineRunning
            ? Mathf.Lerp(.11f, .20f, engineLoad) * Mathf.Lerp(.8f, 1f, revs) * NeonGameSettings.EngineVolume : 0f;
        wind.pitch = Mathf.Lerp(.72f, 1.25f, speed01);
        rolling.pitch = Mathf.Lerp(.86f, 1.08f, roll01) * Mathf.Lerp(.91f, 1f, surfaceMix);
        // A slow, small wander keeps a held drift from sounding like a fixed loop.
        float wander = 1f + .012f * Mathf.Sin(Time.time * 1.7f) + .008f * Mathf.Sin(Time.time * 4.3f + 1.1f);
        tyre.pitch = Mathf.Lerp(.93f, 1.06f, Mathf.InverseLerp(0f, 130f, speed)) * Mathf.Lerp(.93f, 1f, surfaceMix) * (1f + .04f * sideLevel) * wander;
        spin.pitch = Mathf.Lerp(.90f, 1.16f, Mathf.InverseLerp(1.5f, 20f, spinScrub)) * Mathf.Lerp(.93f, 1f, surfaceMix);
        burnout.pitch = Mathf.Lerp(.90f, 1.10f, Mathf.InverseLerp(2f, 22f, spinScrub));
        lockSource.pitch = 1.12f * Mathf.Lerp(.95f, 1.05f, Mathf.InverseLerp(0f, 130f, speed)) * Mathf.Lerp(.93f, 1f, surfaceMix) / wander;
        nitroSound.pitch = Mathf.Lerp(.85f, 1.15f, speed01);
        float timbre = vehicleId == "c63_coupe" ? .84f : .95f;
        fallbackEngine.pitch = timbre * Mathf.Lerp(.72f, 2.35f, revs);
        if(env<=0f)wind.volume=0f;
        if(NeonGameSettings.EngineVolume<=0f){rolling.volume=0f;tyre.volume=0f;}
        if(NeonGameSettings.EngineVolume<=0f||tyres<=0f){tyre.volume=spin.volume=burnout.volume=lockSource.volume=0f;}
        UpdateLoop(wind, targetWind);
        UpdateSurfaceLoop(rolling, targetRolling, paused, .24f, .35f);
        UpdateSurfaceLoop(tyre, targetTyre, paused, .10f, .22f);
        UpdateSurfaceLoop(spin, targetSpin, paused, .06f, .20f);
        UpdateSurfaceLoop(burnout, targetBurnout, paused, .12f, .30f);
        UpdateSurfaceLoop(lockSource, targetLock, paused, .05f, .14f);
        if (pendingChirp)
        {
            pendingChirp = false;
            if (!paused && chirp.clip != null && Time.time >= nextChirp && tyreMix > 0f)
            {
                nextChirp = Time.time + .7f;
                chirp.pitch = UnityEngine.Random.Range(.94f, 1.08f);
                chirp.volume = .50f * tyreMix;
                chirp.Play();
                ChirpCount++;
            }
        }
        UpdateNitro(nitroActive, cockpit);
        UpdateLoop(fallbackEngine, targetEngine);
    }

    private void UpdateNitro(bool active, float cockpit)
    {
        float gain = NeonGameSettings.NitroVolume;
        if (active && !nitroWasBoosting && gain > 0f)
        {
            // Reuse one voice, so rapid presses never stack activation hisses.
            nitroHiss.Stop();
            nitroHiss.volume = 0f;
            nitroHiss.Play();
        }
        nitroWasBoosting = active;
        if (gain <= 0f)
        {
            nitroSound.volume = 0f;
            nitroSound.Stop();
            nitroHiss.volume = 0f;
            nitroHiss.Stop();
            return;
        }
        UpdateSurfaceLoop(nitroSound, targetNitro, false, .12f, .22f);
        float hissTarget = active ? .11f * cockpit * gain : 0f;
        float timeConstant = active ? .025f : .10f;
        nitroHiss.volume = Mathf.Lerp(nitroHiss.volume, hissTarget,
            1f - Mathf.Exp(-Time.unscaledDeltaTime / timeConstant));
        if (!active && nitroHiss.volume <= .001f && nitroHiss.isPlaying) nitroHiss.Stop();
    }

    private static void UpdateSurfaceLoop(AudioSource source, float target, bool paused, float attack, float release)
    {
        if (source == null || source.clip == null) return;
        float timeConstant = paused ? .04f : (target > source.volume ? attack : release);
        float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / timeConstant);
        source.volume = Mathf.Lerp(source.volume, target, blend);
        if (source.volume > .001f && !source.isPlaying)
        {
            if (source.clip.length > 1.5f) source.time = UnityEngine.Random.Range(0f, source.clip.length * .9f);
            source.Play();
        }
        else if (target <= .0001f && source.volume <= .001f && source.isPlaying) source.Stop();
    }

    private static void UpdateLoop(AudioSource source, float target)
    {
        if (source == null || source.clip == null) return;
        source.volume = Mathf.MoveTowards(source.volume, target, 2.5f * Time.unscaledDeltaTime);
        if (source.volume > .001f && !source.isPlaying) source.Play();
        else if (target <= .0001f && source.volume <= .001f && source.isPlaying) source.Stop();
    }

    // Locally synthesized band-limited noise plus harmonics. Loop boundaries
    // overlap/crossfade; clips are allocated once per active car, not per frame.
    private static AudioClip GenerateLoop(string label, int kind)
    {
        const int rate = 22050, overlap = 1024;
        int length = rate * ((kind == 1 || kind == 2) ? 5 : 2);
        var raw = new float[length + overlap];
        uint state = 0x91e10da5u + (uint)kind * 0x13579bdu;
        float slow = 0f, medium = 0f, lowBand = 0f, lowMotion = 0f, highBand = 0f, highMotion = 0f;
        for (int i = 0; i < raw.Length; i++)
        {
            state = state * 1664525u + 1013904223u;
            float noise = ((state >> 8) / 8388608f) - 1f;
            slow += .035f * (noise - slow);
            medium += .18f * (noise - medium);
            float t = i / (float)rate;
            switch (kind)
            {
                case 0: raw[i] = Mathf.Clamp((medium - slow) * .75f + slow * .35f, -1f, 1f); break;
                case 1: raw[i] = Mathf.Clamp(slow * .95f + (medium - slow) * .52f, -1f, 1f); break;
                case 2:
                    // Filtered friction noise avoids a fixed musical chord and
                    // rapid pulsing throughout a brake or slide.
                    lowBand += .15f * lowMotion;
                    lowMotion += .15f * (noise - lowBand - .48f * lowMotion);
                    highBand += .32f * highMotion;
                    highMotion += .32f * (noise - highBand - .55f * highMotion);
                    raw[i] = Mathf.Clamp(lowMotion * .42f + highMotion * .18f + (medium - slow) * .32f, -1f, 1f);
                    break;
                case 3:
                    raw[i] = Mathf.Clamp((medium - slow) * .48f + slow * .15f, -1f, 1f);
                    break;
                default:
                    raw[i] = Mathf.Clamp(.42f * Mathf.Sin(2f * Mathf.PI * 42f * t) +
                        .20f * Mathf.Sin(2f * Mathf.PI * 84f * t) +
                        .12f * Mathf.Sin(2f * Mathf.PI * 126f * t) +
                        .06f * Mathf.Sin(2f * Mathf.PI * 168f * t) + slow * .22f, -1f, 1f);
                    break;
            }
        }
        var samples = new float[length];
        Array.Copy(raw, samples, length);
        for (int i = 0; i < overlap; i++)
        {
            float blend = i / (float)overlap;
            samples[i] = Mathf.Lerp(raw[length + i], raw[i], blend);
        }
        var clip = AudioClip.Create(label, length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip GenerateNitroHiss()
    {
        const int rate = 22050;
        int length = Mathf.RoundToInt(rate * .32f);
        var samples = new float[length];
        uint state = 0x4ab21c3du;
        float low = 0f;
        for (int i = 0; i < length; i++)
        {
            state = state * 1664525u + 1013904223u;
            float noise = ((state >> 8) / 8388608f) - 1f;
            low += .20f * (noise - low);
            float t = i / (float)rate;
            float envelope = Mathf.Min(1f, t / .012f) * Mathf.Exp(-t * 12f);
            samples[i] = (noise - low) * .55f * envelope;
        }
        var clip = AudioClip.Create("Generated nitro activation hiss", length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void OnDisable()
    {
        nitroWasBoosting = false;
        targetNitro = 0f;
        if (nitroSound != null) nitroSound.volume = 0f;
        if (nitroHiss != null) { nitroHiss.volume = 0f; nitroHiss.Stop(); }
        if (wind != null) wind.Stop(); if (rolling != null) rolling.Stop(); if (tyre != null) tyre.Stop(); if (nitroSound != null) nitroSound.Stop(); if (fallbackEngine != null) fallbackEngine.Stop();
        if (spin != null) spin.Stop(); if (burnout != null) burnout.Stop(); if (lockSource != null) lockSource.Stop(); if (chirp != null) chirp.Stop();
        sideLevel = spinLevel = lockLevel = 0f; pendingChirp = false;
    }
    private void OnDestroy()
    {
        if (wind != null) Destroy(wind.gameObject); if (rolling != null) Destroy(rolling.gameObject); if (tyre != null) Destroy(tyre.gameObject); if (nitroSound != null) Destroy(nitroSound.gameObject); if (nitroHiss != null) Destroy(nitroHiss.gameObject); if (fallbackEngine != null) Destroy(fallbackEngine.gameObject);
        if (spin != null) Destroy(spin.gameObject); if (burnout != null) Destroy(burnout.gameObject); if (lockSource != null) Destroy(lockSource.gameObject); if (chirp != null) Destroy(chirp.gameObject);
        // Clips from NeonSoundBank are shared between cars and stay cached.
        if (windClip != null) Destroy(windClip); if (ownsRollingClip && rollingClip != null) Destroy(rollingClip); if (ownsTyreClip && tyreClip != null) Destroy(tyreClip); if (ownsNitroClip && nitroClip != null) Destroy(nitroClip); if (ownsNitroHissClip && nitroHissClip != null) Destroy(nitroHissClip); if (engineClip != null) Destroy(engineClip);
    }
}
