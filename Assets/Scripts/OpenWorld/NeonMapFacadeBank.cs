using System;
using UnityEngine;

// A visual-only bank. The original model/pose/LOD/collider banks remain owners
// of geometry; entries here only substitute shared materials and locate signs.
public sealed class NeonMapFacadeBank:ScriptableObject
{
    public const int CurrentFormat=1;
    public const string ResourcePath="NeonMapFacade/Treatment";
    public int format=CurrentFormat;
    public bool reviewed;
    public string policyHash,buildingSha256,sourceBankSha256,mapSha256;
    public MaterialBinding[] bindings=Array.Empty<MaterialBinding>();
    public Material distantWindowMaterial,signMaterial;
    public Mesh signMesh;
    public Sign[] signs=Array.Empty<Sign>();
    [Serializable] public sealed class MaterialBinding
    {public Material source,replacement;public string sourceAsset,sourceHash,role,finishKey;}
    [Serializable] public sealed class Sign
    {
        public string id,buildingId;
        public Matrix4x4 matrix;
        public Vector3 center;
        public int chunkX,chunkZ,label;
        public float radius;
    }
}
