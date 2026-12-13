using System;
using UnityEngine;

/// <summary>Optional reviewed real-model replacements at original map poses.
/// Format 1 six-module assemblies are deliberately incompatible.</summary>
public sealed class NeonMapBuildingVariantsBank : ScriptableObject
{
    public const string ResourcePath="NeonMapBuildingVariants/Bank";
    public const int CurrentFormat=2;
    public int Format=CurrentFormat;
    public bool GeometryReviewed;
    public string GeometrySha256,LibrarySha256,GalleryProofSha256,ActualMeshProofSha256,ActualMeshProofPath,GenerationPath;
    public string MapSha256,ParcelSha256,BuildingSha256,PayloadSha256,ExternalBankSha256,ProfileHash,SourceProducerSha256;
    public Template[] Templates=Array.Empty<Template>();
    public Assignment[] Assignments=Array.Empty<Assignment>();
    public InputPin[] InputProofs=Array.Empty<InputPin>();
    // Schema0 is the unchanged format2 literal-slot legacy policy. Schema1 is
    // explicit actual source geometry at the original body transform.
    public int PhysicalEnvelopeSchema;
    public string PhysicalEnvelopePolicy,PhysicalEnvelopeProofPath,PhysicalEnvelopeProofSha256;
    public bool PhysicalEnvelopesReviewed;
    public string PhysicalReservationPlanRelativePath,PhysicalReservationPlanSha256,PhysicalOriginalAccessPlanRelativePath,PhysicalOriginalAccessPlanSha256;
    public NeonMapBuildingPhysicalEnvelope.Record[] PhysicalEnvelopes=Array.Empty<NeonMapBuildingPhysicalEnvelope.Record>();
    [Serializable] public sealed class InputPin {public string Role,RelativePath,Sha256,OriginalExtension;}
    [Serializable] public sealed class Template
    {
        public string Id,NameDe,License,LicenseURL,LicenseFAQURL,SourceUrl,SourceSha256,OriginalSha256,GeometrySha256,PrefabContentSha256,PreparedVisualProofRelativePath,PreparedVisualProofSha256;
        public string[] LodMeshHashes,Profiles;
        public int[] LodTriangles,LodMaterials;
        public int MaxInstances;
        public bool PhysicalLodExtent;
        public float MinimumSameTypeDistance;
        public GameObject Prefab;
        public Vector3 Size,BoundsCenter,Front=Vector3.forward;
    }
    [Serializable] public sealed class Assignment
    {
        public string BuildingId,ParcelId,SourceAssetId,DistrictProfile,TemplateId;
        public Vector2 OriginalCenter,OriginalSize,OriginalFront;
        // Height is an immutable metadata pin, not a map/XZ fit constraint.
        public float OriginalYaw,OriginalHeight,OriginalUniformScale,Scale;
        public int ChunkX,ChunkZ;
    }
}
