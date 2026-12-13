using UnityEngine;
using UnityEngine.SceneManagement;

// Shared by the driving chassis: model changes retain the same component.
// Vehicle-specific clips can be supplied in the inspector or under
// Resources/VehicleAudio/Horns/<vehicle id>. Missing clips use a generated horn.
[RequireComponent(typeof(PrototypeCarController))]
public sealed class NeonVehicleHorn : MonoBehaviour
{
    [System.Serializable]
    public sealed class VehicleHornClip
    {
        public string vehicleId;
        public AudioClip clip;
    }

    [SerializeField] private VehicleHornClip[] vehicleClips;
    [SerializeField] private AudioClip defaultClip;
    [SerializeField, Range(0f, 1f)] private float volume = 0.7f;
    [SerializeField] private float maxDistance = 60f;

    private PrototypeCarController car;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private VehicleTuning tuning;
    private AudioSource source;
    private string loadedId;
    private static AudioClip generatedClip;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        foreach (var controller in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (controller.gameObject.scene == scene && controller.GetComponent<NeonVehicleHorn>() == null)
                controller.gameObject.AddComponent<NeonVehicleHorn>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        var emitter = new GameObject("Vehicle horn audio");
        emitter.transform.SetParent(transform, false);
        emitter.transform.localPosition = new Vector3(0f, 0.35f, 1.2f);
        source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 3f;
        source.maxDistance = Mathf.Max(source.minDistance, maxDistance);
        source.volume = volume;
    }

    private void Update()
    {
        if (source != null) source.volume = volume * NeonGameSettings.HornVolume;
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        if (loadedId != id)
        {
            source.Stop();
            source.clip = FindClip(id);
            loadedId = id;
        }
        bool canHonk = car != null && car.isActiveAndEnabled &&
                       (walker == null || (!walker.IsOnFoot && !walker.VehicleMenuOpen)) &&
                       (tuning == null || !tuning.ShopOpen);
        SetHornPressed(canHonk && NeonInputBindings.Get(NeonInputBindings.Action.Horn));
    }

    // Separated from input polling so scripted checks can exercise the same
    // actuator; keyboard focus and the seated-driver gate are handled above.
    public void SetHornPressed(bool pressed)
    {
        if (source == null) return;
        if (pressed)
        {
            if (!source.isPlaying && source.clip != null) source.Play();
        }
        else if (source.isPlaying) source.Stop();
    }

    public AudioSource HornSource => source;

    private AudioClip FindClip(string id)
    {
        if (vehicleClips != null)
            foreach (VehicleHornClip entry in vehicleClips)
                if (entry != null && entry.vehicleId == id && entry.clip != null) return entry.clip;
        AudioClip clip = Resources.Load<AudioClip>("VehicleAudio/Horns/" + id);
        if (clip != null) return clip;
        if (defaultClip != null) return defaultClip;
        if (generatedClip == null) generatedClip = CreateFallbackHorn();
        return generatedClip;
    }

    // Two periodic tones and harmonics form a temporary, seamless horn loop.
    // Integer frequencies ensure the start and end meet at the same phase.
    private static AudioClip CreateFallbackHorn()
    {
        const int rate = 22050;
        var samples = new float[rate];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            samples[i] = 0.25f * (Mathf.Sin(2f * Mathf.PI * 400f * t) +
                                  Mathf.Sin(2f * Mathf.PI * 500f * t)) +
                         0.07f * (Mathf.Sin(2f * Mathf.PI * 800f * t) +
                                  Mathf.Sin(2f * Mathf.PI * 1000f * t));
        }
        AudioClip clip = AudioClip.Create("Generated fallback horn", rate, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused && source != null) source.Stop();
    }

    private void OnDisable()
    {
        if (source != null) source.Stop();
    }

    private void OnDestroy()
    {
        if (source != null) Destroy(source.gameObject);
    }
}


