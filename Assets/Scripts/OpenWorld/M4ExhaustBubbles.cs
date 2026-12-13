using UnityEngine;
using UnityEngine.SceneManagement;

// Shared recorded exhaust shots; each scheduled shot can emit matching flames.
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(PrototypeCarController), typeof(VehicleTuning))]
public sealed class M4ExhaustBubbles : MonoBehaviour
{
    private static readonly Vector2[] ShotWindows = { new Vector2(0f, .15f), new Vector2(.29f, .44f), new Vector2(.68f, .87f) };
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private VillaVehicleSelection selection;
    private AudioSource exhaust;
    private ParticleSystem[] flames;
    private NeonExhaustFx.FlameRig[] flameRigs;
    private string flameVehicleId;
    private AudioClip[] shotClips;
    private int pendingEvents;
    private int sequenceShotCount, sequenceFlameCount, sequenceIndex;
    private int sampleIndex;
    private float nextEventTime;
    private bool releaseArmed;
    private float lastRelease = -10f;
    private float previousThrottle, armedRpm;
    private string previousGear;
    private Light flameLight;
    private float flashUntil, flashPeak;
    private float flameSizeScale = 1f;
    private float flameStrength = 1f;
    private float flamePipeScale = 1f;
    internal event System.Action<float> FlameSequenceStarted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null && car.GetComponent<M4ExhaustBubbles>() == null)
            car.gameObject.AddComponent<M4ExhaustBubbles>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
        var clip = Resources.Load<AudioClip>("VehicleAudio/UniversalExhaustBubbles");
        if (clip == null)
        {
            Debug.LogWarning("Exhaust bubbles clip is missing.", this);
            enabled = false;
            return;
        }
        shotClips = CreateShotClips(clip);
        if (shotClips == null)
        {
            Debug.LogWarning("Unable to prepare exhaust shot samples.", this);
            enabled = false;
            return;
        }
        exhaust = gameObject.AddComponent<AudioSource>();
        exhaust.clip = clip; // Keep the source asset available; shots use prepared segments.
        exhaust.playOnAwake = false;
        exhaust.loop = false;
        exhaust.volume = 0f;
        exhaust.spatialBlend = 0.35f;
        exhaust.minDistance = 4f;
        exhaust.maxDistance = 45f;
        exhaust.dopplerLevel = 0f;
        exhaust.rolloffMode = AudioRolloffMode.Linear;
    }

    // Make short independent shots from the same user-approved universal sample.
    // The source is imported Decompress On Load. Fades avoid cuts at segment boundaries.
    private AudioClip[] CreateShotClips(AudioClip source)
    {
        if (source.loadState != AudioDataLoadState.Loaded && !source.LoadAudioData()) return null;
        var original = new float[source.samples * source.channels];
        if (!source.GetData(original, 0)) return null;
        var result = new AudioClip[ShotWindows.Length];
        for (int i = 0; i < result.Length; i++)
        {
            int begin = Mathf.Clamp(Mathf.RoundToInt(ShotWindows[i].x * source.frequency), 0, source.samples - 1);
            int end = Mathf.Clamp(Mathf.RoundToInt(ShotWindows[i].y * source.frequency), begin + 1, source.samples);
            int frames = end - begin;
            var data = new float[frames * source.channels];
            System.Array.Copy(original, begin * source.channels, data, 0, data.Length);
            int fadeIn = Mathf.Max(1, Mathf.RoundToInt(.006f * source.frequency));
            int fadeOut = Mathf.Max(1, Mathf.RoundToInt(.020f * source.frequency));
            for (int frame = 0; frame < frames; frame++)
            {
                float fade = Mathf.Min(1f, Mathf.Min(frame / (float)fadeIn, (frames - 1 - frame) / (float)fadeOut));
                for (int ch = 0; ch < source.channels; ch++) data[frame * source.channels + ch] *= fade;
            }
            result[i] = AudioClip.Create("Universal exhaust shot " + (i + 1), frames, source.channels, source.frequency, false);
            result[i].SetData(data, 0);
        }
        return result;
    }

    private void Update()
    {
        if (car == null || tuning == null || exhaust == null) return;
        if (flameLight != null)
        {
            // Backfire glow: quadratic decay over 75 ms, evening and night only
            // (by day the flame itself is the effect and a light would not read).
            float k = Mathf.Clamp01((flashUntil - Time.time) / NeonExhaustFx.FlashSeconds);
            flameLight.intensity = NeonCityLighting.NightActive ? flashPeak * k * k : 0f;
            flameLight.enabled = flameLight.intensity > .02f;
        }
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        if (flameVehicleId != id)
        {
            if (exhaust.isPlaying) exhaust.Stop();
            DestroyFlames();
            flameVehicleId = id;
            releaseArmed = false;
            previousThrottle = armedRpm = 0f;
            previousGear = car.GearLabel;
            pendingEvents = 0;
            sequenceIndex = 0;
            sampleIndex = 0;
            lastRelease = -10f;
        }
        // The AMG GT 63 S pairs its own crackles and flames (MercedesAmgGt63Exhaust).
        bool available = tuning.AudioRunning && id != MercedesAmgGt63Visuals.Id &&
            Time.timeScale > 0f && !NeonPauseMenu.IsPaused;
        if (!available)
        {
            releaseArmed = false;
            armedRpm = previousThrottle = 0f;
            previousGear = car.GearLabel;
            pendingEvents = 0;
            if (exhaust.isPlaying) exhaust.Stop();
            ClearFlames();
            if (flameLight != null) flameLight.enabled = false;
            return;
        }

        // A persistent armed flag handles gradual as well as instant pedal release.
        float throttle = Mathf.Clamp01(Mathf.Abs(tuning.AudioThrottle));
        if (throttle > .30f)
        {
            // The player resumed accelerating: cancel the rest of the sequence.
            if (pendingEvents > 0)
            {
                pendingEvents = 0;
            }
            releaseArmed = true;
            armedRpm = Mathf.Max(armedRpm, tuning.AudioRpm);
        }
        bool gearChanged = !string.IsNullOrEmpty(previousGear) && previousGear != car.GearLabel;
        bool pedalReleased = releaseArmed && throttle < .15f;
        bool shiftCut = gearChanged && previousThrottle > .30f && car.SpeedKmh > 5f;
        previousGear = car.GearLabel;
        previousThrottle = throttle;
        if (pedalReleased || shiftCut)
        {
            releaseArmed = false;
            float revs = Mathf.Max(tuning.AudioRpm, armedRpm);
            armedRpm = 0f;
            var profile = GetComponent<NeonTuningProfile>();
            float exhaustStage = profile != null ? profile.CatalogStage(NeonWorkshopCatalog.Exhaust, true) : 0f;
            float chance = Mathf.Clamp01(.50f + .25f * Mathf.InverseLerp(.34f, .85f, revs / Mathf.Max(1f, car.MaxEngineRpm)) + .05f * exhaustStage);
            float character = id == "bugatti_chiron" || id == "lamborghini_svj" || id == "ferrari_laferrari" ? 1.12f : 1f;
            // Size: engine character and exhaust upgrade (pipe diameter is in
            // the emitters). Strength follows the AMG pop curve: higher revs
            // give more flame and light every pipe.
            flameSizeScale = character * (1f + .04f * exhaustStage);
            flameStrength = Mathf.Clamp01(Mathf.Lerp(.55f, 1f, Mathf.InverseLerp(.45f, .95f, revs / Mathf.Max(1f, car.MaxEngineRpm))) + .15f);
            if (revs > Mathf.Max(2200f, car.MaxEngineRpm * .34f) && Time.time - lastRelease > .8f && Random.value < chance)
            {
                // Keep the existing flame visual, but never schedule exhaust pops.
                sequenceShotCount = 0;
                sequenceFlameCount = 1;
                sequenceIndex = 0;
                pendingEvents = Mathf.Max(sequenceShotCount, sequenceFlameCount);
                nextEventTime = Time.time;
                lastRelease = Time.time;
                // Vehicles with their own recorded backfires (Supra) pair a
                // sound with every visible flame. Argument: rpm fraction 0..1.
                FlameSequenceStarted?.Invoke(revs / Mathf.Max(1f, car.MaxEngineRpm));
            }
        }
        if (pendingEvents > 0 && Time.time >= nextEventTime)
        {
            if (sequenceIndex < sequenceShotCount)
            {
                int strength = Mathf.Clamp(tuning.AudioPopAndBangStrength, 1, 5);
                exhaust.volume = Mathf.Clamp01(Mathf.Lerp(.20f, .82f, (strength - 1) / 4f) * NeonGameSettings.HornExhaustVolume);
                exhaust.pitch = Random.Range(.97f, 1.03f);
                exhaust.PlayOneShot(shotClips[sampleIndex % shotClips.Length]);
                sampleIndex++;
            }
            if (sequenceIndex < sequenceFlameCount)
            {
                if (flames == null) CreateFlames(id);
                EmitFlame();
            }
            sequenceIndex++;
            pendingEvents--;
            nextEventTime = Time.time + .18f;
        }
    }

    private void CreateFlames(string id)
    {
        // Layered overrun flame (NeonExhaustFx) on this car's own tailpipes,
        // sized to their diameter. flames holds each rig's flame body.
        Vector3[] outlets = VehicleNitro.ExhaustOutletPositions(id);
        flamePipeScale = NeonExhaustFx.PipeScale(id);
        flames = new ParticleSystem[outlets.Length];
        flameRigs = new NeonExhaustFx.FlameRig[outlets.Length];
        flameLight = NeonExhaustFx.Glow(transform, "Exhaust flame glow", NeonExhaustFx.GlowPosition(outlets, .25f),
            NeonExhaustFx.FlashColour, NeonExhaustFx.FlashRange);
        for (int i = 0; i < outlets.Length; i++)
        {
            flameRigs[i] = NeonExhaustFx.BuildFlame(transform, outlets[i], NeonExhaustFx.Rearward, "Pop exhaust flame " + (i + 1), flamePipeScale, true);
            flames[i] = flameRigs[i].body;
        }
    }

    private void EmitFlame()
    {
        if (flames == null || flameRigs == null) return;
        // Same burst as the AMG (6-14 particles per pipe by strength) plus
        // core, flash, sparks and smoke; weak pops may light one pipe per side.
        int mask = NeonExhaustFx.FlameMask(flames.Length, flameStrength);
        for (int i = 0; i < flameRigs.Length; i++)
            if ((mask & (1 << i)) != 0) NeonExhaustFx.Pop(flameRigs[i], flameStrength, flameSizeScale);
        flashPeak = Mathf.Lerp(3.5f, 8f, flameStrength);
        flashUntil = Time.time + NeonExhaustFx.FlashSeconds;
    }

    private void ClearFlames()
    {
        if (flameRigs == null) return;
        foreach (var rig in flameRigs) NeonExhaustFx.ClearFlame(rig);
    }

    private void DestroyFlames()
    {
        // Materials and textures are shared (NeonExhaustFx) and stay alive.
        if (flames != null) foreach (var flame in flames) if (flame != null) Destroy(flame.gameObject);
        if (flameLight != null) Destroy(flameLight.gameObject);
        flameLight = null;
        flames = null; flameRigs = null;
    }

    private void OnDisable()
    {
        releaseArmed = false;
        pendingEvents = 0;
        if (exhaust != null) exhaust.Stop();
        DestroyFlames();
        flameVehicleId = null;
    }

    private void OnDestroy()
    {
        DestroyFlames();
        if (exhaust != null) Destroy(exhaust);
        if (shotClips != null) foreach (var clip in shotClips) if (clip != null) Destroy(clip);
    }
}
