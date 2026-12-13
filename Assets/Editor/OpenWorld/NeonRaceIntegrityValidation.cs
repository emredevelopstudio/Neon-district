#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonRaceIntegrityValidation
{
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    public static void Run()
    {
        for(int i=0;i<128;i++)
        {
            Vector3 point=NeonRingCircuit.Point(NeonRingCircuit.Length*i/128f)+Vector3.up;
            Require(NeonSuzukaRuntime.DefersAutomaticStreamingForRing(point,true),"Suzuka automatic streaming interrupts the Ring corridor");
            Require(!NeonSuzukaRuntime.DefersAutomaticStreamingForRing(point,false),"Unloaded Ring incorrectly changes Suzuka streaming");
        }
        Require(!NeonSuzukaRuntime.DefersAutomaticStreamingForRing(NeonSuzukaCircuit.Point(0)+Vector3.up,true),"Suzuka approach incorrectly deferred");
        for(int i=0;i<128;i++)
        {
            Vector3 point=NeonSuzukaCircuit.Point(NeonSuzukaCircuit.Length*i/128f)+Vector3.up;
            Require(NeonRingRuntime.DefersAutomaticStreamingForSuzuka(point,true),"Ring automatic streaming interrupts Suzuka");
            Require(!NeonRingRuntime.DefersAutomaticStreamingForSuzuka(point,false),"Unloaded Suzuka incorrectly changes Ring streaming");
        }
        Require(!NeonRingRuntime.DefersAutomaticStreamingForSuzuka(NeonRingCircuit.Point(0)+Vector3.up,true),"Ring approach incorrectly deferred");
        NeonRaceAsphaltValidation.Run();
        NeonRidgeSafetyVisualValidation.Check();
        NeonRidgeCircuitValidation.Check();
        var ringGates=new NeonRingTiming.Gate[6];var ridgeGates=new NeonRidgeTiming.Gate[6];
        for(int i=0;i<6;i++)
        {var p=new Vector3(0,0,i==5?-10:i*20);ringGates[i]=new NeonRingTiming.Gate(p,Vector3.forward);ridgeGates[i]=new NeonRidgeTiming.Gate(p,Vector3.forward);}
        var ring=new NeonRingTiming(ringGates);var ridge=new NeonRidgeTiming(NeonRidgeTiming.RaceMode.TimeAttack,1,ridgeGates);
        ring.Advance(Vector3.back,Vector3.forward,100,101);ridge.Begin(100.5);
        for(int i=1;i<5;i++)
        {Vector3 p=Vector3.forward*(i*20);ring.Advance(p-Vector3.forward,p+Vector3.forward,101+i,102+i);ridge.Advance(p-Vector3.forward,p+Vector3.forward,101+i,102+i);}
        // A single swept step passes the final checkpoint and then the start
        // line. Array index order would incorrectly process the finish first.
        ring.Advance(Vector3.back*11,Vector3.forward,107,108);ridge.Advance(Vector3.back*11,Vector3.forward,107,108);
        Require(ring.LapsCompleted==1&&ridge.LapsCompleted==1,"Ordered finish-line sweep rejected a valid lap");
        Require(Math.Abs(ring.LastRawLap-7.4166667)<.00001&&Math.Abs(ridge.LastRawLap-7.4166667)<.00001,"Finish interpolation lost sub-millisecond accuracy");
        ring.Advance(Vector3.forward,Vector3.back,109,110);ridge.Advance(Vector3.forward,Vector3.back,109,110);
        Require(!ring.LapValid&&!ridge.LapValid,"Wrong-way finish crossing accepted");
        ring.Reset();ring.BeginFromGrid(200);
        ring.Advance(Vector3.zero,new Vector3(float.NaN,0,1),200,200.01);
        Require(!ring.LapValid,"Non-finite Ring/Suzuka position accepted");
        ring.Reset();ring.BeginFromGrid(300);
        ring.Advance(Vector3.zero,Vector3.forward,double.NegativeInfinity,300.01);
        Require(!ring.LapValid,"Non-finite Ring/Suzuka clock accepted");
        var legacySettings=new NeonLapRules.Settings{shortPenalty=1,longPenalty=2,severePenalty=3};
        var rules=new NeonLapRules(legacySettings);rules.Sample(Vector3.zero,0,1000,0,100,true);
        rules.Sample(Vector3.forward,1,1000,4,100.1,true);rules.Sample(Vector3.forward*5,5,1000,4,100.5,true);
        Require(rules.Penalty==3&&!rules.Invalid,"Saved legacy settings bypass the three-second sporting rule");
        Debug.Log("RACE INTEGRITY PASS: chronological swept gates; interpolated finish; reverse/nonfinite rejection; legacy penalty migration");
    }
    public static void Build()
    {
        try {Run();NeonRankedBuild.ExportAndValidate();NeonOpenWorldEditor.BuildWindowsLz4Profiled();EditorApplication.Exit(0);}
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void BuildQa()
    {
        string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        int exit=1;
        try
        {
            PlayerSettings.companyName="NeonDistrictCircuitQA";PlayerSettings.productName="Integrity-20261107";
            Require(NeonCircuitPrecisionAudit.Inspect(),"Numerical/collider audit failed");
            Run();NeonRankedBuild.ExportAndValidate();NeonRingTerrainBake.BakeMenu();NeonOpenWorldEditor.BuildWindowsLz4Profiled();exit=0;
        }
        catch(Exception error){Debug.LogException(error);}
        finally {PlayerSettings.companyName=company;PlayerSettings.productName=product;AssetDatabase.SaveAssets();}
        EditorApplication.Exit(exit);
    }
    // Can follow the shared release in the same warm editor, with isolated saves.
    public static void BuildQaCandidate()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-circuit-qa-output");
        Require(at>=0&&at+1<args.Length,"Explicit isolated circuit QA output required");
        string output=Path.GetFullPath(args[at+1]);
        string shared=Path.GetFullPath("Builds/OpenWorldWindows").TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        Require(!output.StartsWith(shared,StringComparison.OrdinalIgnoreCase),"QA must not replace the shared Windows player");
        string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        try
        {
            Require(NeonCircuitPrecisionAudit.Inspect(),"Integrated circuit geometry/collision audit failed");
            Run();NeonRankedBuild.ExportAndValidate();NeonRingTerrainBake.BakeMenu();
            PlayerSettings.companyName="NeonDistrictCircuitQA";PlayerSettings.productName="Integrity-20261107";
            NeonWindowsGraphicsPolicy.Configure();Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=output,
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4});
            Require(report.summary.result==BuildResult.Succeeded&&report.summary.totalErrors==0,"Isolated circuit QA export failed");
            Debug.Log("CIRCUIT ISOLATED QA BUILD PASS "+output);
        }
        finally {PlayerSettings.companyName=company;PlayerSettings.productName=product;AssetDatabase.SaveAssets();}
    }
    // Staged normal player: the currently running shared game is never touched.
    // Uses the ordinary save/profile identity, with QA runners opt-in only.
    public static void BuildReleaseCandidate()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-circuit-release-output");
        Require(at>=0&&at+1<args.Length,"Explicit staged release output required");
        string output=Path.GetFullPath(args[at+1]);
        string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        try
        {
            Require(NeonCircuitPrecisionAudit.Inspect(),"Release circuit geometry/collision audit failed");
            Run();NeonRankedBuild.ExportAndValidate();NeonRingTerrainBake.BakeMenu();
            PlayerSettings.companyName="DefaultCompany";PlayerSettings.productName="NeonDistrictUnity";
            NeonWindowsGraphicsPolicy.Configure();Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=output,
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4});
            Require(report.summary.result==BuildResult.Succeeded&&report.summary.totalErrors==0,"Staged normal Windows export failed");
            Debug.Log("CIRCUIT NORMAL RELEASE BUILD PASS "+output);
        }
        finally {PlayerSettings.companyName=company;PlayerSettings.productName=product;AssetDatabase.SaveAssets();}
    }
    public static void BuildQaThenRelease()
    {
        BuildQaCandidate();
        BuildReleaseCandidate();
    }
}
#endif
