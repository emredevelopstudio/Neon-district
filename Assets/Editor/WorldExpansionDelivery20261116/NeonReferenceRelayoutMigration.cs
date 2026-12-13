#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// A full-city architecture replacement is a different authoring operation
// from the original appearance-only repairs. It must name the successful,
// freshly measured and already published urban world explicitly.
public static class NeonReferenceRelayoutMigration
{
    public const string SourcePath="Assets/Editor/WorldExpansionDelivery20261116/NeonReferenceRelayoutMigration.cs";
    const string Root="Tools/WorldExpansionDelivery20261116";
    const string NativeFolder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";
    [Serializable] sealed class Stage{public string name;public bool passed;}
    [Serializable] sealed class FreshProof{public bool completed,passed,freshUrbanPlanner;public string mapSha256;public int placedBuildings;public Stage[] stages;}
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class Receipt
    {
        public string utc,kind,reason="Explicit full modern-city relayout after successful fresh current source/parcel/mesh/solid/terrain audits; not an appearance-only repair",previousMapSha256,previousBuildingSha256,currentMapSha256,currentBuildingSha256,currentParcelSha256,currentBankSha256,proofPath,proofSha256,helperSha256,archiveFolder;
        public bool authorizedRelayout,completed,passed,previousPlacementPosesPreserved=false,windowsTested=false,fpsMeasured=false;
        public List<Pin> archivedFiles=new List<Pin>(),previousDependencies=new List<Pin>();
    }
    static void Need(bool b,string s){if(!b)throw new InvalidOperationException(s);}
    public static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    public static string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
    public static void RequireFreshUrban()
    {
        Need(!Application.isPlaying&&NeonReferenceWorldRevision.Enabled,"Offline current-reference relayout only");
        string proofPath=Arg("-neon-city-relayout-proof"),expected=Arg("-neon-city-relayout-proof-sha256");
        Need(!string.IsNullOrEmpty(proofPath)&&File.Exists(proofPath)&&Hash(proofPath)==expected,"Explicit actual fresh-urban proof and exact SHA256 required");
        var p=JsonUtility.FromJson<FreshProof>(File.ReadAllText(proofPath));var u=NeonMapUrbanLayout.Shared;
        Need(p!=null&&p.completed&&p.passed&&p.freshUrbanPlanner&&p.mapSha256==u.MapSha256&&p.placedBuildings==u.Buildings.Count(b=>b.Placed),"Fresh urban operation did not complete successfully for this exact world");
        var required=new[]{"ExactCurrentSourceBindings","FreshCurrentUrbanPlanner","CurrentUrbanParcelGeometry","CurrentFreshLayoutFacadeBank","CurrentActualUrbanMeshesColliders","CurrentActualBodyPairsTerrainPoi","PublishCurrentCompletePlacement"};
        Need(p.stages!=null&&required.All(name=>p.stages.Count(s=>s.name==name&&s.passed)==1)&&p.stages.All(s=>s.passed),"Complete actual source/parcel/mesh/solid publication stages required");
        NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();NeonReferenceUrbanPhysicalValidation.ValidateForBuild();NeonMapUrbanGeometryCacheBake.ValidateForBuild();
        Need(u.RestoredFromReviewedBake&&NeonMapExternalBuildingBank.Load().Entries.Length>=17,"Current complete published expanded world required");
        var parcel=JsonUtility.FromJson<NeonMapUrbanLayoutValidation.Report>(File.ReadAllText(NativeFolder+"/Karten-Neubau-Bauflaechen-Pruefung.json"));
        var mesh=JsonUtility.FromJson<NeonMapUrbanGeometryValidation.Report>(File.ReadAllText(NativeFolder+"/Karten-Neubau-Ist-Mesh-Pruefung.json"));
        Need(parcel.sourceAndParcelPass&&parcel.failures.Count==0&&parcel.mapShaBefore==u.MapSha256&&parcel.mapShaAfter==u.MapSha256&&parcel.geometrySha256==u.GeometrySha256&&parcel.externalBankSha256==u.ExternalBankSha256,"Current actual parcel proof differs");
        Need(mesh.actualMeshColliderPass&&mesh.failures.Count==0&&mesh.obstructionPairs==0&&mesh.unsupportedColliders==0&&mesh.bodyColliders==p.placedBuildings&&mesh.buildingSha256==u.BuildingSha256&&mesh.parcelSha256==u.GeometrySha256&&mesh.mapShaBefore==u.MapSha256&&mesh.mapShaAfter==u.MapSha256,"Current actual source mesh/road clearance proof differs");
    }
    public static Receipt Begin(string kind,UnityEngine.Object previous,string previousMap,string previousBuilding,bool changed)
    {
        if(!changed||string.IsNullOrEmpty(Arg("-neon-city-relayout-proof")))return null;
        RequireFreshUrban();var u=NeonMapUrbanLayout.Shared;
        Need(previous!=null&&previousBuilding!=u.BuildingSha256,"Relayout cannot authorize an unchanged architecture repair");
        string original=AssetDatabase.GetAssetPath(previous);Need(File.Exists(original),"Actual previous bank asset missing");
        var r=new Receipt{utc=DateTime.UtcNow.ToString("o"),kind=kind,previousMapSha256=previousMap,previousBuildingSha256=previousBuilding,currentMapSha256=u.MapSha256,currentBuildingSha256=u.BuildingSha256,currentParcelSha256=u.GeometrySha256,currentBankSha256=u.ExternalBankSha256,proofPath=Arg("-neon-city-relayout-proof"),helperSha256=Hash(SourcePath),authorizedRelayout=true};
        r.proofSha256=Hash(r.proofPath);r.archiveFolder=Root+"/PreviousBanks/"+kind+"-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8);Directory.CreateDirectory(r.archiveFolder);
        void Copy(string source,string name){if(!File.Exists(source))return;string dest=r.archiveFolder+"/"+name;File.Copy(source,dest,false);Need(Hash(source)==Hash(dest),"Previous bank archive differs");r.archivedFiles.Add(new Pin{path=dest,sha256=Hash(dest)});}
        Copy(original,"Original-Bank.asset.txt");Copy(original+".meta","Original-Bank.meta.txt");Copy(r.proofPath,"FreshUrban-Proof.json");
        if(kind=="nature")Copy("Assets/Resources/NeonMapNaturalAssets/SourceInputs.json","Original-SourceInputs.json");
        foreach(string dependency in AssetDatabase.GetDependencies(original,true).OrderBy(p=>p,StringComparer.Ordinal))if(File.Exists(dependency))r.previousDependencies.Add(new Pin{path=dependency,sha256=Hash(dependency)});
        File.WriteAllText(r.archiveFolder+"/Migration-Started.json",JsonUtility.ToJson(r,true),new UTF8Encoding(false));return r;
    }
    public static void Complete(Receipt r,bool passed)
    {
        if(r==null)return;r.completed=true;r.passed=passed;
        foreach(var p in r.archivedFiles)Need(Hash(p.path)==p.sha256,"Retained prior bank archive changed");
        Need(Hash(SourcePath)==r.helperSha256&&Hash(r.proofPath)==r.proofSha256,"Actual relayout gate/proof changed during generation");
        File.WriteAllText(r.archiveFolder+"/Migration-Result.json",JsonUtility.ToJson(r,true),new UTF8Encoding(false));
        if(passed)File.WriteAllText(Root+"/Active-"+r.kind+"-Migration.json",JsonUtility.ToJson(r,true),new UTF8Encoding(false));
    }
    public static void ValidateActive(string kind)
    {
        string path=Root+"/Active-"+kind+"-Migration.json";if(!File.Exists(path))return;
        var r=JsonUtility.FromJson<Receipt>(File.ReadAllText(path));var u=NeonMapUrbanLayout.Shared;
        Need(r.completed&&r.passed&&r.authorizedRelayout&&r.kind==kind&&r.currentMapSha256==u.MapSha256&&r.currentBuildingSha256==u.BuildingSha256&&r.currentParcelSha256==u.GeometrySha256&&r.currentBankSha256==u.ExternalBankSha256&&r.helperSha256==Hash(SourcePath)&&r.proofSha256==Hash(r.proofPath),"Expanded-city relayout receipt differs from current world");
        foreach(var p in r.archivedFiles)Need(Hash(p.path)==p.sha256,"Original relayout bank archive changed");
    }
}
public sealed class NeonReferenceRelayoutBuildGuard:IPreprocessBuildWithReport
{
    public int callbackOrder=>-10440;
    public void OnPreprocessBuild(BuildReport report){if(NeonReferenceWorldRevision.Enabled){NeonReferenceRelayoutMigration.ValidateActive("props");NeonReferenceRelayoutMigration.ValidateActive("nature");}}
}
#endif
