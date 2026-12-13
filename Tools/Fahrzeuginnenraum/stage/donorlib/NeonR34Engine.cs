using System;
using System.IO;
using UnityEngine;

// Engine sound of the Nissan Skyline GT-R R34 (owner 30.11.2026: "der RB26 Sound hoert sich nicht so an", wants it "laut
// mit Turbo"; picked by ear from the preview): SCIBSOUND "Nissan R34 2Fast 2Furious sound mod" for Assetto Corsa
// (overtake.gg, free, credit SCIBSOUND; stock car ks_nissan_skyline_r34). Same playback as NeonE46Engine /
// SkylineRB26FmodEngine: own FMOD Studio system, the game's common bank as master, engine_ext / engine_int by rpm and
// throttle, plus the bank's turbo event (spool and blow-off) driven by a simple boost model. The game's former RB28-based
// engine (SkylineRB26FmodEngine) is switched off while this one plays, the generated fallback engine is muted.
// -neon-r34-vol <0..1> sets the level (default .30), -neon-r34-turbo <0..2> the turbo level, -neon-r34-nosound disables it.
[DefaultExecutionOrder(32110)]
public sealed class NeonR34Engine : MonoBehaviour
{
    const string CarBank = "Nissan-R34-2F2F-SCIBSOUND.bank";
    const string OutsideEvent = "{cedf7e13-159d-4c16-a214-dc9e876cdb05}", InsideEvent = "{568e22bd-6f33-4d22-881c-f9af904db93c}", TurboEvent = "{9bc01ec0-48fa-4dec-b023-dbf3253c2a51}";
    public static string Status = "";
    public static float Level = .30f, TurboLevel = 1f;
    PrototypeCarController car; VehicleTuning tuning; VillaVehicleSelection selection; PrototypeFollowCamera follow; NeonDrivingSound driving; SkylineRB26FmodEngine old;
    FMOD.Studio.System studio; FMOD.System core; FMOD.Studio.Bank masterBank, carBank;
    FMOD.Studio.EventDescription outsideDesc, insideDesc, turboDesc; FMOD.Studio.EventInstance outside, inside, turbo;
    FMOD.Studio.PARAMETER_DESCRIPTION oRpm, oThrottle, iRpm, iThrottle;
    FMOD.Studio.PARAMETER_DESCRIPTION[] turboParams = new FMOD.Studio.PARAMETER_DESCRIPTION[0];
    bool initialized, ready, playing, failed, off, filterLoaded, gainLoaded, primed, paused, muted, hasTurbo; uint filterHandle, gainHandle;
    float rpm, load, insideBlend, boost, bov, lastLoad;

