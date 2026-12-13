using UnityEngine;

// Workshop machinery only. Engine/exhaust remain on the existing FMOD adapters.
// Fan ambience is synthesized; the roller bed reuses the licensed project tyre loop.
[DisallowMultipleComponent]
[RequireComponent(typeof(VehicleTuning))]
public sealed class NeonWorkshopMachineAudio : MonoBehaviour
{
    VehicleTuning tuning;
    AudioSource rollers, ventilation;
    AudioClip fanClip;
    void Start()
    {
        tuning=GetComponent<VehicleTuning>();
        rollers=Source("Dyno roller ambience",Resources.Load<AudioClip>("VehicleAudio/TyreRollRecorded"));
        const int count=44100;
        float[] samples=new float[count];
        uint seed=29173;
        float low=0f;
        for(int i=0;i<count;i++) {
            seed=1664525u*seed+1013904223u;
            float noise=((seed>>8)/(float)0xFFFFFF)*2f-1f;
            low=Mathf.Lerp(low,noise,.09f);
            samples[i]=low*.18f+Mathf.Sin(i*2f*Mathf.PI*85f/count)*.025f+Mathf.Sin(i*2f*Mathf.PI*170f/count)*.009f;
        }
        for(int i=0;i<256;i++) {
            float blend=i/255f;
            samples[count-256+i]=Mathf.Lerp(samples[count-256+i],samples[i],blend);
        }
        fanClip=AudioClip.Create("Synthesized workshop ventilation",count,1,count,false);
        fanClip.SetData(samples,0);
        ventilation=Source("Dyno ventilation ambience",fanClip);
    }
    AudioSource Source(string name,AudioClip clip)
    {
        var obj=new GameObject(name);obj.transform.SetParent(transform,false);
        var source=obj.AddComponent<AudioSource>();source.clip=clip;source.loop=true;source.playOnAwake=false;
        source.spatialBlend=.8f;source.minDistance=2f;source.maxDistance=24f;source.rolloffMode=AudioRolloffMode.Linear;source.volume=0f;
        return source;
    }
    void Update()
    {
        if(tuning==null || rollers==null) return;
        bool active=tuning.ShopOpen && tuning.WorkshopStationIndex==1;
        bool paused=NeonPauseMenu.IsPaused || Time.timeScale<=0f;
        float speed=active ? tuning.WorkshopDynoSpeed : 0f;
        Set(rollers,Mathf.Clamp01(speed/22f)*.18f,Mathf.Clamp(.6f+speed/25f,.6f,1.8f),paused);
        Set(ventilation,active && tuning.Dyno.IsActive ? .2f : 0f,1f,paused);
        if(active) {
            rollers.transform.position=NeonWorkshopStations.DynoCenter+Vector3.up*.3f;
            ventilation.transform.position=NeonWorkshopStations.DynoCenter+new Vector3(4.7f,1f,0f);
        }
    }
    void Set(AudioSource source,float volume,float pitch,bool paused)
    {
        source.volume=Mathf.MoveTowards(source.volume,volume,Time.unscaledDeltaTime*.5f);source.pitch=pitch;
        if(paused) { if(source.isPlaying) source.Pause(); return; }
        if(source.volume>.001f && !source.isPlaying && source.clip!=null) source.Play();
        if(source.volume<=.001f && source.isPlaying) source.Stop();
    }
    void OnDestroy(){if(fanClip!=null)Destroy(fanClip);}
}
