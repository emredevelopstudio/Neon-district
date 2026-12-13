using System;
using System.IO;
using UnityEngine;

// Engine sound of the BMW M3 E46: Iyeed's stock S54 sound bank for Assetto Corsa (overtake.gg, "Iyeed-BMW M3 E46
// Stock-Supercharger Sound Mod", stock car bworx_bmw_e46_m3_exclusive; private project only). Same playback as the
// game's other FMOD engines (SkylineRB26FmodEngine): own FMOD Studio system, the common bank of the game as master,
// events engine_ext / engine_int driven by rpm and throttle. The generated fallback engine is muted while it plays.
// -neon-e46-vol <0..1> sets the level (default .30), -neon-e46-nosound disables it.
[DefaultExecutionOrder(32100)]
public sealed class NeonE46Engine : MonoBehaviour
{
    const string CarBank = "BMW-M3-E46-S54-Iyeed.bank";
    const string OutsideEvent = "{6335bd30-a976-4f1d-92f9-f074722f1baf}", InsideEvent = "{24202812-5034-466a-a7da-1b3c1b6af285}";
    public static string Status = "";
    public static float Level = .30f;
    PrototypeCarController car; VehicleTuning tuning; VillaVehicleSelection selection; PrototypeFollowCamera follow; NeonDrivingSound driving;
    FMOD.Studio.System studio; FMOD.System core; FMOD.Studio.Bank masterBank, carBank;
    FMOD.Studio.EventDescription outsideDesc, insideDesc; FMOD.Studio.EventInstance outside, inside;
    FMOD.Studio.PARAMETER_DESCRIPTION oRpm, oThrottle, iRpm, iThrottle;
    bool initialized, ready, playing, failed, off, filterLoaded, gainLoaded, primed, paused, muted; uint filterHandle, gainHandle;
    float rpm, load, insideBlend;

