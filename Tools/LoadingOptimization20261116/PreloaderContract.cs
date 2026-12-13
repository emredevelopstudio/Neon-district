// Deterministic lifecycle tests for the actual production preloader source.
// Unity/GPU/IO are doubles: tick counts are scheduling evidence, never FPS or
// real startup timings. The separate compile uses actual installed Unity APIs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

static class Scenario
{
    public static int tick, resourceTicks, worldTicks, worldStart, worldEnd, resourceEnd, draws, readbacks, writes;
    public static bool cache, worldFailure, resourceFailure, worldDisposed;
    public static readonly List<Material> materials = new List<Material>();
    public static void Reset(bool hit, int resources, int world)
    {
        Scheduler.Clear(); tick=draws=readbacks=writes=0; worldStart=worldEnd=resourceEnd=-1;
        resourceTicks=resources; worldTicks=world; cache=hit;
        worldFailure=resourceFailure=worldDisposed=false;
        materials.Clear(); for(int i=0;i<25;i++)materials.Add(new Material());
        NeonWorldLoading.Succeeded=false; NeonWorldLoading.Progress=0; NeonWorldLoading.Error=null;
        Application.runInBackground=false; Application.backgroundLoadingPriority=ThreadPriority.Normal;
        QualitySettings.asyncUploadTimeSlice=2; QualitySettings.asyncUploadBufferSize=16;
        typeof(NeonMenuPreloader).GetMethod("Reset",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
    }
}

static class Scheduler
{
    static readonly List<Coroutine> jobs=new List<Coroutine>();
    public static Coroutine Start(IEnumerator work)
    {var job=new Coroutine(work); jobs.Add(job); Step(job); return job;}
    public static void Stop(Coroutine job)
    {if(job==null||job.done)return; job.done=true; while(job.stack.Count>0)(job.stack.Pop() as IDisposable)?.Dispose();}
    public static void Clear(){foreach(var job in jobs.ToArray())Stop(job);jobs.Clear();}
    static void Step(Coroutine job)
    {
        if(job.done)return;
        if(job.wait is ResourceRequest request&&!request.isDone)return;
        job.wait=null;
        while(job.stack.Count>0)
        {
            var work=job.stack.Peek();
            if(!work.MoveNext()){(job.stack.Pop() as IDisposable)?.Dispose();continue;}
            if(work.Current is IEnumerator child){job.stack.Push(child);continue;}
            job.wait=work.Current; return;
        }
        job.done=true;
    }
    public static void Tick()
    {
        Scenario.tick++;
        foreach(var job in jobs.ToArray())Step(job);
        var field=typeof(NeonMenuPreloader).GetField("instance",BindingFlags.Static|BindingFlags.NonPublic);
        var instance=field.GetValue(null);
        if(instance!=null)typeof(NeonMenuPreloader).GetMethod("Update",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(instance,null);
    }
}

static class PreloaderContract
{
    static int passed;
    static void Need(bool value,string message){if(!value)throw new Exception(message);}
    static void SettingsRestored()
    {
        Need(!Application.runInBackground,"Background preference leaked");
        Need(Application.backgroundLoadingPriority==ThreadPriority.Normal,"Loading priority leaked");
        Need(QualitySettings.asyncUploadTimeSlice==2&&QualitySettings.asyncUploadBufferSize==16,"Upload settings leaked");
    }
    static void Finish(string name)
    {passed++;Console.WriteLine("PASS "+name+" ticks="+Scenario.tick+" draws="+Scenario.draws+" readbacks="+Scenario.readbacks);}
    static void Successful(bool cache,int resources,int world)
    {
        Scenario.Reset(cache,resources,world); NeonMenuPreloader.EnsureStarted();
        float last=0;
        while(NeonMenuPreloader.Running&&Scenario.tick<1000)
        {
            Need(!NeonMenuPreloader.Ready&&NeonMenuPreloader.Progress<1,"Premature ready/100%");
            Scheduler.Tick();
            Need(NeonMenuPreloader.Progress>=last,"Progress went backwards");last=NeonMenuPreloader.Progress;
        }
        Need(NeonMenuPreloader.Ready&&NeonMenuPreloader.Error==null,"Expected successful preload");
        bool serial = !cache && Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-menu-preload-check")>=0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-preload-serial-control")>=0;
        Need(Scenario.worldStart>=0&&(serial?Scenario.worldStart>=Scenario.resourceEnd:Scenario.worldStart<Scenario.resourceEnd),"Wrong IO/world scheduling");
        Need(Scenario.worldDisposed&&NeonWorldLoading.Succeeded,"World gate not complete/disposed");
        Need(Scenario.draws==(cache?0:25),"Changed number of cold material warmup renders");
        Need(Scenario.readbacks==(cache?0:1),"Changed GPU completion readbacks");
        Need(Scenario.writes==(cache?0:1),"Unexpected success cache publication");
        SettingsRestored();Finish((cache?"cache":"cold")+" resources="+resources+" world="+world);
    }
    public static void Main()
    {
        foreach(bool cache in new[]{false,true})
        {Successful(cache,12,3); Successful(cache,3,18);}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-menu-preload-check")>=0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-preload-serial-control")>=0)
        {Console.WriteLine("TOTAL PASS "+passed+" serial-control");return;}

