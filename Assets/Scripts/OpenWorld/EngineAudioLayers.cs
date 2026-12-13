using UnityEngine;

// Sources are allocated once per vehicle and reused when the selected profile changes.
public sealed class EngineAudioLayers
{
    private readonly AudioSource[] sources = new AudioSource[7];
    private readonly float[] baseVolumes = new float[7];
    private readonly GameObject root;
    private VehicleAudioProfile profile;
    public EngineAudioLayers(Transform parent)
    {
        root = new GameObject("Vehicle audio layers"); root.transform.SetParent(parent, false);
        for (int i = 0; i < sources.Length; i++)
        {
            var child = new GameObject(((LayerName)i).ToString()); child.transform.SetParent(root.transform, false);
            var source = child.AddComponent<AudioSource>(); source.playOnAwake = false; source.loop = true;
            source.rolloffMode = AudioRolloffMode.Logarithmic; source.volume = 0; sources[i] = source;
        }
    }
    private enum LayerName { Idle, Low, Mid, High, Intake, Exhaust, Turbo }
    public void SetProfile(VehicleAudioProfile next)
    {
        profile = next;
        for (int i = 0; i < sources.Length; i++)
        {
            var s = sources[i]; s.Stop(); s.volume = 0; baseVolumes[i] = 0f;
            var layer = GetLayer(i); s.clip = layer == null ? null : layer.clip;
            if (profile != null) { s.minDistance = profile.vehicleId == "c63_coupe" ? Mathf.Max(profile.minDistance, 12f) : profile.minDistance; s.maxDistance = profile.maxDistance; s.dopplerLevel = profile.doppler; }
        }
    }
    private VehicleAudioProfile.Layer GetLayer(int i)
    {
        if (profile == null) return null;
        switch (i) { case 0: return profile.idle; case 1: return profile.low; case 2: return profile.mid;
            case 3: return profile.high; case 4: return profile.intake; case 5: return profile.exhaust;
            default: return profile.turbocharged ? profile.turbo : null; }
    }
    public void Update(float rpm, float maxRpm, float throttle, bool running, bool inside, bool paused, float limiterCut, float c63Load = -1f)
    {
        if (profile == null) return;
        float normalized = Mathf.Clamp01(rpm / Mathf.Max(1f, maxRpm));
        for (int i = 0; i < sources.Length; i++)
        {
            var s = sources[i]; var layer = GetLayer(i);
            if (layer == null || s.clip == null) continue;
            float load = Mathf.Lerp(1f, throttle, Mathf.Clamp01(layer.throttleInfluence));
            // When a complete W204 off-throttle set is active, fade its C63
            // load bands complementarily. Other vehicles keep their old mix.
            if (profile.vehicleId == "c63_coupe" && c63Load >= 0f && i >= 1 && i <= 3)
                load = Mathf.Lerp(.2f, 1f, Mathf.Clamp01(c63Load));
            float target = running && !paused ? Mathf.Clamp01(layer.rpmVolume.Evaluate(normalized)) * layer.volume * load * NeonGameSettings.EngineVolume : 0f;
            // Use the same direct engine mix in every camera view.
            s.spatialBlend = 0f;
            s.pitch = Mathf.Clamp(rpm / Mathf.Max(100f, layer.referenceRpm), .5f, 2f);
            baseVolumes[i] = Mathf.MoveTowards(baseVolumes[i], Mathf.Clamp01(target), profile.fadeSpeed * Time.unscaledDeltaTime);
            // The ordinary mix fade must not smear actual combustion cuts.
            // The turbo keeps spinning, so its independent layer is unchanged.
            s.volume = baseVolumes[i] * (i == (int)LayerName.Turbo ? 1f : NeonM4EngineAudio.LimiterGain(limiterCut));
            if (baseVolumes[i] > .001f && !s.isPlaying) s.Play();
            else if (target <= .0001f && baseVolumes[i] <= .001f && s.isPlaying) s.Stop();
        }
    }
    public void Destroy() { if (root != null) Object.Destroy(root); }
}

