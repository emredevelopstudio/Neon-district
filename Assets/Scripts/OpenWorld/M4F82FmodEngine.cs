using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// The original M4 CS events use the existing, shared E92 common mixer bank.
// No SDK-derived test mixer is included or required by the player.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
[DefaultExecutionOrder(32100)]
public sealed class M4F82FmodEngine : MonoBehaviour
{
    private const string CarBank = "VehicleAudio/MartiM4CS.bank";
    private const string FilterPlugin = "VehicleAudio/FMOD-DistanceFilter-2.02.34-x64.dll";
    private const string GainPlugin = "VehicleAudio/Neon-FMOD-Gain-x64.dll";
    private const string OutsideEvent = "{ef888bce-845c-4381-b923-85f2a588fa8a}";
    private const string InsideEvent = "{a0a7d9a5-4d6b-4a01-9a0a-d9dd41286182}";
    // GabeIS300 S55 V2.01 (DCT, Non-ZCP). Preferred when the bank file is present.
    private const string GabeBank = "VehicleAudio/GabeIS300-M4-S55-DCT.bank";
    private const string GabeOutsideEvent = "{49e67cde-6c5a-4d5e-a90e-f17a0eb9336c}";
    private const string GabeInsideEvent = "{7aa8a987-b05b-4492-bb77-eff4ffa383e2}";
    private bool useGabe;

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
    private M4F82OriginalEffects originalEffects;
    private FMOD.Studio.PARAMETER_DESCRIPTION outsideRpm, outsideThrottle, insideRpm, insideThrottle;
    private bool ready;
    private bool initialized;
    private bool playing;
    private bool failed;
    private bool pluginLoaded;
    private bool gamePaused, outsideWasPaused, insideWasPaused;
    private uint pluginHandle;
    private bool gainLoaded;
    private uint gainHandle;
    private float insideBlend;
    private float smoothedRpm, smoothedThrottle, smoothedReaction = 1f;
    private bool controlsPrimed;
    // The original bank clips badly at full event gain; measured test peak
    // was below full scale for both events at 0.05. Further listening is needed.
    private const float MartiGain = 0.05f;
    // Gabe banks use the same .15 headroom as the project's other Gabe engines.
    private const float GabeGain = 0.15f;
    private float EventGain => useGabe ? GabeGain : MartiGain;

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
            if (target.gameObject.scene == scene && target.GetComponent<M4F82FmodEngine>() == null)
                target.gameObject.AddComponent<M4F82FmodEngine>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
    }

    private void LateUpdate()
    {
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        SetGamePaused(Time.timeScale <= 0f || NeonPauseMenu.IsPaused);
        if (gamePaused) { if (initialized) soundSystem.update(); return; }
        if (failed) return;
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        bool shouldPlay = selection != null && selection.ActiveVehicleId == "bmw_m4_f82" && AudioRunning;
        if (!shouldPlay)
        {
            if (playing) StopInstances();
            if (initialized) Check(soundSystem.update(), "update");
            return;
        }

        if (!initialized && !Initialize()) return;
        if (!ready && !FinishSampleLoading()) return;

        if (followCamera == null) followCamera = FindFirstObjectByType<PrototypeFollowCamera>();
        bool firstPerson = tuning != null && tuning.ShopOpen ? tuning.ShopInteriorView :
            followCamera != null && followCamera.isActiveAndEnabled && followCamera.IsFirstPerson;
        insideBlend = Mathf.MoveTowards(insideBlend, firstPerson ? 1f : 0f, Time.deltaTime * 4f);
        bool workshop = tuning != null && tuning.ShopOpen;
        float rpmTarget = AudioRpm;
        float throttleTarget = Mathf.Clamp01(Mathf.Abs(AudioThrottle));
        float reaction = M4F82OriginalEffects.EngineReaction(
            workshop ? 0f : NeonM4EngineAudio.LimiterCut(car), workshop ? 0f : car.ShiftTimeRemaining);
        if (!controlsPrimed)
        {
            smoothedRpm = rpmTarget;
            smoothedThrottle = throttleTarget;
            smoothedReaction = reaction;
            controlsPrimed = true;
        }
        else
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            float blend = 1f - Mathf.Exp(-dt / .06f);
            // Preserve actual ignition cuts, while ordinary telemetry transitions
            // remain continuous when the driving frame rate varies.
            smoothedRpm = AudioLimiterActive ? rpmTarget : Mathf.Lerp(smoothedRpm, rpmTarget, blend);
            smoothedThrottle = Mathf.Lerp(smoothedThrottle, throttleTarget, blend);
            smoothedReaction = Mathf.Lerp(smoothedReaction, reaction, 1f - Mathf.Exp(-dt / .025f));
        }
        float limiterGain = smoothedReaction;
        // The engine mix is identical in every camera view: only the exterior
        // event is audible, the interior event stays silent.
        if (!Check(outside.setVolume(EventGain * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume * limiterGain), "outside volume") ||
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
        if (originalEffects == null) originalEffects = new M4F82OriginalEffects(soundSystem, transform, useGabe);
        originalEffects.Update(transform, insideBlend, EventGain * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume,
            EventGain * NeonGameSettings.MasterVolume * NeonGameSettings.HornExhaustVolume,
            AudioThrottle, AudioRpm, car.MaxEngineRpm, car.GearLabel, car.IsRevLimiterActive,
            tuning != null && tuning.ShopOpen, Time.time);
        Check(soundSystem.update(), "update");
    }

    // This component owns a separate FMOD system, unaffected by
    // AudioListener.pause. Preserve each event's original pause state.
    public void SetGamePaused(bool pause)
    {
        if (pause == gamePaused) return;
        gamePaused = pause;
        originalEffects?.SetPaused(pause);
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
        string gabePath = Path.Combine(Application.streamingAssetsPath, GabeBank);
        useGabe = File.Exists(gabePath);
        string carPath = useGabe ? gabePath : Path.Combine(Application.streamingAssetsPath, CarBank);
        string pluginPath = Path.Combine(Application.streamingAssetsPath, FilterPlugin);
        if ((Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer) ||
            IntPtr.Size != 8 || !File.Exists(masterPath) || !File.Exists(carPath) || !File.Exists(pluginPath))
        {
            Debug.LogWarning("M4 FMOD playback needs the Windows x64 filter, the car bank and its compatible master bank; keeping the existing engine audio.", this);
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
                !LoadGain(Path.Combine(Application.streamingAssetsPath, GainPlugin)) ||
                !Check(soundSystem.loadBankFile(masterPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out masterBank), "load master bank") ||
                !Check(soundSystem.loadBankFile(carPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "load M4 bank") ||
                !LoadEngine(useGabe ? GabeOutsideEvent : OutsideEvent, out outsideDescription, out outsideRpm, out outsideThrottle) ||
                !LoadEngine(useGabe ? GabeInsideEvent : InsideEvent, out insideDescription, out insideRpm, out insideThrottle))
            {
                Cleanup();
                return false;
            }
            initialized = true;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("M4 FMOD initialization failed: " + error.Message, this);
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

    // The Gabe bank's mixer chain uses the shared gain plugin; the Marti bank does not.
    private bool LoadGain(string path)
    {
        if (!useGabe) return true;
        if (!File.Exists(path)) { Debug.LogWarning("M4 FMOD gain plugin missing; keeping the existing engine audio.", this); failed = true; return false; }
        if (!Check(coreSystem.loadPlugin(path, out gainHandle), "load gain plugin")) return false;
        gainLoaded = true;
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
            Debug.LogWarning("M4 FMOD sample loading failed; keeping the existing engine audio.", this);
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
        float engineLoad = NeonM4EngineAudio.LimiterLoad(smoothedThrottle, cut);
        // Bypass the bank's parameter seek speed while the limiter is active;
        // otherwise the rapid RPM and load pulses can be smoothed away.
        return Check(instance.setParameterByID(rpm.id, Mathf.Clamp(smoothedRpm, rpm.minimum, rpm.maximum), AudioLimiterActive), "set rpm") &&
               Check(instance.setParameterByID(throttle.id, Mathf.Clamp(engineLoad, throttle.minimum, throttle.maximum), AudioLimiterActive), "set throttle");
    }

    private bool Check(FMOD.RESULT result, string operation)
    {
        if (result == FMOD.RESULT.OK) return true;
        Debug.LogWarning("M4 FMOD " + operation + " failed: " + result + "; keeping the existing engine audio.", this);
        failed = true;
        Cleanup();
        return false;
    }

    private void StopInstances()
    {
        originalEffects?.Stop();
        if (outside.isValid()) outside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        if (inside.isValid()) inside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        playing = false;
        controlsPrimed = false;
        smoothedReaction = 1f;
    }

    private void OnDisable() => Cleanup();

    private void Cleanup()
    {
        StopInstances();
        originalEffects?.Dispose();
        originalEffects = null;
        if (outside.isValid()) outside.release();
        if (inside.isValid()) inside.release();
        if (outsideDescription.isValid()) outsideDescription.unloadSampleData();
        if (insideDescription.isValid()) insideDescription.unloadSampleData();
        if (carBank.isValid()) carBank.unload();
        if (masterBank.isValid()) masterBank.unload();
        if (gainLoaded && coreSystem.hasHandle()) coreSystem.unloadPlugin(gainHandle);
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
        gainLoaded = false;
        initialized = false;
        ready = false;
    }
}
