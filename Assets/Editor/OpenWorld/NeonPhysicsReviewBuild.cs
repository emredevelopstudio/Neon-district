#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class NeonPhysicsReviewBuild
{
    // Separate review output lets an existing shared player finish undisturbed.
    public static void Run() => Build("Builds/PhysicsReviewWindows/NeonDistrictOpenWorld.exe");
    public static void RunRoutes() => Build("Builds/PhysicsReviewRouteWindows/NeonDistrictOpenWorld.exe");
    public static void RunTrackLimit()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        Build("Builds/PhysicsRwdReviewWindows/NeonDistrictOpenWorld.exe");
    }
    public static void RunTrackCorrectionMain()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        NeonOpenWorldEditor.BuildWindowsLz4();
    }
    public static void RunTrackCorrection()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        Build("Builds/PhysicsTrackReviewWindows/NeonDistrictOpenWorld.exe");
    }
    public static void RunTrackBrakeSteering()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        Build("Builds/PhysicsTrackBrakeReviewWindows/NeonDistrictOpenWorld.exe");
    }
    public static void RunTrackBrakeSteeringFinal()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        Build("Builds/PhysicsTrackBrakeFinalWindows/NeonDistrictOpenWorld.exe");
    }
    public static void RunRwd()
    {
        NeonPowerCurveAudit.Run();
        Build("Builds/PhysicsRwdReviewWindows/NeonDistrictOpenWorld.exe");
    }
    public static void RunHighDriftBaseline()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        Build("Builds/PhysicsHighDriftBaselineWindows/NeonDistrictOpenWorld.exe");
    }
    public static void RunHighDriftCandidate()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        Build("Builds/PhysicsHighDriftCandidateWindows/NeonDistrictOpenWorld.exe");
    }
    public static void RunHighDriftBaseline2()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        Build("Builds/PhysicsHighDriftBaseline2Windows/NeonDistrictOpenWorld.exe");
    }
    public static void RunHighDriftFinal()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        string[] args=Environment.GetCommandLineArgs();
        int at=Array.IndexOf(args,"-neon-drift-build-id");
        string suffix=at>=0 && at+1<args.Length?args[at+1]:"";
        if(suffix!="" && (!int.TryParse(suffix,out int number) || number<2 || number>9))throw new ArgumentException("Invalid drift build id");
        Build("Builds/PhysicsHighDriftFinal"+suffix+"Windows/NeonDistrictOpenWorld.exe");
    }
    public static void RunPerformance()
    {
        NeonPowerCurveAudit.Run();
        Run();
    }
    public static void RunContinuation()
    {
        UnityEngine.Physics.simulationMode=UnityEngine.SimulationMode.FixedUpdate;
        string[] args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-response-build-id");
        string variant=at>=0 && at+1<args.Length?args[at+1]:"C1";
        if(variant!="C1" && variant!="C2" && variant!="C3" && variant!="C4" && variant!="C5")throw new ArgumentException("Invalid continuation build id");
        Build("Builds/PhysicsContinuation"+variant+"Windows/NeonDistrictOpenWorld.exe");
    }
    static void Build(string output)
    {
        string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        try {
            if (NeonTyreEffects.FrictionResponse(1.6f,0f,10f,0f,0f,true,false,0f)<=0f ||
                NeonTyreEffects.FrictionResponse(.1f,.1f,.2f,.1f,5f,true,false,500f)>0f ||
                NeonTyreEffects.FrictionResponse(1.6f,0f,0f,0f,0f,true,false,0f)>0f ||
                NeonTyreEffects.FrictionResponse(1.6f,0f,10f,0f,0f,false,false,0f)>0f)
                throw new InvalidOperationException("Tyre response: real scrub must survive torque cuts; idle, gentle rolling and unpowered free wheels must stay quiet.");
            PlayerSettings.companyName=NeonHandlingRoadReviewRunner.WindowsCompany;
            PlayerSettings.productName=NeonHandlingRoadReviewRunner.WindowsProduct;
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=output,
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4,
                extraScriptingDefines=new[]{"NEON_ROAD_REVIEW_QA"}
            });
            if(result.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Physics review build: "+result.summary.result);
        }finally {PlayerSettings.companyName=company;PlayerSettings.productName=product;}
    }
}
#endif
