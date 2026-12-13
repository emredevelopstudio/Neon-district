using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Plays mboyd5's 2JZ 2.3 sound mod (7k rpm variant, chosen by ear over 7.5k/8.5k) through the existing FMOD
// integration. Replaced Dreaddarven's 900 hp bank, whose recordings sounded a
// third below the requested rpm and did not resemble a 2JZ in the game.
// The original vehicle bank is kept unchanged; the existing common bank supplies mixer buses.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
[DefaultExecutionOrder(32100)]
public sealed class Supra900FmodEngine : MonoBehaviour
{
    private const string CarBank = "Toyota-Supra-2JZ-mboyd5-7000.bank";
    private const string FilterPlugin = "VehicleAudio/FMOD-DistanceFilter-2.02.34-x64.dll";
    private const string GainPlugin = "VehicleAudio/Neon-FMOD-Gain-x64.dll";
    private const string OutsideEvent = "{ca65dc36-c77e-4578-9f77-acf460dbc333}"; // engine_ext
    private const string InsideEvent = "{0f36224e-063b-448b-b8fb-9eede1ef2095}"; // engine_int

    private PrototypeCarController car;
    private VehicleTuning tuning;
    private bool AudioRunning => tuning != null ? tuning.AudioRunning : car.EngineRunning;
    private float AudioRpm => tuning != null ? tuning.AudioRpm : car.EngineRpm;
    private float AudioThrottle => tuning != null ? tuning.AudioThrottle : car.ThrottleInput;
    private bool AudioLimiterActive => (tuning == null || !tuning.ShopOpen) && (car.IsLimiterActive || car.LimiterCutAmount > 0f);
    private VillaVehicleSelection selection;
    private PrototypeFollowCamera followCamera;
    private Supra900Effects effects;
    private M4ExhaustBubbles flames;
    // Smoothed engine load fed to the bank's "throttle" parameter: the pedal,
    // cut by the ignition during gear changes and at the rev limiter.
    private float engineLoad;
    internal float EngineLoad => engineLoad;
    internal float Boost => effects != null ? effects.Boost : 0f;
    internal int BackfireCount => effects != null ? effects.BackfireCount : 0;
    internal int ShiftSoundCount => effects != null ? effects.ShiftCount : 0;
    internal int BlowOffCount => effects != null ? effects.BlowOffCount : 0;
    private FMOD.Studio.System soundSystem;
    private FMOD.System coreSystem;
    private FMOD.Studio.Bank masterBank;
    private FMOD.Studio.Bank carBank;
    private FMOD.Studio.EventDescription outsideDescription;
    private FMOD.Studio.EventDescription insideDescription;
    private FMOD.Studio.EventInstance outside;
    private FMOD.Studio.EventInstance inside;
    private FMOD.Studio.PARAMETER_DESCRIPTION outsideRpm, outsideThrottle, insideRpm, insideThrottle;
    private bool ready;
    private bool initialized;
    private bool playing;
    private bool failed;
    private bool pluginLoaded;
    private bool gainPluginLoaded;
    private uint gainPluginHandle;
    private bool gamePaused, outsideWasPaused, insideWasPaused;
    private uint pluginHandle;
    private float insideBlend;

