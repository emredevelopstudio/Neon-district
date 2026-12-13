using System;
using UnityEngine;

// Original events from Dreaddarven's 2JZ bank plus the user-approved blow-off
// sample. Event IDs were identified by offline rendering of the bank:
//   turbo     : boost 0..1 controls compressor whistle/intake hiss (-36 dB at
//               boost 1 relative to a full-load engine at -10 dB, hence gain)
//   backfire  : sounds only at throttle 0 (overrun crackle, ~0.7 s)
//   shift     : state 1 = upshift, 0 = downshift
// Boost is an audio envelope for the sequential twin turbos of the 2JZ-GTE;
// it never changes the vehicle physics.
internal sealed class Supra900Effects : IDisposable
{
    const string TurboId = "{b349f7ee-e56d-410f-ab3c-867b68807d71}";        // turbo
    const string LimiterId = "{3140cdba-17b2-418f-88b7-c6f44783b4c3}";      // limiter
    const string BackfireOutsideId = "{894c2ee3-8ef1-49cd-b65b-b307ae27d867}"; // backfire_ext
    const string BackfireInsideId = "{40c1fa3a-71df-4081-b066-54c2845ee0de}";  // backfire_int
    const string ShiftOutsideId = "{ff48757e-2086-4f65-87be-8c326add75a2}";    // gear_ext
    const string ShiftInsideId = "{79053c8e-b974-409f-9d38-bacce8bad70d}";     // gear_int
    // +20 dB keeps the recorded whistle about 12-15 dB under the engine at full boost.
    internal const float TurboGain = 3f; // mboyd5 bank: blow-off ~17 dB under full load at equal gain
    const float BackfireGain = .85f, ShiftGain = .75f;

    private FMOD.Studio.EventInstance turbo, limiter, backfireOut, backfireIn, shiftOut, shiftIn;
    private readonly AudioSource blowOff;
    private readonly AudioLowPassFilter blowOffFilter;
    private readonly AudioClip blowOffClip;
    private readonly AudioClip flutterClip;
    private bool turboPlaying, limiterPlaying, paused, primed;
    private float boost, previousPedal, armedPedal, armedRpm, lastBackfire = -100f, lastBlowOff = -100f;
    private bool flameRequested, shiftWasActive;
    private string lastGear;
    private readonly System.Random random = new System.Random(2);

    internal float Boost => boost;
    internal int BackfireCount { get; private set; }
    internal int ShiftCount { get; private set; }
    internal int BlowOffCount { get; private set; }

    internal Supra900Effects(FMOD.Studio.System system, Transform car)
    {
        turbo = Create(system, TurboId);
        limiter = Create(system, LimiterId);
        backfireOut = Create(system, BackfireOutsideId);
        backfireIn = Create(system, BackfireInsideId);
        shiftOut = Create(system, ShiftOutsideId);
        shiftIn = Create(system, ShiftInsideId);
        blowOffClip = Resources.Load<AudioClip>("VehicleAudio/TurboBlowOff");
        if (blowOffClip == null) Debug.LogWarning("Supra blow-off sample missing: VehicleAudio/TurboBlowOff");
        var holder = new GameObject("Supra 2JZ blow-off valve");
        holder.transform.SetParent(car, false);
        holder.transform.localPosition = new Vector3(.25f, .05f, 1.35f);   // compressor outlet, engine bay
        blowOff = holder.AddComponent<AudioSource>();
        blowOff.playOnAwake = false; blowOff.loop = false; blowOff.dopplerLevel = 0f;
        blowOff.rolloffMode = AudioRolloffMode.Logarithmic; blowOff.minDistance = 4f; blowOff.maxDistance = 60f;
        blowOffFilter = holder.AddComponent<AudioLowPassFilter>();
        flutterClip = BuildFlutterClip();
    }

    private static FMOD.Studio.EventInstance Create(FMOD.Studio.System system, string idText)
    {
        FMOD.Studio.EventInstance instance = default;
        var result = FMOD.Studio.Util.parseID(idText, out var id);
        FMOD.Studio.EventDescription description = default;
        if (result == FMOD.RESULT.OK) result = system.getEventByID(id, out description);
        if (result == FMOD.RESULT.OK) result = description.createInstance(out instance);
        if (result != FMOD.RESULT.OK) Debug.LogWarning("Supra 900 sound event unavailable: " + idText + " (" + result + ")");
        return instance;
    }

