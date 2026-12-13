using UnityEngine;

// An actual CC0 Toyota Supra turbo dyno recording. Its exact model/engine is
// unverified; this is an interim recording, not a claimed 2JZ-GTE sound pack.
[DisallowMultipleComponent]
public sealed class SupraTurboRecordedAudio : MonoBehaviour
{
    readonly AudioSource[] layers=new AudioSource[3];
    readonly AudioLowPassFilter[] filters=new AudioLowPassFilter[3];
    readonly float[] referenceRpm={1720f,3340f,4620f};
    PrototypeCarController car;VillaVehicleSelection selection;PrototypeFollowCamera cameraView;
    public bool Ready{get;private set;}
    void Awake()
    {
        car=GetComponent<PrototypeCarController>();selection=GetComponent<VillaVehicleSelection>();
        string[] names={"low","mid","high"};
        for(int i=0;i<3;i++)
        {
            var clip=Resources.Load<AudioClip>("VehicleAudio/SupraTurboCC0/"+names[i]);
            if(clip==null){Debug.LogWarning("Supra turbo recording missing: "+names[i]);return;}
            var child=new GameObject("Supra recorded layer "+i);child.transform.SetParent(transform,false);
            var source=child.AddComponent<AudioSource>();source.clip=clip;source.loop=true;source.playOnAwake=false;source.spatialBlend=0f;source.volume=0f;source.Play();layers[i]=source;
            filters[i]=child.AddComponent<AudioLowPassFilter>();
        }
        Ready=car!=null && selection!=null;
    }
    void Update()
    {
        if(!Ready)return;
        if(cameraView==null)cameraView=FindFirstObjectByType<PrototypeFollowCamera>();
        bool inside=cameraView!=null && cameraView.isActiveAndEnabled && cameraView.IsFirstPerson;
        var bank=GetComponent<Supra900FmodEngine>();
        bool active=selection.ActiveVehicleId=="toyota_supra_a80" && car.EngineRunning && Time.timeScale>0f && !NeonPauseMenu.IsPaused && (bank==null || !bank.PlaybackReady);
        float rpm=Mathf.Clamp(car.EngineRpm,800f,7000f),load=Mathf.Clamp01(Mathf.Abs(car.ThrottleInput));
        float a=Mathf.InverseLerp(1650f,3200f,rpm),b=Mathf.InverseLerp(3600f,5200f,rpm);
        float gain=active?Mathf.Lerp(.27f,.48f,load)*NeonGameSettings.EngineVolume:0f;
        float blend=1f-Mathf.Exp(-8f*Time.unscaledDeltaTime);
        for(int i=0;i<3;i++)
        {
            layers[i].pitch=Mathf.Clamp(rpm/referenceRpm[i],.52f,1.6f);
            float weight=i==0?1f-a:i==1?a*(1f-b):b;
            layers[i].volume=Mathf.Lerp(layers[i].volume,gain*weight,blend);filters[i].cutoffFrequency=18000f;
        }
    }
}
