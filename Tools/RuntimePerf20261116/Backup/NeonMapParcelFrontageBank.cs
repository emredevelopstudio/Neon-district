using System;
using UnityEngine;

// New, separately reviewed decoration only. The architecture/road banks are
// never rewritten. Poses here are in the real saved map world coordinates.
public sealed class NeonMapParcelFrontageBank:ScriptableObject
{
    public const int Format=1;
    // |(1,.4)| * 1.24 * .02 * 1.55 < .05 m, including rain=1.
    public const float MaximumWindOffset=.05f;
    public const string ResourcePath="NeonMap/ParcelFrontageBank";
    public const string CandidatePath="Assets/Editor/NeonExactPreview/ParcelFrontage/Bank.preview.asset";
    [Serializable] public sealed class Tile
    {
        public int chunkX,chunkZ,tileX,tileZ;
        public Bounds bounds;
        public Mesh paving,soil,edging,paint;
        public Matrix4x4[] shrubs=Array.Empty<Matrix4x4>();
    }
    [Serializable] public sealed class PlantPart
    {
        public Mesh near,middle;
        public Material material;
        public long nearTriangles,middleTriangles;
    }
    public int format=Format;
    public bool approvedForRuntime;
    public string planSha256,mapSha256,parcelGeometrySha256,buildingSha256,externalBankSha256,profileHash;
    public string geometrySha256,plantSourceBankSha256,sourceManifestJson;
    public string visualReplacementGeometrySha256;
    public string terrainGeometrySha256,terrainPolicyId,terrainProducerSha256,urbanProducerPinsSha256;
    public string reviewedCandidateGeometrySha256;
    public int featureCount,decoratedParcels,plantCount;
    public long surfaceTriangles;
    public Material paving,soil,edging,paint;
    public PlantPart[] plantParts=Array.Empty<PlantPart>();
    // Only actual accepted loading courts; no camera coordinate inferred from a screenshot.
    // These few owner records are included in the producer's geometry hash.
    public Feature[] reviewedLoadingCourts=Array.Empty<Feature>();
    public Bounds shrubNearBounds,shrubMiddleBounds;
    public Tile[] tiles=Array.Empty<Tile>();

    public static bool MatchesVisualGeometry(NeonMapParcelFrontageBank source,string selected)
        =>source!=null&&!string.IsNullOrEmpty(selected)&&selected.Length==64&&!string.IsNullOrEmpty(source.visualReplacementGeometrySha256)&&string.Equals(source.visualReplacementGeometrySha256,selected,StringComparison.Ordinal);

    [Serializable] sealed class ProducerPin{public string path,sha256;}
    [Serializable] sealed class ProducerHeader{public string producerPinsSha256;public ProducerPin[] producerPins;}
    // One startup call, not an Update or a placement/terrain rebuild. Bind the
    // real height producer bytes already pinned by the reviewed urban resource.
    public static string CurrentProducerPins(out string terrainProducer)
    {
        terrainProducer=null;var text=Resources.Load<TextAsset>("NeonMap/UrbanLayout");
        if(text==null)return null;var header=JsonUtility.FromJson<ProducerHeader>(text.text);
        if(header?.producerPins!=null)foreach(var p in header.producerPins)if(p.path.Replace('\\','/')=="Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")terrainProducer=p.sha256;
        return header?.producerPinsSha256;
    }

    // Shared with the offline builder; never planned or searched in Update.
    [Serializable] public sealed class Pins
    {
        public string urbanFileSha256,urbanPayloadSha256,parcelAuditSha256,mapSha256;
        public string parcelGeometrySha256,buildingSha256,externalBankSha256,roadBindingsSha256,visualReplacementGeometrySha256;
    }
    [Serializable] public sealed class Plant {public Vector2 position;public float height,yaw;}
    [Serializable] public sealed class Feature
    {
        public string id,parcelId,buildingId,kind,quarter;
        public Vector2 center,size;
        public float yaw;
        public Plant[] plants=Array.Empty<Plant>();
    }
    [Serializable] public sealed class Plan
    {
        public int format,policyVersion;
        public bool approvedForRuntime;
        public Pins pins;
        public Feature[] features;
    }
}
