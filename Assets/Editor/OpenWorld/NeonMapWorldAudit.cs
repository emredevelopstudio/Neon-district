#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// The fresh map world has its own checks. Legacy reconciliation reports are
// historical evidence and cannot approve this different generated world.
public static class NeonMapWorldAudit
{
    [Serializable] sealed class Stage{public string name,error;public bool passed;public double seconds;}
    [Serializable] sealed class NavigationStatus{public bool passed;}
    [Serializable] sealed class Audit{public string utc,mapSha256;public bool completed,passed,qaPending=true;public List<Stage> stages=new List<Stage>();}
    const string AuditPath="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Gesamtpruefung.json";
    public static void RunTerrain()
    {
        bool force=NeonExactRoadWorld.AuditForce;
        try{NeonExactRoadWorld.AuditForce=true;NeonExactMapTerrainValidation.Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
        finally{NeonExactRoadWorld.AuditForce=force;}
    }
    public static void RunGeometry()
    {
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;bool failed=false;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            void Check(Action work){try{work();}catch(Exception e){Debug.LogException(e);failed=true;}}
            Check(NeonExactMapTerrainValidation.Validate);
            Check(()=>
            {
                NeonExactRemainingBodiesAudit.Export();
                var status=JsonUtility.FromJson<NeonExactRemainingBodiesAudit.Report>(File.ReadAllText("Projektmaterial/Strassenausbau/ExakteKarte/Gebaeude/WeitereBaukoerper/Destinations-Regionalfrontagen-Istgeometrie.json"));
                if(!status.completeStaticGeometryPass)throw new InvalidOperationException("Destination body correction still has measured conflicts");
            });
            Check(NeonMapUrbanBakeBuilder.PrepareReviewAndPublish);
        }
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
        if(Application.isBatchMode)EditorApplication.Exit(failed?1:0);
    }
    public static void RunUrbanCache()
    {
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            NeonMapUrbanLayout.Prepare();NeonMapUrbanBakeBuilder.PublishFromCurrentReview();
            if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
    }
    [Serializable] sealed class NavigationRebindProof
    {
        public string utc,previousAuditSha256,mapSha256,sourceRevision,error;
        public bool candidateExported,currentUrbanSourceAndEvidenceValidated,staticGeometryReused,navigationAccepted,qaPending=true;
        public string scope="Editor-only dependency rebind after nonspatial Editor changes. Original reviewed urban document is never republished; all current urban producer/evidence guards remain mandatory. Fresh actual cached-navigation collider/GPS validation and candidate export, with unresolved source-map navigation findings retained. No vehicle, visual, FPS or whole-world approval.";
    }
    public static void RunNavigationRebind()
    {
        bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        var proof=new NavigationRebindProof{utc=DateTime.UtcNow.ToString("o")};int exit=0;
        try
        {
            NeonMapEditorProjectGuard.Require();
            if(Application.isPlaying)throw new InvalidOperationException("Offline navigation rebind only");
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            if(!File.Exists(AuditPath))throw new InvalidOperationException("Complete prior native-world audit required");
            var audit=JsonUtility.FromJson<Audit>(File.ReadAllText(AuditPath));
            proof.mapSha256=Hash("Assets/Resources/NeonMap/MasterPlan.txt");proof.previousAuditSha256=Hash(AuditPath);
            if(audit==null||!audit.completed||audit.mapSha256!=proof.mapSha256)throw new InvalidOperationException("Prior native geometry audit does not describe this map");
            foreach(var stage in audit.stages)if(!stage.passed&&stage.name!="Navigation")throw new InvalidOperationException("Unresolved native geometry stage: "+stage.name);
            foreach(string name in new[]{"UrbanLayout","UrbanGeometry","UrbanOfflineBake","NativePedestrianBank","NeonExactRoadWorldValidation.Validate","RoadEdgeStructures","DestinationsGeometry","NeonExactMapTerrainValidation.Validate"})
            {
                int count=0;foreach(var stage in audit.stages)if(stage.name==name&&stage.passed)count++;
                if(count!=1)throw new InvalidOperationException("Matching complete native stage required: "+name);
            }
            // The strict current producer and exact parcel/mesh evidence checks
            // prevent this path after any runtime geometry/producer change.
            NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();
            proof.currentUrbanSourceAndEvidenceValidated=true;
            NeonExactNavigationValidation.ValidateCachedCandidate();
            var status=JsonUtility.FromJson<NavigationStatus>(File.ReadAllText("Projektmaterial/Strassenausbau/ExakteKarte/Navigation/GPS-KI-Echte-Strassen-Pruefung.json"));
            proof.navigationAccepted=status!=null&&status.passed;
            PublishCandidate(audit);
            proof.sourceRevision=NeonExactNavigationBakeTool.CreateInputManifest().sourceRevision;
            proof.staticGeometryReused=proof.candidateExported=true;
            Debug.Log("MAP WORLD NAVIGATION DEPENDENCY REBIND EXPORTED; navigationAccepted="+proof.navigationAccepted+"; QA_PENDING, no driving/FPS approval");
        }
        catch(Exception e){proof.error=e.ToString();Debug.LogException(e);exit=1;}
        finally
        {
            NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;
            const string folder="Projektmaterial/Strassenausbau/ExakteKarte/Navigation/EditorDependencyRebind";Directory.CreateDirectory(folder);
            File.WriteAllText(folder+"/Latest-Rebind.json",JsonUtility.ToJson(proof,true),new System.Text.UTF8Encoding(false));
        }
        if(Application.isBatchMode)EditorApplication.Exit(exit);
    }
    public static void Run()
    {
        bool failed=false,road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        var audit=new Audit{utc=DateTime.UtcNow.ToString("o"),mapSha256=Hash("Assets/Resources/NeonMap/MasterPlan.txt")};Directory.CreateDirectory(Path.GetDirectoryName(AuditPath));
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            NeonExactRoadLayoutValidation.Validate();
            void Check(Action work,string label=null)
            {
                var stage=new Stage{name=label??work.Method.DeclaringType.Name+"."+work.Method.Name};var timer=System.Diagnostics.Stopwatch.StartNew();audit.stages.Add(stage);
                try{work();stage.passed=true;}catch(Exception e){Debug.LogException(e);stage.error=e.ToString();failed=true;}
                finally{stage.seconds=timer.Elapsed.TotalSeconds;File.WriteAllText(AuditPath,JsonUtility.ToJson(audit,true));}
            }
            Check(()=>
            {
                if(Resources.Load<NeonMapExternalBuildingBank>(NeonMapExternalBuildingBank.ResourcePath)==null)NeonMapExternalAssetBuilder.PrepareAndValidate();
                else NeonMapExternalAssetBuilder.ValidateBank();
                NeonMapUrbanLayout.ResetForImportedBank();
                string snapshot=Argument("-neon-map-import-placement");
                if(snapshot!=null)NeonMapUrbanLayout.ImportPinnedEditorPlacementSnapshot(snapshot,Argument("-neon-map-import-file-sha"),Argument("-neon-map-import-payload-sha"),2595);
            },"External assets and pinned placement data");
            Check(()=>
            {
                if(UnityEditor.AssetDatabase.LoadMainAssetAtPath("Assets/Resources/NeonMap/StreetLampBank.asset")==null)NeonMapStreetLightingReview.PublishGeometryReviewedBank();
                else if(!NeonMapStreetLightingReview.Export().placementAndAssetGeometryPass)throw new InvalidOperationException("Native street lighting geometry failed");
            });
            Check(NeonExactMapTerrainValidation.Validate);
            Check(()=>{if(!NeonMapUrbanLayoutValidation.Export().sourceAndParcelPass)throw new InvalidOperationException("Native urban parcel audit failed; see actual report");},"UrbanLayout");
            Check(()=>
            {
                if(ArgumentPresent("-neon-map-reuse-urban-review"))NeonMapUrbanBakeBuilder.PublishFromCurrentReview();
                else if(!NeonMapUrbanGeometryValidation.Export().actualMeshColliderPass)throw new InvalidOperationException("Native urban mesh/collider audit failed; see actual report");
            },"UrbanGeometry");
            Check(NeonMapUrbanBakeBuilder.PublishFromCurrentReview,"UrbanOfflineBake");
            Check(NeonMapPedestrianBakeBuilder.PrepareValidateAndPublish,"NativePedestrianBank");
            Check(NeonExactRoadWorldValidation.Validate);
            Check(NeonExactRoadEdgeSupportValidation.Validate,"RoadEdgeStructures");
            Check(NeonExactRoadProfileBaker.ExportControl);
            Check(()=>
            {
                NeonExactRemainingBodiesAudit.Export();
                var status=JsonUtility.FromJson<NeonExactRemainingBodiesAudit.Report>(File.ReadAllText("Projektmaterial/Strassenausbau/ExakteKarte/Gebaeude/WeitereBaukoerper/Destinations-Regionalfrontagen-Istgeometrie.json"));
                if(!status.completeStaticGeometryPass)throw new InvalidOperationException("Actual destination geometry has remaining conflicts; see report");
            },"DestinationsGeometry");
            Check(()=>
            {
                string seed=Argument("-neon-map-nav-seed");
                if(seed!=null)NeonExactNavigationValidation.ValidateCachedCandidateFrom(seed,Argument("-neon-map-nav-digest"));
                else if(File.Exists("Assets/Resources/NeonMap/ExactNavigationBake.asset"))NeonExactNavigationValidation.ValidateCachedCandidate();
                else NeonExactNavigationValidation.Validate();
                var status=JsonUtility.FromJson<NavigationStatus>(File.ReadAllText("Projektmaterial/Strassenausbau/ExakteKarte/Navigation/GPS-KI-Echte-Strassen-Pruefung.json"));
                if(!status.passed)throw new InvalidOperationException("Actual navigation has unresolved measured issues; candidate remains QA_PENDING");
            },"Navigation");
            Check(()=>PublishCandidate(audit));
            // Individual reports contain their measured PASS/FAIL. Completing
            // this inventory does not assert a vehicle drive, Windows or FPS.
        }
        catch(Exception e){Debug.LogException(e);failed=true;}
        finally{audit.completed=true;audit.passed=!failed;File.WriteAllText(AuditPath,JsonUtility.ToJson(audit,true));NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
        if(Application.isBatchMode)EditorApplication.Exit(failed?1:0);
    }
    static void PublishCandidate(Audit audit)
    {
        var preview=AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactPreviewPath);
        if(preview==null||preview.sourceRevision!=NeonExactNavigationBakeTool.CreateInputManifest().sourceRevision)throw new InvalidOperationException("No current actual measured navigation snapshot to export");
        var network=NeonEuropeanRoadNetwork.RestoreExactBake(preview);
        var exported=NeonExactNavigationBakeTool.ExportCandidateForWindows(network,new[]{
            "Projektmaterial/Strassenausbau/ExakteKarte/Hoehenanalyse/NeueKarte-Terrain-Pruefung.json",
            "Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Bauflaechen-Pruefung.json",
            "Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Ist-Mesh-Pruefung.json",
            "Projektmaterial/Strassenausbau/ExakteKarte/Navigation/GPS-KI-Echte-Strassen-Pruefung.json"});
        var urban=NeonMapUrbanLayout.Shared;
        var manifest=new NeonExactRoadActivation.Manifest{sourceRevision=exported.sourceRevision,navigationInputsSha256=exported.navigationInputsSha256,mapSha256=audit.mapSha256,
            parserSha256=NeonExactRoadLayout.Shared.SourceParserSha256,bindingSha256=Hash("Assets/Resources/NeonMap/ExactRoadBindings.json"),terrainGeometryHash=NeonExactMapTerrain.SourceGeometryHash,urbanGeometryHash=urban.GeometrySha256,buildingGeometryHash=urban.BuildingSha256};
        foreach(var stage in audit.stages)
        {
            if(stage.name=="NeonExactRoadWorldValidation.Validate")manifest.nativeGeometryReviewed=stage.passed;
            if(stage.name=="NeonExactMapTerrainValidation.Validate")manifest.terrainReviewed=stage.passed;
            if(stage.name=="UrbanGeometry")manifest.urbanGeometryReviewed=stage.passed;
        }
        const string path="Assets/Resources/NeonMap/ExactRoadAcceptance.json";File.WriteAllText(path,JsonUtility.ToJson(manifest,true));AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);AssetDatabase.SaveAssets();
        Debug.Log("MAP WORLD PINNED CANDIDATE EXPORTED source="+exported.sourceRevision+"; QA_PENDING, no driving/FPS acceptance");
    }
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static bool ArgumentPresent(string flag)=>Array.IndexOf(Environment.GetCommandLineArgs(),flag)>=0;
    static string Argument(string flag){var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,flag);return at>=0&&at+1<args.Length?args[at+1]:null;}
}
#endif
