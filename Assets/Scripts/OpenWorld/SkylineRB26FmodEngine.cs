using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Plays mboyd5's RB26 8000 engine events for the selected Nissan Skyline.
// The original vehicle bank is kept unchanged; the existing common bank supplies mixer buses.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
[DefaultExecutionOrder(32100)]
public sealed class SkylineRB26FmodEngine : MonoBehaviour
{
    private const string CarBank = "Nissan-Skyline-RB26-mboyd5.bank";
    private const string FilterPlugin = "VehicleAudio/FMOD-DistanceFilter-2.02.34-x64.dll";
    private const string GainPlugin = "VehicleAudio/Neon-FMOD-Gain-x64.dll";
    private const string OutsideEvent = "{ca65dc36-c77e-4578-9f77-acf460dbc333}";
    private const string InsideEvent = "{0f36224e-063b-448b-b8fb-9eede1ef2095}";

    private PrototypeCarController car;
    private VehicleTuning tuning;
    private bool AudioRunning => tuning != null ? tuning.AudioRunning : car.EngineRunning;
    private float AudioRpm => tuning != null ? tuning.AudioRpm : car.EngineRpm;
    private float AudioThrottle => CalculateEngineLoad(
        tuning != null ? tuning.AudioThrottle : car.ThrottleInput,
        tuning != null && tuning.ShopOpen, car.ManualTransmission, car.BrakeInput);
    // The road-speed limiter is distinct from the ignition cut at redline.
    private bool AudioLimiterActive => (tuning == null || !tuning.ShopOpen) && car.IsRevLimiterActive;
    internal static float CalculateEngineLoad(float throttle, bool workshop, bool manualTransmission, bool brakeInput)
    {
        // In automatic mode the reverse pedal first applies the service brake
        // against the current direction. In manual mode, gas and brake may be
        // pressed together for a downshift blip, so do not suppress the gas.
        if (!workshop && !manualTransmission && brakeInput) return 0f;
        return Mathf.Clamp01(Mathf.Abs(throttle));
    }
    private VillaVehicleSelection selection;
    private PrototypeFollowCamera followCamera;
    private SkylineRB26Effects effects;
    
    
    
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
    private float smoothedRpm, smoothedLoad;
    private bool controlsPrimed;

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
            if (target.gameObject.scene == scene && target.GetComponent<SkylineRB26FmodEngine>() == null)
                target.gameObject.AddComponent<SkylineRB26FmodEngine>();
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
        SetGamePaused(Time.timeScale <= 0f || NeonPauseMenu.IsPaused);
        if (gamePaused) { if (initialized) soundSystem.update(); return; }
        if (failed) return;
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        bool shouldPlay = selection != null && selection.ActiveVehicleId == "nissan_skyline_rb26" && AudioRunning;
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
        float targetRpm = AudioRpm;
        float targetLoad = Mathf.Abs(AudioThrottle);
        if (!controlsPrimed)
        {
            smoothedRpm = targetRpm;
            smoothedLoad = targetLoad;
            controlsPrimed = true;
        }
        else
        {
            // Smooth frame-to-frame telemetry jumps without making pedal response sluggish.
            float blend = 1f - Mathf.Exp(-Mathf.Min(Time.unscaledDeltaTime, .1f) / .07f);
            smoothedRpm = Mathf.Lerp(smoothedRpm, targetRpm, blend);
            smoothedLoad = Mathf.Lerp(smoothedLoad, targetLoad, blend);
        }
        // Use the original exterior engine sound for every camera view.
        const float bankHeadroom = .15f;
        float volume=bankHeadroom*NeonGameSettings.MasterVolume*NeonGameSettings.EngineVolume;
        if (!Check(outside.setVolume(volume), "outside volume") ||
            !Check(inside.setVolume(0f), "inside volume") ||
            !SetControls(outside, outsideRpm, outsideThrottle) ||
            !SetControls(inside, insideRpm, insideThrottle)) return;

