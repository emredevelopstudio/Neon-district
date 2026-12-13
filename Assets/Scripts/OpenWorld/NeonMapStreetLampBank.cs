using System;
using UnityEngine;

// New bank only; original imported glTF/normal/PBR assets are never rewritten.
public sealed class NeonMapStreetLampBank:ScriptableObject
{
    public const string ResourcePath="NeonMap/StreetLampBank";
    public const string SourceResource="Phase4StreetLamp/street_lamp_01_1k";
    public const string CandidatePath="Assets/Editor/NeonExactPreview/StreetLampBank.preview.asset";
    public const int Format=1;
    [Serializable] public sealed class Part
    {
        public string sourceName;
        public Matrix4x4 rootFromMesh;
        public Mesh near,middle,far;
        public Material[] day,night;
        public long nearTriangles,middleTriangles,farTriangles;
    }
    public int format=Format;
    public bool approvedForRuntime;
    public string sourceGltfSha256,sourceBinSha256,sourceManifestSha256,unityVersion;
    public Bounds rootBounds;
    public Vector3 bulbInRoot;
    public float rootHorizontalRadius;
    public Part[] parts=Array.Empty<Part>();
}