    void Awake()
    {
        var a = Environment.GetCommandLineArgs(); off = Array.IndexOf(a, "-neon-e46-nosound") >= 0;
        int k = Array.IndexOf(a, "-neon-e46-vol");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out Level);
    }

    void LateUpdate()
    {
        if (off || failed) return;
        if (car == null)
        {
            car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return;
            tuning = car.GetComponent<VehicleTuning>(); selection = car.GetComponent<VillaVehicleSelection>(); driving = car.GetComponent<NeonDrivingSound>();
        }
        bool pauseNow = Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        if (pauseNow != paused)
        {
            paused = pauseNow;
            if (outside.isValid()) outside.setPaused(paused);
            if (inside.isValid()) inside.setPaused(paused);
        }
        if (paused) { if (initialized) studio.update(); return; }
        bool running = tuning != null ? tuning.AudioRunning : car.EngineRunning;
        bool should = selection != null && selection.ActiveVehicleId == NeonE46.Id && running;
        if (!should)
        {
            if (playing) Stop();
            Mute(false);
            if (initialized) studio.update();
            return;
        }
        if (!initialized && !Initialize()) return;
        if (!ready && !FinishLoading()) return;
        if (follow == null) follow = FindAnyObjectByType<PrototypeFollowCamera>();
        bool shop = tuning != null && tuning.ShopOpen;
        bool firstPerson = shop ? tuning.ShopInteriorView : follow != null && follow.isActiveAndEnabled && follow.IsFirstPerson;
        insideBlend = Mathf.MoveTowards(insideBlend, firstPerson ? 1f : 0f, Time.deltaTime * 4f);
        float targetRpm = tuning != null ? tuning.AudioRpm : car.EngineRpm;
        float throttle = tuning != null ? tuning.AudioThrottle : car.ThrottleInput;
        float targetLoad = !shop && !car.ManualTransmission && car.BrakeInput ? 0f : Mathf.Clamp01(Mathf.Abs(throttle));
        if (!primed) { rpm = targetRpm; load = targetLoad; primed = true; }
        else { float b = 1f - Mathf.Exp(-Mathf.Min(Time.unscaledDeltaTime, .1f) / .07f); rpm = Mathf.Lerp(rpm, targetRpm, b); load = Mathf.Lerp(load, targetLoad, b); }
        bool limiter = !shop && car.IsRevLimiterActive;
        float volume = Level * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume;
        if (!Check(outside.setVolume(volume * Mathf.Cos(insideBlend * Mathf.PI * .5f)), "outside volume") ||
            !Check(inside.setVolume(volume * Mathf.Sin(insideBlend * Mathf.PI * .5f)), "inside volume") ||
            !Set(outside, oRpm, oThrottle, limiter) || !Set(inside, iRpm, iThrottle, limiter)) return;
        var cam = Camera.main;
        var pos = FMODUnity.RuntimeUtils.To3DAttributes(transform);
        if (cam != null)
        {
            if (!Check(studio.setListenerAttributes(0, FMODUnity.RuntimeUtils.To3DAttributes(cam.transform)), "listener")) return;
            // Fixed distance and angle from the listener, like the other engines of the game.
            pos = FMODUnity.RuntimeUtils.To3DAttributes(cam.transform);
            pos.position = FMODUnity.RuntimeUtils.ToFMODVector(cam.transform.TransformPoint(0f, -.55f, -1.05f));
        }
        if (!Check(outside.set3DAttributes(pos), "outside position") || !Check(inside.set3DAttributes(pos), "inside position")) return;
        if (!playing)
        {
            if (!Check(outside.start(), "start outside") || !Check(inside.start(), "start inside")) return;
            playing = true; Status = "spielt"; Debug.Log("E46 engine sound playing, level " + Level.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }
        Mute(true);
        Check(studio.update(), "update");
    }

    void Mute(bool on)
    {
        if (driving == null || driving.EngineSource == null) return;
        if (on) { driving.EngineSource.mute = true; muted = true; }
        else if (muted) { driving.EngineSource.mute = false; muted = false; }
    }

    bool Set(FMOD.Studio.EventInstance e, FMOD.Studio.PARAMETER_DESCRIPTION r, FMOD.Studio.PARAMETER_DESCRIPTION t, bool limiter) =>
        Check(e.setParameterByID(r.id, Mathf.Clamp(rpm, r.minimum, r.maximum), limiter), "set rpm") &&
        Check(e.setParameterByID(t.id, Mathf.Clamp(load, t.minimum, t.maximum), limiter), "set throttle");

    bool Initialize()
    {
        string dir = Path.Combine(Application.streamingAssetsPath, "VehicleAudio");
        string master = Path.Combine(dir, "BOOGAMANKUS-M3E92-V22-common.bank"), bank = Path.Combine(dir, CarBank);
        string filter = Path.Combine(dir, "FMOD-DistanceFilter-2.02.34-x64.dll"), gain = Path.Combine(dir, "Neon-FMOD-Gain-x64.dll");
        if (IntPtr.Size != 8 || !File.Exists(master) || !File.Exists(bank) || !File.Exists(filter) || !File.Exists(gain))
        { Status = "Dateien fehlen"; Debug.LogWarning("E46 engine sound: bank or plugins missing"); failed = true; return false; }
        try
        {
            if (!Check(FMOD.Studio.System.create(out studio), "create") || !Check(studio.getCoreSystem(out core), "core")) return false;
            studio.setAdvancedSettings(new FMOD.Studio.ADVANCEDSETTINGS { studioupdateperiod = 10 });
            core.setDSPBufferSize(1024, 4);
            if (!Check(studio.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero), "initialize") ||
                !Check(NeonAudioOutput.Register(core), "output") ||
                !Check(core.loadPlugin(filter, out filterHandle), "filter plugin")) return false;
            filterLoaded = true;
            if (!Check(core.loadPlugin(gain, out gainHandle), "gain plugin")) return false;
            gainLoaded = true;
            if (!Check(studio.loadBankFile(master, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out masterBank), "master bank") ||
                !Check(studio.loadBankFile(bank, FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out carBank), "car bank") ||
                !Load(OutsideEvent, out outsideDesc, out oRpm, out oThrottle) || !Load(InsideEvent, out insideDesc, out iRpm, out iThrottle)) return false;
            initialized = true; Status = "laedt";
            return true;
        }
        catch (Exception e) { Debug.LogWarning("E46 engine sound init failed: " + e.Message); failed = true; Cleanup(); return false; }
    }

    bool Load(string id, out FMOD.Studio.EventDescription d, out FMOD.Studio.PARAMETER_DESCRIPTION r, out FMOD.Studio.PARAMETER_DESCRIPTION t)
    {
        d = default; r = default; t = default;
        return Check(FMOD.Studio.Util.parseID(id, out var guid), "parse id") && Check(studio.getEventByID(guid, out d), "find event") &&
               Check(d.getParameterDescriptionByName("rpms", out r), "rpm parameter") && Check(d.getParameterDescriptionByName("throttle", out t), "throttle parameter") &&
               Check(d.loadSampleData(), "samples");
    }

    bool FinishLoading()
    {
        if (!Check(studio.update(), "update loading") || !Check(outsideDesc.getSampleLoadingState(out var a), "state") || !Check(insideDesc.getSampleLoadingState(out var b), "state")) return false;
        if (a == FMOD.Studio.LOADING_STATE.ERROR || b == FMOD.Studio.LOADING_STATE.ERROR) { Check(FMOD.RESULT.ERR_FILE_BAD, "sample loading"); return false; }
        if (a != FMOD.Studio.LOADING_STATE.LOADED || b != FMOD.Studio.LOADING_STATE.LOADED) return false;
        if (!Check(outsideDesc.createInstance(out outside), "instance") || !Check(insideDesc.createInstance(out inside), "instance")) return false;
        ready = true;
        Debug.Log("E46 engine sound ready: rpm " + oRpm.minimum + ".." + oRpm.maximum + ", throttle " + oThrottle.minimum + ".." + oThrottle.maximum);
        return true;
    }

    bool Check(FMOD.RESULT result, string what)
    {
        if (result == FMOD.RESULT.OK) return true;
        Status = what + ": " + result; Debug.LogWarning("E46 engine sound " + what + " failed: " + result);
        failed = true; Cleanup(); return false;
    }

    void Stop()
    {
        if (outside.isValid()) outside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        if (inside.isValid()) inside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        playing = false; primed = false;
    }

    void OnDisable() => Cleanup();

    void Cleanup()
    {
        Stop(); Mute(false);
        if (outside.isValid()) outside.release();
        if (inside.isValid()) inside.release();
        if (outsideDesc.isValid()) outsideDesc.unloadSampleData();
        if (insideDesc.isValid()) insideDesc.unloadSampleData();
        if (carBank.isValid()) carBank.unload();
        if (masterBank.isValid()) masterBank.unload();
        if (studio.isValid()) studio.flushCommands();
        if (gainLoaded && core.hasHandle()) core.unloadPlugin(gainHandle);
        if (filterLoaded && core.hasHandle()) core.unloadPlugin(filterHandle);
        if (core.hasHandle()) NeonAudioOutput.Unregister(core);
        if (studio.isValid()) studio.release();
        outside.clearHandle(); inside.clearHandle(); carBank.clearHandle(); masterBank.clearHandle();
        outsideDesc.clearHandle(); insideDesc.clearHandle(); core.clearHandle(); studio.clearHandle();
        filterLoaded = gainLoaded = initialized = ready = false;
    }
}
