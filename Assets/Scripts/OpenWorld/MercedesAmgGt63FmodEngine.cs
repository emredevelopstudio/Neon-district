using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Plays theadmiester's Assetto Corsa "Mercedes-AMG M177 Sound" bank (user
// supplied; credits in StreamingAssets/VehicleAudio) for the AMG GT 63 S.
// The bank is unchanged. Exterior/interior engine events follow RPM and load;
// backfires, gear changes, turbo/diverter valve and limiter are triggered by
// MercedesAmgGt63EngineAudio, which also times the visible flames.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
[DefaultExecutionOrder(32100)]
public sealed class MercedesAmgGt63FmodEngine : MonoBehaviour
{
    const string CarBank = "Mercedes-AMG-M177-theadmiester.bank";
    const string CommonBank = "BOOGAMANKUS-M3E92-V22-common.bank";
    const string FilterPlugin = "VehicleAudio/FMOD-DistanceFilter-2.02.34-x64.dll";
    const string GainPlugin = "VehicleAudio/Neon-FMOD-Gain-x64.dll";
    const string EngineExtId = "{a77faba4-6327-4f46-a05a-996a3297ae9b}";
    const string EngineIntId = "{ab21bc60-89e7-4e08-8798-7a8bf45cf408}";
    const string BackfireExtId = "{fd909973-b89d-41ed-a86d-be491a8f4a22}";
    const string BackfireIntId = "{b60d9549-5ec0-4afb-868d-500704e74937}";
    const string GearExtId = "{0b9b9aa5-7bf8-4622-b464-9b4ef6a57213}";
    const string GearIntId = "{97d47a76-a112-405a-a6bc-fccd2763830e}";
    const string TurboId = "{a04afb5f-dc39-4873-b876-4c2ce5069ada}";
    const string LimiterId = "{53449e37-e14c-4bf8-8cdc-b0b07e355cc1}";
    // Measured offline (Tools/AmgGt63S20261115): this bank is mixed far lower
    // than the R8/Supra banks. At .15 the 2-3k rpm load sound (-35 dB) was
    // below the driving wind (-33 dB). .85 puts it 12-20 dB above the wind
    // with the overrun peak still below full scale; the cabin track is hotter.
    const float BankHeadroom = .85f, InteriorTrim = .75f;

    PrototypeCarController car;
    VehicleTuning tuning;
    VillaVehicleSelection selection;
    MercedesAmgGt63EngineAudio logic;
    FMOD.Studio.System studio;
    FMOD.System core;
    FMOD.Studio.Bank commonBank, carBank;
    FMOD.Studio.EventDescription extDesc, intDesc;
    FMOD.Studio.EventInstance engineExt, engineInt, turbo, limiter, backfireExt, backfireInt, gearExt, gearInt;
    uint filterHandle, gainHandle;
    bool filterLoaded, gainLoaded, initialized, ready, playing, failed, limiterPlaying, turboPlaying, gamePaused, bound;
    int pendingShift; float pendingPop = -1f, lastBackfire = -10f; bool flamePending;
    public bool PlaybackReady => ready && playing && !failed;
    public int BackfireCount { get; private set; }
    public int ShiftCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register() { SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallInitial() => Install(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var target in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (target.gameObject.scene == scene && target.GetComponent<MercedesAmgGt63FmodEngine>() == null)
                target.gameObject.AddComponent<MercedesAmgGt63FmodEngine>();
    }

    void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
    }

    void Bind()
    {
        if (bound) return;
        logic = GetComponent<MercedesAmgGt63EngineAudio>();
        if (logic == null) return;
        logic.PopFired += s => pendingPop = Mathf.Max(pendingPop, s);
        logic.GearShift += d => pendingShift = d;
        // Every visible flame keeps its loud backfire, never thinned out.
        logic.FlameBackfire += s => { pendingPop = Mathf.Max(pendingPop, s); flamePending = true; };
        bound = true;
    }

