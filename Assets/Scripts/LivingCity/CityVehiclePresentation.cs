using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    // Dedicated, prepared civilian traffic models; garage assets are never loaded here.
    public sealed partial class CityVehiclePresentation : MonoBehaviour
    {
        private sealed class Lamp { public Renderer Renderer; public CityTrafficLampBinding Binding; public bool On, BrakeOnly, Overlay; }
        private readonly Transform[] wheels=new Transform[4];
        private readonly NeonWheelVisualPose[] wheelPoses=new NeonWheelVisualPose[4];
        private readonly List<Lamp> lamps=new List<Lamp>();
        private CityTrafficVehicleSpec definition;
        private CityNpcMotor motor;
        private AudioSource engine,horn,rolling;
        private float audioThrottle, nextAudioPoll;
        private bool nearListener;
        private static AudioListener listener;
        private float wheelRoll;
        private static AudioClip generatedHorn;
        private static readonly List<string> constructionProfile = new List<string>(256);
        private static readonly bool profileConstruction = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-traffic-construction-profile") >= 0;
        private static double rigMs, materialMs, audioMs;
        private Renderer paintRenderer;
        private NeonVehicleContactShadow.Driving chassisContact;
        private void OnDisable() => chassisContact.Hide();
        struct WheelMeasurement {public bool valid;public Vector3 axis,centre;}
        static readonly Dictionary<string,WheelMeasurement[]> preparedWheels=new Dictionary<string,WheelMeasurement[]>();
        public int AnimatedWheelCount {get; private set;}
        public bool ModelAvailable {get; private set;}
        public bool EngineAudioAvailable=>engine!=null&&engine.clip!=null;
        public string ModelId=>definition==null?"":definition.Id;
        public string ResourcePath=>"TrafficVehicles/"+ModelId;
        public int PaintVariant {get; private set;}
        public int LampCount=>lamps.Count;
        public static int LastBuildFrame {get;private set;} = -1;
        public static int BuildCount {get;private set;}
        public static double LastBuildMs {get;private set;}
        public static double LastResourceLoadMs {get;private set;}
        public static double LastInstantiateMs {get;private set;}

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBuildTimings()
        {LastBuildFrame=-1;BuildCount=0;LastBuildMs=LastResourceLoadMs=LastInstantiateMs=0;constructionProfile.Clear();preparedWheels.Clear();lightCandidates.Clear();nextBudget=0;lightingEnvironment=null;lightingCamera=default;}
        private static double ElapsedMs(long start)=>(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000d/System.Diagnostics.Stopwatch.Frequency;

        public static CityVehiclePresentation Create(Transform parent,string resourceId,float length,float width,int variant=0)
        {
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            if(LastBuildFrame!=Time.frameCount)LastBuildMs=LastResourceLoadMs=LastInstantiateMs=0;
            LastBuildFrame=Time.frameCount;BuildCount++;
            var root=new GameObject("NPC civilian vehicle presentation");root.transform.SetParent(parent,false);
            var view=root.AddComponent<CityVehiclePresentation>();view.motor=parent.GetComponent<CityNpcMotor>();
            double loadBefore=LastResourceLoadMs, instantiateBefore=LastInstantiateMs;
            rigMs=materialMs=audioMs=0;
            view.Build(resourceId,variant);
            long weatherStart=System.Diagnostics.Stopwatch.GetTimestamp();
            NeonVehicleWeather.AttachAmbient(parent.gameObject, resourceId, 0, true);
            double weatherMs=ElapsedMs(weatherStart),totalMs=ElapsedMs(started);
            LastBuildMs+=totalMs;
            if(profileConstruction && constructionProfile.Count<65536)
                constructionProfile.Add(FormattableString.Invariant($"{Time.frameCount},{resourceId},{totalMs:F4},{LastResourceLoadMs-loadBefore:F4},{LastInstantiateMs-instantiateBefore:F4},{rigMs:F4},{materialMs:F4},{audioMs:F4},{weatherMs:F4}"));
            return view;
        }
        private void Build(string id,int variant)
        {
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            definition=CityTrafficVehicleCatalog.Get(id);
            LastResourceLoadMs+=ElapsedMs(started);
            if(definition==null||definition.Prefab==null)
            {Debug.LogError("LIVING CITY: prepared traffic vehicle missing: "+id);return;}
            started=System.Diagnostics.Stopwatch.GetTimestamp();
            var model=Instantiate(definition.Prefab,transform,false);model.name="Civilian model "+id;
            LastInstantiateMs+=ElapsedMs(started);
            started=System.Diagnostics.Stopwatch.GetTimestamp();
            foreach(var collider in model.GetComponentsInChildren<Collider>(true)){collider.enabled=false;Destroy(collider);}
            foreach(var body in model.GetComponentsInChildren<Rigidbody>(true))Destroy(body);
            foreach(var light in model.GetComponentsInChildren<Light>(true))Destroy(light);
            foreach(var script in model.GetComponentsInChildren<MonoBehaviour>(true)){script.enabled=false;Destroy(script);}
            foreach(var audio in model.GetComponentsInChildren<AudioSource>(true)){audio.Stop();Destroy(audio);}
            for(int i=0;i<4;i++)
            {
                wheels[i]=model.transform.Find(definition.WheelPaths[i]);
                if(wheels[i]!=null)
                {
                    AnimatedWheelCount++;
                    var collider=motor!=null?motor.GetVisualWheelCollider(i):null;
                    if(collider!=null)
                    {
                        var steer=new GameObject("Traffic steering pivot "+i).transform;
                        steer.SetParent(transform,false);steer.position=wheels[i].position;
                        var roll=new GameObject("Traffic rolling pivot "+i).transform;
                        roll.SetParent(steer,false);wheels[i].SetParent(roll,true);
                        if(NeonWorldQualityPackage.Enabled)
                        {
                            // Civilian prefabs have invariant wheel geometry.
                            // Measure each of their four axles once per session,
                            // including the separate workshop-traffic pool.
                            if(!preparedWheels.TryGetValue(id,out var measured))
                            {measured=new WheelMeasurement[4];preparedWheels.Add(id,measured);}
                            var known=measured[i];
                            wheelPoses[i]=new NeonWheelVisualPose(collider,steer,roll,alignToCollider:true,
                                preparedAxis:known.valid?known.axis:(Vector3?)null,preparedCentre:known.valid?known.centre:(Vector3?)null);
                            if(!known.valid && wheelPoses[i].GeometryMeasured)
                                measured[i]=new WheelMeasurement{valid=true,axis=wheelPoses[i].SpinAxis,centre=wheelPoses[i].MeasuredCentre};
                        }
                        else wheelPoses[i]=new NeonWheelVisualPose(collider,steer,roll,alignToCollider:true);
                    }
                }
            }
            rigMs=ElapsedMs(started);started=System.Diagnostics.Stopwatch.GetTimestamp();
            if(definition.PaintVariants!=null&&definition.PaintVariants.Length>0)
            {
                var body=model.transform.Find(definition.BodyRendererPath)?.GetComponent<Renderer>();
                paintRenderer=body;
                if(body!=null)
                {
                    var materials=body.sharedMaterials;
                    PaintVariant=Mathf.Abs(variant/4+(variant%4==0?1:2))%definition.PaintVariants.Length;
                    if(definition.PaintMaterialSlot>=0&&definition.PaintMaterialSlot<materials.Length)
                    {materials[definition.PaintMaterialSlot]=definition.PaintVariants[PaintVariant];body.sharedMaterials=materials;}
                }
            }
            if(definition.Lamps!=null)foreach(var binding in definition.Lamps)
            {
                var renderer=model.transform.Find(binding.RendererPath)?.GetComponent<Renderer>();
                if(renderer==null||binding.OffMaterial==null||binding.OnMaterial==null)continue;
                renderer.sharedMaterial=binding.OffMaterial;lamps.Add(new Lamp{Renderer=renderer,Binding=binding});
            }
            PrepareTrafficOptics(model.transform);
            PrepareFinishes(variant);
            AttachRotors();
            PrepareDistanceMeshes();
            ModelAvailable=AnimatedWheelCount==4&&lamps.Count>=4;
            if(!ModelAvailable)Debug.LogError("LIVING CITY: incomplete traffic rig "+id+" wheels="+AnimatedWheelCount+" lamps="+lamps.Count);
            materialMs=ElapsedMs(started);started=System.Diagnostics.Stopwatch.GetTimestamp();
            var audioRoot=new GameObject("Civilian vehicle 3D audio");audioRoot.transform.SetParent(transform,false);
            engine=audioRoot.AddComponent<AudioSource>();engine.playOnAwake=false;engine.loop=true;engine.spatialBlend=1;
            engine.minDistance=3;engine.maxDistance=38;engine.volume=0;engine.clip=definition.EngineLoop!=null?definition.EngineLoop:CityTrafficAudio.Engine();
            engine.rolloffMode=AudioRolloffMode.Linear;engine.dopplerLevel=.18f;
            rolling=audioRoot.AddComponent<AudioSource>();rolling.playOnAwake=false;rolling.loop=true;rolling.spatialBlend=1;rolling.minDistance=3;rolling.maxDistance=45;rolling.rolloffMode=AudioRolloffMode.Linear;rolling.dopplerLevel=.12f;rolling.volume=0;rolling.clip=Resources.Load<AudioClip>("VehicleAudio/TyreRollRecorded");
            horn=audioRoot.AddComponent<AudioSource>();horn.playOnAwake=false;horn.spatialBlend=1;horn.minDistance=3;horn.maxDistance=50;horn.volume=0;horn.clip=FallbackHorn();horn.rolloffMode=AudioRolloffMode.Linear;
            audioMs=ElapsedMs(started);
        }
        public static void WriteConstructionProfile(string directory)
        {
            if(!profileConstruction)return;
            System.IO.File.WriteAllText(System.IO.Path.Combine(directory,"Traffic-construction.csv"),
                "frame,vehicle,totalMs,resourceLoadMs,instantiateMs,rigMs,materialMs,audioMs,weatherMs\n"+string.Join("\n",constructionProfile));
            WriteProjectionEvidence(directory);
            WriteChamberEvidence(directory);
        }
        public void Apply(float speed,float steeringDegrees,bool braking,int indicator,bool reverse,float throttle=0f)
        {
            using var cpu=CityWorldTraffic.CpuTrace(CityWorldTraffic.CpuArea.Visual);
            if(definition==null)return;
            wheelRoll=Mathf.Repeat(wheelRoll+speed*Time.deltaTime/Mathf.Max(.1f,definition.WheelRadius)*Mathf.Rad2Deg,360f);
            for(int i=0;i<4;i++)
            {
                if(wheels[i]==null)continue;
                if(wheelPoses[i]==null)wheels[i].localRotation=Quaternion.Euler(0,i<2?steeringDegrees:0,0)*Quaternion.Euler(wheelRoll,0,0);
            }
            if(civilian)
            {
                float dt=Time.deltaTime;
                if(braking || (hasVisualSpeed && dt>0 && lastVisualSpeed-speed>1.4f*dt))
                    brakeHold=.22f;
                else brakeHold=Mathf.Max(0,brakeHold-dt);
                braking=braking || speed<.22f || brakeHold>0;
                lastVisualSpeed=speed;hasVisualSpeed=true;
            }
            ApplyLighting(braking,indicator,reverse);
            if(Time.time>=nextAudioPoll){nextAudioPoll=Time.time+.35f;if(listener==null||!listener.isActiveAndEnabled)listener=FindAnyObjectByType<AudioListener>();nearListener=listener!=null&&(listener.transform.position-transform.position).sqrMagnitude<65f*65f;}
            audioThrottle=Mathf.MoveTowards(audioThrottle,Mathf.Clamp01(throttle),Time.deltaTime*2f);
            float gain=nearListener?NeonGameSettings.TrafficAudioVolume:0f;
            if(NeonGameSettings.TrafficAudioVolume<=0f){if(engine!=null)engine.volume=0f;if(rolling!=null)rolling.volume=0f;}
            if(engine!=null&&engine.clip!=null){engine.pitch=Mathf.Lerp(.78f,1.45f,Mathf.Clamp01(speed/28f))+.18f*audioThrottle;engine.volume=Mathf.MoveTowards(engine.volume,Mathf.Lerp(.035f,.09f,audioThrottle)*gain,Time.deltaTime*.3f);if(engine.volume>.001f&&!engine.isPlaying)engine.Play();else if(engine.volume<=.001f&&engine.isPlaying)engine.Stop();}
            if(rolling!=null&&rolling.clip!=null){rolling.pitch=Mathf.Lerp(.85f,1.08f,Mathf.Clamp01(speed/30f));rolling.volume=Mathf.MoveTowards(rolling.volume,.075f*Mathf.InverseLerp(1f,22f,speed)*gain,Time.deltaTime*.3f);if(rolling.volume>.001f&&!rolling.isPlaying)rolling.Play();else if(rolling.volume<=.001f&&rolling.isPlaying)rolling.Stop();}
            if(horn!=null)horn.volume=.22f*NeonGameSettings.HornVolume;
        }
        public void ResumePresentation(int variant)
        {
            if(civilian)
            {
                SelectStreetColour(variant);
                hasVisualSpeed=false;brakeHold=0;
                UpdateDistanceMeshes();
            }
            if(paintedParts.Count==0 && definition!=null && paintRenderer!=null && definition.PaintVariants!=null && definition.PaintVariants.Length>0)
            {
                var slots=paintRenderer.sharedMaterials;
                PaintVariant=Mathf.Abs(variant/4+(variant%4==0?1:2))%definition.PaintVariants.Length;
                if(definition.PaintMaterialSlot>=0 && definition.PaintMaterialSlot<slots.Length)
                {slots[definition.PaintMaterialSlot]=definition.PaintVariants[PaintVariant];paintRenderer.sharedMaterials=slots;}
            }
            nearListener=false;nextAudioPoll=0;audioThrottle=0;
        }
        public void Honk(){if(horn!=null&&horn.clip!=null&&!horn.isPlaying&&NeonGameSettings.HornVolume>0f&&CityTrafficAudio.TryHorn()){horn.volume=.22f*NeonGameSettings.HornVolume;horn.Play();}}
        private void LateUpdate()
        {
            using var cpu=CityWorldTraffic.CpuTrace(CityWorldTraffic.CpuArea.Visual);
            foreach(var pose in wheelPoses)pose?.Update();
            UpdateTrafficOptics();
            UpdateDistanceMeshes();
            if (definition != null)
                chassisContact.Update(transform,new Vector2(definition.Size.x,definition.Size.z),0f,
                    (NeonGraphicsQuality.PremiumSurfacesActive || civilian && NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel())) && ModelAvailable,true);
        }
        private static AudioClip FallbackHorn()
        {
            if(generatedHorn!=null)return generatedHorn;
            const int rate=22050;int count=(int)(rate*.32f);var samples=new float[count];
            for(int i=0;i<count;i++){float t=(float)i/rate;float envelope=Mathf.Min(1,t/.025f)*Mathf.Min(1,(.32f-t)/.05f);samples[i]=(.32f*Mathf.Sin(t*220*Mathf.PI*2)+.20f*Mathf.Sin(t*329*Mathf.PI*2))*envelope;}
            generatedHorn=AudioClip.Create("Civilian traffic horn",count,1,rate,false);generatedHorn.SetData(samples,0);return generatedHorn;
        }
    }
}
