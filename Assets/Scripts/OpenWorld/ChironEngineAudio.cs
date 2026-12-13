using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Recorded Chiron W16 samples from Revheadz; attribution and source use are
// documented in the audio credits. RPM anchors belong to the source samples.
[RequireComponent(typeof(PrototypeCarController))]
public sealed class ChironEngineAudio : MonoBehaviour
{
    private const string Root = "VehicleAudio/ChironRecorded/";
    private static readonly float[] Rpms = { 1291.225f,1630f,2000.818f,2335.794f,3076.047f,3949.658f,4158.266f,4803.587f,5354.356f,6042.442f,6278.853f,6750f };
    private static readonly int[] Names = {1291,1630,2001,2336,3076,3950,4158,4804,5354,6042,6279,6750};
    private readonly AudioSource[] on = new AudioSource[12], off = new AudioSource[12];
    private AudioSource idle, effects;
    private AudioClip start;
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private VehicleTuning tuning;
    private static readonly System.Reflection.PropertyInfo AudioRpm = typeof(VehicleTuning).GetProperty("AudioRpm");
    private static readonly System.Reflection.PropertyInfo AudioThrottle = typeof(VehicleTuning).GetProperty("AudioThrottle");
    private static readonly System.Reflection.PropertyInfo AudioRunning = typeof(VehicleTuning).GetProperty("AudioRunning");
    private bool wasRunning, muted;
    public bool Ready { get; private set; }
    public float DrivenRpm { get; private set; }
    public float DrivenThrottle { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var controller = FindFirstObjectByType<PrototypeCarController>();
        if (controller != null && controller.GetComponent<ChironEngineAudio>() == null) controller.gameObject.AddComponent<ChironEngineAudio>();
    }
    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.Equals("-muteaudio",StringComparison.OrdinalIgnoreCase) || arg.Equals("-neon-mute-audio",StringComparison.OrdinalIgnoreCase)) muted=true;
        var root=new GameObject("Recorded Chiron W16 engine"); root.transform.SetParent(transform,false);
        root.transform.localPosition=new Vector3(0,.1f,-.9f);
        idle=Loop(root,"idle_850");
        Ready=idle.clip != null;
        for(int i=0;i<Rpms.Length;i++)
        {
            on[i]=Loop(root,"on_"+Names[i]); off[i]=Loop(root,"off_"+Names[i]);
            Ready &= on[i].clip != null && off[i].clip != null;
        }
        effects=root.AddComponent<AudioSource>(); effects.playOnAwake=false; effects.minDistance=4; effects.maxDistance=75;
        start=Resources.Load<AudioClip>(Root+"start"); Ready &= start != null;
        if (!Ready) Debug.LogWarning("Chiron recorded engine: one or more audio samples are missing",this);
    }
    private static AudioSource Loop(GameObject root,string name)
    {
        var source=root.AddComponent<AudioSource>(); source.clip=Resources.Load<AudioClip>(Root+name);
        source.playOnAwake=false; source.loop=true; source.volume=0; source.minDistance=4; source.maxDistance=90; source.dopplerLevel=.15f;
        return source;
    }
    private void Update()
    {
        if(selection==null) selection=GetComponent<VillaVehicleSelection>();
        if(tuning==null) tuning=GetComponent<VehicleTuning>();
        bool selected=selection!=null && selection.ActiveVehicleId=="bugatti_chiron";
        bool running=selected && (tuning!=null && AudioRunning!=null ? (bool)AudioRunning.GetValue(tuning) : car.EngineRunning);
        bool paused=Time.timeScale<=0 || NeonPauseMenu.IsPaused;
        DrivenRpm=selected ? (tuning!=null && AudioRpm!=null ? (float)AudioRpm.GetValue(tuning) : car.EngineRpm) : 0;
        DrivenThrottle=selected ? Mathf.Clamp01(Mathf.Abs(tuning!=null && AudioThrottle!=null ? (float)AudioThrottle.GetValue(tuning) : car.ThrottleInput)) : 0;
        float master=muted || paused || !Ready || !running ? 0 : NeonGameSettings.EngineVolume;
        effects.volume=(muted || paused ? 0 : NeonGameSettings.EngineVolume)*.36f;
        effects.spatialBlend=0f;
        if (running && !wasRunning && selected && !paused && start!=null) effects.PlayOneShot(start);
        if (!selected || paused) effects.Stop();
        float actualRpm=Mathf.Max(850f,DrivenRpm);
        float rpm=Mathf.Min(actualRpm,Rpms[Rpms.Length-1]);
        float first=Mathf.InverseLerp(850f,Rpms[0],rpm);
        Set(idle,master*Mathf.Sqrt(1-first)*.25f,actualRpm/850f);
        int lower=0; while(lower<Rpms.Length-2 && rpm>Rpms[lower+1]) lower++;
        float mix=Mathf.InverseLerp(Rpms[lower],Rpms[lower+1],rpm);
        float load=Mathf.SmoothStep(0,1,DrivenThrottle);
        for(int i=0;i<Rpms.Length;i++)
        {
            float weight = rpm < Rpms[0] ? (i==0 ? Mathf.Sqrt(first) : 0) :
                i==lower ? Mathf.Sqrt(1-mix) : i==lower+1 ? Mathf.Sqrt(mix) : 0;
            float limiter=car.IsRevLimiterActive ? .6f : 1f;
            Set(on[i],master*weight*Mathf.Sqrt(load)*.25f*limiter,actualRpm/Rpms[i]);
            Set(off[i],master*weight*Mathf.Sqrt(1-load)*.20f*limiter,actualRpm/Rpms[i]);
        }
        wasRunning=running;
        Diagnose(selected,running,paused,master);
    }
    // Player.log line on every state change (and every 20 s while running).
    private string diagnosticState; private float diagnosticNext;
    private void Diagnose(bool selected,bool running,bool paused,float master)
    {
        if(!selected){diagnosticState=null;return;}
        int playing=0,virtualVoices=0;float loudest=0f;
        foreach(var s in on) if(s!=null){if(s.isPlaying)playing++;if(s.isPlaying&&s.isVirtual)virtualVoices++;loudest=Mathf.Max(loudest,s.volume);}
        foreach(var s in off) if(s!=null){if(s.isPlaying)playing++;if(s.isPlaying&&s.isVirtual)virtualVoices++;loudest=Mathf.Max(loudest,s.volume);}
        if(idle!=null){if(idle.isPlaying)playing++;loudest=Mathf.Max(loudest,idle.volume);}
        string state="running="+running+" paused="+paused+" muted="+muted+" ready="+Ready+" enabled="+enabled+" activeInHierarchy="+gameObject.activeInHierarchy+" master="+master.ToString("F2");
        bool due=running && Time.unscaledTime>=diagnosticNext;
        if(state==diagnosticState && !due) return;
        diagnosticState=state; diagnosticNext=Time.unscaledTime+20f;
        Debug.Log("CHIRON AUDIO STATE "+state+" playing="+playing+" virtual="+virtualVoices+" loudest="+loudest.ToString("F3")+" rpm="+DrivenRpm.ToString("F0")+" listenerVolume="+AudioListener.volume.ToString("F2")+" listenerPaused="+AudioListener.pause+" listeners="+FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length);
    }
    private static void Set(AudioSource source,float target,float pitch)
    {
        if(source==null || source.clip==null) return;
        source.pitch=Mathf.Clamp(pitch,.65f,1.7f); source.spatialBlend=0f;
        source.volume=Mathf.MoveTowards(source.volume,target,Time.unscaledDeltaTime*2f);
        if(source.volume>.001f && !source.isPlaying) source.Play();
        else if(source.volume<=.001f && source.isPlaying) source.Stop();
    }
    private void OnDisable()
    {
        if(idle!=null) idle.Stop();
        foreach(var source in on) if(source!=null) source.Stop();
        foreach(var source in off) if(source!=null) source.Stop();
        if(effects!=null) effects.Stop();
    }
}