    // A live event has passed loading and startup checks. Listening in the game
    // remains necessary to assess the mix and the local test mixer routing.
    public bool PlaybackReady => ready && playing && !failed;
    public bool ShouldReplaceLegacy => PlaybackReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() => Install(SceneManager.GetActiveScene(), LoadSceneMode.Single);

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var target in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (target.gameObject.scene == scene && target.GetComponent<Supra900FmodEngine>() == null)
                target.gameObject.AddComponent<Supra900FmodEngine>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
    }

    // Read the driving and workshop controls after their Update/LateUpdate work.
    private void LateUpdate()
    {
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        Diagnose();
        SetGamePaused(Time.timeScale <= 0f || NeonPauseMenu.IsPaused);
        if (gamePaused) { if (initialized) soundSystem.update(); return; }
        if (failed) return;
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        bool shouldPlay = selection != null && selection.ActiveVehicleId == "toyota_supra_a80" && AudioRunning;
        if (!shouldPlay)
        {
            if (playing) StopInstances();
            if (initialized) Check(soundSystem.update(), "update");
            return;
        }

        if (!initialized && !Initialize()) return;
        if (!ready && !FinishSampleLoading()) return;

        if (followCamera == null) followCamera = FindFirstObjectByType<PrototypeFollowCamera>();
        bool firstPerson = tuning != null && tuning.ShopOpen
            ? tuning.ShopInteriorView
            : followCamera != null && followCamera.isActiveAndEnabled && followCamera.IsFirstPerson;
        insideBlend = Mathf.MoveTowards(insideBlend, firstPerson ? 1f : 0f, Time.deltaTime * 4f);
        UpdateEngineLoad(Time.deltaTime);
        // The exterior engine sound is used for every camera view.
        const float bankHeadroom = .11f; // mboyd5 bank is ~2.7 dB louder than the former bank
        float volume=bankHeadroom*NeonGameSettings.MasterVolume*NeonGameSettings.EngineVolume;
        if (!Check(outside.setVolume(volume), "outside volume") ||
            !Check(inside.setVolume(0f), "inside volume") ||
            !SetControls(outside, outsideRpm, outsideThrottle) ||
            !SetControls(inside, insideRpm, insideThrottle)) return;

        var camera = Camera.main;
        if (camera != null && !Check(soundSystem.setListenerAttributes(0, FMODUnity.RuntimeUtils.To3DAttributes(camera.transform)), "listener")) return;
        // The bank uses listener distance and angle to mix its original samples.
        // Attach the source to the Supra's front engine, not the moving camera.
        var position = FMODUnity.RuntimeUtils.To3DAttributes(transform);
        position.position = FMODUnity.RuntimeUtils.ToFMODVector(transform.TransformPoint(0f, .35f, 1.1f));
        // Assetto Corsa banks expect engine_ext, limiter and backfires at the
        // exhaust with the event facing out of the tail pipe: their built-in
        // cone filter then sounds open from behind and muffled from the front.
        // Facing forward from the engine bay made the chase view hear the dull side.
        var exhaust = position; exhaust.position = FMODUnity.RuntimeUtils.ToFMODVector(transform.TransformPoint(ExhaustOutlet));
        exhaust.forward = FMODUnity.RuntimeUtils.ToFMODVector(-transform.forward);
        var gearbox = position; gearbox.position = FMODUnity.RuntimeUtils.ToFMODVector(transform.TransformPoint(0f, .05f, .25f));
        if (!Check(outside.set3DAttributes(exhaust), "outside position") ||
            !Check(inside.set3DAttributes(position), "inside position")) return;
        if (!playing)
        {
            if (!Check(outside.start(), "start outside engine") || !Check(inside.start(), "start inside engine")) return;
            playing = true;
        }
        BindFlames();
        if (effects != null)
        {
            bool shop = tuning != null && tuning.ShopOpen;
            var profile = GetComponent<NeonTuningProfile>();
            effects.Update(new Supra900Effects.Frame {
                engine = position, exhaust = exhaust, gearbox = gearbox, inside = insideBlend,
                pedal = Mathf.Clamp01(Mathf.Abs(AudioThrottle)), load = engineLoad, rpm = AudioRpm, maxRpm = car.MaxEngineRpm,
                dt = Time.deltaTime, now = Time.unscaledTime, tuningStage = car.EngineTuningStage,
                exhaustStage = profile != null ? profile.CatalogStage(NeonWorkshopCatalog.Exhaust, true) : 0f,
                gear = car.GearLabel, shifting = !shop && car.ShiftTimeRemaining > 0f, limiterActive = AudioLimiterActive,
                workshop = shop, loudBlowOff = tuning != null && tuning.TurboWhistleEnabled });
        }
        Check(soundSystem.update(), "update");
    }

    private static readonly Vector3 ExhaustOutlet = VehicleNitro.ExhaustOutletPositions("toyota_supra_a80")[0];

    // Player.log line on every state change of the Supra engine audio (and every
    // 20 s while it should play), so silent sessions can be diagnosed afterwards.
    private string diagnosticState;
    private float diagnosticNext;
    private void Diagnose()
    {
        if (selection == null || selection.ActiveVehicleId != "toyota_supra_a80") { diagnosticState = null; return; }
        bool running = AudioRunning;
        string state = "running=" + running + " paused=" + gamePaused + " failed=" + failed + " initialized=" + initialized +
            " ready=" + ready + " playing=" + playing + " output=" + (NeonAudioOutput.OutputMuted ? "muted" : "on") +
            " engineVolume=" + NeonGameSettings.EngineVolume.ToString("F2") + " master=" + NeonGameSettings.MasterVolume.ToString("F2");
        bool due = running && Time.unscaledTime >= diagnosticNext;
        if (state == diagnosticState && !due) return;
        diagnosticState = state; diagnosticNext = Time.unscaledTime + 20f;
        string evt = "";
        if (outside.isValid() && outside.getVolume(out float v) == FMOD.RESULT.OK && outside.getPlaybackState(out var ps) == FMOD.RESULT.OK)
            evt = " outsideVolume=" + v.ToString("F3") + " outsideState=" + ps;
        var cam = Camera.main;
        string listener = cam != null ? " listener=" + cam.name + " distance=" + Vector3.Distance(cam.transform.position, transform.position).ToString("F1") + "m" : " listener=none";
        Debug.Log("SUPRA AUDIO STATE " + state + evt + listener + " rpm=" + AudioRpm.ToString("F0") + " inside=" + insideBlend.ToString("F2"));
    }

    private void UpdateEngineLoad(float dt)
    {
        float pedal = Mathf.Clamp01(Mathf.Abs(AudioThrottle));
        float target = pedal;
        if (tuning == null || !tuning.ShopOpen)
        {
            // The ECU cuts ignition while the gearbox changes ratio, so the
            // recording must drop to its overrun layer instead of sweeping
            // the full-load samples down with the falling crank speed.
            if (car.ShiftTimeRemaining > 0f) target = Mathf.Min(target, .06f);
            target *= 1f - .8f * Mathf.Clamp01(car.LimiterCutAmount);
        }
        // Manifold pressure follows the throttle plate within ~0.1 s; this also
        // removes hard layer switches from digital (keyboard) pedal input.
        float tau = target > engineLoad ? .06f : .09f;
        engineLoad = dt <= 0f ? target : Mathf.Lerp(engineLoad, target, 1f - Mathf.Exp(-dt / tau));
    }

    private void BindFlames()
    {
        if (flames != null) return;
        flames = GetComponent<M4ExhaustBubbles>();
        if (flames != null) flames.FlameSequenceStarted += OnFlame;
    }

    private void OnFlame(float revs)
    {
        if (selection != null && selection.ActiveVehicleId == "toyota_supra_a80") effects?.RequestFlameBackfire();
    }

    internal static float OutsideWeight(float blend) => Mathf.Cos(Mathf.Clamp01(blend) * Mathf.PI * .5f);
    internal static float InsideWeight(float blend) => Mathf.Sin(Mathf.Clamp01(blend) * Mathf.PI * .5f);

    // This component owns a separate FMOD system, unaffected by
    // AudioListener.pause. Preserve each event's original pause state.
    public void SetGamePaused(bool pause)
    {
        if (pause == gamePaused) return;
        gamePaused = pause;
        effects?.SetPaused(pause);
        if (pause)
        {
            outsideWasPaused = insideWasPaused = false;
            if (outside.isValid()) { outside.getPaused(out outsideWasPaused); outside.setPaused(true); }
            if (inside.isValid()) { inside.getPaused(out insideWasPaused); inside.setPaused(true); }
        }
        else
        {
            if (outside.isValid()) outside.setPaused(outsideWasPaused);
            if (inside.isValid()) inside.setPaused(insideWasPaused);
        }
        if (initialized) soundSystem.update();
    }

    private bool Initialize()
    {
        string masterPath = Path.Combine(Application.streamingAssetsPath, "VehicleAudio", "BOOGAMANKUS-M3E92-V22-common.bank");
        string carPath = Path.Combine(Application.streamingAssetsPath, "VehicleAudio", CarBank);
        string pluginPath = Path.Combine(Application.streamingAssetsPath, FilterPlugin);
        string gainPluginPath = Path.Combine(Application.streamingAssetsPath, GainPlugin);
        if ((Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer) ||
            IntPtr.Size != 8 || !File.Exists(masterPath) || !File.Exists(carPath) || !File.Exists(pluginPath) || !File.Exists(gainPluginPath))
        {
            Debug.LogWarning("Supra 900 FMOD playback needs both Windows x64 DSP plugins and both sound banks; Supra 900 engine audio unavailable.", this);
            failed = true;
            return false;
        }
        try
        {
            if (!Check(FMOD.Studio.System.create(out soundSystem), "create system") ||
                !Check(soundSystem.getCoreSystem(out coreSystem), "get core system"))
            {
                Cleanup();
                return false;
            }
            bool studioTuned = ConfigureStudioResponse();
            // A shorter mixer block makes pedal/RPM updates reach the output
            // sooner. Keep four blocks for stability and fall back to FMOD's
            // defaults if the device cannot accept this setting.
            FMOD.RESULT bufferResult = coreSystem.setDSPBufferSize(512, 4);
            if (bufferResult != FMOD.RESULT.OK)
                Debug.LogWarning("Supra 900 FMOD could not reduce the mixer buffer; using the default: " + bufferResult, this);
            FMOD.RESULT initResult = soundSystem.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero);
            if (initResult != FMOD.RESULT.OK && (bufferResult == FMOD.RESULT.OK || studioTuned))
            {
                // Some devices reject the requested size only when opened.
                // Recreate the system to retry with the device defaults.
                Debug.LogWarning("Supra 900 FMOD low-latency output failed; retrying with the default buffer: " + initResult, this);
                soundSystem.release();
                soundSystem.clearHandle();
                coreSystem.clearHandle();
                if (!Check(FMOD.Studio.System.create(out soundSystem), "recreate system") ||
                    !Check(soundSystem.getCoreSystem(out coreSystem), "get fallback core system"))
                {
                    Cleanup();
                    return false;
                }
                initResult = soundSystem.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero);
            }
            if (!Check(initResult, "initialize") ||
                !Check(NeonAudioOutput.Register(coreSystem), "apply output mute") ||
                !LoadFilter(pluginPath) ||
                !LoadGain(gainPluginPath) ||
                !Check(soundSystem.loadBankFile(masterPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out masterBank), "load master bank") ||
                !Check(soundSystem.loadBankFile(carPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "load Supra 900 bank") ||
                !LoadEngine(OutsideEvent, out outsideDescription, out outsideRpm, out outsideThrottle) ||
                !LoadEngine(InsideEvent, out insideDescription, out insideRpm, out insideThrottle))
            {
                Cleanup();
                return false;
            }
            effects = new Supra900Effects(soundSystem, transform);
            initialized = true;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Supra 900 FMOD initialization failed: " + error.Message, this);
            failed = true;
            Cleanup();
            return false;
        }
    }

    private bool ConfigureStudioResponse()
    {
        // Run the Supra 900's asynchronous Studio updates at roughly one mixer block
        // instead of the default 20 ms; use FMOD defaults if this is rejected.
        var settings = new FMOD.Studio.ADVANCEDSETTINGS { studioupdateperiod = 10 };
        FMOD.RESULT result = soundSystem.setAdvancedSettings(settings);
        if (result != FMOD.RESULT.OK)
            Debug.LogWarning("Supra 900 FMOD could not shorten the Studio update period; using the default: " + result, this);
        return result == FMOD.RESULT.OK;
    }

    private bool LoadFilter(string path)
    {
        if (!Check(coreSystem.loadPlugin(path, out pluginHandle), "load distance filter")) return false;
        pluginLoaded = true;
        return true;
    }

    private bool LoadGain(string path)
    {
        if (!Check(coreSystem.loadPlugin(path, out gainPluginHandle), "load gain plugin")) return false;
        gainPluginLoaded = true;
        return true;
    }

    private bool LoadEngine(string eventId, out FMOD.Studio.EventDescription description,
        out FMOD.Studio.PARAMETER_DESCRIPTION rpm, out FMOD.Studio.PARAMETER_DESCRIPTION throttle)
    {
        description = default;
        rpm = default;
        throttle = default;
        if (!Check(FMOD.Studio.Util.parseID(eventId, out var guid), "parse event ID") ||
            !Check(soundSystem.getEventByID(guid, out description), "find engine event") ||
            !Check(description.getParameterDescriptionByName("rpms", out rpm), "find rpm parameter") ||
            !Check(description.getParameterDescriptionByName("throttle", out throttle), "find throttle parameter") ||
            !Check(description.loadSampleData(), "load engine samples")) return false;
        return true;
    }

    private bool FinishSampleLoading()
    {
        if (!Check(soundSystem.update(), "update while loading") ||
            !Check(outsideDescription.getSampleLoadingState(out var outsideState), "outside sample status") ||
            !Check(insideDescription.getSampleLoadingState(out var insideState), "inside sample status")) return false;
        if (outsideState == FMOD.Studio.LOADING_STATE.ERROR || insideState == FMOD.Studio.LOADING_STATE.ERROR)
        {
            Debug.LogWarning("Supra 900 FMOD sample loading failed; Supra 900 engine audio unavailable.", this);
            failed = true;
            Cleanup();
            return false;
        }
        if (outsideState != FMOD.Studio.LOADING_STATE.LOADED || insideState != FMOD.Studio.LOADING_STATE.LOADED) return false;
        if (!Check(outsideDescription.createInstance(out outside), "create outside engine") ||
            !Check(insideDescription.createInstance(out inside), "create inside engine")) return false;
        ready = true;
        return true;
    }

    private bool SetControls(FMOD.Studio.EventInstance instance, FMOD.Studio.PARAMETER_DESCRIPTION rpm,
        FMOD.Studio.PARAMETER_DESCRIPTION throttle)
    {
        // Feed the original FMOD events the crank speed converted to the bank's
        // own "rpms" scale, so the recording sounds at the actual engine speed.
        // The real physical limiter also triggers the bank's limiter event.
        float crank = AudioRpm;
        return Check(instance.setParameterByID(rpm.id, Mathf.Clamp(BankRpm(crank), rpm.minimum, rpm.maximum), AudioLimiterActive), "set rpm") &&
               Check(instance.setPitch(BankPitch(crank)), "set pitch") &&
               Check(instance.setParameterByID(throttle.id, Mathf.Clamp(engineLoad, throttle.minimum, throttle.maximum), AudioLimiterActive), "set throttle");
    }

    // Measured by offline rendering of the bank (inline-six firing frequency,
    // order 3): the 7k variant sounds at 1.15 x rpms over 850-7000 (measured
    // 2026-11-16; the 7.5k/8.5k variants were 0.95/0.935). Feed rpm / 1.15:
    // the 8000 rpm limiter maps to ~6960, inside the recorded range, so the
    // whole band up to the limiter plays original samples without pitch shift.
    internal const float SoundingPerBankRpm = 1.15f, TopBankRpm = 7000f;
    internal static float BankRpm(float crankRpm) => Mathf.Min(crankRpm / SoundingPerBankRpm, TopBankRpm);
    internal static float BankPitch(float crankRpm) => Mathf.Max(1f, crankRpm / (SoundingPerBankRpm * TopBankRpm));

    private bool Check(FMOD.RESULT result, string operation)
    {
        if (result == FMOD.RESULT.OK) return true;
        Debug.LogWarning("Supra 900 FMOD " + operation + " failed: " + result + "; Supra 900 engine audio unavailable.", this);
        failed = true;
        Cleanup();
        return false;
    }

    private void StopInstances()
    {
        effects?.Stop();
        if (outside.isValid()) outside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        if (inside.isValid()) inside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        playing = false;
    }

    private void OnDisable()
    {
        if (flames != null) { flames.FlameSequenceStarted -= OnFlame; flames = null; }
        Cleanup();
    }

    private void Cleanup()
    {
        StopInstances();
        effects?.Dispose();
        effects = null;
        if (outside.isValid()) outside.release();
        if (inside.isValid()) inside.release();
        if (outsideDescription.isValid()) outsideDescription.unloadSampleData();
        if (insideDescription.isValid()) insideDescription.unloadSampleData();
        if (carBank.isValid()) carBank.unload();
        if (masterBank.isValid()) masterBank.unload();
        // Bank unloads are queued. Complete them before unloading their DSPs.
        if (soundSystem.isValid()) soundSystem.flushCommands();
        if (gainPluginLoaded && coreSystem.hasHandle()) coreSystem.unloadPlugin(gainPluginHandle);
        if (pluginLoaded && coreSystem.hasHandle()) coreSystem.unloadPlugin(pluginHandle);
        NeonAudioOutput.Unregister(coreSystem);
        if (soundSystem.isValid()) soundSystem.release();
        outside.clearHandle();
        inside.clearHandle();
        carBank.clearHandle();
        masterBank.clearHandle();
        outsideDescription.clearHandle();
        insideDescription.clearHandle();
        coreSystem.clearHandle();
        soundSystem.clearHandle();
        pluginLoaded = false;
        gainPluginLoaded = false;
        initialized = false;
        ready = false;
    }
}

