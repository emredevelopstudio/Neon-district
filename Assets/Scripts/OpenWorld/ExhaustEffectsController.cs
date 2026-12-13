using UnityEngine;

// One-shot voices are shared by shifts, exhaust and turbo; no per-frame allocation.
public sealed class ExhaustEffectsController
{
    private readonly AudioSource[] pool = new AudioSource[4];
    private readonly GameObject root;
    private VehicleAudioProfile profile;
    private float previousThrottle, lastRelease = -100f, lastLimiter = -100f;
    private string previousGear;
    private bool previousRunning;
    private bool initialized;
    public ExhaustEffectsController(Transform parent)
    {
        root = new GameObject("Vehicle audio effects"); root.transform.SetParent(parent, false);
        for (int i = 0; i < pool.Length; i++) { pool[i] = root.AddComponent<AudioSource>(); pool[i].playOnAwake = false; pool[i].rolloffMode = AudioRolloffMode.Logarithmic; }
    }
    public void SetProfile(VehicleAudioProfile next)
    {
        foreach (var s in pool) s.Stop(); profile = next; initialized = false;
        if (profile == null) return;
        foreach (var s in pool) { s.minDistance = profile.minDistance; s.maxDistance = profile.maxDistance; s.dopplerLevel = profile.doppler; }
    }
    private void Play(AudioClip clip, bool inside, float gain)
    {
        if (clip == null || profile == null) return;
        foreach (var s in pool)
        {
            if (s.isPlaying) continue;
            s.spatialBlend = inside ? .15f : 1f; s.volume = Mathf.Clamp01(profile.effectVolume * gain * (inside ? .55f : 1f));
            s.pitch = Random.Range(.97f, 1.03f); s.clip = clip; s.Play(); return;
        }
    }
    public void Update(PrototypeCarController car, VehicleTuning tuning, bool inside, bool paused)
    {
        if (profile == null || car == null) return;
        float throttle = Mathf.Clamp01(Mathf.Abs(car.ThrottleInput));
        float rpm = Mathf.Clamp01(car.EngineRpm / Mathf.Max(1f, car.MaxEngineRpm));
        if (!initialized) { previousThrottle = throttle; previousGear = car.GearLabel; previousRunning = car.EngineRunning; initialized = true; return; }
        if (paused) { previousThrottle = throttle; previousGear = car.GearLabel; previousRunning = car.EngineRunning; return; }
        if (car.EngineRunning != previousRunning) Play(car.EngineRunning ? profile.engineStart : profile.engineStop, inside, NeonGameSettings.EngineVolume);
        if (car.EngineRunning && car.GearLabel != previousGear && throttle > .15f) Play(profile.gearShift, inside, NeonGameSettings.EngineVolume);
        bool released = previousThrottle >= profile.liftPreviousThrottle && throttle <= profile.liftThrottleThreshold;
        if (car.EngineRunning && released && rpm >= profile.minimumPopRpm && Time.time - lastRelease >= profile.releaseCooldown)
        {
            lastRelease = Time.time;
            if (profile.turbocharged) Play(profile.turboRelease, inside, NeonGameSettings.EngineVolume);
        }
        if (car.EngineRunning && car.IsRevLimiterActive && Time.time - lastLimiter >= profile.limiterCooldown)
        { Play(profile.limiter, inside, NeonGameSettings.EngineVolume); lastLimiter = Time.time; }
        previousThrottle = throttle; previousGear = car.GearLabel; previousRunning = car.EngineRunning;
    }
    public void Destroy() { if (root != null) Object.Destroy(root); }
}
