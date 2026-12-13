#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class NeonOpticsBuild
{
    const string Evidence="Projektmaterial/Optik-Neu-20261109";
    // The rejected automatic mesh generator must never be invoked again.
    public static void Audit()=>NeonFittedOpticsBuild.Import();
    public static void BuildQa()=>Build(true);
    public static void BuildMain()=>Build(false);
    public static void ReleaseF82()
    {
        try
        {
            foreach(string run in new[]{"QA-Achsen","Reload-Achsen"})
                if(!File.ReadAllText(Evidence+"/"+run+"/Checks.txt").Contains("RESULT PASS"))throw new Exception("Missing successful native QA: "+run);
            if(!File.Exists(Evidence+"/Sichtabnahme-Achsen.txt"))throw new Exception("Missing completed screenshot review");
            var catalog=AssetDatabase.LoadAssetAtPath<NeonFittedVisualCatalog>("Assets/Resources/FittedOptics/bmw_m4_f82/Catalog.asset");
            if(catalog==null)throw new Exception("Missing fitted F82 catalogue");
            foreach(var variant in catalog.variants)
                if(variant.slot==12)throw new Exception("Rear-light upgrade has no accepted licensed LCI asset yet");
            catalog.approved=true;EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();Build(false);
        }
        catch(Exception error){UnityEngine.Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void Build(bool qa)
    {
        string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        try
        {
            Directory.CreateDirectory(Evidence);
            if(qa){PlayerSettings.companyName="NeonDistrictQA";PlayerSettings.productName="NeonOpticsQa20261109";}
            string output=qa?"Builds/OpticsQA/NeonOpticsQA.exe":"Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var options=BuildOptions.CompressWithLz4;
            if(qa&&File.Exists(output)&&Array.IndexOf(Environment.GetCommandLineArgs(),"-optics-scripts")>=0)options|=BuildOptions.BuildScriptsOnly;
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=output,target=BuildTarget.StandaloneWindows64,options=options,extraScriptingDefines=qa?new[]{"NEON_OPTICS_QA"}:Array.Empty<string>()});
            File.WriteAllText(Evidence+(qa?"/QA-Build.txt":"/Main-Build.txt"),report.summary.result+"; errors="+report.summary.totalErrors+"; "+report.summary.totalTime);
            if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Optics build failed");
            PlayerSettings.companyName=company;PlayerSettings.productName=product;AssetDatabase.SaveAssets();EditorApplication.Exit(0);
        }
        catch(Exception error){PlayerSettings.companyName=company;PlayerSettings.productName=product;UnityEngine.Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
