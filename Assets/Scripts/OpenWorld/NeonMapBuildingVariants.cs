using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Optional immutable ID lookup; no runtime planning or downloads.</summary>
public static class NeonMapBuildingVariants
{
    static NeonMapBuildingVariantsBank selected;
    static bool prepared;static int referenceModels;
    static readonly Dictionary<string,NeonMapBuildingVariantsBank.Template> templates=new Dictionary<string,NeonMapBuildingVariantsBank.Template>(StringComparer.Ordinal);
    static readonly Dictionary<string,NeonMapBuildingVariantsBank.Assignment> assignments=new Dictionary<string,NeonMapBuildingVariantsBank.Assignment>(StringComparer.Ordinal);
    public static string SelectedGeometryHash=>NeonReferenceWorldRevision.Enabled?NeonMapExternalBuildingBank.Load().BakeHash:selected==null?"":selected.GeometrySha256;
    public static int SelectedReplacementCount=>NeonReferenceWorldRevision.Enabled?referenceModels:selected==null?0:selected.Assignments.Length;
    [Serializable] sealed class PayloadHeader{public string payloadSha256;}
    public static void Prepare()
    {
        if(prepared)return;
        // Reference-world buildings use the directly measured modern external palette.
        // An old same-ID optional bank cannot be reused after road/parcel rebuilding.
        if(NeonReferenceWorldRevision.Enabled){selected=null;templates.Clear();assignments.Clear();referenceModels=0;foreach(var b in NeonMapUrbanLayout.Shared.Buildings)if(b.Placed&&b.ExternalModel)referenceModels++;prepared=true;return;}
        var bank=Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath);
        if(bank==null){prepared=true;return;}
        Select(bank,false);
    }
    static void Select(NeonMapBuildingVariantsBank bank,bool explicitEditorCandidate)
    {
        var layout=NeonMapUrbanLayout.Shared;var original=NeonMapExternalBuildingBank.Load();var urban=Resources.Load<TextAsset>("NeonMap/UrbanLayout");
        if(bank==null||bank.Format!=2||string.IsNullOrEmpty(bank.GeometrySha256)||(!explicitEditorCandidate&&(!bank.GeometryReviewed||string.IsNullOrEmpty(bank.ActualMeshProofSha256)||string.IsNullOrEmpty(bank.ActualMeshProofPath))))
            throw new InvalidOperationException("Existing real-building variant bank has no current format-2 actual-geometry review.");
        if(layout.MapSha256!=bank.MapSha256||layout.GeometrySha256!=bank.ParcelSha256||layout.BuildingSha256!=bank.BuildingSha256||original==null||original.BakeHash!=bank.ExternalBankSha256||urban==null||JsonUtility.FromJson<PayloadHeader>(urban.text).payloadSha256!=bank.PayloadSha256||NeonExactRoadProfiles.CurrentProfileHash!=bank.ProfileHash)
            throw new InvalidOperationException("Optional real-building bank is stale; original map/poses/palette/profile differs.");
        if(bank.Templates==null||bank.Templates.Length==0||bank.Assignments==null||bank.InputProofs==null||bank.InputProofs.Length==0)
            throw new InvalidOperationException("Incomplete real-building library/provenance.");
        var nextTemplates=new Dictionary<string,NeonMapBuildingVariantsBank.Template>(StringComparer.Ordinal);
        var nextAssignments=new Dictionary<string,NeonMapBuildingVariantsBank.Assignment>(StringComparer.Ordinal);
        foreach(var t in bank.Templates)
        {
            if(t==null||string.IsNullOrEmpty(t.Id)||t.Prefab==null||(t.License!="royalty_free"&&t.License!="cc_zero")||t.LicenseURL!="https://www.blendkit.com/docs/licenses/"||string.IsNullOrEmpty(t.OriginalSha256)||string.IsNullOrEmpty(t.SourceSha256)||string.IsNullOrEmpty(t.SourceUrl)||t.Size.x<=0||t.Size.y<=0||t.Size.z<=0||t.Front!=Vector3.forward||t.MaxInstances<0||!float.IsFinite(t.MinimumSameTypeDistance)||t.MinimumSameTypeDistance<0||t.Profiles==null||t.Profiles.Length==0||t.LodTriangles==null||t.LodTriangles.Length!=3||t.LodMaterials==null||t.LodMaterials.Length!=3||t.LodMeshHashes==null||t.LodMeshHashes.Length!=3||string.IsNullOrEmpty(t.GeometrySha256))
                throw new InvalidOperationException("Incomplete licensed real-building template.");
            for(int i=0;i<3;i++)if(t.LodTriangles[i]<=0||t.LodMaterials[i]<=0||string.IsNullOrEmpty(t.LodMeshHashes[i]))throw new InvalidOperationException("Missing genuine imported LOD.");
            nextTemplates.Add(t.Id,t);
        }
        var bodies=new Dictionary<string,NeonMapUrbanLayout.Building>(StringComparer.Ordinal);foreach(var b in layout.Buildings)if(b.Placed)bodies.Add(b.Id,b);
        if(bodies.Count!=2595)throw new InvalidOperationException("The original 2595 building-body inventory changed.");
        var physical=NeonMapBuildingPhysicalEnvelope.Validate(bank,explicitEditorCandidate);
        if(NeonMapBuildingPhysicalEnvelope.Enabled(bank))foreach(var b in bodies.Values)
            if(!physical.TryGetValue(b.Id,out var p)||!Matches(p.Original,b))throw new InvalidOperationException("Actual physical record is not the original exact body.");
        var used=new Dictionary<string,List<Vector2>>(StringComparer.Ordinal);foreach(var t in bank.Templates)used.Add(t.Id,new List<Vector2>());
        foreach(var a in bank.Assignments)
        {
            if(a==null||!bodies.TryGetValue(a.BuildingId,out var b)||!nextTemplates.TryGetValue(a.TemplateId,out var t)||!Matches(a,b)||!(a.Scale>=.95f&&a.Scale<=1)||Array.IndexOf(t.Profiles,b.DistrictProfile)<0||!NeonMapBuildingPhysicalEnvelope.Fits(layout,bank,t,a,b,physical)||(!explicitEditorCandidate&&(string.IsNullOrEmpty(t.PreparedVisualProofRelativePath)||string.IsNullOrEmpty(t.PreparedVisualProofSha256))))
                throw new InvalidOperationException("Real-building replacement does not match its original exact XZ slot.");
            var positions=used[t.Id];if(positions.Count>=t.MaxInstances)throw new InvalidOperationException("Real-building instance budget exceeded.");
            foreach(var p in positions)if((p-b.Center).sqrMagnitude<t.MinimumSameTypeDistance*t.MinimumSameTypeDistance)throw new InvalidOperationException("Real-building spacing budget changed.");
            positions.Add(b.Center);nextAssignments.Add(a.BuildingId,a);
        }
        templates.Clear();assignments.Clear();foreach(var p in nextTemplates)templates.Add(p.Key,p.Value);foreach(var p in nextAssignments)assignments.Add(p.Key,p.Value);selected=bank;prepared=true;NeonMapBuildingPhysicalEnvelope.Select(bank,explicitEditorCandidate);layout.RebuildPhysicalBuildingIndex();
    }
    public static bool TryGet(NeonMapUrbanLayout.Building b,out NeonMapBuildingVariantsBank.Template template,out NeonMapBuildingVariantsBank.Assignment assignment)
    {
        template=null;assignment=null;Prepare();if(selected==null||b==null||!b.Placed||!assignments.TryGetValue(b.Id,out assignment))return false;
        if(!Matches(assignment,b))throw new InvalidOperationException("Original building slot changed after real-model preparation: "+b.Id);template=templates[assignment.TemplateId];return true;
    }
    public static bool TryBuild(Transform parent,NeonMapUrbanLayout.Building b,float ground,out Transform built)
    {
        built=null;if(!TryGet(b,out var t,out var a))return false;if(!float.IsFinite(ground))throw new ArgumentOutOfRangeException(nameof(ground));
        var model=UnityEngine.Object.Instantiate(t.Prefab,new Vector3(b.Center.x,ground,b.Center.y),Quaternion.Euler(0,b.Yaw,0),parent);
        model.name=b.Id+" / licensed real model "+t.Id;model.transform.localScale=Vector3.one*a.Scale;built=model.transform;return true;
    }
    static int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
    static bool Fits(NeonMapBuildingVariantsBank.Template t,float scale,Vector2 size)=>Mathf.Max(Mathf.Abs(t.BoundsCenter.x-t.Size.x*.5f),Mathf.Abs(t.BoundsCenter.x+t.Size.x*.5f))*scale<=size.x*.5f&&Mathf.Max(Mathf.Abs(t.BoundsCenter.z-t.Size.z*.5f),Mathf.Abs(t.BoundsCenter.z+t.Size.z*.5f))*scale<=size.y*.5f;
    static bool Same(Vector2 a,Vector2 b)=>Bits(a.x)==Bits(b.x)&&Bits(a.y)==Bits(b.y);
    public static bool Matches(NeonMapBuildingVariantsBank.Assignment a,NeonMapUrbanLayout.Building b)=>a!=null&&b!=null&&b.Placed&&a.BuildingId==b.Id&&a.ParcelId==b.ParcelId&&a.SourceAssetId==b.SourceAssetId&&a.DistrictProfile==b.DistrictProfile&&Same(a.OriginalCenter,b.Center)&&Same(a.OriginalSize,b.Size)&&Same(a.OriginalFront,b.Front)&&Bits(a.OriginalYaw)==Bits(b.Yaw)&&Bits(a.OriginalHeight)==Bits(b.Height)&&Bits(a.OriginalUniformScale)==Bits(b.UniformScale)&&a.ChunkX==b.ChunkX&&a.ChunkZ==b.ChunkZ;
