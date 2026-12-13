using UnityEngine;
using UnityEngine.SceneManagement;

// Optional turbo release sound. The clip is supplied separately after approval.
[DefaultExecutionOrder(110)]
[DisallowMultipleComponent, RequireComponent(typeof(PrototypeCarController), typeof(VehicleTuning))]
public sealed class TurboWhistleAudio : MonoBehaviour
{
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private VillaVehicleSelection selection;
    private AudioSource voice;
    private AudioClip clip;
    private bool attemptedLoad;
    private bool armed;
    private bool previousShop;
    private bool modeInitialized;
    private string previousVehicle;
    private float lastRelease = -10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() => Install(SceneManager.GetActiveScene(), LoadSceneMode.Single);

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var car in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (car.gameObject.scene == scene && car.GetComponent<TurboWhistleAudio>() == null)
                car.gameObject.AddComponent<TurboWhistleAudio>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.loop = false;
        voice.spatialBlend = .6f;
        voice.minDistance = 4f;
        voice.maxDistance = 45f;
        voice.dopplerLevel = 0f;
        voice.rolloffMode = AudioRolloffMode.Logarithmic;
    }

    private void Update()
    {
        if (car == null || tuning == null || voice == null) return;
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string vehicle = selection != null ? selection.ActiveVehicleId : "bmw";
        // The Skyline's RB26 mod already includes its own turbo sound.
        // Never overlay the generic tuning whistle on that vehicle.
        if (vehicle == "nissan_skyline_rb26") { StopAndReset(); return; }
        // The Supra vents its blow-off valve from its own boost model
        // (Supra900Effects), louder when this workshop option is enabled.
        if (vehicle == "toyota_supra_a80" || vehicle == MercedesAmgGt63Visuals.Id) { StopAndReset(); return; }
        bool shop = tuning.ShopOpen;
        if (!modeInitialized || previousVehicle != vehicle || previousShop != shop)
        {
            StopAndReset();
            modeInitialized = true;
            previousVehicle = vehicle;
            previousShop = shop;
            lastRelease = -10f;
        }
        if (!tuning.AudioTurboWhistleEnabled || !tuning.AudioRunning ||
            Time.timeScale <= 0f || NeonPauseMenu.IsPaused)
        {
            StopAndReset();
            return;
        }
        if (!attemptedLoad)
        {
            attemptedLoad = true;
            clip = Resources.Load<AudioClip>("VehicleAudio/TurboBlowOff");
            if (clip == null) Debug.LogWarning("Turbo whistle sample is not installed; the selection is silent.", this);
        }
        if (clip == null) return;

        float throttle = Mathf.Clamp01(Mathf.Abs(tuning.AudioThrottle));
        if (throttle > .30f) armed = true;
        if (armed && throttle < .15f)
        {
            armed = false;
            if (tuning.AudioRpm > 1500f && Time.time - lastRelease > .6f)
            {
                lastRelease = Time.time;
                voice.clip = clip;
                voice.pitch = 1f;
                voice.volume = 0f;
                voice.Play();
            }
        }
        if (voice.isPlaying)
        {
            float elapsed = voice.time;
            float remaining = Mathf.Max(0f, clip.length - elapsed);
            float envelope = Mathf.Clamp01(Mathf.Min(elapsed / .015f, remaining / .08f));
            voice.volume = Mathf.Clamp01(.55f * NeonGameSettings.EngineVolume * envelope);
        }
    }

    private void StopAndReset()
    {
        armed = false;
        if (voice != null && voice.isPlaying) voice.Stop();
    }

    private void OnDisable() { StopAndReset(); modeInitialized = false; }
    private void OnDestroy() { if (voice != null) Destroy(voice); }
}
