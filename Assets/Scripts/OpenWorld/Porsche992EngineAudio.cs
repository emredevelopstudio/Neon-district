using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Interim recorded exhaust: Porsche 992 Turbo with a Kline exhaust, not a
// verified stock Turbo S. Source, licence and processing are in the credits.
[DisallowMultipleComponent, RequireComponent(typeof(PrototypeCarController))]
public sealed class Porsche992EngineAudio : MonoBehaviour
{
    private const string AudioRoot = "VehicleAudio/Porsche992/";
    private static readonly string[] ClipNames = { "idle_800", "low_1550", "mid_2400", "high_3500", "top_5000" };
    private static readonly float[] Anchors = { 800f, 1550f, 2400f, 3500f, 5000f };
    private readonly AudioSource[] layers = new AudioSource[5];
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private VehicleTuning tuning;
    private GameObject audioRoot;
    private bool testMuted;
    public bool Ready { get; private set; }
    public float DrivenRpm { get; private set; }
    public float DrivenThrottle { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register() { SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() { Install(SceneManager.GetActiveScene(), LoadSceneMode.Single); }

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var controller in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (controller.gameObject.scene == scene && controller.GetComponent<Porsche992EngineAudio>() == null)
                controller.gameObject.AddComponent<Porsche992EngineAudio>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.Equals("-muteaudio", StringComparison.OrdinalIgnoreCase) || arg.Equals("-neon-mute-audio", StringComparison.OrdinalIgnoreCase)) testMuted = true;
        audioRoot = new GameObject("Porsche 992 recorded exhaust");
        audioRoot.transform.SetParent(transform, false);
        audioRoot.transform.localPosition = new Vector3(0f, .05f, -1.65f);
        Ready = true;
        for (int i = 0; i < layers.Length; i++)
        {
            var layerObject = new GameObject("Porsche exhaust " + ClipNames[i]);
            layerObject.transform.SetParent(audioRoot.transform, false);
            layers[i] = layerObject.AddComponent<AudioSource>();
            layers[i].clip = Resources.Load<AudioClip>(AudioRoot + ClipNames[i]);
            layers[i].loop = true;
            layers[i].playOnAwake = false;
            layers[i].volume = 0f;
            layers[i].minDistance = 4f;
            layers[i].maxDistance = 75f;
            layers[i].rolloffMode = AudioRolloffMode.Logarithmic;
            layers[i].dopplerLevel = .1f;
            Ready &= layers[i].clip != null;
        }
        if (!Ready) Debug.LogWarning("Porsche recorded exhaust samples missing; generated fallback remains available.", this);
    }

    private void Update()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        bool selected = selection != null && (selection.ActiveVehicleId == "porsche_911_turbo_s" || selection.ActiveVehicleId == "porsche_911_gt2_rs");
        bool running = selected && (tuning != null ? tuning.AudioRunning : car.EngineRunning);
        bool paused = Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        DrivenRpm = selected ? Mathf.Max(0f, tuning != null ? tuning.AudioRpm : car.EngineRpm) : 0f;
        DrivenThrottle = selected ? Mathf.Clamp01(Mathf.Abs(tuning != null ? tuning.AudioThrottle : car.ThrottleInput)) : 0f;
        float gain = Ready && running && !paused && !testMuted ? NeonGameSettings.EngineVolume * .39f : 0f;
        gain *= Mathf.Lerp(.72f, 1f, DrivenThrottle);
        if (car.IsRevLimiterActive && (tuning == null || !tuning.ShopOpen)) gain *= .65f;
        float rpm = Mathf.Max(Anchors[0], DrivenRpm);
        int lower = 0;
        while (lower < Anchors.Length - 2 && rpm > Anchors[lower + 1]) lower++;
        float mix = Mathf.InverseLerp(Anchors[lower], Anchors[lower + 1], rpm);
        for (int i = 0; i < layers.Length; i++)
        {
            AudioSource source = layers[i];
            if (source == null || source.clip == null) continue;
            float weight = i == lower ? Mathf.Sqrt(1f - mix) : i == lower + 1 ? Mathf.Sqrt(mix) : 0f;
            source.pitch = Mathf.Clamp(rpm / Anchors[i], .55f, 1.8f);
            source.spatialBlend = 0f;
            source.volume = Mathf.MoveTowards(source.volume, gain * weight, Time.unscaledDeltaTime * 2f);
            if (source.volume > .001f && !source.isPlaying) source.Play();
            else if (source.volume <= .001f && source.isPlaying) source.Stop();
        }
    }

    private void OnDisable() { foreach (AudioSource source in layers) if (source != null) source.Stop(); }
    private void OnDestroy() { if (audioRoot != null) Destroy(audioRoot); }
}
