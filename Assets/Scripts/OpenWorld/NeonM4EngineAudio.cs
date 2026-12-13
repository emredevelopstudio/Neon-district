using UnityEngine;
using UnityEngine.SceneManagement;

// The M4 recordings are shared by both M4 visual models. Other vehicles remain
// silent until their own recordings have been reviewed and approved.
[RequireComponent(typeof(PrototypeCarController))]
public sealed class NeonM4EngineAudio : MonoBehaviour
{
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private VillaVehicleSelection selection;
    private AudioSource idle;
    private AudioSource engine;
    private float idleBaseVolume, engineBaseVolume;
    private GameObject soundObject;
    private M4F82FmodEngine fmodEngine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null && car.GetComponent<NeonM4EngineAudio>() == null)
            car.gameObject.AddComponent<NeonM4EngineAudio>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        soundObject = new GameObject("M4 engine audio");
        soundObject.transform.SetParent(transform, false);
        idle = CreateLoop("VehicleAudio/m4_idle");
        engine = CreateLoop("VehicleAudio/m4_engine");
    }

    private AudioSource CreateLoop(string path)
    {
        var source = soundObject.AddComponent<AudioSource>();
        source.clip = Resources.Load<AudioClip>(path);
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.minDistance = 3f;
        source.maxDistance = 40f;
        source.volume = 0f;
        if (source.clip == null) Debug.LogWarning("M4 audio clip missing: " + path, this);
        return source;
    }

    private void Update()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        string id = selection == null ? "" : selection.ActiveVehicleId;
        // The old F82 fallback recordings are disabled at the player's request;
        // the separate M4 CS FMOD engine remains available for the F82.
        bool audible = id == "bmw_m4_g82" && (tuning != null ? tuning.AudioRunning : car.EngineRunning) && !(GetComponent<VehicleAudioController>()?.HasEngineAudio ?? false);
        if (id == "bmw_m4_f82")
        {
            if (fmodEngine == null) fmodEngine = GetComponent<M4F82FmodEngine>();
            if (fmodEngine != null && fmodEngine.isActiveAndEnabled && fmodEngine.ShouldReplaceLegacy) audible = false;
        }
        float rpm = Mathf.Clamp01(((tuning != null ? tuning.AudioRpm : car.EngineRpm) - 850f) / (car.MaxEngineRpm - 850f));
        float throttle = Mathf.Clamp01(Mathf.Abs(tuning != null ? tuning.AudioThrottle : car.ThrottleInput));
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rpm * 2.2f + throttle * .18f));
        idle.pitch = Mathf.Lerp(.9f, 1.25f, rpm);
        engine.pitch = Mathf.Lerp(.68f, 1.65f, rpm);
        float limiterGain = LimiterGain(tuning != null && tuning.ShopOpen ? 0f : LimiterCut(car));
        SetLoop(idle, audible ? Mathf.Lerp(.34f, .09f, blend) * NeonGameSettings.EngineVolume : 0f,
            ref idleBaseVolume, limiterGain);
        float engineTarget = audible ? blend * Mathf.Lerp(.24f, .42f, throttle) * NeonGameSettings.EngineVolume : 0f;
        engineBaseVolume = Mathf.MoveTowards(engineBaseVolume, engineTarget, Time.deltaTime * 1.5f);
        // Use the actual combustion cut after the ordinary mix fade. RPM can
        // stay high while wheel inertia keeps the engine mechanically coupled.
        engine.volume = engineBaseVolume * limiterGain;
        if (engine.clip != null)
        {
            if (engineBaseVolume > .001f && !engine.isPlaying) engine.Play();
            else if (engineTarget == 0f && engineBaseVolume <= .001f && engine.isPlaying) engine.Stop();
        }
    }

    internal static float LimiterCut(PrototypeCarController car) => car.LimiterCutAmount;

    // Retain mechanical sound during a combustion cut without raising the
    // existing mix gain or synthesizing a separate, unsynchronized pulse.
    internal static float LimiterGain(float cut) => Mathf.Lerp(1f, .7f, Mathf.Clamp01(cut));

    // Bank load selects timbre, not physical engine torque. Keep the
    // voiced high-RPM layer audible while the ignition cut shapes gain.
    internal static float LimiterLoad(float throttle, float cut) =>
        Mathf.Abs(throttle) * Mathf.Lerp(1f, .6f, Mathf.Clamp01(cut));

    private static void SetLoop(AudioSource source, float target, ref float baseVolume, float limiterGain)
    {
        if (source.clip == null) return;
        baseVolume = Mathf.MoveTowards(baseVolume, target, Time.deltaTime * 1.5f);
        source.volume = baseVolume * limiterGain;
        if (baseVolume > .001f && !source.isPlaying) source.Play();
        else if (target == 0f && baseVolume <= .001f && source.isPlaying) source.Stop();
    }

    private void OnDestroy()
    {
        if (soundObject != null) Destroy(soundObject);
    }
}
