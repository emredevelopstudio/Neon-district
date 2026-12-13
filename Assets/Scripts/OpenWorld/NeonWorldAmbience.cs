using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Subtle synthetic ambience: generated locally, no third-party samples.
public sealed class NeonWorldAmbience : MonoBehaviour
{
    AudioSource city, nature, wind, local, rainfall, phone, storyVoice, radioVoice, finale, archiveTape;
    AudioClip courtyardNight, club, paddock, phoneTone, keys;
    static NeonWorldAmbience active;
    NeonWorldMap map;
    GarageFirstPerson walker;
    VillaVehicleSelection selection;
    Vector3 lastSeenAt;
    string lastModel, district;
    bool showCar, storyAudioPaused, radioSuspended, radioPaused;
    float nextDistrictCheck, nextReaction, storyVoiceGain = .72f;
    enum Place { Streets, Home, Hills, Meet, Track, Terrace }
    Place place;
    AudioClip[] clips;
    PrototypeCarController car;
    VillaGarageTransition villa;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register(){SceneManager.sceneLoaded-=SceneLoaded;SceneManager.sceneLoaded+=SceneLoaded;}
    static void SceneLoaded(Scene scene,LoadSceneMode mode){InstallScene(scene);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install(){InstallScene(SceneManager.GetActiveScene());}
    static void InstallScene(Scene scene)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" || FindAnyObjectByType<NeonWorldAmbience>()!=null)return;
        var owner=new GameObject("World ambience audio");SceneManager.MoveGameObjectToScene(owner,scene);owner.AddComponent<NeonWorldAmbience>();
    }
    void Awake()
    {
        clips=new[]{MakeLoop(0),MakeLoop(1),MakeLoop(2)};
        city=Source("Distant urban traffic",clips[0]);nature=Source("Nature ambience",clips[1]);wind=Source("Outdoor breeze",clips[2]);
        active = this;
        courtyardNight = Sound("CourtyardNight"); club = Sound("ClubCourtyard"); paddock = Sound("Paddock");
        // Message ping: soft recorded "pop" (Effekte/Nachricht.wav, CC0) instead of the two-sine beep;
        // the old clip stays as fallback when the loose file is missing.
        phoneTone = NeonSoundBank.Get("Nachricht"); if (phoneTone == null) phoneTone = Sound("Phone");
        keys = Sound("Keys");
        local = Source("District sounds", null);
        rainfall = Source("Rain on pavement", Sound("Rain"));
        phone = Source("Cabin messages and keys", null);
        phone.loop = false;
        storyVoice = Source("German story dialogue", null);
        storyVoice.loop = false;
        radioVoice = Source("German radio dialogue", null);
        radioVoice.loop = false;
        finale = Source("Donnerstag", null);
        finale.loop = false;
    }
    static AudioClip Sound(string name) => Resources.Load<AudioClip>("FirstDriveAudio/" + name);
    internal static void PlayMoment() { if (active != null) active.OneShot(active.keys); }
    internal static void PlayPhone() { if (active != null) active.OneShot(active.phoneTone); }
    internal static void PlayNightTape() { if (active != null) active.OneShot(Sound("NikosKassette")); }
    internal static void PlayFinale()
    {
        if (active == null || NeonGameSettings.WorldAudioVolume <= 0) return;
        var clip = Sound("Donnerstag");
        if (clip == null) return;
        active.finale.clip = clip;
        active.finale.volume = 0;
        active.finale.Play();
    }
    internal enum DialoguePreset { Dry, Radio, Cassette }

    internal static float PlayStoryVoice(string episode, int beat, int choice, bool cassette = false)
    {
        string id = $"{episode}-{beat}-{choice}";
        return cassette ? PlayTapeVoice(id) : PlayDialogue(id, DialoguePreset.Dry, true);
    }

    internal static float PlayTapeVoice(string id) => PlayDialogue(id, DialoguePreset.Cassette, true);
    internal static float PlayRadioVoice(string id) => PlayDialogue(id, DialoguePreset.Radio, true);
    internal static float PlayCabinVoice(string id) => PlayDialogue(id, DialoguePreset.Dry, false);
    internal static void StopTapeVoice() { if (active != null && active.storyVoice != null) active.storyVoice.Stop(); }
    internal static void StopRadioVoice() { if (active != null && active.radioVoice != null) active.radioVoice.Stop(); }
    internal static void SuspendRadioVoice(bool suspended) { if (active != null) active.radioSuspended = suspended; }
    internal static bool StoryVoiceBusy => active != null && active.storyVoice != null && active.storyVoice.isPlaying;

    internal static AudioClip ResolveTapeDialogue(string id, out bool recorded)
    {
        var clip = ResolveDialogue(id, null, out recorded);
        return clip != null ? clip : Sound("NikosKassette");
    }

    internal static void PlayArchiveTape(string id)
    {
        if (active == null) return;
        StopArchiveTape();
        var clip = ResolveTapeDialogue(id, out bool recorded);
        if (clip == null || NeonGameSettings.WorldAudioVolume <= 0f) return;
        if (active.archiveTape == null)
        {
            active.archiveTape = active.Source("Cassette archive", null);
            active.archiveTape.loop = false;
            active.archiveTape.ignoreListenerPause = true;
            ConfigureDialogue(active.archiveTape, DialoguePreset.Cassette);
        }
        PlayVoice(active.archiveTape, clip, recorded ? .72f : .38f);
    }