    // A visible exhaust flame always comes with an audible backfire.
    internal void RequestFlameBackfire() => flameRequested = true;

    internal struct Frame
    {
        public FMOD.ATTRIBUTES_3D engine, exhaust, gearbox;
        public float inside, pedal, load, rpm, maxRpm, dt, now, tuningStage, exhaustStage;
        public string gear;
        public bool shifting, limiterActive, workshop, loudBlowOff;
    }

    internal void Update(in Frame f)
    {
        if (paused) return;
        float master = NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume;
        float gain = .15f * master;
        float outside = Supra900FmodEngine.OutsideWeight(f.inside), inside = Supra900FmodEngine.InsideWeight(f.inside);

        // --- sequential twin turbo: primary 1.7-3.0k rpm, secondary 3.5-4.3k rpm.
        float primary = Smooth(1700f, 3000f, f.rpm), secondary = Smooth(3500f, 4300f, f.rpm);
        float capacity = Mathf.Clamp01(.62f * primary + .38f * secondary + .06f * f.tuningStage * secondary);
        float target = f.workshop ? Mathf.Clamp01(f.pedal) * capacity : f.load * capacity;
        float tau = target > boost ? Mathf.Lerp(.75f, .38f, secondary) : (f.pedal < .2f ? .10f : .22f);
        float formerBoost = boost;
        boost = Mathf.Lerp(boost, target, 1f - Mathf.Exp(-f.dt / tau));
        if (turbo.isValid())
        {
            turbo.set3DAttributes(f.engine);
            turbo.setVolume(gain * TurboGain * Mathf.Lerp(.9f, 1f, f.inside));
            turbo.setParameterByName("boost", boost);
            // mboyd5 bank: bov = 1 while boost falls plays its recorded blow-off.
            turbo.setParameterByName("bov", f.now < bankBlowOffUntil ? 1f : 0f);
            turbo.setParameterByName("bov_decay", 0f);
            if (!turboPlaying) turboPlaying = turbo.start() == FMOD.RESULT.OK;
        }

        // --- blow-off valve: vents stored boost when the throttle plate closes.
        bool shiftStarted = f.shifting && !shiftWasActive;
        bool lifted = previousPedal > .45f && f.pedal < .2f;
        if (!f.workshop && (lifted || (shiftStarted && previousPedal > .5f)) && formerBoost > .30f && f.now - lastBlowOff > .35f)
        {
            // Default: compressor surge flutter ("stu-tu-tu") as the throttle
            // closes on boost. Workshop "turbo whistle" option: the bank's
            // recorded vent-to-atmosphere blow-off valve instead.
            if (f.loudBlowOff || flutterClip == null) { bankBlowOffUntil = f.now + .9f; BlowOffCount++; }
            else PlayBlowOff(formerBoost, f.inside, f.loudBlowOff, master);
            lastBlowOff = f.now;
        }
        UpdateBlowOffEnvelope(f.inside, f.loudBlowOff, master);

        // --- gear changes
        int current = 0, previous = 0;
        bool numeric = int.TryParse(f.gear, out current) && int.TryParse(lastGear, out previous);
        bool shifted = primed && numeric && current > 0 && previous > 0 && current != previous && !f.workshop;
        if (shifted)
        {
            float state = current > previous ? 1f : 0f;
            Fire(shiftOut, f.gearbox, gain * ShiftGain * outside, "state", state);
            Fire(shiftIn, f.gearbox, gain * ShiftGain * inside, "state", state);
            ShiftCount++;
        }

        // --- overrun backfires: lift-off, closed-throttle downshift, flame pairing.
        if (f.pedal > .55f) { armedPedal = f.pedal; armedRpm = Mathf.Max(armedRpm, f.rpm); }
        float revs = f.rpm / Mathf.Max(1f, f.maxRpm);
        bool request = false;
        if (flameRequested) { request = true; flameRequested = false; }
        if (!f.workshop && primed)
        {
            float stage = Mathf.Clamp01(f.exhaustStage / 3f);
            if (armedPedal > 0f && f.pedal < .12f)
            {
                float chance = Mathf.Lerp(.25f, .55f, Mathf.InverseLerp(.50f, .90f, Mathf.Max(revs, armedRpm / Mathf.Max(1f, f.maxRpm)))) + .2f * stage;
                if (f.rpm > 3600f && Roll(chance)) request = true;
                armedPedal = 0f; armedRpm = 0f;
            }
            if (shifted && current < previous && f.pedal < .2f && f.rpm > 3000f && Roll(.55f + .2f * stage)) request = true;
            if (shifted && current > previous && previousPedal > .8f && revs > .72f && Roll(.25f + .2f * stage)) request = true;
        }
        if (request && f.now - lastBackfire > .9f && !f.workshop)
        {
            Fire(backfireOut, f.exhaust, gain * BackfireGain * outside, "throttle", 0f);
            Fire(backfireIn, f.exhaust, gain * BackfireGain * inside, "throttle", 0f);
            lastBackfire = f.now; BackfireCount++;
        }

        // --- rev limiter (original event)
        if (limiter.isValid())
        {
            limiter.set3DAttributes(f.exhaust);
            limiter.setVolume(gain * Mathf.Lerp(1f, .72f, f.inside));
            bool active = f.limiterActive && !f.workshop;
            if (active && !limiterPlaying)
            {
                limiter.setParameterByName("decay", 1f);
                limiterPlaying = limiter.start() == FMOD.RESULT.OK;
            }
            else if (!active && limiterPlaying)
            {
                limiter.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
                limiterPlaying = false;
            }
        }
        previousPedal = f.pedal;
        shiftWasActive = f.shifting;
        lastGear = f.gear;
        primed = true;
    }

