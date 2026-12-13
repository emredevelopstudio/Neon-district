using System;
using UnityEngine;

// Explicit, inspected source assemblies. No runtime mesh cutting or guessed
// name matching: an unsupported vehicle keeps its original model intact.
public sealed class NeonVehicleOpeningCatalog : ScriptableObject
{
    public enum Kind { LeftDoor, RightDoor, Hood, Boot }
    public string vehicleId, resourcePath, sourceSha256;
    public bool approved;
    public Panel[] panels=Array.Empty<Panel>();
    public string courtesyAnchor;
    public Vector3 courtesyLocalPosition;
    [Serializable] public sealed class Panel
    {
        public Kind kind;
        public string label,hingeAnchor;
        public string focusAnchor;
        public Vector3 focusLocalPosition;
        public Vector3 hingeLocalPosition,axis;
        public float angle;
        public Part[] parts=Array.Empty<Part>();
    }
    [Serializable] public sealed class Part { public string renderer;public int vertices; }
}
