#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Completes the genuinely failed nature stage without replaying the six
// already published and independently measured geometry stages. The failed
// original receipt is retained and linked; it is never relabelled a pass.
public static class NeonReferenceNatureCompletion
{
    [Serializable] sealed class Stage{public string name,error;public bool passed;public double seconds;}
    [Serializable] sealed class Prior{public bool completed,passed;public string error;public Stage[] stages;}
    [Serializable] sealed class Result
    {
        public string utc,finishedUtc,priorDetails,priorDetailsSha256,sourceSha256,mapSha256,buildingSha256,error;
        public bool completed,passed,retainedOriginalFailure=true,windowsTested=false,fpsMeasured=false;
        public string scope="Current published geometry-cache/frontage/props bindings revalidated; original six measured details stages retained by exact original failed receipt. Only nature is regenerated after genuine current UV/source reinspection. No old failure rewritten and no Windows/FPS acceptance.";
        public List<Stage> stages=new List<Stage>();
    }
    static string Hash(string p){using(var s=File.OpenRead(p))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
    static void Need(bool b,string s){if(!b)throw new InvalidOperationException(s);}
    static string Arg(string n){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,n);Need(i>=0&&i+1<a.Length,"Explicit argument required: "+n);return a[i+1];}
    static void Check(Result r,string name,Action action)
    {
        var s=new Stage{name=name};r.stages.Add(s);var w=System.Diagnostics.Stopwatch.StartNew();
        try{action();s.passed=true;}catch(Exception e){s.error=e.ToString();throw;}finally{s.seconds=w.Elapsed.TotalSeconds;}
    }
    public static void Run()
    {
        string output=Arg("-neon-city-details-proof");Need(!File.Exists(output),"Fresh nature-completion output required");
        var r=new Result{utc=DateTime.UtcNow.ToString("o"),priorDetails=Arg("-neon-city-prior-details"),sourceSha256=Hash("Assets/Editor/WorldExpansionDelivery20261116/NeonReferenceNatureCompletion.cs")};int exit=1;
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline actual main world required");
            r.priorDetailsSha256=Hash(r.priorDetails);Need(r.priorDetailsSha256==Arg("-neon-city-prior-details-sha256"),"Exact original partial details receipt required");
            var old=JsonUtility.FromJson<Prior>(File.ReadAllText(r.priorDetails));
            string[] names={"CurrentActualUrbanGeometryCache","FreshActualEnvelopeFrontagePlan","CurrentNativeFrontageGeometry","CurrentActualRoadFacesAndPlants","PublishCurrentMeasuredFrontages","CurrentActualParcelProps","CurrentNativeNatureAndStreetTrees"};
            Need(old!=null&&old.completed&&!old.passed&&old.stages!=null&&old.stages.Length==7&&old.error.Contains("GrassWind.shader"),"Expected actual UV-shader nature failure, not another failed operation");
            for(int i=0;i<7;i++)Need(old.stages[i].name==names[i]&&old.stages[i].passed==(i<6),"Original native stage history differs");
            Check(r,"CurrentFreshUrbanAndPhysicalInputs",NeonReferenceRelayoutMigration.RequireFreshUrban);
            var u=NeonMapUrbanLayout.Shared;r.mapSha256=u.MapSha256;r.buildingSha256=u.BuildingSha256;
            Check(r,"CurrentGeometryCache",NeonMapUrbanGeometryCacheBake.ValidateForBuild);
            Check(r,"CurrentPublishedFrontages",()=>
            {
                var b=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
                Need(b!=null&&b.approvedForRuntime&&b.featureCount>0&&b.plantCount>0&&b.geometrySha256==NeonMapParcelFrontageBuilder.GeometryHash(b),"Published actual frontage content changed");
                string producers=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrain);
                Need(b.mapSha256==u.MapSha256&&b.parcelGeometrySha256==u.GeometrySha256&&b.buildingSha256==u.BuildingSha256&&b.externalBankSha256==u.ExternalBankSha256&&b.profileHash==NeonExactRoadProfiles.CurrentProfileHash&&b.terrainGeometrySha256==NeonExactMapTerrain.SourceGeometryHash&&b.urbanProducerPinsSha256==producers&&b.terrainProducerSha256==terrain&&NeonMapParcelFrontageBank.MatchesVisualGeometry(b,NeonMapBuildingVariants.SelectedGeometryHash),"Current frontage world/source binding differs");
            });
            Check(r,"CurrentPublishedParcelProps",()=>{NeonMapParcelPropsBake.ValidateForBuild();NeonReferenceRelayoutMigration.ValidateActive("props");});
            Check(r,"CurrentNativeReinspectedForestUV",NeonForestSourceUvRepair.ValidateForSourceBinding);
            Check(r,"RegenerateCurrentNatureAndStreetTrees",()=>{NeonMapNaturalAssetBake.Bake();NeonMapNaturalAssetValidation.ValidateForBuild();});
            Need(Hash(r.priorDetails)==r.priorDetailsSha256,"Original failed receipt changed during completion");r.passed=true;exit=0;
        }
        catch(Exception e){r.error=e.ToString();Debug.LogException(e);}
        finally{r.completed=true;r.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(r,true),new UTF8Encoding(false));if(Application.isBatchMode)EditorApplication.Exit(exit);}
    }
}
#endif
