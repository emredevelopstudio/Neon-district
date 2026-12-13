using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Plays the user-supplied BMW M3 E92 V2.2 engine events from the original bank.
// The original common bank supplies the mod's own mixer and buses.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
public sealed class M3E92V22FmodEngine : MonoBehaviour
{
    private const string CarBank = "BOOGAMANKUS-M3E92-V22.bank";
    private const string FilterPlugin = "VehicleAudio/FMOD-DistanceFilter-2.02.34-x64.dll";
    private const string OutsideEvent = "{5a7a99f9-b44d-4c47-9c19-6fa68c6c3076}";
    private const string InsideEvent = "{97c9e740-2717-4111-bd25-215030b78b97}";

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
    private bool gamePaused, outsideWasPaused, insideWasPaused;
    private uint pluginHandle;
    private float insideBlend;

    // A live event has passed loading and startup checks. Listening in the game
    // remains necessary to assess the mix and the local test mixer routing.
    public bool PlaybackReady => ready && playing && !failed;
    public bool ShouldReplaceLegacy => PlaybackReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var target = FindFirstObjectByType<PrototypeCarController>();
        if (target != null && target.GetComponent<M3E92V22FmodEngine>() == null)
            target.gameObject.AddComponent<M3E92V22FmodEngine>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
    }

    private void Update()
    {
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        SetGamePaused(Time.timeScale <= 0f || NeonPauseMenu.IsPaused);
        if (gamePaused) { if (initialized) soundSystem.update(); return; }
        if (failed) return;
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        bool shouldPlay = selection != null && selection.ActiveVehicleId == "bmw" && AudioRunning;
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
        if (!Check(outside.setVolume(NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume * limiterGain), "outside volume") ||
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
        if ((Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer) ||
            IntPtr.Size != 8 || !File.Exists(masterPath) || !File.Exists(carPath) || !File.Exists(pluginPath))
        {
            Debug.LogWarning("M3 E92 V2.2 FMOD playback needs the Windows x64 filter and both original sound banks; M3 engine audio unavailable.", this);
            failed = true;
            return false;
        }
        try
        {
            if (!Check(FMOD.Studio.System.create(out soundSystem), "create system") ||
                !Check(soundSystem.getCoreSystem(out coreSystem), "get core system") ||
                !Check(soundSystem.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero), "initialize") ||
                !Check(NeonAudioOutput.Register(coreSystem), "apply output mute") ||
                !LoadFilter(pluginPath) ||
                !Check(soundSystem.loadBankFile(masterPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out masterBank), "load master bank") ||
                !Check(soundSystem.loadBankFile(carPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "load M3 E92 bank") ||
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
            Debug.LogWarning("M3 E92 V2.2 FMOD initialization failed: " + error.Message, this);
            failed = true;
            Cleanup();
            return false;
        }
    }

    private bool LoadFilter(string path)
    {
        if (!Check(coreSystem.loadPlugin(path, out pluginHandle), "load distance filter")) return false;
        pluginLoaded = true;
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
            Debug.LogWarning("M3 E92 V2.2 FMOD sample loading failed; M3 engine audio unavailable.", this);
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
        Debug.LogWarning("M3 E92 V2.2 FMOD " + operation + " failed: " + result + "; M3 engine audio unavailable.", this);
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
        initialized = false;
        ready = false;
    }
}
