using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using NeonDistrict.LivingCity;

/// <summary>Bounded lighting and reverb pools; no vehicle parameters or player preferences are changed.</summary>
[DefaultExecutionOrder(12000)]
public sealed class NeonAutobahnEnvironment : MonoBehaviour
{
    public float TunnelBlend { get; private set; }
    public float AcousticBlend { get; private set; }
    public int ActiveLights { get; private set; }
    private const float LuminaireSpacing = 10f;
    private const float LuminaireIntensity = 12f;
    // URP permits four additional lights per object: retain two slots for headlights.
    readonly Light[] lights=new Light[2]; readonly List<AudioReverbFilter> filters=new List<AudioReverbFilter>();
    readonly Dictionary<AudioReverbFilter, Transform> trafficOwners = new Dictionary<AudioReverbFilter, Transform>();
    readonly Dictionary<AudioReverbFilter, float> trafficBlend = new Dictionary<AudioReverbFilter, float>();
    sealed class Reverb
    {
        public FMOD.System System; public FMOD.ChannelGroup Group; public FMOD.DSP Dsp, Echo;
        public MonoBehaviour Owner; public FieldInfo SystemField;
        // hasHandle() only tests a nonzero pointer. Vehicle audio can already
        // have released its entire FMOD system in OnDisable, before our cleanup.
        // Check the owner's managed field before touching any native handle.
        public bool IsAlive => Owner != null && SystemField != null &&
            ((FMOD.System)SystemField.GetValue(Owner)).handle == System.handle;
    }
    readonly List<Reverb> reverbs=new List<Reverb>();
    PrototypeCarController car;NeonCityLighting dayNight;PrototypeFollowCamera follow;Light sun;float nextScan,nextTrafficScan;
    float boreWidth=12f,wallDistance=5f, cockpitMix;
    bool applied,night,audioDirty;float audioBlend=-1f,appliedBlend=-1f;float baseSun,baseAmbient;Color sky,equator,ground;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register(){SceneManager.sceneLoaded-=SceneLoaded;SceneManager.sceneLoaded+=SceneLoaded;}
    static void SceneLoaded(Scene scene,LoadSceneMode mode){Install();}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(NeonMapRebuildMode.Enabled)return;
        if(SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||FindFirstObjectByType<NeonAutobahnEnvironment>()!=null)return;
        new GameObject("Autobahn tunnel environment").AddComponent<NeonAutobahnEnvironment>();
    }
    void Start()
    {
        car=FindFirstObjectByType<PrototypeCarController>();dayNight=FindFirstObjectByType<NeonCityLighting>();
        sun=RenderSettings.sun;
        if(sun==null)foreach(var l in FindObjectsByType<Light>(FindObjectsSortMode.None))if(l.type==LightType.Directional){sun=l;break;}
        for(int i=0;i<lights.Length;i++)
        {
            var go=new GameObject("A7 pooled luminaire "+i);go.transform.SetParent(transform,false);
            var l=go.AddComponent<Light>();l.type=LightType.Point;l.range=23f;l.color=new Color(.84f,.9f,1f);l.shadows=LightShadows.None;l.enabled=false;lights[i]=l;
        }
    }
    void Capture()
    {
        baseSun=sun!=null?sun.intensity:0;sky=RenderSettings.ambientSkyColor;equator=RenderSettings.ambientEquatorColor;ground=RenderSettings.ambientGroundColor;baseAmbient=RenderSettings.ambientIntensity;
        night=dayNight!=null&&dayNight.IsNight;
    }
    void LateUpdate()
    {
        if(car==null)return;
        Vector3 p=NeonDroneMode.IsActive ? NeonDroneMode.Active.View.transform.position : car.transform.position;bool inside=NeonAutobahnScenery.TryTunnel(p,out var t);
        float target=inside?Mathf.SmoothStep(0f,1f,Mathf.Min(p.x-t.Start,t.End-p.x)/24f):0f;
        TunnelBlend=Mathf.MoveTowards(TunnelBlend,target,(NeonDroneMode.IsActive ? Time.unscaledDeltaTime : Time.deltaTime)*2.5f);
        float acousticTarget=target;
        if(inside)
        {
            // Each carriageway is enclosed by the centre divider and outer wall.
            float lateral=Mathf.Abs(p.z-NeonPhase5A3Highway.CenterZ(p.x));
            boreWidth=12.15f+NeonAutobahnScenery.Bay(p.x,t);
            wallDistance=Mathf.Max(.25f,Mathf.Min(lateral,boreWidth-lateral));
        }
        if(NeonTunnelAcousticVolume.Sample(p,out float extra,out float width,out float wall) && extra>acousticTarget)
        {acousticTarget=extra;boreWidth=width;wallDistance=wall;}
        AcousticBlend=Mathf.MoveTowards(AcousticBlend,acousticTarget,Time.unscaledDeltaTime*1.1f);
        if(TunnelBlend>.001f)
        {
            if(!applied||(dayNight!=null&&dayNight.IsNight!=night)){Capture();applied=true;appliedBlend=-1f;}
            if(Mathf.Abs(TunnelBlend-appliedBlend)>.001f)
            {
            appliedBlend=TunnelBlend;
            if(sun!=null)sun.intensity=baseSun*Mathf.Lerp(1f,.04f,TunnelBlend);
            RenderSettings.ambientIntensity=baseAmbient*Mathf.Lerp(1f,.25f,TunnelBlend);
            RenderSettings.ambientSkyColor=sky*Mathf.Lerp(1f,.18f,TunnelBlend);
            RenderSettings.ambientEquatorColor=equator*Mathf.Lerp(1f,.23f,TunnelBlend);
            RenderSettings.ambientGroundColor=ground*Mathf.Lerp(1f,.3f,TunnelBlend);
            }
        }
        else if(applied)Restore();
        ActiveLights=0;
        float firstLuminaire=Mathf.Floor(p.x/LuminaireSpacing)*LuminaireSpacing;
        float between=(p.x-firstLuminaire)/LuminaireSpacing;
        for(int i=0;i<lights.Length;i++)
        {
            var l=lights[i];if(l==null)continue;
            float x=firstLuminaire+i*LuminaireSpacing;
            bool near=inside&&x>=t.Start&&x<t.End;
            l.enabled=near;
            if(near)
            {
                float side=p.z<NeonPhase5A3Highway.CenterZ(p.x)?-1f:1f;
                l.transform.position=new Vector3(x,NeonPhase5A3Highway.HighwayY(x)+6.0f,NeonPhase5A3Highway.CenterZ(x)+side*3.4f);
                // Reassign a light only when its contribution has faded out.
                l.intensity=LuminaireIntensity*(i==0?1f-between:between);
                ActiveLights++;
            }
        }
        if(Time.unscaledTime>=nextScan){nextScan=Time.unscaledTime+1f;ScanAudio();}
        if(AcousticBlend>.005f && Time.unscaledTime>=nextTrafficScan)
        {nextTrafficScan=Time.unscaledTime+1.5f;ScanTraffic();}
        reverbs.RemoveAll(r => !r.IsAlive);
        if(follow==null)follow=FindAnyObjectByType<PrototypeFollowCamera>();
        bool cockpit=follow!=null && follow.isActiveAndEnabled && follow.IsFirstPerson;
        cockpitMix=Mathf.MoveTowards(cockpitMix,cockpit?1f:0f,Time.unscaledDeltaTime*2f);
        // Update continuously: cockpit, speed and wall distance may change while fully inside.
        if(audioDirty||AcousticBlend>.001f||Mathf.Abs(audioBlend-AcousticBlend)>.002f)
        {
        audioDirty=false;audioBlend=AcousticBlend;
        float speed=Mathf.InverseLerp(0f,200f,car.SpeedKmh);
        float proximity=1f-Mathf.InverseLerp(.5f,Mathf.Max(2f,boreWidth*.5f),wallDistance);
        float strength=AcousticBlend*Mathf.Lerp(1f,.76f,cockpitMix)*Mathf.Lerp(.88f,1f,speed);
        // Louder exhaust reflections under load, with modest headroom.
        float load=Mathf.Clamp01(Mathf.Abs(car.ThrottleInput));
        float driveDb=Mathf.Lerp(0f,1.5f,load);
        float decay=Mathf.Lerp(1.35f,2.25f,Mathf.InverseLerp(7f,18f,boreWidth));
        foreach(var f in filters)if(f!=null)
        {
            float sourceStrength=strength;
            if(trafficOwners.TryGetValue(f,out var owner))
            {
                float trafficTarget=0f;
                if(owner!=null)
                {
                    Vector3 q=owner.position;
                    if(NeonAutobahnScenery.TryTunnel(q,out var other))
                        trafficTarget=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(Mathf.Min(q.x-other.Start,other.End-q.x)/24f));
                    if(NeonTunnelAcousticVolume.Sample(q,out float zone,out _,out _))trafficTarget=Mathf.Max(trafficTarget,zone);
                }
                trafficBlend.TryGetValue(f,out float current);
                current=Mathf.MoveTowards(current,trafficTarget,Time.unscaledDeltaTime*1.1f);
                trafficBlend[f]=current;
                sourceStrength=Mathf.Min(strength,current);
            }
            float fadeMb=20f*Mathf.Log10(Mathf.Max(.00001f,sourceStrength))*100f;
            f.enabled=sourceStrength>.001f;
            f.room=-850;
            f.reverbLevel=Mathf.Clamp(Mathf.RoundToInt(-450+fadeMb+(trafficOwners.ContainsKey(f)?0f:driveDb*100f)),-10000,2000);
            f.reflectionsLevel=Mathf.Clamp(Mathf.RoundToInt(-450+proximity*250+fadeMb),-10000,1000);
            f.decayTime=decay;f.roomHF=Mathf.RoundToInt(Mathf.Lerp(-450f,-1200f,cockpitMix));
            f.reflectionsDelay=Mathf.Clamp(wallDistance*2f/343f,.002f,.08f);
        }
        foreach(var r in reverbs)if(r.Dsp.hasHandle())
        {
            r.Dsp.setBypass(strength<.001f);
            float fadeDb=20f*Mathf.Log10(Mathf.Max(.0001f,strength));
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.WETLEVEL,Mathf.Max(-80f,Mathf.Lerp(-10f,-14f,cockpitMix)+fadeDb+driveDb));
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.DECAYTIME,decay*1000f);
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.EARLYDELAY,Mathf.Clamp(wallDistance*2000f/343f,1f,80f));
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.HIGHCUT,Mathf.Lerp(10500f,5500f,cockpitMix));
            if(r.Echo.hasHandle())
            {r.Echo.setBypass(strength<.001f);
                r.Echo.setParameterFloat((int)FMOD.DSP_ECHO.DELAY,Mathf.Clamp(55f+boreWidth*3f,65f,125f));
                r.Echo.setParameterFloat((int)FMOD.DSP_ECHO.WETLEVEL,Mathf.Max(-80f,Mathf.Lerp(-21f,-25f,cockpitMix)+fadeDb+driveDb));}
        }
        }
    }
    void AddAudioFilter(AudioSource source, Transform trafficOwner = null)
    {
        if(source==null||source.GetComponent<AudioReverbFilter>()!=null)return;
        var f=source.gameObject.AddComponent<AudioReverbFilter>();f.reverbPreset=AudioReverbPreset.User;
        f.decayTime=1.8f;f.reflectionsDelay=.025f;f.reverbDelay=.045f;f.dryLevel=0;
        f.room=-10000;f.reverbLevel=-10000;f.reflectionsLevel=-10000;f.enabled=false;filters.Add(f);
        if(trafficOwner!=null){trafficOwners[f]=trafficOwner;trafficBlend[f]=0f;}audioDirty=true;
    }
    void ScanTraffic()
    {
        // Retire distant traffic effects rather than accumulating DSPs as cars stream in.
        for(int i=filters.Count-1;i>=0;i--)
        {
            var f=filters[i];
            if(f==null){if(!ReferenceEquals(f,null)){trafficOwners.Remove(f);trafficBlend.Remove(f);}filters.RemoveAt(i);continue;}
            if(!trafficOwners.TryGetValue(f,out var owner))continue;
            if(owner!=null&&(owner.position-car.transform.position).sqrMagnitude<70f*70f)continue;
            trafficOwners.Remove(f);trafficBlend.Remove(f);filters.RemoveAt(i);Destroy(f);
        }
        foreach(var traffic in FindObjectsByType<CityVehiclePresentation>(FindObjectsSortMode.None))
        {
            if((traffic.transform.position-car.transform.position).sqrMagnitude>55f*55f)continue;
            // Traffic puts motor, tyres and horn on one 3D audio object.
            foreach(var source in traffic.GetComponentsInChildren<AudioSource>(true))AddAudioFilter(source,traffic.transform);
        }
    }
    void ScanAudio()
    {
        for(int i=filters.Count-1;i>=0;i--)
        {
            var f=filters[i];
            if(f!=null)continue;
            if(!ReferenceEquals(f,null)){trafficOwners.Remove(f);trafficBlend.Remove(f);}
            filters.RemoveAt(i);
        }
        foreach(var source in car.GetComponentsInChildren<AudioSource>(true))AddAudioFilter(source);
        // Existing vehicle mixers own their systems. Discover their public SDK
        // handle without replacing audio engines or creating another mixer.
        foreach(var component in car.GetComponents<MonoBehaviour>())
        {
            if(component==null||component==this)continue;
            foreach(var field in component.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic))
            {
                if(field.FieldType!=typeof(FMOD.System))continue;
                var system=(FMOD.System)field.GetValue(component);if(!system.hasHandle())continue;
                bool seen=false;foreach(var r in reverbs)if(r.System.handle==system.handle)seen=true;if(seen)continue;
                if(system.getMasterChannelGroup(out var group)!=FMOD.RESULT.OK||system.createDSPByType(FMOD.DSP_TYPE.SFXREVERB,out var dsp)!=FMOD.RESULT.OK)continue;
                dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.DECAYTIME,2800f);dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.WETLEVEL,-80f);dsp.setBypass(true);
                if(group.addDSP((int)FMOD.CHANNELCONTROL_DSP_INDEX.TAIL,dsp)==FMOD.RESULT.OK)
                {
                    var item=new Reverb{System=system,Group=group,Dsp=dsp,Owner=component,SystemField=field};
                    if(system.createDSPByType(FMOD.DSP_TYPE.ECHO,out var echo)==FMOD.RESULT.OK)
                    {
                        echo.setParameterFloat((int)FMOD.DSP_ECHO.DELAY,95f);
                        echo.setParameterFloat((int)FMOD.DSP_ECHO.FEEDBACK,12f);
                        echo.setParameterFloat((int)FMOD.DSP_ECHO.DRYLEVEL,0f);
                        echo.setParameterFloat((int)FMOD.DSP_ECHO.WETLEVEL,-80f);echo.setBypass(true);
                        if(group.addDSP((int)FMOD.CHANNELCONTROL_DSP_INDEX.TAIL,echo)==FMOD.RESULT.OK)item.Echo=echo;else echo.release();
                    }
                    reverbs.Add(item);audioDirty=true;
                }else dsp.release();
            }
        }
    }
    void Restore()
    {
        if(sun!=null)sun.intensity=baseSun;
        RenderSettings.ambientIntensity=baseAmbient;RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=equator;RenderSettings.ambientGroundColor=ground;applied=false;appliedBlend=-1f;
    }
    void OnDisable(){if(applied)Restore();foreach(var l in lights)if(l!=null)l.enabled=false;foreach(var f in filters)if(f!=null)f.enabled=false;foreach(var r in reverbs)if(r.IsAlive){if(r.Dsp.hasHandle())r.Dsp.setBypass(true);if(r.Echo.hasHandle())r.Echo.setBypass(true);}AcousticBlend=0;audioDirty=true;}
    void OnDestroy()
    {
        foreach(var f in filters)if(f!=null){if(Application.isPlaying)Destroy(f);else DestroyImmediate(f);}
        foreach(var r in reverbs)if(r.IsAlive){if(r.Echo.hasHandle()){r.Group.removeDSP(r.Echo);r.Echo.release();}if(r.Dsp.hasHandle()){r.Group.removeDSP(r.Dsp);r.Dsp.release();}}
        filters.Clear();trafficOwners.Clear();trafficBlend.Clear();reverbs.Clear();
    }
}
