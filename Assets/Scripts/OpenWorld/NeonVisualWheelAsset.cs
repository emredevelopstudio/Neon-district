using UnityEngine;

// An actual extracted donor rim, normalized around its hub. X is the axle;
// positive X is the outside face. Tyres, brakes and wheel pivots stay original.
public sealed class NeonVisualWheelAsset : ScriptableObject
{
    public Mesh mesh;
    public Material[] materials;
    public string source, author, license;
}
