using System;
using System.Collections;
using UnityEngine;

public sealed partial class NeonPerformanceQa
{
    CharacterController diagnosticWalker;
    Vector3 diagnosticWalkOrigin,diagnosticWalkDirection;
    float diagnosticWalkSign=1,diagnosticWalkMetres;
    int diagnosticWalkBlocked;
    bool recordingInteriorLoad;
    float peakInteriorLoadFrameMs;
    int interiorLoadFrames;
    [Serializable] sealed class InteriorLoad
    {
        public string build,startedUtc,finishedUtc,method="Separate entry/loading measurement, outside steady-state FPS probes; unscaled frame deltas include synchronous construction and resource loading.";
        public double synchronousEntryMs,totalMs;
        public float maximumFrameMs;
        public int observedFrames;
        public bool loaded;
    }

    void UpdateDiagnosticWalk()
    {
        if(recordingInteriorLoad){peakInteriorLoadFrameMs=Mathf.Max(peakInteriorLoadFrameMs,Time.unscaledDeltaTime*1000f);interiorLoadFrames++;}
        if(diagnosticWalker==null||!diagnosticWalker.enabled||Time.timeScale<=0)return;
        Vector3 before=diagnosticWalker.transform.position;
        float along=Vector3.Dot(before-diagnosticWalkOrigin,diagnosticWalkDirection);
        if(along>1.5f)diagnosticWalkSign=-1;else if(along<-.1f)diagnosticWalkSign=1;
        float step=1.5f*Time.deltaTime;
        var flags=diagnosticWalker.Move((diagnosticWalkDirection*diagnosticWalkSign*1.5f+Vector3.down*.1f)*Time.deltaTime);
        Vector3 delta=diagnosticWalker.transform.position-before;delta.y=0;
        diagnosticWalkMetres+=delta.magnitude;
        if((flags&CollisionFlags.Sides)!=0&&step>0&&delta.magnitude<step*.2f)
        {diagnosticWalkBlocked++;diagnosticWalkSign=-diagnosticWalkSign;}
        anchor.transform.position=diagnosticWalker.transform.position;
    }
    IEnumerator SurveyVillaPerformance(VillaGarageTransition villa,GarageFirstPerson walker)
    {
        Require(NeonSaveSystem.IsDiagnosticRun&&villa!=null&&walker!=null,"Villa diagnostic dependencies missing");
        report.siteFilter = RequestedVilla();
        report.method="Native 1920x1080 "+SystemInfo.graphicsDeviceType+", Ultra. A 15-second walk uses the original CharacterController and collision geometry in each room. Loading and setup occur before measurement.";
        report.repeats=1;repeat=1;
        villa.enabled=true;
        var loading=new InteriorLoad{build=report.build,startedUtc=DateTime.UtcNow.ToString("O")};
        double loadStarted=Time.realtimeSinceStartupAsDouble;
        recordingInteriorLoad=true;peakInteriorLoadFrameMs=0;interiorLoadFrames=0;
        try
        {
            long entryStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            bool entered=report.siteFilter=="Meditation"?villa.EnterMeditationForHouseStart():report.siteFilter=="Fontanelles"?villa.EnterFontanelles(true):villa.EnterVillaForHouseStart();
            loading.synchronousEntryMs=(System.Diagnostics.Stopwatch.GetTimestamp()-entryStarted)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            Require(entered,"Villa living-room entry failed");
            yield return NeonWorldLoading.PrepareCurrentArea();
            Require(NeonWorldLoading.Succeeded&&walker.IsOnFoot,"Villa living-room loading failed");
            yield return EndFrame;yield return null;
            loading.loaded=true;
        }
        finally
        {
            recordingInteriorLoad=false;loading.finishedUtc=DateTime.UtcNow.ToString("O");
            loading.totalMs=(Time.realtimeSinceStartupAsDouble-loadStarted)*1000;
            loading.maximumFrameMs=peakInteriorLoadFrameMs;loading.observedFrames=interiorLoadFrames;
            System.IO.File.WriteAllText(System.IO.Path.Combine(output,"Villa-Ladevorgang.json"),JsonUtility.ToJson(loading,true));
        }
        bool garageBatch=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-garage-batch-comparison")>=0;
        bool garageCosts=garageBatch||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-villa-gpu-costs")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-roof-shadow-comparison")>=0;
        if(!garageCosts)yield return CompareInterior("Villa-"+report.siteFilter+"-Wohnen",walker,true);
        typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);
        Require(walker.TryStartInGarage(),"Villa garage walking entry failed");
        // ExitCar creates a new walker. Point loading at that live controller,
        // rather than the previous house walker pending destruction this frame.
        streamer.player=walker.PlayerTransform;
        yield return NeonWorldLoading.PrepareCurrentArea();
        Require(NeonWorldLoading.Succeeded&&walker.IsOnFoot,"Villa garage loading failed");
        if(garageBatch)yield return SurveyGarageBatches(car.GetComponent<VillaVehicleSelection>());
        else if(garageCosts)yield return SurveyGarageCosts(car.GetComponent<VillaVehicleSelection>());
        else yield return CompareInterior("Villa-"+report.siteFilter+"-Garage",walker,false);

        if(VillaWalkOnly)yield break;
        // Native review of the requested single-mode menu, outside FPS probes.
        var menu=FindFirstObjectByType<NeonPauseMenu>();
        Require(menu!=null,"Villa menu missing");
        typeof(NeonPauseMenu).GetMethod("Pause",Hidden).Invoke(menu,null);
        typeof(NeonPauseMenu).GetField("settingsOpen",Hidden).SetValue(menu,true);
        NeonGameSettings.Instance.SynchronizeDiagnosticDisplay();
        NeonGameSettings.Instance.OpenGaragePresentation();
        for(int i=0;i<4;i++)yield return EndFrame;
        Require(CaptureFramebuffer("Grafikmodus-Ultra-Villa.png"),"Single graphics-mode menu capture failed");
        typeof(NeonPauseMenu).GetMethod("Resume",Hidden).Invoke(menu,null);
    }
    IEnumerator CompareInterior(string name,GarageFirstPerson walker,bool soak)
    {
        site=new Site{name=name,start=walker.PlayerTransform.position};
        anchor.transform.position=site.start;
        float originalTime=Time.timeScale;
        Time.timeScale=0;
        try
        {
            NeonInteriorVehicleVisibility.SetForDiagnostic(false);
            if(VillaWalkOnly) Time.timeScale=1;
            if(soak||VillaWalkOnly)
            {
                double until=Time.realtimeSinceStartupAsDouble+(VillaWalkOnly?8:30);
                while(Time.realtimeSinceStartupAsDouble<until)yield return EndFrame;
            }
            if(!VillaWalkOnly)foreach(string mode in new[]{"none","interior-visibility","none"})
            {
                int index=report.probes.FindAll(p=>p.site==name).Count;
                NeonInteriorVehicleVisibility.SetForDiagnostic(mode=="interior-visibility");
                report.isolation=mode;
                yield return Measure("Isolation-"+index.ToString("D2")+"-"+mode,8,false,false);
            }
        }
        finally{Time.timeScale=originalTime;NeonInteriorVehicleVisibility.SetForDiagnostic(false);}
        Time.timeScale=1;
        diagnosticWalker=walker.PlayerTransform.GetComponent<CharacterController>();
        Require(diagnosticWalker!=null,"Original villa walking controller missing");
        diagnosticWalkOrigin=diagnosticWalker.transform.position;
        diagnosticWalkDirection=Vector3.ProjectOnPlane(walker.PlayerTransform.forward,Vector3.up).normalized;
        diagnosticWalkSign=1;
        // The unapproved colour-culling experiment is not normal gameplay.
        NeonInteriorVehicleVisibility.SetForDiagnostic(false);
        report.isolation="production-walking";
        try{yield return Measure("Gehen",15,false,false);}
        finally{diagnosticWalker=null;NeonInteriorVehicleVisibility.SetForDiagnostic(false);}
    }
}
