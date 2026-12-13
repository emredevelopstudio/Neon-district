using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Local audition of the user-provided RV Sound C63 W204 bank. The SDK-derived
// master bank remains in Projektmaterial; the C63 clip profile is the fallback.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
public sealed class C63RVW204FmodEngine : MonoBehaviour
{
    private const string CarBank = "RV-C63-W204-UserBank.bank";
    private const string FilterPlugin = "VehicleAudio/FMOD-DistanceFilter-2.02.34-x64.dll";
    private const string OutsideEvent = "{7b9c53f9-cabb-457e-99b3-6e3089b36129}";
    private const string InsideEvent = "{14d76e36-3f92-4c26-974c-d3251f60596c}";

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
    // Initial levels based on numeric offline signal measurements.
    private const float OutsideGain = 0.11f;
    private const float InsideGain = 0.10f;

    // A live event has passed loading and startup checks. Listening in the game
    // remains necessary to assess the mix and the local test mixer routing.
    public bool PlaybackReady => ready && playing && !failed;
    public bool ShouldReplaceLegacy => PlaybackReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var target = FindFirstObjectByType<PrototypeCarController>();
        if (target != null && target.GetComponent<C63RVW204FmodEngine>() == null)
            target.gameObject.AddComponent<C63RVW204FmodEngine>();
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
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        bool selected = selection != null && selection.ActiveVehicleId == "c63_coupe";
        if (!selected)
        {
            // This bank is large: release its samples when another car is chosen.
            if (soundSystem.isValid() || initialized || ready || playing) Cleanup();
            failed = false;
            return;
        }
        SetGamePaused(Time.timeScale <= 0f || NeonPauseMenu.IsPaused);
        if (gamePaused) { if (initialized) soundSystem.update(); return; }
        if (failed) return;
        if (!AudioRunning)
        {
            if (playing) StopInstances();
            if (initialized) Check(soundSystem.update(), "update");
            return;
        }

        if (!initialized && !Initialize()) return;
        if (!ready && !FinishSampleLoading()) return;

        if (followCamera == null) followCamera = FindFirstObjectByType<PrototypeFollowCamera>();
        bool firstPerson = followCamera != null && followCamera.isActiveAndEnabled && followCamera.IsFirstPerson;
        insideBlend = Mathf.MoveTowards(insideBlend, firstPerson ? 1f : 0f, Time.deltaTime * 4f);
        float lowRpm = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(850f, 2200f, AudioRpm));
        float outsideGain = Mathf.Lerp(OutsideGain, 0.15f, lowRpm);
        float insideGain = Mathf.Lerp(InsideGain, 0.13f, lowRpm);
        float limiterGain = NeonM4EngineAudio.LimiterGain(
            tuning != null && tuning.ShopOpen ? 0f : NeonM4EngineAudio.LimiterCut(car));
        if (!Check(outside.setVolume(outsideGain * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume * limiterGain), "outside volume") ||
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
            Debug.Log("C63 RV W204 FMOD engine events started; dynamic bank active.", this);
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
        // In the Editor Assets is a direct child of the project root. The
        // existing Windows build lives at Builds/OpenWorldWindows/<name>_Data.
        // This never includes the SDK-derived test mixer in build artifacts.
#if UNITY_EDITOR
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
#else
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
#endif
        string masterPath = Path.Combine(root, "Projektmaterial", "M4RoutingProbe", "MasterPatched.bank");
        string carPath = Path.Combine(root, "Projektmaterial", CarBank);
        string pluginPath = Path.Combine(Application.streamingAssetsPath, FilterPlugin);
        if ((Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer) ||
            IntPtr.Size != 8 || !File.Exists(masterPath) || !File.Exists(carPath) || !File.Exists(pluginPath))
        {
            Debug.LogWarning("C63 W204 RV FMOD playback needs the Windows x64 filter, the car bank and its compatible master bank; keeping the existing engine audio.", this);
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
                !Check(soundSystem.loadBankFile(carPath, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "load C63 W204 bank") ||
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
            Debug.LogWarning("C63 W204 RV FMOD initialization failed: " + error.Message, this);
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
            Debug.LogWarning("C63 W204 RV FMOD sample loading failed; keeping the existing engine audio.", this);
            failed = true;
            Cleanup();
            return false;
        }
        if (outsideState != FMOD.Studio.LOADING_STATE.LOADED || insideState != FMOD.Studio.LOADING_STATE.LOADED) return false;
        if (!Check(outsideDescription.createInstance(out outside), "create outside engine") ||
            !Check(insideDescription.createInstance(out inside), "create inside engine")) return false;
        if (outside.setProperty(FMOD.Studio.EVENT_PROPERTY.MINIMUM_DISTANCE, 12f) != FMOD.RESULT.OK)
            Debug.LogWarning("C63 RV FMOD could not adjust outside sound distance; using the bank default.", this);
        ready = true;
        return true;
    }

    private bool SetControls(FMOD.Studio.EventInstance instance, FMOD.Studio.PARAMETER_DESCRIPTION rpm,
        FMOD.Studio.PARAMETER_DESCRIPTION throttle)
    {
        float cut = tuning != null && tuning.ShopOpen ? 0f : NeonM4EngineAudio.LimiterCut(car);
        float engineLoad = NeonM4EngineAudio.LimiterLoad(AudioThrottle, cut);
        // Bypass the bank's parameter seek speed while the limiter is active;
        // otherwise the rapid RPM and load pulses can be smoothed away.
        return Check(instance.setParameterByID(rpm.id, Mathf.Clamp(AudioRpm, rpm.minimum, rpm.maximum), AudioLimiterActive), "set rpm") &&
               Check(instance.setParameterByID(throttle.id, Mathf.Clamp(engineLoad, throttle.minimum, throttle.maximum), AudioLimiterActive), "set throttle");
    }

    private bool Check(FMOD.RESULT result, string operation)
    {
        if (result == FMOD.RESULT.OK) return true;
        Debug.LogWarning("C63 W204 RV FMOD " + operation + " failed: " + result + "; keeping the existing engine audio.", this);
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
