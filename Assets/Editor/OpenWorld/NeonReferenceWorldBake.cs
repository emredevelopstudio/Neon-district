#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// New-map entry points. Neither path imports the obsolete 2595 placement
// snapshot or repairs/relabels an old cached network as a new authored graph.
public static class NeonReferenceWorldBake
{
    const string RebuildMenu="Neon District/Open World/Urban und Navigation neu aufbauen";
    const string RebuildReports="Projektmaterial/Strassenausbau/ExakteKarte/Editor-Neuaufbau";
    [Serializable] sealed class Stage{public string name,error;public bool passed;public double seconds;}
    [Serializable] sealed class Proof
    {
        public string utc,mapSha256,referenceDefinitionSha256,sourceRevision,error;
        public string scope="Fresh current-reference native geometry and source export. Actual Windows driving, whole-world visual quality and FPS remain separate requirements.";
        public bool completed,passed,candidateExported,qaPending=true,freshUrbanPlanner,freshNetwork;
        public bool vehicleDrivePassed=false,fpsMeasured=false;
        public int nativeLines,parcels,buildingRecords,placedBuildings,unplacedBuildings;
        public List<Stage> stages=new List<Stage>();
    }
    [Serializable] sealed class NavigationStatus{public bool passed;public int failedSamples;}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Argument(string flag){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,flag);if(i<0||i+1>=a.Length)throw new InvalidOperationException("Required argument: "+flag);return a[i+1];}
    static Proof Begin(string expectedMapSha256)
    {
        NeonMapEditorProjectGuard.Require();if(!NeonReferenceWorldRevision.Enabled||Application.isPlaying)throw new InvalidOperationException("Current authored reference revision and offline main project required");
        string map=Hash("Assets/Resources/NeonMap/MasterPlan.txt");if(map!=expectedMapSha256)throw new InvalidOperationException("Explicit current reference map pin differs");
        return new Proof{utc=DateTime.UtcNow.ToString("o"),mapSha256=map,referenceDefinitionSha256=Hash("Assets/Resources/NeonReferenceWorld/Definition.json")};
    }
    static bool Check(Proof p,string name,Action action)
    {
        var s=new Stage{name=name};p.stages.Add(s);var watch=System.Diagnostics.Stopwatch.StartNew();
        try{action();s.passed=true;return true;}catch(Exception e){s.error=e.ToString();Debug.LogException(e);return false;}finally{s.seconds=watch.Elapsed.TotalSeconds;}
    }
    static void Save(Proof p,string output)
    {
        p.completed=true;p.passed=p.error==null&&p.stages.Count>0;foreach(var s in p.stages)p.passed&=s.passed;
        if(p.mapSha256!=null&&(Hash("Assets/Resources/NeonMap/MasterPlan.txt")!=p.mapSha256||Hash("Assets/Resources/NeonReferenceWorld/Definition.json")!=p.referenceDefinitionSha256)){p.passed=false;p.error="Authored map/revision changed during native job";}
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(p,true),new UTF8Encoding(false));
    }
    // Independent physical road test before the new city is published. It
    // builds the real production mesh/collider union; it does not approve GPS,
    // scenery or a vehicle drive and never enables the Windows activation.
    public static void RunRoadGeometry()
    {
        string output=Argument("-neon-reference-proof-output");Proof p=null;
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;int exit=1;
        try
        {
            p=Begin(Argument("-neon-reference-map-sha256"));NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;
            if(!Check(p,"ExactCurrentSourceBindings",NeonExactRoadLayoutValidation.Validate))return;
            p.nativeLines=NeonExactRoadLayout.Shared.NativeLineCount;
            Check(p,"CurrentRoadUnionAndRealColliders",NeonExactRoadWorldValidation.Validate);
        }
        catch(Exception e){if(p==null)p=new Proof{utc=DateTime.UtcNow.ToString("o")};p.error=e.ToString();Debug.LogException(e);}
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;if(p!=null){Save(p,output);exit=p.passed?0:1;}if(Application.isBatchMode)EditorApplication.Exit(exit);}
    }
    public static void RunFreshUrban()
    {
        var proof=BakeFreshUrban(Argument("-neon-reference-proof-output"),Argument("-neon-reference-map-sha256"));
        if(Application.isBatchMode)EditorApplication.Exit(proof.passed?0:1);
    }

    [MenuItem(RebuildMenu,true)]
    static bool CanRebuildUrbanAndNavigation()=>!EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(RebuildMenu)]
    static void RebuildUrbanAndNavigation()
    {
        string mapHash=Hash("Assets/Resources/NeonMap/MasterPlan.txt");
        try
        {
            EditorUtility.DisplayProgressBar("Neon District","Stadtgeometrie aufbauen und prüfen",.1f);
            var urban=BakeFreshUrban(RebuildReports+"/Urban.json",mapHash);
            if(!urban.passed) { Debug.LogError("Stadtgeometrie konnte nicht veröffentlicht werden. Bericht: "+RebuildReports+"/Urban.json"); return; }
            EditorUtility.DisplayProgressBar("Neon District","Straßen und Navigation aufbauen und prüfen",.5f);
            var navigation=BakeRoadsNavigation(RebuildReports+"/RoadsNavigation.json",mapHash);
            if(navigation.candidateExported)
                Debug.Log("Navigationscache als QA_PENDING exportiert. Bericht: "+RebuildReports+"/RoadsNavigation.json");
            else
                Debug.LogError("Navigationscache konnte nicht veröffentlicht werden. Bericht: "+RebuildReports+"/RoadsNavigation.json");
        }
        finally { EditorUtility.ClearProgressBar(); }
    }

    static Proof BakeFreshUrban(string output,string mapHash)
    {
        Proof p=null;bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce,fresh=NeonMapUrbanLayout.ForceFreshOfflinePreparation;
        try
        {
            p=Begin(mapHash);NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonMapUrbanLayout.ForceFreshOfflinePreparation=true;NeonMapUrbanLayout.ResetForImportedBank();
            if(!Check(p,"ExactCurrentSourceBindings",NeonExactRoadLayoutValidation.Validate))return p;
            if(!Check(p,"FreshCurrentUrbanPlanner",()=>
            {
                NeonMapUrbanLayout.Prepare();var u=NeonMapUrbanLayout.Shared;
                if(u.RestoredFromReviewedBake||u.RestoredFromUnreviewedEditorSnapshot||u.MapSha256!=p.mapSha256)throw new InvalidOperationException("A stale placement snapshot was used instead of the new source planner");
                p.freshUrbanPlanner=true;p.nativeLines=u.NativeLines;p.parcels=u.Parcels.Count;p.buildingRecords=u.Buildings.Count;
                foreach(var b in u.Buildings){if(b.Placed)p.placedBuildings++;else p.unplacedBuildings++;}
                if(p.placedBuildings<=0)throw new InvalidOperationException("Current new-reference planner produced no physical buildings");
            }))return p;
            bool parcel=Check(p,"CurrentUrbanParcelGeometry",()=>{if(!NeonMapUrbanLayoutValidation.Export().sourceAndParcelPass)throw new InvalidOperationException("New-reference parcel proof failed");});
            // BuildChunk applies facade materials through the production path.
            // Bake that bank against this very same fresh layout before any
            // world mesh audit; a C1 facade bank cannot describe new parcels.
            bool facade=parcel&&Check(p,"CurrentFreshLayoutFacadeBank",()=>
            {
                var r=NeonMapFacadeBake.Bake();
                if(!r.reviewedForGeometryBinding||!r.geometryAndLodsUnchanged||!r.sourceAssetsUnchanged||r.failures.Count!=0)throw new InvalidOperationException("Current fresh-layout facade binding/geometry proof failed");
                var u=NeonMapUrbanLayout.Shared;
                if(r.mapSha256!=p.mapSha256||r.buildingSha256!=u.BuildingSha256||r.sourceBankSha256!=u.ExternalBankSha256)throw new InvalidOperationException("Facade bank was not baked for the exact new current layout/source palette");
            });
            bool geometry=facade&&Check(p,"CurrentActualUrbanMeshesColliders",()=>{if(!NeonMapUrbanGeometryValidation.Export().actualMeshColliderPass)throw new InvalidOperationException("New-reference actual mesh/collider proof failed");});
            bool physical=geometry&&Check(p,"CurrentActualBodyPairsTerrainPoi",()=>
            {
                var r=NeonReferenceUrbanPhysicalValidation.Export();
                if(!r.passed||!r.completed||!r.sourceInputsUnchanged||r.bodies!=p.placedBuildings)throw new InvalidOperationException("Fresh all-body oriented solids/native terrain/POI physical guard failed");
            });
            if(parcel&&facade&&geometry&&physical)Check(p,"PublishCurrentCompletePlacement",NeonMapUrbanBakeBuilder.PublishFromCurrentReview);
        }
        catch(Exception e){if(p==null)p=new Proof{utc=DateTime.UtcNow.ToString("o")};p.error=e.ToString();Debug.LogException(e);}
        finally
        {
            NeonMapUrbanLayout.ForceFreshOfflinePreparation=fresh;NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;
            if(p!=null)Save(p,output);
        }
        return p;
    }
    public static void RunRoadsNavigation()
    {
        var proof=BakeRoadsNavigation(Argument("-neon-reference-proof-output"),Argument("-neon-reference-map-sha256"));
        if(Application.isBatchMode)EditorApplication.Exit(proof.passed?0:1);
    }

    static Proof BakeRoadsNavigation(string output,string mapHash)
    {
        Proof p=null;bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try
        {
            p=Begin(mapHash);NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;
            if(!Check(p,"ExactCurrentSourceBindings",NeonExactRoadLayoutValidation.Validate))return p;
            if(!Check(p,"CurrentReviewedUrbanInputs",NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild))return p;
            var urban=NeonMapUrbanLayout.Shared;p.nativeLines=urban.NativeLines;p.parcels=urban.Parcels.Count;p.buildingRecords=urban.Buildings.Count;foreach(var b in urban.Buildings){if(b.Placed)p.placedBuildings++;else p.unplacedBuildings++;}
            Check(p,"CurrentNativeTerrain",NeonExactMapTerrainValidation.Validate);
            Check(p,"CurrentNativePedestrianBank",NeonMapPedestrianBakeBuilder.PrepareValidateAndPublish);
            Check(p,"CurrentStreetLightingGeometry",()=>{if(!NeonMapStreetLightingReview.Export().placementAndAssetGeometryPass)throw new InvalidOperationException("Current actual street-light placement/source geometry failed");});
            Check(p,"CurrentRoadUnionAndRealColliders",NeonExactRoadWorldValidation.Validate);
            Check(p,"CurrentRoadEdgeStructures",NeonExactRoadEdgeSupportValidation.Validate);
            Check(p,"CurrentRoadHeightControls",NeonExactRoadProfileBaker.ExportControl);
            Check(p,"PreservedPoiActualGeometry",()=>
            {
                NeonExactRemainingBodiesAudit.Export();var status=JsonUtility.FromJson<NeonExactRemainingBodiesAudit.Report>(File.ReadAllText("Projektmaterial/Strassenausbau/ExakteKarte/Gebaeude/WeitereBaukoerper/Destinations-Regionalfrontagen-Istgeometrie.json"));
                if(!status.completeStaticGeometryPass)throw new InvalidOperationException("Actual preserved POI geometry conflicts with authored streets");
            });
            bool producedFresh=Check(p,"FreshCurrentNetworkAndActualAsphalt",()=>{NeonExactNavigationValidation.Validate();p.freshNetwork=true;});
            if(producedFresh)
            {
                Check(p,"CurrentDirectedNavigation",()=>
                {
                    var n=JsonUtility.FromJson<NavigationStatus>(File.ReadAllText("Projektmaterial/Strassenausbau/ExakteKarte/Navigation/GPS-KI-Echte-Strassen-Pruefung.json"));
                    if(n==null||!n.passed)throw new InvalidOperationException("Current authored network retains measured navigation findings; see complete fresh report");
                });
                Check(p,"ExportHonestCurrentTestCandidate",()=>
                {
                    var preview=AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactPreviewPath);
                    if(preview==null||preview.sourceRevision!=NeonExactNavigationBakeTool.CreateInputManifest().sourceRevision)throw new InvalidOperationException("No complete fresh current-source graph capture exists");
                    var network=NeonEuropeanRoadNetwork.RestoreExactBake(preview);
                    var exported=NeonExactNavigationBakeTool.ExportCandidateForWindows(network,new[]{
                        "Projektmaterial/Strassenausbau/ExakteKarte/Hoehenanalyse/NeueKarte-Terrain-Pruefung.json",
                        "Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Bauflaechen-Pruefung.json",
                        "Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Ist-Mesh-Pruefung.json",
                        "Projektmaterial/Strassenausbau/ExakteKarte/Navigation/GPS-KI-Echte-Strassen-Pruefung.json",
                        "Projektmaterial/Strassenausbau/ExakteKarte/Navigation/Current-Reference-Fresh-Network-Certification.json"});
                    var m=new NeonExactRoadActivation.Manifest{nativeLines=NeonExactRoadLayout.Shared.NativeLineCount,additionLines=0,sourceRevision=exported.sourceRevision,navigationInputsSha256=exported.navigationInputsSha256,mapSha256=p.mapSha256,parserSha256=NeonExactRoadLayout.Shared.SourceParserSha256,bindingSha256=Hash("Assets/Resources/NeonMap/ExactRoadBindings.json"),terrainGeometryHash=NeonExactMapTerrain.SourceGeometryHash,urbanGeometryHash=urban.GeometrySha256,buildingGeometryHash=urban.BuildingSha256};
                    foreach(var s in p.stages){if(s.name=="CurrentRoadUnionAndRealColliders")m.nativeGeometryReviewed=s.passed;if(s.name=="CurrentNativeTerrain")m.terrainReviewed=s.passed;}
                    m.urbanGeometryReviewed=true;const string path="Assets/Resources/NeonMap/ExactRoadAcceptance.json";File.WriteAllText(path,JsonUtility.ToJson(m,true),new UTF8Encoding(false));AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);AssetDatabase.SaveAssets();p.sourceRevision=exported.sourceRevision;p.candidateExported=true;
                });
            }
        }
        catch(Exception e){if(p==null)p=new Proof{utc=DateTime.UtcNow.ToString("o")};p.error=e.ToString();Debug.LogException(e);}
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;if(p!=null)Save(p,output);}
        return p;
    }
}
#endif
