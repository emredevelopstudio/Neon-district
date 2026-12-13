using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#endif

// Explicit city QA only. Normal sessions retain Unity's real preference API.
// Lazy configuration is intentional: scene Awake and runtime-initializer order
// cannot allow one earlier preference read to observe the player's loadout.
public static class NeonCityQaPlayerPrefs
{
    public const string Flag="-neon-city-qa-stock-porsche";
    public const string VehicleId="porsche_911_gt3_rs_992";
    public const string ActiveKey="NeonDistrict.Garage.ActiveVehicle.v1";
    static readonly object gate=new object();
    static readonly Dictionary<string,object> memory=new Dictionary<string,object>(StringComparer.Ordinal);
    static bool configured,requested,valid;
    static string reason;
    public static bool Isolated {get{Configure();return requested;}}
    public static bool LaunchValid {get{Configure();return valid;}}
    public static string LaunchReason {get{Configure();return reason;}}
    public static bool NativeValidationActive {
        get {
#if UNITY_EDITOR
            return nativeValidationActive;
#else
            return false;
#endif
        }
    }
    public static long MemoryReads {get;private set;}
    public static long MemoryWrites {get;private set;}
    public static long ForwardedCalls {get;private set;}

    public interface Backend
    {
        int GetInt(string key,int fallback);float GetFloat(string key,float fallback);string GetString(string key,string fallback);
        bool HasKey(string key);void SetInt(string key,int value);void SetFloat(string key,float value);void SetString(string key,string value);
        void DeleteKey(string key);void DeleteAll();void Save();
    }
    sealed class UnityBackend:Backend
    {
        static string ProfileKey(string key)
        {
#if NEON_LOCAL_DEVELOPER && !UNITY_EDITOR
            return NeonDeveloperMode.PreferenceKey(key);
#else
            return key;
#endif
        }
        public int GetInt(string k,int d)=>PlayerPrefs.GetInt(ProfileKey(k),d);
        public float GetFloat(string k,float d)=>PlayerPrefs.GetFloat(ProfileKey(k),d);
        public string GetString(string k,string d)=>PlayerPrefs.GetString(ProfileKey(k),d);
        public bool HasKey(string k)=>PlayerPrefs.HasKey(ProfileKey(k));
        public void SetInt(string k,int v)=>PlayerPrefs.SetInt(ProfileKey(k),v);
        public void SetFloat(string k,float v)=>PlayerPrefs.SetFloat(ProfileKey(k),v);
        public void SetString(string k,string v)=>PlayerPrefs.SetString(ProfileKey(k),v);
        public void DeleteKey(string k)=>PlayerPrefs.DeleteKey(ProfileKey(k));
        public void DeleteAll()
        {
#if NEON_LOCAL_DEVELOPER && !UNITY_EDITOR
            if (NeonDeveloperMode.Active) return;
#endif
            PlayerPrefs.DeleteAll();
        }
        public void Save()=>PlayerPrefs.Save();
    }
    static Backend backend=new UnityBackend();