    void Awake()
    {
        var a = Environment.GetCommandLineArgs(); off = Array.IndexOf(a, "-neon-r34-nosound") >= 0;
        int k = Array.IndexOf(a, "-neon-r34-vol");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out Level);
        k = Array.IndexOf(a, "-neon-r34-turbo");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out TurboLevel);
    }

    void LateUpdate()
    {
        if (off) return;
        if (car == null)
        {
            car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return;
            tuning = car.GetComponent<VehicleTuning>(); selection = car.GetComponent<VillaVehicleSelection>(); driving = car.GetComponent<NeonDrivingSound>(); old = car.GetComponent<SkylineRB26FmodEngine>();
        }
        bool mine = selection != null && selection.ActiveVehicleId == NeonR34Lamps.Id;
        // the former engine only while this one cannot play
        if (old != null) { bool oldOn = !mine || failed; if (old.enabled != oldOn) old.enabled = oldOn; }
        if (failed) return;
        bool pauseNow = Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        if (pauseNow != paused)
        {
            paused = pauseNow;
            if (outside.isValid()) outside.setPaused(paused);
            if (inside.isValid()) inside.setPaused(paused);
            if (turbo.isValid()) turbo.setPaused(paused);
        }
        if (paused) { if (initialized) studio.update(); return; }
        bool running = tuning != null ? tuning.AudioRunning : car.EngineRunning;
        if (!mine || !running)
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
        if (!primed) { rpm = targetRpm; load = targetLoad; boost = 0f; primed = true; }
        else { float b = 1f - Mathf.Exp(-Mathf.Min(Time.unscaledDeltaTime, .1f) / .07f); rpm = Mathf.Lerp(rpm, targetRpm, b); load = Mathf.Lerp(load, targetLoad, b); }
        // boost: twin turbos spool with load above ~3000 rpm, collapse quickly when the throttle closes (blow-off)
        float want = targetLoad * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2800f, 5600f, rpm));
        // blow-off valve (turbo event "bov" 0..1): fires with the boost that was there when the throttle snaps shut
        if (lastLoad - targetLoad > .45f && boost > .25f) bov = Mathf.Max(bov, boost); else bov = Mathf.MoveTowards(bov, 0f, Time.deltaTime * 1.6f);
        lastLoad = targetLoad;
        boost = Mathf.MoveTowards(boost, want, Time.deltaTime * (want > boost ? .9f : 3.5f));
        bool limiter = !shop && car.IsRevLimiterActive;
        float volume = Level * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume;
        if (!Check(outside.setVolume(volume * Mathf.Cos(insideBlend * Mathf.PI * .5f)), "outside volume") ||
            !Check(inside.setVolume(volume * Mathf.Sin(insideBlend * Mathf.PI * .5f)), "inside volume") ||
            !Set(outside, oRpm, oThrottle, limiter) || !Set(inside, iRpm, iThrottle, limiter)) return;
        if (hasTurbo)
        {
            turbo.setVolume(volume * TurboLevel);
            foreach (var p in turboParams)
            {
                string n = p.name;   // bank: boost 0..1, bov 0..1, bov_decay 0..10 (left at its default)
                float v = n == "rpms" ? rpm : n == "throttle" ? load : n == "boost" ? boost : n == "bov" ? bov : float.NaN;
                if (!float.IsNaN(v)) turbo.setParameterByID(p.id, Mathf.Clamp(v, p.minimum, p.maximum));
            }
        }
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
        if (hasTurbo) turbo.set3DAttributes(pos);
        if (!playing)
        {
            if (!Check(outside.start(), "start outside") || !Check(inside.start(), "start inside")) return;
            if (hasTurbo) turbo.start();
            playing = true; Status = "spielt"; Debug.Log("R34 engine sound playing (SCIBSOUND 2F2F), level " + Level.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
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
        { Status = "Dateien fehlen"; Debug.LogWarning("R34 engine sound: bank or plugins missing"); failed = true; return false; }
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
            // turbo is optional: never fail the engine because of it
            if (FMOD.Studio.Util.parseID(TurboEvent, out var tg) == FMOD.RESULT.OK && studio.getEventByID(tg, out turboDesc) == FMOD.RESULT.OK && turboDesc.loadSampleData() == FMOD.RESULT.OK)
            {
                turboDesc.getParameterDescriptionCount(out int n); turboParams = new FMOD.Studio.PARAMETER_DESCRIPTION[n];
                var sb = new System.Text.StringBuilder("R34 turbo event parameters:");
                for (int i = 0; i < n; i++) { turboDesc.getParameterDescriptionByIndex(i, out turboParams[i]); sb.Append(" " + (string)turboParams[i].name + " " + turboParams[i].minimum + ".." + turboParams[i].maximum); }
                Debug.Log(sb.ToString());
            }
            initialized = true; Status = "laedt";
            return true;
        }
        catch (Exception e) { Debug.LogWarning("R34 engine sound init failed: " + e.Message); failed = true; Cleanup(); return false; }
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
        if (turboDesc.isValid())
        {
            turboDesc.getSampleLoadingState(out var c);
            if (c == FMOD.Studio.LOADING_STATE.LOADING) return false;
            hasTurbo = c == FMOD.Studio.LOADING_STATE.LOADED && turboDesc.createInstance(out turbo) == FMOD.RESULT.OK;
        }
        if (!Check(outsideDesc.createInstance(out outside), "instance") || !Check(insideDesc.createInstance(out inside), "instance")) return false;
        ready = true;
        Debug.Log("R34 engine sound ready: rpm " + oRpm.minimum + ".." + oRpm.maximum + ", throttle " + oThrottle.minimum + ".." + oThrottle.maximum + ", turbo " + (hasTurbo ? "ja" : "nein"));
        return true;
    }

    bool Check(FMOD.RESULT result, string what)
    {
        if (result == FMOD.RESULT.OK) return true;
        Status = what + ": " + result; Debug.LogWarning("R34 engine sound " + what + " failed: " + result);
        failed = true; Cleanup(); return false;
    }

    void Stop()
    {
        if (outside.isValid()) outside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        if (inside.isValid()) inside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        if (turbo.isValid()) turbo.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        playing = false; primed = false;
    }

    void OnDisable() => Cleanup();

    void Cleanup()
    {
        Stop(); Mute(false);
        if (outside.isValid()) outside.release();
        if (inside.isValid()) inside.release();
        if (turbo.isValid()) turbo.release();
        if (outsideDesc.isValid()) outsideDesc.unloadSampleData();
        if (insideDesc.isValid()) insideDesc.unloadSampleData();
        if (turboDesc.isValid()) turboDesc.unloadSampleData();
        if (carBank.isValid()) carBank.unload();
        if (masterBank.isValid()) masterBank.unload();
        if (studio.isValid()) studio.flushCommands();
        if (gainLoaded && core.hasHandle()) core.unloadPlugin(gainHandle);
        if (filterLoaded && core.hasHandle()) core.unloadPlugin(filterHandle);
        if (core.hasHandle()) NeonAudioOutput.Unregister(core);
        if (studio.isValid()) studio.release();
        outside.clearHandle(); inside.clearHandle(); turbo.clearHandle(); carBank.clearHandle(); masterBank.clearHandle();
        outsideDesc.clearHandle(); insideDesc.clearHandle(); turboDesc.clearHandle(); core.clearHandle(); studio.clearHandle();
        filterLoaded = gainLoaded = initialized = ready = hasTurbo = false;
    }
}