#if UNITY_EDITOR
    public static IDisposable UseAuditCandidate(NeonMapBuildingVariantsBank candidate)
    {
        if(Application.isPlaying)throw new InvalidOperationException("Unaccepted real-building candidates are Edit Mode audit-only.");
        var old=selected;bool wasPrepared=prepared;Select(candidate,true);return new AuditSelection(old,wasPrepared);
    }
    sealed class AuditSelection:IDisposable
    {
        NeonMapBuildingVariantsBank old;readonly bool wasPrepared;bool disposed;
        public AuditSelection(NeonMapBuildingVariantsBank bank,bool ready){old=bank;wasPrepared=ready;}
        public void Dispose(){if(disposed)return;disposed=true;selected=null;prepared=false;templates.Clear();assignments.Clear();NeonMapBuildingPhysicalEnvelope.Reset();if(old!=null)Select(old,!old.GeometryReviewed);else{prepared=wasPrepared;if(NeonMapUrbanLayout.Ready)NeonMapUrbanLayout.Shared.RebuildPhysicalBuildingIndex();}old=null;}
    }
    public static void ResetForPublishedBank(){selected=null;prepared=false;templates.Clear();assignments.Clear();NeonMapBuildingPhysicalEnvelope.Reset();if(NeonMapUrbanLayout.Ready)NeonMapUrbanLayout.Shared.RebuildPhysicalBuildingIndex();}
#endif
}