    internal static bool ArchiveTapePlaying => active != null && active.archiveTape != null && active.archiveTape.isPlaying;
    internal static void StopArchiveTape() { if (active != null && active.archiveTape != null) active.archiveTape.Stop(); }

    internal static AudioClip ResolveDialogue(string id, AudioClip fallback, out bool recorded)
    {
        AudioClip clip = null;
        if (!string.IsNullOrEmpty(id) && id.Length <= 96 && Array.TrueForAll(id.ToCharArray(),
            c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_'))
            clip = Resources.Load<AudioClip>("StoryDialogue/de/" + id);
        recorded = clip != null;
        return clip != null ? clip : fallback;
    }

    internal static void ConfigureDialogue(AudioSource source, DialoguePreset preset)
    {
        if (!source.TryGetComponent(out AudioHighPassFilter high)) high = source.gameObject.AddComponent<AudioHighPassFilter>();
        if (!source.TryGetComponent(out AudioLowPassFilter low)) low = source.gameObject.AddComponent<AudioLowPassFilter>();
        high.highpassResonanceQ = 1f;
        low.lowpassResonanceQ = 1f;
        high.cutoffFrequency = preset == DialoguePreset.Radio ? 330f : 105f;
        low.cutoffFrequency = preset == DialoguePreset.Radio ? 3000f : 4900f;
        high.enabled = low.enabled = preset != DialoguePreset.Dry;
    }

    private static float PlayDialogue(string id, DialoguePreset preset, bool signalFallback)
    {
        if (active == null || NeonGameSettings.WorldAudioVolume <= 0) return 0;
        var voice = preset == DialoguePreset.Radio ? active.radioVoice : active.storyVoice;
        bool cassette = preset == DialoguePreset.Cassette;
        bool recorded;
        var clip = cassette ? ResolveTapeDialogue(id, out recorded) :
            ResolveDialogue(id, signalFallback ? active.phoneTone : null, out recorded);
        voice.Stop();
        if (clip == null)
        {
            if (cassette && signalFallback) active.OneShot(active.phoneTone);
            return 0;
        }
        if (!recorded && !cassette)
        {
            active.OneShot(clip);
            return 0;
        }
        ConfigureDialogue(voice, preset);
        float gain = recorded ? .72f : .38f;
        if (cassette || preset == DialoguePreset.Dry) active.storyVoiceGain = gain;
        PlayVoice(voice, clip, gain);
        return recorded ? clip.length : 0f;
    }
    private static void PlayVoice(AudioSource voice, AudioClip clip, float gain)
    {
        voice.clip = clip;
        voice.volume = NeonGameSettings.WorldAudioVolume * gain;
        voice.Play();
    }
    void OneShot(AudioClip clip)
    {
        if (clip == null || NeonGameSettings.WorldAudioVolume <= 0) return;
        phone.volume = NeonGameSettings.WorldAudioVolume;
        phone.PlayOneShot(clip, .38f);
    }
    AudioSource Source(string name,AudioClip clip)
    {
        var o=new GameObject(name);o.transform.SetParent(transform,false);var a=o.AddComponent<AudioSource>();
        a.clip=clip;a.loop=true;a.playOnAwake=false;a.spatialBlend=0;a.volume=0;return a;
    }
    void Update()
    {
        bool paused = NeonPauseMenu.IsPaused || Time.timeScale <= 0 || NeonWorldLoading.IsLoading;
        if (Time.unscaledTime >= nextDistrictCheck)
        {
            nextDistrictCheck = Time.unscaledTime + .6f;
            if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
            if (car == null) return;
            if (walker == null) walker = car.GetComponent<GarageFirstPerson>();
            if (villa == null) villa = car.GetComponent<VillaGarageTransition>();
            if (selection == null) selection = car.GetComponent<VillaVehicleSelection>();
            if (map == null) map = FindAnyObjectByType<NeonWorldMap>();
            Vector3 p = walker != null && walker.IsOnFoot && walker.PlayerTransform != null ? walker.PlayerTransform.position : car.transform.position;
            district = map != null ? map.DistrictAt(p) : null;
            place = Locate(p, district);
            if (!paused && NeonSaveSystem.LocalGarage != null && car.enabled && (villa == null || !villa.InVilla))
                ObserveCar(p);
        }
        bool inside = villa != null && villa.InVilla;
        bool night = NeonCityLighting.NightActive;
        var weather = NeonWeatherSystem.Instance;
        float rain = weather == null ? 0 : weather.CurrentRain;
        float world = paused ? 0 : NeonGameSettings.WorldAudioVolume;
        phone.volume = world;
        UpdateStoryMix(paused,world);
        float outside = inside ? .12f : 1f;
        bool terrace=place==Place.Terrace;
        float urban = terrace ? .56f : place == Place.Hills ? .025f : place == Place.Streets ? 1f : .22f;
        Blend(city, .24f * urban * world * outside * (night ? .58f : 1f));
        Blend(nature, (terrace ? .23f : place == Place.Hills ? .55f : .12f) * (night ? 0 : 1 - rain) * world * outside);
        Blend(wind, paused || inside ? 0 : (terrace ? .19f : place == Place.Hills ? .15f : .045f) * NeonDrivingSound.EnvironmentGain);
        Blend(rainfall, .40f * rain * world * outside * (weather != null && weather.CameraSheltered ? .24f : 1f));
        AudioClip wanted = place == Place.Meet ? club : place == Place.Track && !night ? paddock :
            (place == Place.Home || place == Place.Hills) && night ? courtyardNight : null;
        if (local.clip != wanted && local.volume <= .0001f) { local.Stop(); local.clip = wanted; }
        Blend(local, wanted != null && local.clip == wanted ? .48f * world * outside * (1 - .72f * rain) : 0);
    }
    void UpdateStoryMix(bool paused, float volume)
    {
        if (storyAudioPaused != paused)
        {
            storyAudioPaused = paused;
            if (paused) { storyVoice.Pause(); finale.Pause(); }
            else { storyVoice.UnPause(); finale.UnPause(); }
        }
        bool pauseRadio = paused || radioSuspended;
        if (radioPaused != pauseRadio)
        {
            radioPaused = pauseRadio;
            if (pauseRadio) radioVoice.Pause(); else radioVoice.UnPause();
        }
        storyVoice.volume = volume * storyVoiceGain;
        radioVoice.volume = pauseRadio ? 0f : volume * .72f;
        if (!finale.isPlaying || finale.clip == null) return;
        float position = finale.timeSamples / (float)finale.clip.frequency;
        float envelope = Mathf.Clamp01(position / .75f) * Mathf.Clamp01((finale.clip.length - position) / 1.25f);
        float target = volume * envelope * (storyVoice.isPlaying ? .11f : .27f);
        finale.volume = Mathf.MoveTowards(finale.volume,target,Time.unscaledDeltaTime * .85f);
    }
    static Place Locate(Vector3 p, string area)
    {
        if(NeonFontanellesLookout.OnAccess(p)) return Place.Terrace;
        if (NeonDestinations.Meeting.Contains(p.x, p.z, 55)) return Place.Meet;
        if ((p - NeonFontanellesHouse.Origin).sqrMagnitude < 190 * 190 || area == "Sonnenhöhe" || area == "Westend") return Place.Home;
        if (NeonSuzukaSite.Contains(p) || (p - NeonRidgeEntrance.Center).sqrMagnitude < 560 * 560 ||
            (p - NeonRingCircuit.Entrance).sqrMagnitude < 450 * 450) return Place.Track;
        if (area == "Hügelpass" || area == "Seelandschaft Nord") return Place.Hills;
        return Place.Streets;
    }

    void ObserveCar(Vector3 position)
    {
        string id = selection != null ? selection.ActiveVehicleId : null;
        if (id != lastModel)
        {
            lastModel = id;
            showCar = id != null && NeonVehiclePerformance.Saved(id).PI >= 700;
        }
        if (!showCar || car.SpeedKmh > 45f || Time.time < nextReaction || (position - lastSeenAt).sqrMagnitude < 16 * 16) return;
        lastSeenAt = position;
        nextReaction = Time.time + 4f;
        NeonDistrict.LivingCity.CityPedestrian.WatchPassingCar(position);
    }
    static void Blend(AudioSource a,float target)
    {
        a.volume=Mathf.MoveTowards(a.volume,target,Time.unscaledDeltaTime*.08f);
        if(a.volume>.0001f&&!a.isPlaying)a.Play();else if(target<=0&&a.volume<=.0001f&&a.isPlaying)a.Stop();
    }
    static AudioClip MakeLoop(int kind)
    {
        const int rate=22050,seconds=8,fade=1024;int n=rate*seconds;var data=new float[n];uint seed=(uint)(917+kind*197);float low=0,mid=0;
        for(int i=0;i<n;i++)
        {
            seed=1664525u*seed+1013904223u;float noise=((seed>>8)/(float)0xFFFFFF)*2-1;
            low+=.004f*(noise-low);mid+=.035f*(noise-mid);float t=i/(float)rate;
            float x=kind==0?low*2.2f+mid*.12f:kind==2?low*1.6f+mid*.25f:mid*.07f;
            if(kind==1){float phase=Mathf.Repeat(t*1.25f,1);float env=Mathf.Exp(-phase*phase*230f);x+=.045f*env*Mathf.Sin(2*Mathf.PI*(1350*t+120*Mathf.Sin(t*3)));}
            data[i]=Mathf.Clamp(x,-.5f,.5f);
        }
        for(int i=0;i<fade;i++){float k=i/(float)fade;data[i]*=k;data[n-1-i]*=k;}
        var clip=AudioClip.Create("Generated outdoor ambience "+kind,n,1,rate,false);clip.SetData(data,0);return clip;
    }
    void OnDestroy(){if(active==this)active=null;if(clips!=null)foreach(var c in clips)if(c!=null)Destroy(c);}
}
