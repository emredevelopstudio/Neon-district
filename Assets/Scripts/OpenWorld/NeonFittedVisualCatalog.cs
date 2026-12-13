using System;
using UnityEngine;

// Baked in the vehicle's original renderer frames. No runtime cutting,
// deformation or guessed exhaust/wheel scaling is permitted here.
public sealed class NeonFittedVisualCatalog : ScriptableObject
{
    public string vehicleId;
    public bool approved;
    public Bounds bodyBounds;
    public Marker[] markers = Array.Empty<Marker>();
    public Variant[] variants = Array.Empty<Variant>();

    [Serializable] public sealed class Marker
    {
        public int slot;
        public string label, anchor;
        public Vector3 localPosition, normal;
        // Optional opposite-side hotspot for one logical axle selection.
        public string oppositeAnchor;
        public Vector3 oppositeLocalPosition, oppositeNormal;
    }
    [Serializable] public sealed class Variant
    {
        // 1 and 2 belonged to the rejected generator. Never reuse these IDs:
        // an old save must not silently install a different replacement part.
        public int saveId, slot;
        public string label, description, source, author, license;
        public Attachment[] attachments = Array.Empty<Attachment>();
    }
    [Serializable] public sealed class Attachment
    {
        public string anchor;
        public string[] hiddenRenderers = Array.Empty<string>();
        public GameObject prefab;
    }
}
