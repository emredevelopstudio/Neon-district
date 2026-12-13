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
    const string ProducerResource="NeonMap/UrbanLayout";
    static TextAsset cachedProducerSource;
    static string cachedProducerResource,cachedProducerRevision,cachedProducerHash,cachedTerrainProducer;
    static bool cachedProducerAvailable;
#if UNITY_EDITOR
    static int producerHeaderParses;
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRuntimeProducerHeader()
    {
        cachedProducerSource=null;cachedProducerResource=cachedProducerRevision=cachedProducerHash=cachedTerrainProducer=null;cachedProducerAvailable=false;
#if UNITY_EDITOR
        producerHeaderParses=0;
#endif
    }
    // The immutable packaged TextAsset is checked by identity on each request.
    // A newly streamed urban bank can verify the same pins without parsing the
    // complete multi-megabyte placement document again. Authoring always reads
    // current bytes, including a reimport that retains its native asset identity.
    public static string CurrentProducerPins(out string terrainProducer)
    {
        var text=Resources.Load<TextAsset>(ProducerResource);
        string revision=NeonReferenceWorldRevision.Enabled?NeonReferenceWorldRevision.Revision:"legacy";
#if UNITY_EDITOR
        return ReadProducerPins(text,ProducerResource,revision,false,out terrainProducer);
#else
        return ReadProducerPins(text,ProducerResource,revision,Application.isPlaying,out terrainProducer);
#endif
    }
    static string ReadProducerPins(TextAsset source,string resource,string revision,bool immutablePlayer,out string terrainProducer)
    {
        terrainProducer=null;if(source==null)return null;
        if(immutablePlayer&&cachedProducerAvailable&&ReferenceEquals(cachedProducerSource,source)&&cachedProducerResource==resource&&cachedProducerRevision==revision)
        {terrainProducer=cachedTerrainProducer;return cachedProducerHash;}
        var header=JsonUtility.FromJson<ProducerHeader>(source.text);
#if UNITY_EDITOR
        producerHeaderParses++;
#endif
        if(header?.producerPins!=null)foreach(var p in header.producerPins)if(p.path.Replace('\\','/')=="Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")terrainProducer=p.sha256;
        string producer=header?.producerPinsSha256;
        if(immutablePlayer)
        {
            cachedProducerSource=source;cachedProducerResource=resource;cachedProducerRevision=revision;cachedProducerHash=producer;cachedTerrainProducer=terrainProducer;cachedProducerAvailable=true;
        }
        return producer;
    }
#if UNITY_EDITOR
    // Native review calls the exact player-cache core with actual TextAssets.
    // Ordinary Edit/Play authoring calls above never use this review entry.
    public static string EditorReadProducerPinsPlayerPath(TextAsset source,string resource,string revision,out string terrainProducer)
        =>ReadProducerPins(source,resource,revision,true,out terrainProducer);
    public static void EditorResetProducerHeaderCache()=>ResetRuntimeProducerHeader();
    public static int EditorProducerHeaderParses=>producerHeaderParses;
#endif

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
