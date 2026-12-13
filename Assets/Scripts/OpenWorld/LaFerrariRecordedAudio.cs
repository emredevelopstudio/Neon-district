using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Four engine loops from the downloaded LaFerrari mod. Their mapping is a
// game calibration, not a claim of measured RPM or a factory recording.
[DisallowMultipleComponent, RequireComponent(typeof(PrototypeCarController))]
public sealed class LaFerrariRecordedAudio : MonoBehaviour
{
    const string Root="VehicleAudio/LaFerrari/";
    static readonly string[] Names={"idle","low","mid","high"};
    static readonly float[] Anchors={900f,1900f,4800f,7200f};
    readonly AudioSource[] sources=new AudioSource[4];
    PrototypeCarController car; VillaVehicleSelection selection; VehicleTuning tuning;
    bool muted;
    public bool Ready {get;private set;}
    public bool Active {get;private set;}
    public float DrivenRpm {get;private set;}
    public int LoadedLayers {get;private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallInitial()=>Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        foreach(var controller in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if(controller.gameObject.scene==scene&&controller.GetComponent<LaFerrariRecordedAudio>()==null)
                controller.gameObject.AddComponent<LaFerrariRecordedAudio>();
    }
    void Awake()
    {
        car=GetComponent<PrototypeCarController>();selection=GetComponent<VillaVehicleSelection>();tuning=GetComponent<VehicleTuning>();
        foreach(string arg in Environment.GetCommandLineArgs())if(arg.Equals("-muteaudio",StringComparison.OrdinalIgnoreCase)||arg.Equals("-neon-mute-audio",StringComparison.OrdinalIgnoreCase))muted=true;
        var root=new GameObject("LaFerrari recorded engine");root.transform.SetParent(transform,false);
        for(int i=0;i<sources.Length;i++)
        {
            var source=root.AddComponent<AudioSource>();source.clip=Resources.Load<AudioClip>(Root+Names[i]);
            source.playOnAwake=false;source.loop=true;source.volume=0;source.spatialBlend=0;source.dopplerLevel=0;
            sources[i]=source;if(source.clip!=null)LoadedLayers++;
        }
        Ready=LoadedLayers==Names.Length;
        if(!Ready)Debug.LogWarning("LaFerrari recordings incomplete; V12 fallback remains available.");
    }
    void Update()
    {
        if(selection==null)selection=GetComponent<VillaVehicleSelection>();if(tuning==null)tuning=GetComponent<VehicleTuning>();
        bool selected=selection!=null&&selection.ActiveVehicleId=="ferrari_laferrari";
        bool running=selected&&(tuning!=null?tuning.AudioRunning:car.EngineRunning);
        bool paused=Time.timeScale<=0f||NeonPauseMenu.IsPaused;
        Active=Ready&&running&&!paused;DrivenRpm=selected?Mathf.Max(0,tuning!=null?tuning.AudioRpm:car.EngineRpm):0;
        float load=selected?Mathf.Clamp01(Mathf.Abs(tuning!=null?tuning.AudioThrottle:car.ThrottleInput)):0;
        float gain=Active&&!muted?NeonGameSettings.MasterVolume*NeonGameSettings.EngineVolume*Mathf.Lerp(.22f,.34f,load):0;
        if(car.IsRevLimiterActive&&(tuning==null||!tuning.ShopOpen))gain*=.65f;
        float rpm=Mathf.Max(Anchors[0],DrivenRpm);int lower=0;while(lower<Anchors.Length-2&&rpm>Anchors[lower+1])lower++;
        float mix=Mathf.InverseLerp(Anchors[lower],Anchors[lower+1],rpm);
        for(int i=0;i<sources.Length;i++)
        {
            var source=sources[i];if(source==null||source.clip==null)continue;
            float weight=i==lower?Mathf.Sqrt(1-mix):i==lower+1?Mathf.Sqrt(mix):0;
            source.pitch=Mathf.Clamp(rpm/Anchors[i],.55f,1.65f);
            source.volume=Mathf.MoveTowards(source.volume,gain*weight,Time.unscaledDeltaTime*2f);
            if(source.volume>.001f&&!source.isPlaying)source.Play();else if(source.volume<=.001f&&source.isPlaying)source.Stop();
        }
    }
    void OnDisable(){Active=false;foreach(var source in sources)if(source!=null)source.Stop();}
}
