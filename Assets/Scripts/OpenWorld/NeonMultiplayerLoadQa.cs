using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

// Opt-in rendered comparison using real presence requests and loopback peers.
// It never signs in to a real account or submits ranked results.
internal sealed class NeonMultiplayerLoadQa : MonoBehaviour
{
    const string Flag="-neon-mp-load-qa";
    static readonly WaitForEndOfFrame End=new WaitForEndOfFrame();
    string output,pin;NeonVillaPresence presence;Report report=new Report();
    readonly FrameTiming[] timing=new FrameTiming[1];
    [Serializable] sealed class Report
    {
        public string build,gpu,api,error,method="Rendered production scene and presence transport; synthetic loopback peers; fixed camera; same native resolution/settings; not a public-server latency test";
        public int width,height,quality;public bool baseline,paired,passed;public List<Phase> phases=new List<Phase>();
    }
    [Serializable] sealed class Phase
    {
        public string name;public int peers,frames,minPeers=99,maxDetailed,reads,writes,focusRestarts;public bool baseline,focused=true;
        public double seconds,fps,low1,p95Ms,p99Ms,worstMs,readCpuMs,gpuMs,mainMs;
    }
    [Serializable] sealed class Config {public int peers;public bool walk,behind;public Vector3 origin,right,forward;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,Flag);
        if(Application.isEditor||!NeonSaveSystem.IsDiagnosticRun||i<0||i+2>=a.Length)return;
        UnityEngine.Random.InitState(90211);
        var qa=new GameObject("Multiplayer load comparison").AddComponent<NeonMultiplayerLoadQa>();qa.output=Path.GetFullPath(a[i+1]);qa.pin=a[i+2];
        qa.report.baseline=Array.IndexOf(a,"-neon-mp-baseline")>=0;NeonMultiplayerPerformance.Baseline=qa.report.baseline;
        qa.report.paired=Array.IndexOf(a,"-neon-mp-paired")>=0;
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            bool more=false;Exception error=null;object item=null;
            try{more=stack.Peek().MoveNext();if(more)item=stack.Peek().Current;}catch(Exception e){error=e;}
            if(error!=null){report.error=error.ToString();break;}
            if(!more){stack.Pop();continue;}if(item is IEnumerator next)stack.Push(next);else yield return item;
        }
        report.passed=report.error==null;File.WriteAllText(Path.Combine(output,"Multiplayer-FPS.json"),JsonUtility.ToJson(report,true));
        Debug.Log("MP LOAD QA "+(report.passed?"PASS":report.error));Application.Quit(report.passed?0:1);
    }
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        Check(NeonSaveSystem.IsDiagnosticRun&&NeonAudioOutput.TestMuted,"Protected muted diagnostic required");
        Application.runInBackground=true;Screen.SetResolution(1920,1080,false);
        var pause=FindAnyObjectByType<NeonPauseMenu>();while(pause==null||!pause.MainMenuOpen){yield return null;pause=FindAnyObjectByType<NeonPauseMenu>();}
        if(NeonWorldLoading.ReleaseCount==0)yield return NeonWorldLoading.PrepareForMenu();
        while(NeonWorldLoading.IsLoading)yield return null;
        typeof(NeonPauseMenu).GetMethod("Resume",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(pause,null);
        FindAnyObjectByType<NeonGameSettings>().ApplyDiagnosticGraphicsPreset(3);QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        var car=FindAnyObjectByType<PrototypeCarController>();var body=car.GetComponent<Rigidbody>();
        var walker=car.GetComponent<GarageFirstPerson>();var transition=car.GetComponent<VillaGarageTransition>();
        if(walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(walker,null);
        if(transition.InVilla)Check(transition.LeaveVilla(),"Cannot leave villa");
        var origin=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight+.82f,99);
        car.enabled=false;body.isKinematic=true;body.position=origin;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(origin,Quaternion.identity);
        FindAnyObjectByType<NeonWorldStreamer>().player=car.transform;yield return NeonWorldLoading.Prepare(origin);Check(NeonWorldLoading.Succeeded,"World warmup failed");
        FindAnyObjectByType<PrototypeFollowCamera>().enabled=false;Camera.main.transform.SetPositionAndRotation(origin+new Vector3(0,2.2f,-6),Quaternion.LookRotation(new Vector3(0,-1.7f,20)));
        report.build=Application.buildGUID;report.gpu=SystemInfo.graphicsDeviceName;report.api=SystemInfo.graphicsDeviceType.ToString();report.width=Screen.width;report.height=Screen.height;report.quality=QualitySettings.GetQualityLevel();
        Check(report.width==1920&&report.height==1080,"Native 1080p required");
        // Keep both variants in one process so another build/test cannot take
        // the shared output between launches. Geometry is warmed before each
        // sample, and both variants use the same loaded production scene.
        foreach(bool baseline in report.paired?new[]{true,false}:new[]{report.baseline})
        {
            NeonMultiplayerPerformance.Baseline=baseline;string prefix=report.paired?(baseline?"Vorher-":"Nachher-"):"";
            yield return Measure(prefix+"Offline",0);
            presence=gameObject.AddComponent<NeonVillaPresence>();presence.FpsProbeCertificate=pin;
            yield return presence.Connect(new NeonFirebaseAuth.Session{localId="fps-observer",idToken="loopback-only",displayName="MP Performance"},"");
            Check(presence.Error==null,"Fixture connect failed: "+presence.Error);presence.Enter(walker,FindAnyObjectByType<NeonMeditationVilla>(),true);
            foreach(var scenario in new[]{new Config{peers=7},new Config{peers=15,behind=true},new Config{peers=15,walk=true},new Config{peers=31,walk=true,behind=true}})
            {
                var local=NeonMeditationVilla.Local(origin-(scenario.walk?Vector3.up*.8f:Vector3.zero));
                scenario.origin=local;scenario.right=NeonMeditationVilla.Local(origin+Vector3.right)-NeonMeditationVilla.Local(origin);scenario.forward=NeonMeditationVilla.Local(origin+Vector3.forward)-NeonMeditationVilla.Local(origin);
                using(var request=UnityWebRequest.Post(NeonMultiplayerFpsProbe.Endpoint+"/configure",JsonUtility.ToJson(scenario),"application/json"))
                {request.certificateHandler=new NeonMultiplayerFpsProbe.LoopbackCertificate(pin);request.timeout=5;yield return request.SendWebRequest();Check(request.result==UnityWebRequest.Result.Success,"Fixture config failed");}
                yield return Measure(prefix+(scenario.walk?"People":"Cars")+scenario.peers+(scenario.behind?"-Behind":"-Front"),scenario.peers);
            }
            yield return presence.Leave();Destroy(presence);presence=null;yield return null;
        }
    }
    IEnumerator Measure(string name,int peers)
    {
        double deadline=Time.realtimeSinceStartupAsDouble+9;
        if(presence!=null)while(presence.RemoteCount!=peers&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
        int restarts=0;
        while(true)
        {
            File.WriteAllText(Path.Combine(output,"Messstatus.txt"),name+" · Aufwärmen / Spielfokus erforderlich");
            double until=Time.realtimeSinceStartupAsDouble+5;bool waiting=false;
            while(Time.realtimeSinceStartupAsDouble<until)
            {
                if(!Application.isFocused)
                {
                    if(!waiting){Debug.Log("MP LOAD WAIT FOCUS "+name);File.WriteAllText(Path.Combine(output,"Messstatus.txt"),name+" · PAUSE: Spielfenster in den Vordergrund holen");}
                    waiting=true;Application.targetFrameRate=15;until=Time.realtimeSinceStartupAsDouble+5;
                }
                else
                {
                    Application.targetFrameRate=-1;
                    if(waiting){waiting=false;Debug.Log("MP LOAD RESUME "+name);until=Time.realtimeSinceStartupAsDouble+5;}
                }
                yield return null;
            }
            File.WriteAllText(Path.Combine(output,"Messstatus.txt"),name+" · 12 Sekunden Messung");
            var phase=new Phase{name=name,peers=peers,baseline=NeonMultiplayerPerformance.Baseline,focusRestarts=restarts};var samples=new List<double>(2048);
            int before=presence?.FpsProbeReads??0,write=presence?.FpsProbeWrites??0;
            double cpu=presence?.FpsProbeReadCpuMs??0,now=Time.realtimeSinceStartupAsDouble,start=now,last=now,gpu=0,main=0;int validTimings=0;
            while(now-start<12)
            {
                yield return End;
                if(!Application.isFocused){phase.focused=false;break;}
                now=Time.realtimeSinceStartupAsDouble;samples.Add((now-last)*1000);last=now;
                phase.minPeers=Math.Min(phase.minPeers,presence?.RemoteCount??0);
                if(presence!=null){presence.CountFpsProbeVisuals(out _,out int detailed);phase.maxDetailed=Math.Max(phase.maxDetailed,detailed);}
                FrameTimingManager.CaptureFrameTimings();if(FrameTimingManager.GetLatestTimings(1,timing)>0&&timing[0].gpuFrameTime>0){gpu+=timing[0].gpuFrameTime;main+=timing[0].cpuMainThreadFrameTime;validTimings++;}
            }
            if(!phase.focused){restarts++;Debug.Log("MP LOAD DISCARD UNFOCUSED "+name);continue;}
            phase.seconds=now-start;phase.frames=samples.Count;phase.fps=samples.Count/phase.seconds;samples.Sort();phase.p95Ms=samples[(int)Math.Ceiling(.95*samples.Count)-1];phase.p99Ms=samples[(int)Math.Ceiling(.99*samples.Count)-1];phase.worstMs=samples[samples.Count-1];
            int slow=Math.Max(1,(int)Math.Ceiling(.01*samples.Count));double total=0;for(int i=samples.Count-slow;i<samples.Count;i++)total+=samples[i];phase.low1=1000/(total/slow);
            phase.reads=(presence?.FpsProbeReads??0)-before;phase.writes=(presence?.FpsProbeWrites??0)-write;phase.readCpuMs=(presence?.FpsProbeReadCpuMs??0)-cpu;
            phase.gpuMs=validTimings>0?gpu/validTimings:0;phase.mainMs=validTimings>0?main/validTimings:0;report.phases.Add(phase);
            Debug.Log("MP LOAD PHASE "+JsonUtility.ToJson(phase));ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return null;
            Check(phase.minPeers==peers,"Wrong remote count: "+name);if(peers>0)Check(phase.reads>0&&phase.writes>0,"Presence traffic stopped");
            break;
        }
    }
}