        Scenario.Reset(false,30,3);Scenario.worldFailure=true;NeonMenuPreloader.EnsureStarted();
        while(NeonMenuPreloader.Running&&Scenario.tick<100)Scheduler.Tick();
        Need(!NeonMenuPreloader.Ready&&NeonMenuPreloader.Error!=null&&Scenario.writes==0,"World failure published ready/cache");
        Need(Scenario.tick<Scenario.resourceTicks&&Scenario.worldDisposed,"World error did not fail promptly");
        SettingsRestored();Finish("world failure during IO");

        // Explicit retry must perform a fresh successful gate, never reuse the failure.
        Scenario.worldFailure=false;NeonMenuPreloader.EnsureStarted(true);
        while(NeonMenuPreloader.Running&&Scenario.tick<200)Scheduler.Tick();
        Need(NeonMenuPreloader.Ready&&NeonMenuPreloader.Error==null&&Scenario.writes==1,"Retry failed");
        SettingsRestored();Finish("retry after world failure");

        Scenario.Reset(false,2,50);Scenario.resourceFailure=true;NeonMenuPreloader.EnsureStarted();
        while(NeonMenuPreloader.Running&&Scenario.tick<100)Scheduler.Tick();
        Need(!NeonMenuPreloader.Ready&&NeonMenuPreloader.Error!=null&&Scenario.writes==0,"Resource failure published ready/cache");
        Need(Scenario.worldDisposed&&Scenario.worldEnd<0,"Resource failure left background world running");
        SettingsRestored();Finish("resource failure cancels world");

        Scenario.Reset(false,30,50);NeonMenuPreloader.EnsureStarted();Scheduler.Tick();Scheduler.Tick();Scheduler.Clear();
        Need(!NeonMenuPreloader.Running&&!NeonMenuPreloader.Ready&&NeonMenuPreloader.Error!=null,"Cancellation kept preload running");
        Need(Scenario.worldDisposed&&Scenario.writes==0,"Cancellation leaked world/cache");
        SettingsRestored();Finish("cancellation cleanup");

        Scenario.Reset(false,2,400);NeonMenuPreloader.EnsureStarted();
        while(NeonMenuPreloader.Running&&Scenario.tick<450)Scheduler.Tick();
        Need(!NeonMenuPreloader.Ready&&NeonMenuPreloader.Error!=null&&Scenario.writes==0,"Timeout published ready/cache");
        Need(Scenario.worldDisposed,"Timeout left world running");SettingsRestored();Finish("timeout cleanup");
        Console.WriteLine("TOTAL PASS "+passed);
    }
}

