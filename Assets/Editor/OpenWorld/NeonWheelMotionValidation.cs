#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

[InitializeOnLoad]
public static class NeonWheelMotionValidation
{
    const string Pending="NeonWheelMotionValidation.Pending";
    static NeonWheelMotionValidation()
    {
        EditorApplication.playModeStateChanged+=state=>
        {
            if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool(Pending,false))return;
            SessionState.SetBool(Pending,false);new UnityEngine.GameObject("Wheel motion QA").AddComponent<NeonWheelMotionProbe>();
        };
    }
    public static void Run()
    {
        NeonNitroAccelerationValidation.RunInteractive();
        if(!EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.Exit(1);return;}
        SessionState.SetBool(Pending,true);
    }
    public static void BuildQa()
    {
        string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        try
        {
            PlayerSettings.companyName="NeonDistrictPhysicsQA";PlayerSettings.productName=NeonWheelMotionProbe.Product;
            Directory.CreateDirectory("Builds/WheelValidation");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName="Builds/WheelValidation/NeonDistrictWheelQA.exe",
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.None,extraScriptingDefines=new[]{"NEON_WHEEL_VALIDATION"}});
            if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Wheel QA build failed "+report.summary.result);
            UnityEngine.Debug.Log("WHEEL QA WINDOWS BUILD PASS");
        }
        finally{PlayerSettings.companyName=company;PlayerSettings.productName=product;AssetDatabase.SaveAssets();}
    }
}
#endif
