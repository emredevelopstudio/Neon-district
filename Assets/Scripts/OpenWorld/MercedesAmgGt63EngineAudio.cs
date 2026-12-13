using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Recorded M177/M178 4.0 V8 biturbo for the Mercedes-AMG GT 63 S.
// Sources (CC BY 3.0, Wikimedia Commons) and processing are documented in
// StreamingAssets/VehicleAudio/Mercedes-AMG-GT63S-Credits.txt. The load and
// overrun loops are order-resampled (crank-angle synchronous) windows of one
// tracked dyno pull and coast-down; they are cross-faded at constant power and
// only pitched within half an anchor step. Turbo whistle, intake noise and the
// shift thump are synthesised; idle, start and crackles are recordings.
[DefaultExecutionOrder(105)]
[RequireComponent(typeof(PrototypeCarController))]
public sealed class MercedesAmgGt63EngineAudio : MonoBehaviour
{
    const string Root = "VehicleAudio/AmgGt63S/";
    static readonly int[] OnRpm = { 2250, 2600, 2950, 3300, 3650, 4000, 4350, 4700, 5050, 5400, 5750, 6100, 6450, 6750 };
    static readonly int[] OffRpm = { 3350, 3700, 4050, 4400, 4750, 5100 };
    const float IdleRpm = 680f;

    PrototypeCarController car;
    VillaVehicleSelection selection;
    VehicleTuning tuning;
    NeonTuningProfile profile;
    VehicleNitro nitro;
    PrototypeFollowCamera follow;
    Transform voiceRoot;
    readonly System.Collections.Generic.List<AudioLowPassFilter> cabinFilters = new System.Collections.Generic.List<AudioLowPassFilter>();
    AudioLowPassFilter[] popFilters;
    AudioSource[] on, off;
    AudioSource idle, idleCold, starter;
    AudioSource[] popVoices;
    int popVoice;
    AudioClip startCold, startWarm;
    AudioClip[] pops;
    AmgGt63Synth synth;
    AudioSource blowOff;
    AudioLowPassFilter blowOffFilter;
    AudioClip blowOffClip;
    bool muted, wasRunning, wasSelected, primed;
    float load, boost, inside, startTimer = -1f, coldTimer, lastStopTime = -1000f, duck = 1f;
    float armedRpm, armedPedal, previousPedal, nextPop, lastBigPop = -10f, lastBlowOff = -10f, limiterPhase;
    int popsPending; float popStrength;
    string lastGear;
    readonly System.Random random = new System.Random(63);

