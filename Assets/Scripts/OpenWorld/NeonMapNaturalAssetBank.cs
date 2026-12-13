using System;
using UnityEngine;

public sealed class NeonMapNaturalAssetBank:ScriptableObject
{
    public const string Resource="NeonMapNaturalAssets/Bank";
    public int format=1;
    public bool geometryReviewed;
    public string mapSha256,sourceManifestSha256,geometrySha256,scope;
    public string terrainGeometrySha256,profileHash,buildingSha256,parcelGeometrySha256,urbanProducerPinsSha256;
    public int poiRevision;
    [Serializable] public sealed class Part {public Mesh mesh;public Material[] materials;}
    [Serializable] public sealed class Species
    {
        public string id,source,license;
        public Part[] near,middle,far;
        public Mesh trunk;
        public Bounds bounds;
        public float actualVertexRadius;
        public long[] triangles;
        public bool tree;
    }
    [Serializable] public sealed class Placement
    {
        public string id,mapFillId,district;
        public int species,chunkX,chunkZ;
        public Vector3 position;
        public float yaw,scale=1;
        public Matrix4x4 Matrix=>Matrix4x4.TRS(position,Quaternion.Euler(0,yaw,0),Vector3.one*scale);
    }
    public Species[] species=Array.Empty<Species>();
    public Placement[] placements=Array.Empty<Placement>();
}
