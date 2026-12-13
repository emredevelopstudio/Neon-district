#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Explicit real scene/CharacterController proof; no scene/save/preference
// mutation is persisted. This does not claim a vehicle drive or Windows FPS.
[InitializeOnLoad]
public static class NeonMapPedestrianPlayAudit
{
    const string Key="NeonMapPedestrianPlayAudit.Running",Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Fussgaenger";
    [Serializable] sealed class Failure {public string actor,reason;public Vector3 at;}
    [Serializable] sealed class Report
    {
        public string utc,waitingFor,bankSha256;
        public bool realCharacterControllers,sharedColliderBindings,originalModelLods,walkAndPoolPass,vehicleDrivePassed=false,fpsMeasured=false,productionApproval=false;
        public int peakActive,createdActors,reuses,actorSamples,groundProbes,groundFailures,oldPilotInstances;
        public float maximumPolylineError,maximumWalked;
        public List<Failure> failures=new List<Failure>();
    }
    static readonly List<NeonMapPedestrianPopulation.ActorBinding> bindings=new List<NeonMapPedestrianPopulation.ActorBinding>();
    static Report report;static PrototypeCarController car;static Rigidbody body;static Vector3 savedPosition;static Quaternion savedRotation;static bool savedKinematic,savedEnabled;
    static float phaseStarted,nextCheck;static int phase;static NeonMapPedestrianBank bank;
    static NeonMapPedestrianPlayAudit(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    public static void Run()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-native-population-audit")<0||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-exact-world-audit")<0)
            throw new InvalidOperationException("Root's explicit -neon-native-population-audit and -neon-exact-world-audit startup required");
        NeonPhase5AIsolatedPrefs.Begin(Key);SessionState.SetFloat(Key+".Started",(float)EditorApplication.timeSinceStartup);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity",OpenSceneMode.Single);EditorApplication.isPlaying=true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode){report=new Report{utc=DateTime.UtcNow.ToString("o")};phase=0;phaseStarted=Time.realtimeSinceStartup;nextCheck=0;}
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||SessionState.GetBool(Key+".Complete",false))return;
        try
        {
            if(!Application.isPlaying)
            {if(EditorApplication.timeSinceStartup-SessionState.GetFloat(Key+".Started",0)>90)throw new TimeoutException("Native population PlayMode did not enter");return;}
            if(report==null)return;
            if(Time.realtimeSinceStartup<nextCheck)return;nextCheck=Time.realtimeSinceStartup+.25f;
            var pause=UnityEngine.Object.FindFirstObjectByType<NeonPauseMenu>();if(pause!=null&&pause.MainMenuOpen)typeof(NeonPauseMenu).GetMethod("Resume",BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(pause,null);Time.timeScale=1;
            if(phase==0)
            {
                var owner=NeonMapPedestrianPopulation.Active;bank=Resources.Load<NeonMapPedestrianBank>(NeonMapPedestrianBank.ResourcePath);
                car=UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
                if(owner==null||bank==null||car==null||NeonMapPedestrianPopulation.CreatedCount<NeonMapPedestrianPopulation.MaximumActors)
                {Wait("NPC pool / original assets / player");return;}
                body=car.GetComponent<Rigidbody>();if(body==null)throw new InvalidOperationException("Player rigidbody missing");
                savedPosition=car.transform.position;savedRotation=car.transform.rotation;savedKinematic=body.isKinematic;savedEnabled=car.enabled;
                body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;car.enabled=false;
                report.bankSha256=bank.bankSha256;foreach(var pilot in UnityEngine.Object.FindObjectsByType<NeonDistrict.LivingCity.CitySimulation>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(pilot.isActiveAndEnabled)report.oldPilotInstances++;
                if(report.oldPilotInstances!=0)Fail("old workshop pilot","Fixed old pilot still exists in map rebuild mode",Vector3.zero);
                MoveObserver(false);Phase(1);return;
            }
            CheckActors();
            if(phase==1)
            {
                if(Time.realtimeSinceStartup-phaseStarted<20)return;
                if(report.peakActive<2||report.maximumWalked<6){Wait("Actual actors walking on their loaded native sidewalk collider");return;}
                MoveObserver(true);Phase(2);return;
            }
            if(phase==2&&Time.realtimeSinceStartup-phaseStarted>=20)
            {
                report.createdActors=NeonMapPedestrianPopulation.CreatedCount;report.reuses=NeonMapPedestrianPopulation.ReuseCount;
                report.realCharacterControllers=report.actorSamples>0;report.sharedColliderBindings=report.groundFailures==0&&report.groundProbes>0;
                report.originalModelLods=bank.visuals.Length>0;report.walkAndPoolPass=report.failures.Count==0&&report.peakActive>=2&&report.maximumWalked>=6&&report.createdActors<=NeonMapPedestrianPopulation.MaximumActors&&report.reuses>report.peakActive;
                if(!report.walkAndPoolPass)Fail("population","Walking, source LODs, bound colliders or bounded pool reuse not proven",car.transform.position);
                Save();Finish(report.walkAndPoolPass);
            }
            Save();
        }
        catch(Exception error){Debug.LogException(error);if(report!=null){Fail("audit",error.Message,car!=null?car.transform.position:Vector3.zero);Save();}Finish(false);}
    }
    static void Phase(int value){phase=value;phaseStarted=Time.realtimeSinceStartup;report.waitingFor=null;Save();}
    static void Wait(string reason){report.waitingFor=reason;Save();if(Time.realtimeSinceStartup-phaseStarted>75)throw new TimeoutException(reason);}
    static void MoveObserver(bool second)
    {
        NeonMapPedestrianBank.Route selected=null;float best=float.PositiveInfinity;Vector3 target=second?new Vector3(450,0,350):Vector3.zero;
        foreach(var route in bank.routes)
        {
            var p=route.points[route.points.Length/2];if(NeonMasterPlan.Load().AreaName(new Vector2(p.x,p.z))!="Innenstadt")continue;
            if(second&&(p-car.transform.position).sqrMagnitude<250*250)continue;float d=(p-target).sqrMagnitude;if(d<best){best=d;selected=route;}
        }
        if(selected==null)throw new InvalidOperationException("No original native downtown sidewalk route for actual walking fixture");
        var foot=selected.points[selected.points.Length/2];var road=NeonExactRoadLayout.Shared.Nearest(new Vector2(foot.x,foot.z));var p3=NeonExactRoadWorld.Point(road.PositionXZ)+Vector3.up*1.2f;
        body.position=p3;body.rotation=Quaternion.LookRotation(new Vector3(road.TangentXZ.x,0,road.TangentXZ.y));car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
    }
    static void CheckActors()
    {
        var owner=NeonMapPedestrianPopulation.Active;if(owner==null)throw new InvalidOperationException("Native population disappeared");bindings.Clear();owner.GetActiveBindings(bindings);report.peakActive=Math.Max(report.peakActive,bindings.Count);
        if(bindings.Count>NeonMapPedestrianPopulation.MaximumActors)Fail("pool","Active actor cap exceeded",Vector3.zero);
        foreach(var entry in bindings)
        {
            var actor=entry.Actor;var p=actor.transform.position;report.actorSamples++;report.maximumWalked=Mathf.Max(report.maximumWalked,actor.Travelled);
            if(actor.GetComponent<CharacterController>()==null||!actor.NativeRouteBound||entry.Collider==null){Fail(actor.name,"Actual CharacterController or strictly bound loaded sidewalk missing",p);continue;}
            float distance=float.PositiveInfinity;for(int i=0;i+1<entry.Route.points.Length;i++)
            {var a=entry.Route.points[i];var d=entry.Route.points[i+1]-a;d.y=0;var q=p-a;q.y=0;float t=Mathf.Clamp01(Vector3.Dot(q,d)/Mathf.Max(1e-7f,d.sqrMagnitude));distance=Mathf.Min(distance,(q-d*t).magnitude);}
            report.maximumPolylineError=Mathf.Max(report.maximumPolylineError,distance);if(distance>.45f)Fail(actor.name,"Actual controller left its reviewed route corridor",p);
            for(int i=-1;i<8;i++)
            {
                Vector3 delta=i<0?Vector3.zero:new Vector3(Mathf.Cos(i*Mathf.PI*.25f),0,Mathf.Sin(i*Mathf.PI*.25f))*.3f;report.groundProbes++;
                if(!entry.Collider.Raycast(new Ray(p+delta+Vector3.up,Vector3.down),out var hit,2)||hit.normal.y<.9f||Mathf.Abs(hit.point.y-p.y)>.16f)
                {report.groundFailures++;Fail(actor.name,"Actual standing/walking foot capsule lacks cooked sidewalk support",p+delta);}
            }
            var lod=actor.GetComponent<LODGroup>();if(lod==null||lod.lodCount!=3)Fail(actor.name,"Three original animated index LOD levels missing",p);
        }
    }
    static void Fail(string actor,string reason,Vector3 at){report.failures.Add(new Failure{actor=actor,reason=reason,at=at});}
    static void Save(){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Native-Fussgaenger-PlayMode-Pruefung.json",JsonUtility.ToJson(report,true));}
    static void Finish(bool passed)
    {
        if(body!=null){body.position=savedPosition;body.rotation=savedRotation;body.isKinematic=savedKinematic;}if(car!=null)car.enabled=savedEnabled;
        NeonPhase5AIsolatedPrefs.Complete(Key,passed);
    }
}
#endif
