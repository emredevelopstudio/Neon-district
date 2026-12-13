using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Plays the GabeIS300 SVJ engine events for the selected SVJ.
// The original vehicle bank is kept unchanged; the existing common bank supplies mixer buses.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
[DefaultExecutionOrder(32100)]
public sealed class SVJFmodEngine : MonoBehaviour
{
    private const string CarBank = "Gabe-SVJ-F1.bank";
    private const string FilterPlugin = "VehicleAudio/FMOD-DistanceFilter-2.02.34-x64.dll";
    private const string GainPlugin = "VehicleAudio/Neon-FMOD-Gain-x64.dll";
    private const string OutsideEvent = "{cd5dcb2b-7028-4b29-8c35-a0cc43194bb8}";
    private const string InsideEvent = "{23588d6a-2fd6-4bdf-b465-1be26e4b3188}";

    private PrototypeCarController car;
    private VehicleTuning tuning;
    private bool AudioRunning => tuning != null ? tuning.AudioRunning : car.EngineRunning;
    private float AudioRpm => tuning != null ? tuning.AudioRpm : car.EngineRpm;
    private float AudioThrottle => tuning != null ? tuning.AudioThrottle : car.ThrottleInput;
    private bool AudioLimiterActive => (tuning == null || !tuning.ShopOpen) && (car.IsLimiterActive || car.LimiterCutAmount > 0f);
    private VillaVehicleSelection selection;
    private PrototypeFollowCamera followCamera;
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
            if (target.gameObject.scene == scene && target.GetComponent<SVJFmodEngine>() == null)
                target.gameObject.AddComponent<SVJFmodEngine>();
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
        bool shouldPlay = selection != null && (selection.ActiveVehicleId == "lamborghini_svj" || (selection.ActiveVehicleId == "ferrari_laferrari" && !(GetComponent<LaFerrariRecordedAudio>()?.Ready ?? false))) && AudioRunning;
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
        float limiterGain = NeonM4EngineAudio.LimiterGain(
            tuning != null && tuning.ShopOpen ? 0f : NeonM4EngineAudio.LimiterCut(car));
        // Restore the headroom originally used for the Gabe sound bank.
        const float bankHeadroom = 0.15f;
        if (!Check(outside.setVolume(bankHeadroom * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume * limiterGain), "outside volume") ||
            !Check(inside.setVolume(0f), "inside volume") ||
            !SetControls(outside, outsideRpm, outsideThrottle) ||
            !SetControls(inside, insideRpm, insideThrottle)) return;

        var camera = Camera.main;
        if (camera != null && !Check(soundSystem.setListenerAttributes(0, FMODUnity.RuntimeUtils.To3DAttributes(camera.transform)), "listener")) return;
        // Keep the engine at the same listener-relative position as the hood view.
        // Other vehicle effects keep their own world-space positions.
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
        Check(soundSystem.update(), "update");
    }

    // This component owns a separate FMOD system, unaffected by
    // AudioListener.pause. Preserve each event's original pause state.
    public void SetGamePaused(bool pause)
    {
        if (pause == gamePaused) return;
        gamePaused = pause;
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
            Debug.LogWarning("SVJ Gabe FMOD playback needs both Windows x64 DSP plugins and both sound banks; SVJ engine audio unavailable.", this);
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
                Debug.LogWarning("SVJ FMOD could not reduce the mixer buffer; using the default: " + bufferResult, this);
            FMOD.RESULT initResult = soundSystem.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero);
            if (initResult != FMOD.RESULT.OK && (bufferResult == FMOD.RESULT.OK || studioTuned))
            {
                // Some devices reject the requested size only when opened.
                // Recreate the system to retry with the device defaults.
                Debug.LogWarning("SVJ FMOD low-latency output failed; retrying with the default buffer: " + initResult, this);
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
                !Check(soundSystem.loadBankFile(carPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "load SVJ bank") ||
                !LoadEngine(OutsideEvent, out outsideDescription, out outsideRpm, out outsideThrottle) ||
                !LoadEngine(InsideEvent, out insideDescription, out insideRpm, out insideThrottle))
            {
                Cleanup();
                return false;
            }
            initialized = true;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("SVJ Gabe FMOD initialization failed: " + error.Message, this);
            failed = true;
            Cleanup();
            return false;
        }
    }

    private bool ConfigureStudioResponse()
    {
        // Run the SVJ's asynchronous Studio updates at roughly one mixer block
        // instead of the default 20 ms; use FMOD defaults if this is rejected.
        var settings = new FMOD.Studio.ADVANCEDSETTINGS { studioupdateperiod = 10 };
        FMOD.RESULT result = soundSystem.setAdvancedSettings(settings);
        if (result != FMOD.RESULT.OK)
            Debug.LogWarning("SVJ FMOD could not shorten the Studio update period; using the default: " + result, this);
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
            Debug.LogWarning("SVJ Gabe FMOD sample loading failed; SVJ engine audio unavailable.", this);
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
        float cut = tuning != null && tuning.ShopOpen ? 0f : NeonM4EngineAudio.LimiterCut(car);
        float engineLoad = NeonM4EngineAudio.LimiterLoad(AudioThrottle, cut);
        // Preserve the actual RPM; bypass parameter smoothing only during the
        // physical limiter interruption and its short audible release.
        return Check(instance.setParameterByID(rpm.id, Mathf.Clamp(AudioRpm, rpm.minimum, rpm.maximum), AudioLimiterActive), "set rpm") &&
               Check(instance.setParameterByID(throttle.id, Mathf.Clamp(engineLoad, throttle.minimum, throttle.maximum), AudioLimiterActive), "set throttle");
    }

    private bool Check(FMOD.RESULT result, string operation)
    {
        if (result == FMOD.RESULT.OK) return true;
        Debug.LogWarning("SVJ Gabe FMOD " + operation + " failed: " + result + "; SVJ engine audio unavailable.", this);
        failed = true;
        Cleanup();
        return false;
    }

    private void StopInstances()
    {
        if (outside.isValid()) outside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        if (inside.isValid()) inside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        playing = false;
    }

    private void OnDisable() => Cleanup();

    private void Cleanup()
    {
        StopInstances();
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