    public static bool CheckArguments(string[] args,out string failure)
    {
        failure=null;int flags=0,modes=0;string mode=null;
        foreach(string arg in args)if(arg==Flag)flags++;
        if(flags==0){failure="Stock city QA flag absent";return false;}
        if(flags!=1){failure="Stock city QA flag must occur exactly once";return false;}
        foreach(string allowed in new[]{"-neon-map-world-qa","-neon-map-green-qa","-neon-map-presentation-qa"})
        {
            int count=0,at=-1;for(int i=0;i<args.Length;i++)if(args[i]==allowed){count++;at=i;}
            if(count==0)continue;modes+=count;mode=allowed;
            if(count!=1||at+1>=args.Length||!Path.IsPathRooted(args[at+1])){failure="One absolute output required for "+allowed;return false;}
        }
        if(modes!=1){failure="Exactly one supported city Windows QA mode required";return false;}
        if(Array.IndexOf(args,"-neon-mute-audio")<0){failure="Muted city QA required";return false;}
        foreach(string arg in args)
        {
            if(!arg.StartsWith("-neon-",StringComparison.Ordinal))continue;
            bool qa=arg.EndsWith("-qa",StringComparison.Ordinal)||arg.EndsWith("-suite",StringComparison.Ordinal)||
                arg=="-neon-performance"||arg=="-neon-landscape-drive"||arg=="-neon-city-visual-check";
            if(qa&&arg!=mode&&!(arg=="-neon-real-building-qa"&&mode=="-neon-map-world-qa"))
            {failure="Conflicting QA owner "+arg;return false;}
        }
        return true;
    }
    static void Configure()
    {
        if(configured)return;
        lock(gate)
        {
            if(configured)return;ConfigureArguments(Environment.GetCommandLineArgs());
        }
    }
    static void ConfigureArguments(string[] args)
    {
        configured=true;requested=Array.IndexOf(args,Flag)>=0;valid=CheckArguments(args,out reason);
        memory.Clear();MemoryReads=MemoryWrites=ForwardedCalls=0;
        // An invalid explicit request also stays in memory, then fails closed;
        // it never falls back to reading or writing the real player's store.
        if(requested)memory[ActiveKey]=VehicleId;

    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){lock(gate){configured=false;Configure();}}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ValidateLaunch()
    {
        Configure();if(requested&&!valid){Debug.LogError("CITY QA PREFS REJECTED: "+reason);Application.Quit(2);}
    }
    static bool UseMemory
    {
        get
        {
#if NEON_CAREER_QA && !UNITY_EDITOR
            if (NeonCareerTestFiles.Isolated) return true;
#endif
            return requested;
        }
    }
    // Normal forwarding has no dictionary lookup, lock or delegate allocation.
    public static int GetInt(string key,int fallback=0){Configure();if(!UseMemory){ForwardedCalls++;return backend.GetInt(key,fallback);}lock(gate){MemoryReads++;return memory.TryGetValue(key,out object value)&&value is int typed?typed:fallback;}}
    public static float GetFloat(string key,float fallback=0){Configure();if(!UseMemory){ForwardedCalls++;return backend.GetFloat(key,fallback);}lock(gate){MemoryReads++;return memory.TryGetValue(key,out object value)&&value is float typed?typed:fallback;}}
    public static string GetString(string key,string fallback=""){Configure();if(!UseMemory){ForwardedCalls++;return backend.GetString(key,fallback);}lock(gate){MemoryReads++;return memory.TryGetValue(key,out object value)&&value is string typed?typed:fallback;}}
    public static bool HasKey(string key){Configure();if(!UseMemory){ForwardedCalls++;return backend.HasKey(key);}lock(gate){MemoryReads++;return memory.ContainsKey(key);}}
    public static void SetInt(string key,int value){Configure();if(!UseMemory){ForwardedCalls++;backend.SetInt(key,value);return;}lock(gate){MemoryWrites++;memory[key]=value;}}
    public static void SetFloat(string key,float value){Configure();if(!UseMemory){ForwardedCalls++;backend.SetFloat(key,value);return;}lock(gate){MemoryWrites++;memory[key]=value;}}
    public static void SetString(string key,string value){Configure();if(!UseMemory){ForwardedCalls++;backend.SetString(key,value);return;}lock(gate){MemoryWrites++;memory[key]=value;}}
    public static void DeleteKey(string key){Configure();if(!UseMemory){ForwardedCalls++;backend.DeleteKey(key);return;}lock(gate){MemoryWrites++;memory.Remove(key);}}
    public static void DeleteAll(){Configure();if(!UseMemory){ForwardedCalls++;backend.DeleteAll();return;}lock(gate){MemoryWrites++;memory.Clear();}}
    public static void Save(){Configure();if(!UseMemory){ForwardedCalls++;backend.Save();return;}lock(gate){MemoryWrites++;}}

#if UNITY_EDITOR
    static bool nativeValidationActive;
    // Native controls use a spy, never the persistent preference backend. A scope may be
    // entered only in a deliberately isolated, nonplaying batch Editor.
    public static IDisposable BeginNativeValidation(string[] args,Backend spy)
    {
        if(!Application.isBatchMode||Application.isPlaying||spy==null||
            !UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))
            throw new InvalidOperationException("Isolated nonplaying batch preference validation required");
        Configure();lock(gate){var scope=new ValidationScope();backend=spy;ConfigureArguments(args);nativeValidationActive=true;return scope;}
    }
    sealed class ValidationScope:IDisposable
    {
        readonly Backend priorBackend=backend;readonly bool priorRequested=requested,priorValid=valid;
        readonly bool priorValidation=nativeValidationActive;
        readonly string priorReason=reason;readonly Dictionary<string,object> priorMemory=new Dictionary<string,object>(memory);
        readonly long priorReads=MemoryReads,priorWrites=MemoryWrites,priorForwards=ForwardedCalls;bool disposed;
        public void Dispose(){lock(gate){if(disposed)return;disposed=true;backend=priorBackend;requested=priorRequested;valid=priorValid;reason=priorReason;nativeValidationActive=priorValidation;memory.Clear();foreach(var item in priorMemory)memory.Add(item.Key,item.Value);MemoryReads=priorReads;MemoryWrites=priorWrites;ForwardedCalls=priorForwards;configured=true;}}
    }
#endif
}
