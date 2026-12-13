#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// One explicit native authoring run, using the ordinary producers and their
// full independent geometry guards. A failed stage stops the next producer.
public static class NeonReferenceFreshCityDetails
{
    [Serializable] sealed class PlanResult{public bool passed;public string planPath;}
    [Serializable] sealed class Stage{public string name,error;public bool passed;public double seconds;}
    [Serializable] sealed class Result
    {
        public string utc,finishedUtc,mapSha256,buildingSha256,planPath,error;
        public bool completed,passed,windowsTested=false,fpsMeasured=false;
        public List<Stage> stages=new List<Stage>();
    }
    static Result result;
    static void Need(bool b,string m){if(!b)throw new InvalidOperationException(m);}
    static void Check(string name,Action action)
    {
        var stage=new Stage{name=name};result.stages.Add(stage);var timer=System.Diagnostics.Stopwatch.StartNew();
        try{action();stage.passed=true;}catch(Exception e){stage.error=e.ToString();throw;}finally{stage.seconds=timer.Elapsed.TotalSeconds;}
    }
    public static void Run()
    {
        string output=NeonReferenceRelayoutMigration.Arg("-neon-city-details-proof");
        Need(!string.IsNullOrEmpty(output)&&!File.Exists(output),"Explicit fresh city-details proof output required");
        int code=1;result=new Result{utc=DateTime.UtcNow.ToString("o")};
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline current city authoring required");
            Check("CurrentActualUrbanGeometryCache",()=>{var p=NeonMapUrbanGeometryCacheBake.Bake();Need(p.passed&&p.publicationCompleted&&p.allDraftCellsValidated,"Full native geometry cache failed");});
            Check("FreshActualEnvelopeFrontagePlan",()=>
            {
                NeonReferenceFreshFrontages.Bake();var p=JsonUtility.FromJson<PlanResult>(File.ReadAllText("Tools/WorldExpansionDelivery20261116/Current-Frontage-Plan.json"));
                Need(p.passed&&File.Exists(p.planPath),"No fresh current-geometry frontage proposals");result.planPath=p.planPath;
            });
            Check("CurrentNativeFrontageGeometry",()=>{var p=NeonMapParcelFrontageBuilder.PrepareCandidateFrom(result.planPath);Need(p.acceptedFeatures>0&&p.plants>0,"No valid current frontage geometry");});
            Check("CurrentActualRoadFacesAndPlants",()=>{var p=NeonMapParcelFrontageValidation.Export();Need(p.actualGeometryPass&&p.sourceInputsUnchanged&&p.failures.Count==0,"Actual road-face/plant review failed");});
            Check("PublishCurrentMeasuredFrontages",()=>
            {
                NeonMapParcelFrontageBuilder.PublishGeometryReviewedBank();
                // Clear only the existing memoized mask after its freshly
                // published paving changes; no guard or exclusion is waived.
                var reset=typeof(NeonMapGrassMask).GetMethod("Reset",BindingFlags.NonPublic|BindingFlags.Static);Need(reset!=null,"Production meadow-mask invalidator missing");reset.Invoke(null,null);
            });
            Check("CurrentActualParcelProps",()=>{var p=NeonMapParcelPropsBake.Bake();Need(p!=null&&p.approvedForRuntime&&p.actualGeometryReviewed,"Current native prop generation failed");NeonMapParcelPropsBake.ValidateForBuild();});
            Check("CurrentNativeNatureAndStreetTrees",()=>{NeonMapNaturalAssetBake.Bake();NeonMapNaturalAssetValidation.ValidateForBuild();});
            var u=NeonMapUrbanLayout.Shared;result.mapSha256=u.MapSha256;result.buildingSha256=u.BuildingSha256;result.passed=true;code=0;
        }
        catch(Exception e){result.error=e.ToString();Debug.LogException(e);}
        finally{result.completed=true;result.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(result,true),new UTF8Encoding(false));if(Application.isBatchMode)EditorApplication.Exit(code);}
    }
}
#endif
