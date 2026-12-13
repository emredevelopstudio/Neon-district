using UnityEngine;

// Opt-in C63 trial helper. The recordings come from the user-supplied W204
// sound mod and are not claimed to be W205 material.
public sealed class C63W204OffLoadAudio
{
    private const string Prefix = "VehicleAudio/Provisional/C63W204RVTrial/RV-C63-W204-off";
    private readonly GameObject root;
    private readonly AudioSource[] voices = new AudioSource[3];
    private readonly float[] referenceRpm = { 2050f, 3950f, 5850f };
    private float smoothedLoad;
    private bool initialized;

    // All bands are required. Otherwise leave the existing engine mix alone.
    public static C63W204OffLoadAudio TryCreate(Transform parent, VehicleAudioProfile profile)
    {
        if (parent == null || profile == null || profile.vehicleId != "c63_coupe") return null;
        AudioClip[] clips = { Resources.Load<AudioClip>(Prefix + "low"),
            Resources.Load<AudioClip>(Prefix + "mid"), Resources.Load<AudioClip>(Prefix + "high") };
        if (clips[0] == null || clips[1] == null || clips[2] == null) return null;
        return new C63W204OffLoadAudio(parent, profile, clips);
    }

    private C63W204OffLoadAudio(Transform parent, VehicleAudioProfile profile, AudioClip[] clips)
    {
        root = new GameObject("C63 W204 off-throttle layers");
        root.transform.SetParent(parent, false);
        for (int i = 0; i < voices.Length; i++)
        {
            var child = new GameObject(i == 0 ? "Low off" : i == 1 ? "Mid off" : "High off");
            child.transform.SetParent(root.transform, false);
            var voice = child.AddComponent<AudioSource>();
            voice.clip = clips[i]; voice.loop = true; voice.playOnAwake = false; voice.volume = 0f;
            voice.rolloffMode = AudioRolloffMode.Logarithmic;
            voice.minDistance = Mathf.Max(profile.minDistance, 12f);
            voice.maxDistance = Mathf.Max(profile.maxDistance, voice.minDistance);
            voice.dopplerLevel = profile.doppler;
            voices[i] = voice;
        }
    }

    // Returns the smoothed load so the C63's existing ON layers can use the
    // same control for a complementary crossfade.
    public float Update(float rpm, float throttle, bool running, bool inside, bool paused)
    {
        float targetLoad = Mathf.Clamp01(throttle);
        if (!initialized) { smoothedLoad = targetLoad; initialized = true; }
        smoothedLoad = Mathf.MoveTowards(smoothedLoad, targetLoad, 4f * Time.unscaledDeltaTime);
        float lowToMid = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2050f, 3950f, rpm));
        float midToHigh = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3950f, 5850f, rpm));
        float idleFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(850f, 1600f, rpm));

        for (int i = 0; i < voices.Length; i++)
        {
            var voice = voices[i];
            float band = i == 0 ? (1f - lowToMid) * idleFade : i == 1 ? lowToMid * (1f - midToHigh) : midToHigh;
            float volume = running && !paused ? band * (1f - smoothedLoad) * .30f * NeonGameSettings.EngineVolume : 0f;
            voice.spatialBlend = 0f;
            voice.pitch = Mathf.Clamp(rpm / referenceRpm[i], .5f, 2f);
            voice.volume = Mathf.MoveTowards(voice.volume, Mathf.Clamp01(volume), 3f * Time.unscaledDeltaTime);
            if (voice.volume > .001f && !voice.isPlaying) voice.Play();
            else if (volume <= .0001f && voice.volume <= .001f && voice.isPlaying) voice.Stop();
        }
        return smoothedLoad;
    }

    public void Dispose() { if (root != null) Object.Destroy(root); }
}
