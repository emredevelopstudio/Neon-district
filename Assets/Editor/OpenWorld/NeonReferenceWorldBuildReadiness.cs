#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Build-only authority gate. A published reference definition must never
// silently produce the legacy world while its replacement banks are unfinished.
// No InitializeOnLoad, PlayMode or offline-authoring hook is installed here.
public sealed class NeonReferenceWorldBuildReadiness : IPreprocessBuildWithReport
{
    const string DefinitionPath="Assets/Resources/NeonReferenceWorld/Definition.json";
    const string MapPath="Assets/Resources/NeonMap/MasterPlan.txt";
    const string ActivationPath="Assets/Resources/NeonMap/ExactRoadAcceptance.json";
    const string BindingPath="Assets/Resources/NeonMap/ExactRoadBindings.json";
    const string NavigationInputPath="Assets/Resources/NeonMap/ExactNavigationInputs.json";
    public int callbackOrder=>int.MinValue+4096;

    public void OnPreprocessBuild(BuildReport report)=>ValidateForBuild();

    static void Need(bool condition,string message)
    {if(!condition)throw new InvalidOperationException(message);}
    static bool ValidHash(string value)
    {if(value==null||value.Length!=64)return false;foreach(char c in value)if(!((c>='0'&&c<='9')||(c>='a'&&c<='f')))return false;return true;}
    static string Hash(string path)
    {
        Need(File.Exists(path),"Required published input is missing: "+path);
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
    }
    static void Check(string name,Action validate)
    {
        try{validate();}
        catch(Exception error)
        {
            throw new BuildFailedException("REFERENCE WORLD BUILD BLOCKED ["+name+"]: "+error.Message+
                ". The authored reference world is not ready for a player build. Complete its current offline bakes/reviews and navigation export; legacy fallback is forbidden. No world data was published by this guard.");
        }
    }
    public static void ValidateForBuild()
    {
        // Read actual authoring bytes before consulting cached runtime booleans.
        // A malformed/stale definition is a build error, never a legacy opt-out.
        bool requested=File.Exists(DefinitionPath);
        if(!requested)
        {
            Check("reference authority",()=>Need(!NeonReferenceWorldRevision.Enabled,"A cached reference revision remains active but its authority file is missing"));
            return;
        }
        NeonReferenceWorldRevision.Definition definition=null;
        NeonExactRoadActivation.Manifest activation=null;
        Check("current reference authority and physical activation",()=>
        {
            definition=JsonUtility.FromJson<NeonReferenceWorldRevision.Definition>(File.ReadAllText(DefinitionPath));
            Need(definition!=null&&definition.format==1&&definition.revision==NeonReferenceWorldRevision.Revision&&
                definition.retainExistingCircuits&&definition.retainImportantSites&&ValidHash(definition.referenceSha256)&&definition.currentMapSha256==Hash(MapPath),
                "The actual reference definition does not bind the current authored map");
            Need(NeonReferenceWorldRevision.Enabled,"The published reference authority is not active");
            Need(File.Exists(ActivationPath),"No current physical-world activation has been published");
            activation=JsonUtility.FromJson<NeonExactRoadActivation.Manifest>(File.ReadAllText(ActivationPath));
            Need(activation!=null&&activation.format==2&&activation.mapSha256==definition.currentMapSha256&&
                ValidHash(activation.sourceRevision)&&activation.parserSha256==Hash("Assets/Scripts/OpenWorld/NeonMasterPlan.cs")&&
                activation.bindingSha256==Hash(BindingPath)&&activation.navigationInputsSha256==Hash(NavigationInputPath),
                "Physical activation still belongs to an old map/binding/navigation export");
            Need(activation.buildPurpose=="candidate-test"&&activation.qaPending||activation.buildPurpose=="validated-test"&&
                !activation.qaPending&&activation.windowsDrivingPassed&&activation.fpsCompared,
                "Physical activation must retain the existing explicit candidate or genuinely validated status");
            Need(activation.nativeGeometryReviewed&&activation.urbanGeometryReviewed&&activation.terrainReviewed,
                "Current actual road, city and terrain geometry reviews are required even for a QA_PENDING testbuild");
            Need(!NeonExactRoadWorld.AuditForce&&!NeonExactBuildingLayout.AuditForce&&!NeonExactPoiLayout.AuditForce&&
                !NeonExactBuildingLayout.IsReadingOriginalStock&&!NeonMapFacadeTreatment.AuditBypass,
                "Editor audit/old-stock overrides cannot authorize player readiness");
            Need(NeonExactRoadActivation.Enabled&&NeonExactRoadWorld.Enabled&&NeonMapRebuildMode.Enabled,
                "The current reference must activate the real map-built player world");
        });
        Check("current measured modern source palette",NeonReferenceModernPaletteBake.ValidatePublishedForBuild);
        Check("current reviewed complete urban placement",NeonMapUrbanBakeBuilder.ValidatePublishedPlacement);
        Check("actual native body/terrain/POI review",NeonReferenceUrbanPhysicalValidation.ValidatePublishedReport);
        Check("complete current urban geometry cache",NeonMapUrbanGeometryCacheBake.ValidateForBuild);
        Check("current native pedestrian bank",()=>NeonMapPedestrianBakeBuilder.ValidatePublishedBank());
        Check("current physical geometry identity",()=>
        {
            var layout=NeonMapUrbanLayout.Shared;
            Need(layout.RestoredFromReviewedBake&&layout.MapSha256==definition.currentMapSha256&&
                activation.nativeLines==layout.NativeLines&&activation.nativeLines==NeonExactRoadLayout.Shared.NativeLineCount&&
                activation.additionLines==0&&activation.urbanGeometryHash==layout.GeometrySha256&&
                activation.buildingGeometryHash==layout.BuildingSha256&&activation.terrainGeometryHash==NeonExactMapTerrain.SourceGeometryHash,
                "Player activation differs from actual reviewed current road/urban/terrain geometry");
            var facade=AssetDatabase.LoadAssetAtPath<NeonMapFacadeBank>("Assets/Resources/"+NeonMapFacadeBank.ResourcePath+".asset");
            Need(facade!=null&&facade.reviewed&&facade.format==NeonMapFacadeBank.CurrentFormat&&
                facade.mapSha256==layout.MapSha256&&facade.buildingSha256==layout.BuildingSha256&&
                facade.sourceBankSha256==layout.ExternalBankSha256&&NeonMapFacadeTreatment.ActiveBank!=null,
                "Current reviewed facade bank is missing or stale");
        });
        Check("current published frontage and grass exclusions",()=>
        {
            var frontage=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>("Assets/Resources/"+NeonMapParcelFrontageBank.ResourcePath+".asset");
            Need(frontage!=null&&frontage.approvedForRuntime&&frontage.featureCount>0&&frontage.plantCount>0,
                "The actual published frontage bank is absent, incomplete or changed");
            NeonMapParcelFrontageBuilder.ValidatePublishedGeometry(frontage);
            var layout=NeonMapUrbanLayout.Shared;string producers=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrainProducer);
            Need(frontage.mapSha256==layout.MapSha256&&frontage.parcelGeometrySha256==layout.GeometrySha256&&
                frontage.buildingSha256==layout.BuildingSha256&&frontage.externalBankSha256==layout.ExternalBankSha256&&
                frontage.profileHash==NeonExactRoadProfiles.CurrentProfileHash&&frontage.terrainGeometrySha256==NeonExactMapTerrain.SourceGeometryHash&&
                frontage.urbanProducerPinsSha256==producers&&frontage.terrainProducerSha256==terrainProducer&&
                NeonMapParcelFrontageBank.MatchesVisualGeometry(frontage,NeonMapBuildingVariants.SelectedGeometryHash),
                "Published frontage does not match the actual current world");
            Need(NeonMapGrassMask.Prepare()!=null,"Current actual native meadow exclusion mask is unavailable");
        });
        Check("current measured parcel props",NeonMapParcelPropsBake.ValidatePublishedBank);
        Check("current measured natural asset bank",NeonMapNaturalAssetValidation.ValidatePublishedBank);
        // This preserves the existing accepted versus explicit QA_PENDING
        // candidate distinction, complete source pins and exact graph digest.
        Check("current actual GPS/AI navigation export",NeonExactNavigationBakeTool.ValidateForBuild);
    }
}
#endif