    private void PlayBlowOff(float pressure, float inside, bool loud, float master)
    {
        var clip = flutterClip != null ? flutterClip : blowOffClip;
        if (clip == null || blowOff == null) return;
        blowOff.Stop();
        blowOff.clip = clip;
        // Higher pressure: a louder and slightly lower, longer vent.
        blowOff.pitch = Mathf.Lerp(1.06f, .93f, Mathf.InverseLerp(.3f, 1f, pressure)) * (.98f + .04f * (float)random.NextDouble());
        blowOffPeak = Mathf.Pow(Mathf.Clamp01(pressure), .8f);
        blowOff.volume = 0f;
        blowOff.Play();
        BlowOffCount++;
    }
    private float blowOffPeak, bankBlowOffUntil;

    private void UpdateBlowOffEnvelope(float inside, bool loud, float master)
    {
        if (blowOff == null || !blowOff.isPlaying || blowOff.clip == null) return;
        float elapsed = blowOff.time, remaining = Mathf.Max(0f, blowOff.clip.length - elapsed);
        float envelope = Mathf.Clamp01(Mathf.Min(elapsed / .012f, remaining / .08f));
        // Stock 2JZ-GTE: recirculating valve, a muffled whoosh in the intake.
        // Workshop "turbo whistle" option: vent-to-atmosphere valve.
        bool flutter = blowOff.clip == flutterClip;
        float level = flutter ? .55f : loud ? .62f : .30f;
        blowOff.volume = Mathf.Clamp01(level * blowOffPeak * envelope * NeonGameSettings.EngineVolume * Mathf.Lerp(1f, .8f, inside));
        blowOff.spatialBlend = Mathf.Lerp(.85f, .3f, inside);
        if (blowOffFilter != null) blowOffFilter.cutoffFrequency = flutter || loud ? 16000f : Mathf.Lerp(3800f, 2600f, inside);
    }