    public bool Ready { get; private set; }
    public bool Active { get; private set; }
    public float Boost => boost;
    public float BlowOffPressure { get; private set; }
    public float BlowOffTime { get; private set; } = -10f;
    public float Load => load;
    public float DrivenRpm { get; private set; }
    public int PopCount { get; private set; }
    public int ShiftCount { get; private set; }
    public int StartCount { get; private set; }
    /// <summary>Strength 0..1 of an audible backfire that should show a flame.</summary>
    public event Action<float> FlameBackfire;
    /// <summary>+1 upshift with ignition cut, -1 downshift.</summary>
    public event Action<int> GearShift;
    /// <summary>Strength 0..1 of each crackle (the FMOD bank plays its own backfire).</summary>
    public event Action<float> PopFired;
    /// <summary>Set each frame by MercedesAmgGt63FmodEngine while the M177 bank
    /// is playing: the recorded loops, crackles and synthesised layers then
    /// stay silent, while start-up, event timing and effects remain here.</summary>
    public bool ExternalEngine { get; set; }
    public float StartGate { get; private set; } = 1f;
    public float InsideBlend => inside;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var controller = FindFirstObjectByType<PrototypeCarController>();
        if (controller != null && controller.GetComponent<MercedesAmgGt63EngineAudio>() == null)
            controller.gameObject.AddComponent<MercedesAmgGt63EngineAudio>();
    }

    void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.Equals("-muteaudio", StringComparison.OrdinalIgnoreCase) || arg.Equals("-neon-mute-audio", StringComparison.OrdinalIgnoreCase)) muted = true;
        var go = new GameObject("AMG GT 63 S V8 biturbo"); go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, -.30f, -2.35f);
        voiceRoot = go.transform;
        Ready = true;
        on = new AudioSource[OnRpm.Length]; off = new AudioSource[OffRpm.Length];
        for (int i = 0; i < OnRpm.Length; i++) { on[i] = Loop(go, "on_" + OnRpm[i]); Ready &= on[i].clip != null; }
        for (int i = 0; i < OffRpm.Length; i++) { off[i] = Loop(go, "off_" + OffRpm[i]); Ready &= off[i].clip != null; }
        idle = Loop(go, "idle_680"); idleCold = Loop(go, "idle_cold");
        Ready &= idle.clip != null && idleCold.clip != null;
        starter = Voice(go.transform, "start", out var starterFilter); starter.loop = false; cabinFilters.Add(starterFilter);
        startCold = Resources.Load<AudioClip>(Root + "start_cold"); startWarm = Resources.Load<AudioClip>(Root + "start_warm");
        pops = new AudioClip[14];
        for (int i = 0; i < pops.Length; i++) pops[i] = Resources.Load<AudioClip>(Root + "pop_" + i.ToString("00"));
        Ready &= startCold != null && startWarm != null && Array.TrueForAll(pops, p => p != null);
        // Crackles come from the tailpipes; a separate object keeps the
        // cabin filter independent of the engine loops.
        var popGo = new GameObject("AMG GT 63 S exhaust crackle"); popGo.transform.SetParent(transform, false);
        popGo.transform.localPosition = new Vector3(0f, -.35f, -2.5f);
        popVoices = new AudioSource[3]; popFilters = new AudioLowPassFilter[3];
        for (int i = 0; i < popVoices.Length; i++) { popVoices[i] = Voice(popGo.transform, "crackle " + i, out popFilters[i]); popVoices[i].loop = false; }
        var synthGo = new GameObject("AMG GT 63 S turbo and intake"); synthGo.transform.SetParent(transform, false);
        synthGo.transform.localPosition = new Vector3(0f, .05f, 1.4f);
        var synthSource = synthGo.AddComponent<AudioSource>(); Configure(synthSource);
        synth = synthGo.AddComponent<AmgGt63Synth>(); synth.Bind(synthSource);
        blowOffClip = Resources.Load<AudioClip>("VehicleAudio/TurboBlowOff");
        blowOff = Voice(transform, "AMG GT 63 S diverter valve", out blowOffFilter); blowOff.loop = false;
        blowOff.transform.localPosition = new Vector3(.25f, .05f, 1.45f); blowOffFilter.cutoffFrequency = 3000f;
        if (!Ready) Debug.LogWarning("AMG GT 63 S recorded engine: one or more samples are missing", this);
    }

    static void Configure(AudioSource s)
    {
        s.playOnAwake = false; s.volume = 0f; s.minDistance = 5f; s.maxDistance = 140f;
        s.rolloffMode = AudioRolloffMode.Logarithmic; s.dopplerLevel = .2f; s.spatialBlend = .6f;
    }

    // One GameObject per voice: Unity audio filters belong to a GameObject.
    static AudioSource Voice(Transform parent, string name, out AudioLowPassFilter filter)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        var s = go.AddComponent<AudioSource>(); Configure(s);
        filter = go.AddComponent<AudioLowPassFilter>(); filter.cutoffFrequency = 22000f; filter.lowpassResonanceQ = 1f;
        return s;
    }

    AudioSource Loop(GameObject root, string name)
    {
        var s = Voice(root.transform, name, out var filter); cabinFilters.Add(filter);
        s.clip = Resources.Load<AudioClip>(Root + name); s.loop = true;
        return s;
    }

    void Update()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (profile == null) profile = GetComponent<NeonTuningProfile>();
        if (nitro == null) nitro = GetComponent<VehicleNitro>();
        if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
        bool selected = selection != null && selection.ActiveVehicleId == MercedesAmgGt63Visuals.Id;
        bool paused = Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        bool running = selected && (tuning != null ? tuning.AudioRunning : car.EngineRunning);
        bool workshop = tuning != null && tuning.ShopOpen;
        Active = selected && Ready;
        float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
        if (!selected)
        {
            if (wasSelected) StopAll();
            wasSelected = false; wasRunning = false; DrivenRpm = 0f; return;
        }
        wasSelected = true;
        DrivenRpm = tuning != null ? tuning.AudioRpm : car.EngineRpm;
        float pedal = Mathf.Clamp01(Mathf.Abs(tuning != null ? tuning.AudioThrottle : car.ThrottleInput));
        // Engine sound is identical in every camera view, so the cabin blend stays at zero.
        inside = Mathf.MoveTowards(inside, 0f, dt * 4f);
        float exhaustStage = profile != null ? Mathf.Clamp01(profile.CatalogStage(NeonWorkshopCatalog.Exhaust, true) / 4f) : 0f;
        float turboStage = profile != null ? Mathf.Clamp01(profile.CatalogStage(NeonWorkshopCatalog.Induction, true) / 4f) : 0f;
        float master = muted || paused || !Ready ? 0f : NeonGameSettings.EngineVolume;
        bool bank = ExternalEngine;

        // --- start / stop
        if (running && !wasRunning && !paused)
        {
            bool coldStart = !primed && (StartCount == 0 || Time.unscaledTime - lastStopTime > 600f);
            starter.clip = coldStart ? startCold : startWarm;
            starter.volume = master * (coldStart ? .62f : .52f);
            starter.pitch = 1f; starter.Play();
            startTimer = 0f; coldTimer = coldStart ? 45f : 0f; StartCount++;
        }
        if (!running && wasRunning) { lastStopTime = Time.unscaledTime; starter.Stop(); }
        wasRunning = running;
        if (startTimer >= 0f) { startTimer += dt; if (startTimer > 1.6f) startTimer = -1f; }
        coldTimer = Mathf.Max(0f, coldTimer - dt);
        // The recorded start contains the flare; loops fade in under its tail.
        float startGate = startTimer < 0f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.75f, 1.45f, startTimer));

        // --- load and turbo boost (audio envelope only; physics untouched)
        float boosting = nitro != null && nitro.IsBoosting ? 1f : 0f;
        float targetLoad = running ? Mathf.Clamp01(pedal * (car.IsRevLimiterActive ? .85f : 1f)) : 0f;
        load = Mathf.Lerp(load, targetLoad, 1f - Mathf.Exp(-dt / (targetLoad > load ? .07f : .10f)));
        float rpm = running ? Mathf.Max(IdleRpm, DrivenRpm) : 0f;
        float spool = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1700f, 3300f, rpm));
        float boostTarget = (workshop ? pedal : load) * spool * (1f + .25f * turboStage) + .25f * boosting;
        float formerBoost = boost;
        boost = Mathf.Lerp(boost, Mathf.Clamp01(boostTarget), 1f - Mathf.Exp(-dt / (boostTarget > boost ? .32f : .11f)));

        // --- gear changes: 9G MCT ignition cut on full-load upshifts.
        string gear = car.GearLabel;
        int g0 = 0, g1 = 0;
        bool shifted = primed && int.TryParse(lastGear, out g0) && int.TryParse(gear, out g1) && g0 > 0 && g1 > 0 && g0 != g1 && !workshop;
        if (shifted)
        {
            int dir = g1 > g0 ? 1 : -1;
            ShiftCount++;
            if (dir > 0 && previousPedal > .55f)
            {
                duck = .22f; // ~60 ms torque cut
                if (!bank) synth.Thump(.55f + .35f * exhaustStage);
                if (rpm > 4800f || exhaustStage > .4f) SchedulePops(1 + (Roll(.4f + .4f * exhaustStage) ? 1 : 0), .75f + .25f * exhaustStage, true);
            }
            else if (dir < 0)
            {
                if (!bank) synth.Thump(.30f);
                if (pedal < .25f && rpm > 2600f && Roll(.55f + .35f * exhaustStage)) SchedulePops(2 + random.Next(3), .55f + .25f * exhaustStage, Roll(.35f + .3f * exhaustStage));
            }
            GearShift?.Invoke(dir);
        }
        lastGear = gear;
        duck = Mathf.MoveTowards(duck, 1f, dt / .07f);

        // --- overrun crackle on lift-off (AMG Dynamic Select "Sport+" behaviour)
        if (pedal > .55f) { armedPedal = pedal; armedRpm = Mathf.Max(armedRpm, rpm); }
        if (armedPedal > 0f && pedal < .12f && !workshop)
        {
            float revs = armedRpm / Mathf.Max(1f, car.MaxEngineRpm);
            if (armedRpm > 3000f && Roll(Mathf.Lerp(.45f, .9f, Mathf.InverseLerp(.45f, .9f, revs)) + .1f * exhaustStage))
            {
                int count = 3 + random.Next(3) + Mathf.RoundToInt(3f * exhaustStage);
                bool flame = revs > .62f && Roll(.45f + .45f * exhaustStage);
                SchedulePops(count, Mathf.Lerp(.55f, 1f, Mathf.InverseLerp(.45f, .95f, revs)), flame);
            }
            if (formerBoost > .35f && Time.time - lastBlowOff > .4f) { if (bank) { lastBlowOff = Time.time; BlowOffPressure = formerBoost; BlowOffTime = Time.time; } else PlayBlowOff(formerBoost, turboStage, master); }
            armedPedal = 0f; armedRpm = 0f;
        }
        if (popsPending > 0 && pedal > .3f) popsPending = 0; // back on throttle
        if (popsPending > 0 && Time.time >= nextPop) FirePop(master, exhaustStage);
        if (car.IsRevLimiterActive && running && !workshop && Time.time >= nextPop && Roll(.035f)) { popsPending = Mathf.Max(popsPending, 1); popStrength = .5f; }
        previousPedal = pedal;

        // --- loop mixing
        float limiterGate = 1f;
        if (car.IsRevLimiterActive && running)
        {
            limiterPhase += dt * 19f; // fuel cut chop
            limiterGate = Mathf.Lerp(.35f, 1f, .5f + .5f * Mathf.Sin(limiterPhase * Mathf.PI * 2f));
        }
        float exhaustGain = (1f + .32f * exhaustStage) * Mathf.Lerp(1f, .78f, inside);
        float g = master * startGate * (running ? 1f : 0f) * exhaustGain;
        float onGain = g * Mathf.Sqrt(load) * duck * limiterGate * (1f + .12f * boosting);
        float offGain = g * Mathf.Sqrt(1f - load) * .78f;
        StartGate = startGate;
        if (bank) { onGain = offGain = g = 0f; }
        MixTable(on, OnRpm, rpm, onGain * .62f, 1300f);
        MixTable(off, OffRpm, rpm, offGain * .52f, 1600f);
        // Idle and warm-up: the cold-start fast idle settles over ~45 s.
        float idleWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(900f, 2000f, rpm));
        float cold = Mathf.Clamp01(coldTimer / 30f);
        float idlePitch = rpm / IdleRpm * Mathf.Lerp(1f, .92f, cold);
        Set(idle, g * idleWeight * (1f - cold) * Mathf.Lerp(.68f, .85f, load), idlePitch);
        Set(idleCold, g * idleWeight * cold * .7f, Mathf.Lerp(1f, rpm / 1100f, .5f));

        // --- synthesised turbo whistle, intake and cabin character
        float whistle = boost * Mathf.Lerp(.010f, .022f, turboStage) * (1f + .6f * inside);
        float intake = load * Mathf.InverseLerp(1500f, 7000f, rpm) * (.030f + .03f * inside) * (1f + .4f * boosting);
        synth.Set(bank ? 0f : master * startGate * (running ? 1f : 0f), 2600f + 5600f * boost + 900f * turboStage, whistle, intake, 500f + rpm * .16f);
        // Camera perspective: the cabin hears a low-passed, bass-heavy engine.
        float cabinCut = Mathf.Lerp(22000f, Mathf.Lerp(3600f, 5200f, load), inside);
        foreach (var f in cabinFilters) f.cutoffFrequency = cabinCut;
        float spatial = Mathf.Lerp(.62f, 0f, inside);
        foreach (var s in on) s.spatialBlend = spatial;
        foreach (var s in off) s.spatialBlend = spatial;
        idle.spatialBlend = idleCold.spatialBlend = starter.spatialBlend = spatial;
        foreach (var v in popVoices) v.spatialBlend = Mathf.Lerp(.75f, 0f, inside);
        foreach (var f in popFilters) f.cutoffFrequency = Mathf.Lerp(22000f, 2600f, inside);
        if (blowOff.isPlaying) blowOffFilter.cutoffFrequency = turboStage > .45f ? 14000f : Mathf.Lerp(3400f, 2400f, inside);
        if (paused) { foreach (var v in popVoices) v.Pause(); } else foreach (var v in popVoices) v.UnPause();
        primed = running;
    }

    // Constant-power crossfade between the two neighbouring anchors. Outside
    // the table the nearest loop is pitched (clamped) and faded towards idle.
    void MixTable(AudioSource[] sources, int[] anchors, float rpm, float gain, float fadeFrom)
    {
        int n = anchors.Length;
        float r = Mathf.Clamp(rpm, anchors[0] * .62f, anchors[n - 1] * 1.38f);
        int lower = 0; while (lower < n - 2 && r > anchors[lower + 1]) lower++;
        float mix = Mathf.Clamp01(Mathf.InverseLerp(anchors[lower], anchors[lower + 1], r));
        float lowFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeFrom * .75f, fadeFrom * 1.25f, rpm));
        for (int i = 0; i < n; i++)
        {
            float w = i == lower ? Mathf.Sqrt(1f - mix) : i == lower + 1 ? Mathf.Sqrt(mix) : 0f;
            Set(sources[i], gain * w * lowFade, r / anchors[i]);
        }
    }

    static void Set(AudioSource s, float target, float pitch)
    {
        if (s == null || s.clip == null) return;
        s.pitch = Mathf.Clamp(pitch, .55f, 1.6f);
        s.volume = Mathf.MoveTowards(s.volume, Mathf.Clamp01(target), Time.unscaledDeltaTime * 3f);
        if (s.volume > .0005f && !s.isPlaying) { s.timeSamples = UnityEngine.Random.Range(0, Mathf.Max(1, s.clip.samples - 1)); s.Play(); }
        else if (s.volume <= .0005f && s.isPlaying) s.Stop();
    }

    void SchedulePops(int count, float strength, bool flame)
    {
        if (count <= 0) return;
        popsPending = Mathf.Max(popsPending, count); popStrength = Mathf.Clamp01(strength);
        nextPop = Time.time + .02f + (float)random.NextDouble() * .05f;
        if (flame && Time.time - lastBigPop > .9f) { lastBigPop = Time.time; flameQueued = true; }
    }
    bool flameQueued;

    void FirePop(float master, float exhaustStage)
    {
        var v = popVoices[popVoice++ % popVoices.Length];
        var clip = pops[random.Next(pops.Length)];
        float strength = popStrength * (.65f + .35f * (float)random.NextDouble());
        v.pitch = .9f + .2f * (float)random.NextDouble();
        if (!ExternalEngine) v.PlayOneShot(clip, Mathf.Clamp01(master * NeonGameSettings.HornExhaustVolume * Mathf.Lerp(.30f, .78f, strength) * (1f + .3f * exhaustStage)));
        PopCount++;
        PopFired?.Invoke(strength);
        if (flameQueued) { flameQueued = false; FlameBackfire?.Invoke(Mathf.Clamp01(strength + .15f)); }
        popsPending--; popStrength *= .86f;
        nextPop = Time.time + .045f + (float)random.NextDouble() * .14f;
    }

    void PlayBlowOff(float pressure, float turboStage, float master)
    {
        if (blowOffClip == null) return;
        lastBlowOff = Time.time;
        blowOff.Stop(); blowOff.clip = blowOffClip;
        blowOff.pitch = Mathf.Lerp(1.05f, .94f, Mathf.InverseLerp(.35f, 1f, pressure));
        // M177 recirculates into the intake; a tuned build vents audibly.
        blowOff.volume = master * Mathf.Lerp(.10f, .42f, turboStage) * Mathf.Clamp01(pressure);
        blowOff.Play();
    }

    bool Roll(float chance) => random.NextDouble() < Mathf.Clamp01(chance);

    void StopAll()
    {
        foreach (var s in on) if (s != null) { s.Stop(); s.volume = 0f; }
        foreach (var s in off) if (s != null) { s.Stop(); s.volume = 0f; }
        if (idle != null) { idle.Stop(); idle.volume = 0f; }
        if (idleCold != null) { idleCold.Stop(); idleCold.volume = 0f; }
        if (starter != null) starter.Stop();
        if (blowOff != null) blowOff.Stop();
        synth?.Set(0f, 3000f, 0f, 0f, 800f);
        popsPending = 0; load = boost = 0f; primed = false; lastGear = null;
    }

    void OnDisable() => StopAll();

    // Player.log line on state changes and every 20 s while running.
    string diagnosticState; float diagnosticNext;
    void LateUpdate()
    {
        if (!Active) { diagnosticState = null; return; }
        int playing = 0; float loudest = 0f;
        foreach (var s in on) if (s.isPlaying) { playing++; loudest = Mathf.Max(loudest, s.volume); }
        foreach (var s in off) if (s.isPlaying) { playing++; loudest = Mathf.Max(loudest, s.volume); }
        string state = "running=" + wasRunning + " inside=" + (inside > .5f) + " ready=" + Ready;
        if (state == diagnosticState && Time.unscaledTime < diagnosticNext) return;
        diagnosticState = state; diagnosticNext = Time.unscaledTime + 20f;
        Debug.Log("AMG GT63S AUDIO " + state + " rpm=" + DrivenRpm.ToString("F0") + " load=" + load.ToString("F2") + " boost=" + boost.ToString("F2") +
            " loops=" + playing + " loudest=" + loudest.ToString("F3") + " pops=" + PopCount + " shifts=" + ShiftCount + " starts=" + StartCount);
    }
}