        var camera = Camera.main;
        if (camera != null && !Check(soundSystem.setListenerAttributes(0, FMODUnity.RuntimeUtils.To3DAttributes(camera.transform)), "listener")) return;
        // Keep the engine at a fixed distance and angle from the listener.
        var position = FMODUnity.RuntimeUtils.To3DAttributes(transform);
        if (camera != null)
        {
            position = FMODUnity.RuntimeUtils.To3DAttributes(camera.transform);
            position.position = FMODUnity.RuntimeUtils.ToFMODVector(camera.transform.TransformPoint(0f, -.55f, -1.05f));
        }
        if (!Check(outside.set3DAttributes(position), "outside position") ||
            !Check(inside.set3DAttributes(position), "inside position")) return;
        if (!playing)
        {
            if (!Check(outside.start(), "start outside engine") || !Check(inside.start(), "start inside engine")) return;
            playing = true;
        }
        effects?.Update(transform, insideBlend, AudioThrottle, AudioRpm, car.MaxEngineRpm,
            car.GearLabel, AudioLimiterActive, tuning != null && tuning.ShopOpen,
            tuning != null && tuning.PopAndBangEnabled, Time.unscaledTime);
        Check(soundSystem.update(), "update");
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
            Debug.LogWarning("Nissan Skyline RB26 FMOD playback needs both Windows x64 DSP plugins and both sound banks; Nissan Skyline RB26 engine audio unavailable.", this);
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
            // Give the audio device more headroom against mixer underruns.
            FMOD.RESULT bufferResult = coreSystem.setDSPBufferSize(1024, 4);
            if (bufferResult != FMOD.RESULT.OK)
                Debug.LogWarning("Nissan Skyline RB26 FMOD could not reduce the mixer buffer; using the default: " + bufferResult, this);
            FMOD.RESULT initResult = soundSystem.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero);
            if (initResult != FMOD.RESULT.OK && (bufferResult == FMOD.RESULT.OK || studioTuned))
            {
                // Some devices reject the requested size only when opened.
                // Recreate the system to retry with the device defaults.
                Debug.LogWarning("Nissan Skyline RB26 FMOD low-latency output failed; retrying with the default buffer: " + initResult, this);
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
                !Check(soundSystem.loadBankFile(carPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "load Nissan Skyline RB26 bank") ||
                !LoadEngine(OutsideEvent, out outsideDescription, out outsideRpm, out outsideThrottle) ||
                !LoadEngine(InsideEvent, out insideDescription, out insideRpm, out insideThrottle))
            {
                Cleanup();
                return false;
            }
            effects = new SkylineRB26Effects(soundSystem);
            initialized = true;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Nissan Skyline RB26 FMOD initialization failed: " + error.Message, this);
            failed = true;
            Cleanup();
            return false;
        }
    }

    private bool ConfigureStudioResponse()
    {
        // Run the Nissan Skyline RB26's asynchronous Studio updates at roughly one mixer block
        // instead of the default 20 ms; use FMOD defaults if this is rejected.
        var settings = new FMOD.Studio.ADVANCEDSETTINGS { studioupdateperiod = 10 };
        FMOD.RESULT result = soundSystem.setAdvancedSettings(settings);
        if (result != FMOD.RESULT.OK)
            Debug.LogWarning("Nissan Skyline RB26 FMOD could not shorten the Studio update period; using the default: " + result, this);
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
            Debug.LogWarning("Nissan Skyline RB26 FMOD sample loading failed; Nissan Skyline RB26 engine audio unavailable.", this);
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
        // Feed the original FMOD events actual vehicle/workshop telemetry.
        // The real physical limiter also triggers the bank's limiter event.
        return Check(instance.setParameterByID(rpm.id, Mathf.Clamp(smoothedRpm, rpm.minimum, rpm.maximum), AudioLimiterActive), "set rpm") &&
               Check(instance.setParameterByID(throttle.id, Mathf.Clamp(smoothedLoad, throttle.minimum, throttle.maximum), AudioLimiterActive), "set throttle");
    }

    private bool Check(FMOD.RESULT result, string operation)
    {
        if (result == FMOD.RESULT.OK) return true;
        Debug.LogWarning("Nissan Skyline RB26 FMOD " + operation + " failed: " + result + "; Nissan Skyline RB26 engine audio unavailable.", this);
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
        controlsPrimed = false;
    }

    private void OnDisable() => Cleanup();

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

