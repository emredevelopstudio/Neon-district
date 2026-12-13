#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Read-only bank/navigation export. No scene generation, AssetDatabase write,
// test model instantiation, source-coordinate change, or inferred test success.
public static class NeonRealBuildingQaInputExport
{
    [Serializable] sealed class Pin {public string path,sha256;public long bytes;}
    [Serializable] sealed class Receipt
    {
        public int format=1,cases,streetViews,courtyardViews;public string utc,outputPath,outputSha256,expectedBuildGuid,mapSha256,buildingSha256,bankGeometrySha256,navigationGeometrySha256,frontageGeometrySha256;
        public List<Pin> assets=new List<Pin>();public List<string> unavailableTemplates=new List<string>();
        public string coveragePolicy;public string[] activeAssignedTemplateIds;public bool completeActiveFamilyCoverage;
        public string scope="Read-only export from actual published Format2 models. Each case declares unchanged street view or reviewed courtyard walk-up camera; the vehicle setup always remains on native ground-street asphalt. Windows instance/paving/ground/headroom/framebuffer/FPS verification remains pending.";
    }
    public static void Export()
    {
        var args=Environment.GetCommandLineArgs();
        string output=Argument(args,"-neon-real-building-input-output"),guid=Argument(args,"-neon-real-building-build-guid");
        Export(output,guid,Argument(args,"-neon-real-building-ids",false),Array.IndexOf(args,"-neon-real-building-active-families")>=0);
    }
    public static void Export(string output,string expectedBuildGuid,string explicitBuildingIds=null,bool currentActiveFamilies=false)
    {
        if(Application.isPlaying||string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||string.IsNullOrEmpty(expectedBuildGuid)||!Guid.TryParseExact(expectedBuildGuid,"N",out _))
            throw new InvalidOperationException("Read-only EditMode export needs an explicit absolute output and the actual32-hex Windows BuildGUID.");
        if(!NeonMapRebuildMode.Enabled)throw new InvalidOperationException("Actual map-rebuild mode is required; no legacy/candidate context substitution.");
        var bank=NeonRealBuildingQaInput.PublishedBank();var layout=NeonMapUrbanLayout.Shared;var network=NeonEuropeanRoadNetwork.Shared;
        var nav=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        if(nav==null||string.IsNullOrEmpty(nav.networkGeometrySha256))throw new InvalidOperationException("Current actual navigation bake required.");
        var input=new NeonRealBuildingQaInput{expectedBuildGuid=expectedBuildGuid,mapSha256=layout.MapSha256,buildingSha256=layout.BuildingSha256,bankGeometrySha256=bank.GeometrySha256,navigationGeometrySha256=nav.networkGeometrySha256};
        var chosen=new Dictionary<string,NeonRealBuildingQaInput.Case>(StringComparer.Ordinal);var scores=new Dictionary<string,float>(StringComparer.Ordinal);var templates=new HashSet<string>(StringComparer.Ordinal);
        var requested=new HashSet<string>(StringComparer.Ordinal);
        if(!string.IsNullOrEmpty(explicitBuildingIds))foreach(string id in explicitBuildingIds.Split(';'))if(!requested.Add(id)||string.IsNullOrEmpty(id))throw new InvalidOperationException("Empty/duplicate requested actual building ID.");
        var active=NeonRealBuildingQaInput.ActiveAssignedFamilyIds(bank);
        if(currentActiveFamilies)
        {
            if(requested.Count>0)throw new InvalidOperationException("Complete current family coverage cannot be restricted to explicit body IDs.");
            input.coveragePolicy=NeonRealBuildingQaInput.CurrentActiveFamilyPolicy;input.activeAssignedTemplateIds=active;
            foreach(string id in active)templates.Add(id);
        }
        var buildings=new List<NeonMapUrbanLayout.Building>(layout.Buildings);buildings.Sort((a,b)=>string.CompareOrdinal(a.Id,b.Id));
        foreach(var building in buildings)
        {
            if(requested.Count>0&&!requested.Contains(building.Id))continue;
            if(!NeonMapBuildingVariants.TryGet(building,out var template,out var assignment))continue;templates.Add(template.Id);
            if(!NeonRealBuildingQaInput.TrySupportedCase(network,building,template,assignment,out var item,out float score))continue;
            string key=requested.Count>0?building.Id:template.Id;
            if(!scores.TryGetValue(key,out float old)||score<old){scores[key]=score;chosen[key]=item;}
        }
        if(requested.Count>0)foreach(string id in requested)if(!chosen.ContainsKey(id))throw new InvalidOperationException("Requested building has no published real-model assignment and actual front-facing native ground-street view: "+id);
        var keys=new List<string>(chosen.Keys);keys.Sort(StringComparer.Ordinal);foreach(string key in keys)input.cases.Add(chosen[key]);
        if(input.cases.Count==0)throw new InvalidOperationException("No published real building has a valid actual street view. No dummy JSON was written.");
        string json=JsonUtility.ToJson(input,true);string full=Path.GetFullPath(output);Directory.CreateDirectory(Path.GetDirectoryName(full));
        if(File.Exists(full))throw new IOException("Refusing to overwrite a previous test input: "+full);
        var receipt=new Receipt{utc=DateTime.UtcNow.ToString("o"),cases=input.cases.Count,outputPath=full,outputSha256=Hash(Encoding.UTF8.GetBytes(json)),expectedBuildGuid=expectedBuildGuid,mapSha256=input.mapSha256,buildingSha256=input.buildingSha256,bankGeometrySha256=input.bankGeometrySha256,navigationGeometrySha256=input.navigationGeometrySha256};
        foreach(string id in templates)if(!chosen.ContainsKey(id)&&requested.Count==0)receipt.unavailableTemplates.Add(id);receipt.unavailableTemplates.Sort(StringComparer.Ordinal);
        if(currentActiveFamilies)
        {
            receipt.coveragePolicy=input.coveragePolicy;receipt.activeAssignedTemplateIds=active;
            receipt.completeActiveFamilyCoverage=receipt.unavailableTemplates.Count==0&&input.cases.Count==active.Length;
            if(receipt.completeActiveFamilyCoverage)NeonRealBuildingQaInput.ValidateActiveFamilyCoverageIfDeclared(input,bank);
        }
        AddAsset(receipt,bank);AddAsset(receipt,nav);foreach(var template in bank.Templates)AddAsset(receipt,template.Prefab);
        NeonMapParcelFrontageBank courtyardBank=null;
        foreach(var item in input.cases)
        {
            if(item.viewKind!=NeonRealBuildingQaInput.CourtyardKind){receipt.streetViews++;continue;}
            receipt.courtyardViews++;NeonMapUrbanLayout.Building owner=null;foreach(var b in buildings)if(b.Id==item.buildingId){owner=b;break;}
            if(!NeonRealBuildingQaInput.TryResolveCourtyard(owner,item,out var surface))throw new InvalidOperationException("Actual exported courtyard source changed");
            if(courtyardBank==null){courtyardBank=surface.bank;receipt.frontageGeometrySha256=courtyardBank.geometrySha256;AddAsset(receipt,courtyardBank);AddAsset(receipt,courtyardBank.paving);}
            AddAsset(receipt,surface.mesh);
        }
        File.WriteAllText(full,json,new UTF8Encoding(false));File.WriteAllText(full+".Pins.json",JsonUtility.ToJson(receipt,true),new UTF8Encoding(false));
        if(currentActiveFamilies&&!receipt.completeActiveFamilyCoverage)throw new InvalidOperationException("INCOMPLETE_CURRENT_ACTIVE_FAMILY_EXPORT: "+string.Join(",",receipt.unavailableTemplates)+"; partial real input/pins retained, never complete or accepted.");
        Debug.Log("REAL BUILDING INPUT EXPORTED "+input.cases.Count+" actual cases -> "+full+"; no runtime acceptance claimed.");
    }
    static string Argument(string[] args,string flag,bool mandatory=true)
    {int i=Array.IndexOf(args,flag);if(i<0||i+1>=args.Length){if(mandatory)throw new ArgumentException("Required "+flag);return null;}return args[i+1];}
    static string Hash(byte[] value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","").ToLowerInvariant();}
    static void AddAsset(Receipt receipt,UnityEngine.Object asset)
    {
        string relative=UnityEditor.AssetDatabase.GetAssetPath(asset);if(string.IsNullOrEmpty(relative)||!File.Exists(relative))throw new InvalidOperationException("Published asset has no actual source file: "+asset);
        byte[] bytes=File.ReadAllBytes(relative);receipt.assets.Add(new Pin{path=Path.GetFullPath(relative),sha256=Hash(bytes),bytes=bytes.LongLength});
    }
}
#endif