public static class NeonWorldLoading
{
    public static float Progress; public static bool Succeeded; public static string Error,Stage="World";
    public static IEnumerator PrepareForMenu()
    {
        Scenario.worldStart=Scenario.tick;Scenario.worldDisposed=false;Succeeded=false;
        try
        {
            for(int i=0;i<Scenario.worldTicks;i++)
            {Progress=i/(float)Scenario.worldTicks;yield return null;}
            if(Scenario.worldFailure)throw new InvalidOperationException("Synthetic world GPU failure");
            Scenario.worldEnd=Scenario.tick;Succeeded=true;Progress=1;
        }
        finally{Scenario.worldDisposed=true;}
    }
}
static class NeonMenuPreloadCache
{
    public static string Signature(string text)=>"signature";
    public static string PathForRun()=>"isolated";
    public static bool Valid(string path,string signature)=>Scenario.cache;
    public static void Write(string path,string signature)
    {if(!NeonWorldLoading.Succeeded||Scenario.resourceEnd<0)throw new Exception("Premature cache write");Scenario.writes++;}
}
public class GarageVehicleCollection:Behaviour{public string[] OwnedVehicleIds=new string[0];}
public static class VillaVehicleSelection{public static string ResourcePath(string id)=>id;}

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public static T FindAnyObjectByType<T>() where T:class=>null;
        public static void Destroy(Object value){}
        public static void DontDestroyOnLoad(Object value){}
    }
    public class Behaviour:Object{}
    public class MonoBehaviour:Behaviour
    {public GameObject gameObject;public Coroutine StartCoroutine(IEnumerator work)=>Scheduler.Start(work);public void StopCoroutine(Coroutine job)=>Scheduler.Stop(job);}
    public class Coroutine
    {public readonly Stack<IEnumerator> stack=new Stack<IEnumerator>();public object wait;public bool done;public Coroutine(IEnumerator work){stack.Push(work);}}
    public class GameObject:Object
    {
        public Transform transform=new Transform(); public HideFlags hideFlags;public int layer;
        public GameObject(string name=""){this.name=name;}
        public T AddComponent<T>() where T:new(){var value=new T();if(value is MonoBehaviour m)m.gameObject=this;return value;}
        public T GetComponent<T>() where T:new()=>new T();
        public T[] GetComponentsInChildren<T>(bool include)=>new T[0];
        public static GameObject CreatePrimitive(PrimitiveType type)=>new GameObject();
    }
    public class Transform{public Vector3 position;}
    public struct Vector3
    {public static Vector3 forward=>new Vector3();public Vector3(float x,float y,float z){}public static Vector3 operator +(Vector3 a,Vector3 b)=>a;public static Vector3 operator *(Vector3 a,float b)=>a;}
    public class Renderer:Object{public Material[] sharedMaterials=new Material[0];public Material sharedMaterial;}
    public class Collider:Object{}
    public class Shader:Object{public bool isSupported=true;public Shader(){name="TestShader";}}
    public class Material:Object{public Shader shader=new Shader();public string[] GetTexturePropertyNames()=>new string[0];public Texture GetTexture(string name)=>null;}
    public class Texture:Object{}
    public class TextAsset:Object{public string text="catalog";}
    public class ResourceRequest
    {
        public int readyAt;public Object result;
        public bool isDone=>Scenario.tick>=readyAt;
        public float progress=>isDone?1:.25f;
        public Object asset
        {
            get
            {
                if(!isDone)throw new Exception("Read asset before request completed");
                if(result is Material){Scenario.resourceEnd=Scenario.tick;return Scenario.resourceFailure?null:result;}
                return result;
            }
        }
    }
    public static class Resources
    {
        public static ResourceRequest LoadAsync<T>(string path)
        {
            bool catalog=typeof(T)==typeof(TextAsset);
            return new ResourceRequest{readyAt=Scenario.tick+(catalog?1:Scenario.resourceTicks),result=catalog?(Object)new TextAsset():Scenario.materials[int.Parse(path)]};
        }
        public static T[] FindObjectsOfTypeAll<T>()=>new T[0];
    }
    public static class JsonUtility
    {
        public static T FromJson<T>(string text)
        {
            var paths=new string[Scenario.materials.Count];for(int i=0;i<paths.Length;i++)paths[i]=i.ToString();
            return (T)(object)new NeonMenuPreloader.Catalog{materials=paths};
        }
    }
    public static class Debug{public static void Log(object text){}public static void LogWarning(object text){}public static void LogException(Exception error){}}
    public static class Time{public static double realtimeSinceStartupAsDouble=>Scenario.tick;}
    public static class Mathf
    {public static int Max(int a,int b)=>Math.Max(a,b);public static float Max(float a,float b)=>Math.Max(a,b);public static float Min(float a,float b)=>Math.Min(a,b);}
    public enum ThreadPriority{Normal,High}
    public static class Application{public static bool runInBackground,isFocused=true;public static ThreadPriority backgroundLoadingPriority;}
    public static class QualitySettings{public static int asyncUploadTimeSlice,asyncUploadBufferSize;}
    public static class SystemInfo{public static Rendering.GraphicsDeviceType graphicsDeviceType=>Rendering.GraphicsDeviceType.Direct3D11;}
    public class RenderTexture:Texture
    {public static RenderTexture active;public HideFlags hideFlags;public RenderTexture(int w,int h,int depth){}public bool Create()=>true;public void Release(){}}
    public class Texture2D:Texture
    {public Texture2D(int w,int h,TextureFormat format,bool mip){}public void ReadPixels(Rect rect,int x,int y,bool mip){Scenario.readbacks++;}}
    public class Camera:Behaviour
    {public bool enabled,useOcclusionCulling,allowHDR,allowMSAA;public int cullingMask;public Transform transform=new Transform();public CameraClearFlags clearFlags;public float nearClipPlane,farClipPlane;public RenderTexture targetTexture;public void Render(){Scenario.draws++;}}
    public struct Rect{public Rect(float x,float y,float w,float h){}}
    public enum TextureFormat{RGBA32}
    public enum PrimitiveType{Cube}
    public enum CameraClearFlags{SolidColor}
    public enum HideFlags{HideAndDontSave}
    public enum RuntimeInitializeLoadType{SubsystemRegistration}
    [AttributeUsage(AttributeTargets.Method)]public class RuntimeInitializeOnLoadMethodAttribute:Attribute{public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type){}}
}
namespace UnityEngine.Rendering{public enum GraphicsDeviceType{Null,Direct3D11}}
namespace UnityEngine.Rendering.Universal
{
    public class UniversalAdditionalCameraData{public bool renderPostProcessing;}
    public static class CameraExtensions{public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this Camera camera)=>new UniversalAdditionalCameraData();}
}