    // Compressor surge synthesis (prototype measured offline: ~18-20 Hz air
    // pulses, 50 dB deep, decaying over 0.6 s, with a short "s" onset).
    // Generated once per car; no per-frame allocation.
    private static AudioClip BuildFlutterClip()
    {
        const int rate = 44100; int n = (int)(.62f * rate);
        var data = new float[n]; var rng = new System.Random(7);
        for (int i = 0; i < n; i++) data[i] = Gauss(rng) * Mathf.Exp(-(i / (float)rate) / .07f) * .35f;
        BandPass(data, rate, 3200f, .9f);
        float pos = .012f; int k = 0; int length = (int)(.028f * rate);
        var burst = new float[length]; var upper = new float[length];
        float span = (length - 1) / (float)rate;
        while (pos < .55f)
        {
            int start = (int)(pos * rate); if (start + length > n) break;
            float amp = Mathf.Exp(-pos / .19f) * (k == 0 ? .8f : 1f);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                burst[i] = Gauss(rng) * (1f - Mathf.Exp(-t / .0012f)) * Mathf.Exp(-t / .009f); upper[i] = burst[i];
            }
            BandPass(burst, rate, 1150f + 120f * Gauss(rng), 2.2f);
            BandPass(upper, rate, 2700f, 3f);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float thump = Mathf.Sin(2f * Mathf.PI * (210f - 40f * t / span) * t) * Mathf.Exp(-t / .011f) * .55f;
                data[start + i] += amp * ((burst[i] + upper[i] * .45f) * 2.2f + thump);
            }
            float pulsesPerSecond = 22f - 9f * (pos / .55f);
            pos += 1f / pulsesPerSecond * (1f + .06f * Gauss(rng)); k++;
        }
        float peak = 1e-6f;
        for (int i = 0; i < n; i++) { data[i] *= Mathf.Min(1f, (n - i) / (.03f * rate)); peak = Mathf.Max(peak, Mathf.Abs(data[i])); }
        for (int i = 0; i < n; i++) data[i] *= .9f / peak;
        var clip = AudioClip.Create("Supra 2JZ compressor flutter", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
    private static float Gauss(System.Random rng)
    {
        double u = 1.0 - rng.NextDouble(), v = rng.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v));
    }
    private static void BandPass(float[] x, int rate, float f0, float q)
    {
        float w = 2f * Mathf.PI * f0 / rate, alpha = Mathf.Sin(w) / (2f * q);
        float a0 = 1f + alpha, a1 = -2f * Mathf.Cos(w), a2 = 1f - alpha;
        float x1 = 0f, x2 = 0f, y1 = 0f, y2 = 0f;
        for (int i = 0; i < x.Length; i++)
        {
            float v = x[i], o = (alpha * v - alpha * x2 - a1 * y1 - a2 * y2) / a0;
            x2 = x1; x1 = v; y2 = y1; y1 = o; x[i] = o;
        }
    }

    private static void Fire(FMOD.Studio.EventInstance instance, FMOD.ATTRIBUTES_3D at, float volume, string parameter, float value)
    {
        if (!instance.isValid()) return;
        instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        instance.set3DAttributes(at);
        instance.setVolume(volume);
        instance.setParameterByName(parameter, value);
        instance.start();
    }

    private bool Roll(float chance) => random.NextDouble() < Mathf.Clamp01(chance);
    private static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    internal void SetPaused(bool value)
    {
        paused = value;
        foreach (var e in new[] { turbo, limiter, backfireOut, backfireIn, shiftOut, shiftIn }) if (e.isValid()) e.setPaused(value);
        if (blowOff != null) { if (value) blowOff.Pause(); else blowOff.UnPause(); }
        if (!value) { primed = false; armedPedal = 0f; flameRequested = false; }
    }

    internal void Stop()
    {
        foreach (var e in new[] { turbo, limiter, backfireOut, backfireIn, shiftOut, shiftIn }) if (e.isValid()) e.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        if (blowOff != null) blowOff.Stop();
        turboPlaying = limiterPlaying = primed = flameRequested = shiftWasActive = false;
        boost = previousPedal = armedPedal = armedRpm = 0f;
        lastBackfire = lastBlowOff = -100f;
        lastGear = null;
    }

    public void Dispose()
    {
        Stop();
        foreach (var e in new[] { turbo, limiter, backfireOut, backfireIn, shiftOut, shiftIn }) if (e.isValid()) e.release();
        turbo.clearHandle(); limiter.clearHandle(); backfireOut.clearHandle(); backfireIn.clearHandle(); shiftOut.clearHandle(); shiftIn.clearHandle();
        if (blowOff != null) UnityEngine.Object.Destroy(blowOff.gameObject);
    }
}
