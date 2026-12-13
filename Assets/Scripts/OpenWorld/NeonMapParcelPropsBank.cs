using System;
using UnityEngine;

// Original licensed models on reviewed parcel surfaces only. A missing,
// unreviewed or stale bank never initiates a runtime placement search.
public sealed class NeonMapParcelPropsBank:ScriptableObject
{
    public const int Format=1;
    public const string ResourcePath="NeonMapParcelProps/Bank";
    public const string AssetPath="Assets/Resources/NeonMapParcelProps/Bank.asset";
    [Serializable] public sealed class Part
    {
        public Mesh mesh;public Material material;public int submesh;public Matrix4x4 localMatrix;
        public long triangles;
    }
    [Serializable] public sealed class Level {public float maximumDistance;public Part[] parts=Array.Empty<Part>();public long triangles;}
    [Serializable] public sealed class Entry
    {
        public string id,prefabPath,dependencyHash,sourceUrl,license,licenseUrl,sourceFilesJson,lodPolicy;
        public Bounds actualLocalBounds;public Level[] levels=Array.Empty<Level>();
    }
    [Serializable] public sealed class Placement
    {
        public string id,featureId,parcelId;public int entry,chunkX,chunkZ;public Matrix4x4 matrix;public Bounds bounds;
    }
    public int format=Format;
    public bool actualGeometryReviewed,approvedForRuntime;
    public string mapSha256,parcelGeometrySha256,buildingSha256,externalBankSha256,terrainGeometrySha256,terrainPolicyId,profileHash;
    public string urbanProducerPinsSha256,terrainProducerSha256,frontageGeometrySha256,acceptedFeaturesSha256,geometrySha256,sourceManifestJson;
    public string visualReplacementGeometrySha256;
    public Entry[] entries=Array.Empty<Entry>();public Placement[] placements=Array.Empty<Placement>();
}
