using UnityEngine;

// Preliminary engine layers from the licensed Pole Position Production R35
// recording. Reference RPMs are estimates; a dedicated startup recording and
// calibrated on/off-load layers have not yet been identified in the source.
[DisallowMultipleComponent]
public sealed class NissanGtrNismoAudio : MonoBehaviour
{
    const string VehicleId = "nissan_gtr_r35_nismo";
    readonly float[] referenceRpm = { 920f, 2000f, 6100f };
    readonly AudioSource[] layers = new AudioSource[3];
    PrototypeCarController car;
    VillaVehicleSelection selection;
    PrototypeFollowCamera cameraView;
    AudioLowPassFilter[] filters = new AudioLowPassFilter[3];
    public bool Ready { get; private set; }

    void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        selection = GetComponent<VillaVehicleSelection>();
        string[] names = { "low", "mid", "high" };
        for (int i = 0; i < names.Length; i++)
        {
            var clip = Resources.Load<AudioClip>("VehicleAudio/GtrR35Nismo/" + names[i]);
            if (clip == null) { Debug.LogWarning("GT-R engine recording missing: " + names[i]); return; }
            var child = new GameObject("GT-R engine " + names[i]); child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>(); source.clip = clip; source.loop = true;
            source.playOnAwake = false; source.spatialBlend = 0f; source.volume = 0f; layers[i] = source;
            filters[i] = child.AddComponent<AudioLowPassFilter>();
        }
        Ready = car != null;
    }

    void Update()
    {
        if (!Ready) return;
        if (cameraView == null) cameraView = FindFirstObjectByType<PrototypeFollowCamera>();
        bool inside = cameraView != null && cameraView.isActiveAndEnabled && cameraView.IsFirstPerson;
        var replacement = GetComponent<NissanR35FmodEngine>();
        bool active = selection != null && selection.ActiveVehicleId == VehicleId && car.EngineRunning && Time.timeScale > 0f && !NeonPauseMenu.IsPaused && (replacement == null || !replacement.PlaybackReady);
        float rpm = Mathf.Clamp(car.EngineRpm, 800f, 7100f);
        float load = Mathf.Clamp01(Mathf.Abs(car.ThrottleInput));
        // Both neighbours cover the crossover at their measured reference
        // speeds; the old mid layer stopped rising above 3300 rpm while the
        // high layer was still silent, leaving an unnatural flat spot.
        float first = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1200f, 2600f, rpm));
        float second = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3000f, 4800f, rpm));
        float gain = active ? Mathf.Lerp(.30f, .50f, load) * NeonGameSettings.EngineVolume : 0f;
        float blend = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i].pitch = Mathf.Clamp(rpm / referenceRpm[i], .48f, 1.85f);
            float weight = i == 0 ? 1f - first : i == 1 ? first * (1f - second) : second;
            float target = gain * weight * NeonM4EngineAudio.LimiterGain(car.LimiterCutAmount);
            layers[i].volume = Mathf.Lerp(layers[i].volume, target, blend);
            if (layers[i].volume > .001f && !layers[i].isPlaying) layers[i].Play();
            else if (target <= .0001f && layers[i].volume <= .001f && layers[i].isPlaying) layers[i].Stop();
            filters[i].cutoffFrequency = 18000f;
        }
    }

    void OnDisable()
    {
        foreach (var source in layers) if (source != null) { source.volume = 0f; source.Stop(); }
    }
}
