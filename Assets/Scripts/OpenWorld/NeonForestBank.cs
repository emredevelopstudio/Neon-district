using System;
using UnityEngine;

/// <summary>Offline prepared, shared URP meshes. No model import or mesh simplification during driving.</summary>
public sealed class NeonForestBank : ScriptableObject
{
    [Serializable] public sealed class Part { public Mesh mesh; public Material material; }
    [Serializable] public sealed class Species
    {
        public string name;
        public Part[] near, middle;
        public Material[] views;
        public float aspect, heightFraction, baseFraction;
        public Vector3 crownOffset;
        public Vector3[] stem;
        public float[] stemRadius;
    }
    public Species[] species;
    public Part[] shrubs, ferns;
    public Part[] shrubsMiddle;
    // Depth-separated leaf slices from Evergreen16 and Broadleaf9, rooted on
    // the native trees. Both share one atlas and use the meadow wind shader.
    public Part firCrown, broadleafCrown;
    public Part[] nettles, wildflowers;
    public Mesh billboard;
    public Material trail;
}
