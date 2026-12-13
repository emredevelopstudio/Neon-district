using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent, RequireComponent(typeof(PrototypeCarController))]
public sealed class VehicleAudioController : MonoBehaviour
{
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private VehicleTuning tuning;
    private PrototypeFollowCamera follow;
    private VillaGarageTransition villa;
    private EngineAudioLayers layers;
    private ExhaustEffectsController effects;
    private VehicleAudioProfile profile;
    private C63W204OffLoadAudio c63OffLoad;
    private C63RVW204FmodEngine c63Fmod;
    private M4G82KCMIR0FmodEngine g82Fmod;
    private string selectedId;
    public bool HasEngineAudio => profile != null && profile.vehicleId == CurrentId && profile.HasEngineClips;
    public bool HasExhaustAudio => profile != null && profile.vehicleId == CurrentId && profile.HasExhaustClips;
    private string CurrentId => selection != null ? selection.ActiveVehicleId : "bmw";
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register() { SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() { Install(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var car in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (car.gameObject.scene == scene && car.GetComponent<VehicleAudioController>() == null) car.gameObject.AddComponent<VehicleAudioController>();
    }
    private void Awake()
    {
        car = GetComponent<PrototypeCarController>(); selection = GetComponent<VillaVehicleSelection>(); tuning = GetComponent<VehicleTuning>();
        layers = new EngineAudioLayers(transform); effects = new ExhaustEffectsController(transform);
    }
    private void Update()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (villa == null) villa = GetComponent<VillaGarageTransition>();
        string id = CurrentId;
        if (id != selectedId)
        {
            c63OffLoad?.Dispose(); c63OffLoad = null;
            selectedId = id;
            string name = id == "c63_coupe" ? "C63W205" : id == "bmw_m4_g82" ? "M4G82" : null;
            profile = name == null ? null : Resources.Load<VehicleAudioProfile>("VehicleAudio/Profiles/" + name);
            layers.SetProfile(profile); effects.SetProfile(profile);
            if (id == "c63_coupe") c63OffLoad = C63W204OffLoadAudio.TryCreate(transform, profile);
        }
        bool inside = follow != null && follow.isActiveAndEnabled && follow.IsFirstPerson;
        // These cars can be revved while seated in the villa garage.
        bool paused = Time.timeScale <= 0f || NeonPauseMenu.IsPaused ||
            (id != "c63_coupe" && id != "bmw" && id != "bmw_m4_g82" && villa != null && villa.InVilla);
        float throttle = Mathf.Clamp01(Mathf.Abs(tuning != null ? tuning.AudioThrottle : car.ThrottleInput));
        float rpm = tuning != null ? tuning.AudioRpm : car.EngineRpm;
        bool running = tuning != null ? tuning.AudioRunning : car.EngineRunning;
        if (id == "c63_coupe" && c63Fmod == null) c63Fmod = GetComponent<C63RVW204FmodEngine>();
        bool useC63Fmod = id == "c63_coupe" && c63Fmod != null && c63Fmod.PlaybackReady;
        float c63Load = c63OffLoad == null ? -1f : c63OffLoad.Update(rpm, throttle, running, inside, paused || useC63Fmod);
        if (id == "bmw_m4_g82" && g82Fmod == null) g82Fmod = GetComponent<M4G82KCMIR0FmodEngine>();
        bool useG82Fmod = id == "bmw_m4_g82" && g82Fmod != null && g82Fmod.PlaybackReady;
        layers.Update(rpm, car.MaxEngineRpm, throttle, running, inside, paused || useG82Fmod || useC63Fmod,
            tuning != null && tuning.ShopOpen ? 0f : NeonM4EngineAudio.LimiterCut(car), c63Load);
        effects.Update(car, tuning, inside, paused);
    }
    private void OnDisable()
    {
        layers?.SetProfile(null); effects?.SetProfile(null);
        c63OffLoad?.Dispose(); c63OffLoad = null; profile = null; selectedId = null;
    }
    private void OnDestroy() { layers?.Destroy(); effects?.Destroy(); c63OffLoad?.Dispose(); c63OffLoad = null; }
}

