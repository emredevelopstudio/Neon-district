#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Read-only current external-source model coverage. No model/scene is spawned.
public static class NeonReferenceBuildingQaInputExport
{
    [Serializable] sealed class Pin{public string path,sha256;public long bytes;}
    [Serializable] sealed class Receipt
    {
        public string utc,output,outputSha256,buildGuid,mapSha256,externalBankSha256,navigationGeometrySha256;
        public int sourceFamilies,actualCases,streetViews,courtyardViews;
        public bool completePublishedFamilyCoverage,nativeWindowsVisibilityAccepted=false,FPSMeasured=false;
        public string scope="Actual current direct-source external bank and current placed body metadata; one original street or genuinely reviewed courtyard view per published family. Real Windows streamed instance, source visibility, framebuffer, vehicle and FPS verification remain pending.";
        public List<string> unavailableFamilies=new List<string>();public List<Pin> files=new List<Pin>();
    }
    static string Arg(string flag){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,flag);if(i<0||i+1>=a.Length)throw new InvalidOperationException("Required argument: "+flag);return a[i+1];}
    static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static void Add(Receipt r,string path)
    {if(string.IsNullOrEmpty(path)||!File.Exists(path))throw new InvalidOperationException("Actual source dependency missing: "+path);foreach(var p in r.files)if(p.path==path)return;r.files.Add(new Pin{path=path,sha256=Hash(path),bytes=new FileInfo(path).Length});}
    static void AddAsset(Receipt r,UnityEngine.Object source)
    {if(source==null)throw new InvalidOperationException("Actual published source asset missing");string path=AssetDatabase.GetAssetPath(source);foreach(string p in AssetDatabase.GetDependencies(path,true))if(File.Exists(p)){Add(r,p);if(File.Exists(p+".meta"))Add(r,p+".meta");}}
    public static void Run()
    {
        try{Export();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Export()
    {
        if(Application.isPlaying||!NeonReferenceWorldRevision.Enabled)throw new InvalidOperationException("Current reference EditMode world required");
        NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();
        string output=Arg("-neon-reference-building-input-output"),guid=Arg("-neon-reference-building-build-guid");
        if(!Path.IsPathRooted(output)||!Guid.TryParseExact(guid,"N",out _))throw new InvalidOperationException("Explicit absolute output and actual32-hex build GUID required");
        string full=Path.GetFullPath(output);if(File.Exists(full)||File.Exists(full+".Pins.json"))throw new IOException("Fresh current input/receipt output required");
        var bank=NeonReferenceBuildingQaInput.PublishedBank();var layout=NeonMapUrbanLayout.Shared;var network=NeonEuropeanRoadNetwork.Shared;
        var nav=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);if(nav==null||nav.mapSha256!=layout.MapSha256)throw new InvalidOperationException("Actual current navigation bake missing");
        var input=new NeonReferenceBuildingQaInput{expectedBuildGuid=guid,mapSha256=layout.MapSha256,buildingSha256=layout.BuildingSha256,bankGeometrySha256=bank.BakeHash,navigationGeometrySha256=nav.networkGeometrySha256};
        var receipt=new Receipt{utc=DateTime.UtcNow.ToString("o"),output=full,buildGuid=guid,mapSha256=layout.MapSha256,externalBankSha256=bank.BakeHash,navigationGeometrySha256=nav.networkGeometrySha256,sourceFamilies=bank.Entries.Length};
        var entries=new List<NeonMapExternalBuildingBank.Entry>(bank.Entries);entries.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));var familyIds=new List<string>();
        var bodies=new List<NeonMapUrbanLayout.Building>(layout.Buildings);bodies.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));
        AddAsset(receipt,bank);AddAsset(receipt,nav);AddAsset(receipt,Resources.Load<TextAsset>("NeonReferenceWorld/Definition"));AddAsset(receipt,Resources.Load<TextAsset>("NeonMap/UrbanLayout"));AddAsset(receipt,Resources.Load<TextAsset>("NeonMap/MasterPlan"));
        foreach(var entry in entries)
        {
            familyIds.Add(entry.Id);NeonRealBuildingQaInput.Case best=null;float score=float.PositiveInfinity;
            foreach(var b in bodies)if(b.Placed&&b.ExternalModel&&b.SourceAssetId==entry.Id&&NeonReferenceBuildingQaInput.TryCase(network,b,entry,out var candidate,out float distance)&&distance<score){best=candidate;score=distance;}
            if(best==null){receipt.unavailableFamilies.Add(entry.Id);continue;}input.cases.Add(best);
            if(best.viewKind==NeonRealBuildingQaInput.CourtyardKind)
            {
                receipt.courtyardViews++;var b=bodies.Find(x=>x.Id==best.buildingId);
                if(!NeonRealBuildingQaInput.TryResolveCourtyard(b,best,out var surface))throw new InvalidOperationException("Genuine current reviewed courtyard source changed");AddAsset(receipt,surface.bank);AddAsset(receipt,surface.mesh);AddAsset(receipt,surface.bank.paving);
            }
            else receipt.streetViews++;
        }
        input.sourceFamilyIds=familyIds.ToArray();receipt.actualCases=input.cases.Count;receipt.completePublishedFamilyCoverage=receipt.unavailableFamilies.Count==0&&input.cases.Count==entries.Count;
        if(receipt.completePublishedFamilyCoverage)NeonReferenceBuildingQaInput.ValidateCoverage(input,bank);
        Directory.CreateDirectory(Path.GetDirectoryName(full));File.WriteAllText(full,JsonUtility.ToJson(input,true),new UTF8Encoding(false));receipt.outputSha256=Hash(full);File.WriteAllText(full+".Pins.json",JsonUtility.ToJson(receipt,true),new UTF8Encoding(false));
        if(!receipt.completePublishedFamilyCoverage)throw new InvalidOperationException("Incomplete actual published external family cohort; unavailable="+string.Join(",",receipt.unavailableFamilies)+"; partial evidence retained without coverage acceptance");
        Debug.Log("CURRENT REFERENCE BUILDING INPUT EXPORTED families="+receipt.actualCases+"; native visibility, physical vehicle and FPS pending");
    }
}
#endif