    void LateUpdate()
    {
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        Bind();
        SetGamePaused(Time.timeScale <= 0f || NeonPauseMenu.IsPaused);
        if (gamePaused) { if (initialized) studio.update(); return; }
        bool selected = selection != null && selection.ActiveVehicleId == MercedesAmgGt63Visuals.Id;
        bool running = selected && (tuning != null ? tuning.AudioRunning : car.EngineRunning);
        if (logic != null) logic.ExternalEngine = selected && PlaybackReady;
        if (failed || !running)
        {
            if (playing) StopInstances();
            if (initialized) studio.update();
            pendingPop = -1f; pendingShift = 0; flamePending = false;
            return;
        }
        if (!initialized && !Initialize()) return;
        if (!ready && !FinishLoading()) return;

        float rpm = tuning != null ? tuning.AudioRpm : car.EngineRpm;
        float throttle = Mathf.Clamp01(Mathf.Abs(tuning != null ? tuning.AudioThrottle : car.ThrottleInput));
        float inside = logic != null ? logic.InsideBlend : 0f;
        float startGate = logic != null ? logic.StartGate : 1f;
        float outsideW = Mathf.Cos(inside * Mathf.PI * .5f), insideW = Mathf.Sin(inside * Mathf.PI * .5f);
        float volume = BankHeadroom * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume * startGate;
        var camera = Camera.main;
        if (camera != null) studio.setListenerAttributes(0, FMODUnity.RuntimeUtils.To3DAttributes(camera.transform));
        // As the R8/Supra banks: engine at a fixed offset from the listener, so
        // the authored mix is heard independent of the chase-camera distance.
        var at = FMODUnity.RuntimeUtils.To3DAttributes(transform);
        if (camera != null)
        {
            at = FMODUnity.RuntimeUtils.To3DAttributes(camera.transform);
            at.position = FMODUnity.RuntimeUtils.ToFMODVector(camera.transform.TransformPoint(0f, -.55f, -1.05f));
        }
        Engine(engineExt, volume * outsideW, rpm, throttle, at);
        Engine(engineInt, volume * insideW * InteriorTrim, rpm, throttle, at);
        if (!playing)
        {
            if (!Check(engineExt.start(), "start exterior engine") || !Check(engineInt.start(), "start interior engine")) return;
            playing = true;
        }

        // Turbo whistle and diverter valve from the shared boost envelope.
        if (turbo.isValid())
        {
            float boost = logic != null ? logic.Boost : 0f;
            float bov = logic != null ? Mathf.Clamp01(logic.BlowOffPressure * (1f - (Time.time - logic.BlowOffTime) / .45f)) : 0f;
            turbo.set3DAttributes(at);
            turbo.setVolume(volume * Mathf.Lerp(1f, .85f, inside));
            turbo.setParameterByName("boost", boost);
            turbo.setParameterByName("throttle", throttle);
            turbo.setParameterByName("bov", bov);
            if (!turboPlaying) turboPlaying = turbo.start() == FMOD.RESULT.OK;
        }
        // Backfires and gear changes, as decided by the shared event logic.
        // The bank's engine event already crackles on overrun: add its louder
        // backfire only for strong pops, at most every 0.22 s.
        if (pendingPop >= 0f && !flamePending && (pendingPop < .55f || Time.time - lastBackfire < .22f)) pendingPop = -1f;
        if (pendingPop >= 0f)
        {
            lastBackfire = Time.time;
            Fire(backfireExt, at, volume * outsideW * Mathf.Lerp(.7f, 1.1f, pendingPop) * NeonGameSettings.HornExhaustVolume, "throttle", 0f);
            Fire(backfireInt, at, volume * insideW * InteriorTrim * Mathf.Lerp(.7f, 1.1f, pendingPop) * NeonGameSettings.HornExhaustVolume, "throttle", 0f);
            BackfireCount++; pendingPop = -1f; flamePending = false;
        }
        if (pendingShift != 0)
        {
            float state = pendingShift > 0 ? 1f : 0f;
            Fire(gearExt, at, volume * outsideW, "state", state);
            Fire(gearInt, at, volume * insideW * InteriorTrim, "state", state);
            ShiftCount++; pendingShift = 0;
        }
        // Original limiter event while the physical rev limiter cuts.
        if (limiter.isValid())
        {
            bool active = car.IsRevLimiterActive && (tuning == null || !tuning.ShopOpen);
            limiter.set3DAttributes(at); limiter.setVolume(volume * Mathf.Lerp(1f, .75f, inside));
            if (active && !limiterPlaying) { limiter.setParameterByName("decay", 1f); limiterPlaying = limiter.start() == FMOD.RESULT.OK; }
            else if (!active && limiterPlaying) { limiter.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT); limiterPlaying = false; }
        }
        Check(studio.update(), "update");
    }

    void Engine(FMOD.Studio.EventInstance e, float volume, float rpm, float throttle, FMOD.ATTRIBUTES_3D at)
    {
        if (!e.isValid()) return;
        e.setVolume(volume); e.set3DAttributes(at);
        e.setParameterByName("rpms", Mathf.Clamp(rpm, 0f, 15000f));
        e.setParameterByName("throttle", throttle);
    }

    static void Fire(FMOD.Studio.EventInstance e, FMOD.ATTRIBUTES_3D at, float volume, string parameter, float value)
    {
        if (!e.isValid() || volume <= .0001f) return;
        e.stop(FMOD.Studio.STOP_MODE.IMMEDIATE); e.set3DAttributes(at); e.setVolume(volume);
        e.setParameterByName(parameter, value); e.start();
    }

    public void SetGamePaused(bool pause)
    {
        if (pause == gamePaused) return;
        gamePaused = pause;
        foreach (var e in new[] { engineExt, engineInt, turbo, limiter, backfireExt, backfireInt, gearExt, gearInt })
            if (e.isValid()) e.setPaused(pause);
        if (initialized) studio.update();
    }

    bool Initialize()
    {
        string root = Path.Combine(Application.streamingAssetsPath, "VehicleAudio");
        string common = Path.Combine(root, CommonBank), bank = Path.Combine(root, CarBank);
        string filter = Path.Combine(Application.streamingAssetsPath, FilterPlugin), gain = Path.Combine(Application.streamingAssetsPath, GainPlugin);
        if ((Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer) || IntPtr.Size != 8 ||
            !File.Exists(common) || !File.Exists(bank) || !File.Exists(filter) || !File.Exists(gain))
        {
            Debug.LogWarning("AMG GT 63 S M177 bank unavailable (Windows x64, banks and DSP plugins required); using the recorded fallback.", this);
            failed = true; return false;
        }
        try
        {
            if (!Check(FMOD.Studio.System.create(out studio), "create") || !Check(studio.getCoreSystem(out core), "core")) return false;
            studio.setAdvancedSettings(new FMOD.Studio.ADVANCEDSETTINGS { studioupdateperiod = 10 });
            core.setDSPBufferSize(512, 4);
            if (!Check(studio.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero), "initialize") ||
                !Check(NeonAudioOutput.Register(core), "output mute") ||
                !Check(core.loadPlugin(filter, out filterHandle), "distance filter")) return false;
            filterLoaded = true;
            if (!Check(core.loadPlugin(gain, out gainHandle), "gain plugin")) return false;
            gainLoaded = true;
            if (!Check(studio.loadBankFile(common, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out commonBank), "common bank") ||
                !Check(studio.loadBankFile(bank, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "M177 bank") ||
                !Description(EngineExtId, out extDesc) || !Description(EngineIntId, out intDesc) ||
                !Check(extDesc.loadSampleData(), "exterior samples") || !Check(intDesc.loadSampleData(), "interior samples")) return false;
            initialized = true;
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("AMG GT 63 S M177 FMOD initialization failed: " + e.Message, this);
            failed = true; Cleanup(); return false;
        }
    }

    bool Description(string id, out FMOD.Studio.EventDescription d)
    {
        d = default;
        return Check(FMOD.Studio.Util.parseID(id, out var guid), "parse " + id) && Check(studio.getEventByID(guid, out d), "event " + id);
    }

    FMOD.Studio.EventInstance Optional(string id)
    {
        FMOD.Studio.EventInstance i = default;
        if (FMOD.Studio.Util.parseID(id, out var guid) == FMOD.RESULT.OK && studio.getEventByID(guid, out var d) == FMOD.RESULT.OK)
        { d.loadSampleData(); d.createInstance(out i); }
        if (!i.isValid()) Debug.LogWarning("AMG GT 63 S M177 event unavailable: " + id, this);
        return i;
    }

    bool FinishLoading()
    {
        if (!Check(studio.update(), "update while loading") || !Check(extDesc.getSampleLoadingState(out var a), "exterior state") ||
            !Check(intDesc.getSampleLoadingState(out var b), "interior state")) return false;
        if (a == FMOD.Studio.LOADING_STATE.ERROR || b == FMOD.Studio.LOADING_STATE.ERROR) { failed = true; Cleanup(); return false; }
        if (a != FMOD.Studio.LOADING_STATE.LOADED || b != FMOD.Studio.LOADING_STATE.LOADED) return false;
        if (!Check(extDesc.createInstance(out engineExt), "exterior instance") || !Check(intDesc.createInstance(out engineInt), "interior instance")) return false;
        turbo = Optional(TurboId); limiter = Optional(LimiterId);
        backfireExt = Optional(BackfireExtId); backfireInt = Optional(BackfireIntId);
        gearExt = Optional(GearExtId); gearInt = Optional(GearIntId);
        ready = true;
        Debug.Log("AMG GT 63 S M177 FMOD bank playing (exterior/interior engine, turbo, backfire, gear, limiter).", this);
        return true;
    }

    bool Check(FMOD.RESULT result, string operation)
    {
        if (result == FMOD.RESULT.OK) return true;
        Debug.LogWarning("AMG GT 63 S M177 FMOD " + operation + " failed: " + result + "; using the recorded fallback.", this);
        failed = true; Cleanup();
        return false;
    }

    void StopInstances()
    {
        foreach (var e in new[] { engineExt, engineInt, turbo, limiter, backfireExt, backfireInt, gearExt, gearInt })
            if (e.isValid()) e.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        playing = turboPlaying = limiterPlaying = false;
    }

    void OnDisable()
    {
        if (logic != null) logic.ExternalEngine = false;
        Cleanup();
    }

    void Cleanup()
    {
        StopInstances();
        foreach (var e in new[] { engineExt, engineInt, turbo, limiter, backfireExt, backfireInt, gearExt, gearInt }) if (e.isValid()) e.release();
        if (extDesc.isValid()) extDesc.unloadSampleData();
        if (intDesc.isValid()) intDesc.unloadSampleData();
        if (carBank.isValid()) carBank.unload();
        if (commonBank.isValid()) commonBank.unload();
        if (studio.isValid()) studio.flushCommands();
        if (gainLoaded && core.hasHandle()) core.unloadPlugin(gainHandle);
        if (filterLoaded && core.hasHandle()) core.unloadPlugin(filterHandle);
        NeonAudioOutput.Unregister(core);
        if (studio.isValid()) studio.release();
        engineExt.clearHandle(); engineInt.clearHandle(); turbo.clearHandle(); limiter.clearHandle();
        backfireExt.clearHandle(); backfireInt.clearHandle(); gearExt.clearHandle(); gearInt.clearHandle();
        carBank.clearHandle(); commonBank.clearHandle(); extDesc.clearHandle(); intDesc.clearHandle();
        core.clearHandle(); studio.clearHandle();
        filterLoaded = gainLoaded = initialized = ready = false;
    }
}
