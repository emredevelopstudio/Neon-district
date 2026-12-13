using System;
using UnityEngine;

// Appended save indices. Existing performance/chassis indices are never moved.
internal static class NeonVisualParts
{
    internal const int First = 61, Count = 13, End = First + Count;
    internal const int MaxSavedVariant = 31;
    internal static NeonFittedVisualCatalog Catalog(string id) => string.IsNullOrEmpty(id) ? null :
        Resources.Load<NeonFittedVisualCatalog>("FittedOptics/" + id + "/Catalog");
    internal static bool EnabledFor(string id)
    { var catalog=Catalog(id); return Approved(catalog) && catalog.markers.Length>0 && catalog.variants.Length>0; }
    internal static bool Approved(NeonFittedVisualCatalog catalog)
    {
#if NEON_OPTICS_QA
        return catalog!=null;
#else
        return catalog!=null && catalog.approved;
#endif
    }
    internal static readonly string[] Names = { "Frontstoßstange", "Frontsplitter", "Motorhaube", "Felgen Vorderachse", "Felgen Hinterachse", "Seitenschweller links", "Seitenschweller rechts", "Kotflügel / Bodykit", "Heckstoßstange", "Diffusor", "Spoiler", "Auspuffendrohre", "Rückleuchten" };
    internal readonly struct Point
    {
        internal readonly int Slot;
        internal readonly Vector3 Position, Normal;
        internal readonly string Label;
        internal readonly Transform Anchor;
        internal readonly Vector3 AnchorLocalPosition;
        internal Point(int slot, Vector3 position, Vector3 normal, string label = null,Transform anchor=null,Vector3 anchorLocalPosition=default)
        { Slot = slot; Position = position; Normal = normal; Label = label ?? Names[slot];Anchor=anchor;AnchorLocalPosition=anchorLocalPosition; }
        internal Vector3 PositionNow(Transform chassis)=>Anchor!=null?chassis.InverseTransformPoint(Anchor.TransformPoint(AnchorLocalPosition)):Position;
    }
    internal static Point[] Points(Bounds b, Vector3[] wheels)
    {
        float x=b.extents.x, y=b.min.y, h=b.size.y, f=b.max.z, r=b.min.z;
        return new[] {
            new Point(0,new Vector3(0,y+h*.36f,f),Vector3.forward),
            new Point(1,new Vector3(-x*.55f,y+h*.18f,f),Vector3.forward),
            new Point(2,new Vector3(0,y+h*.63f,Mathf.Lerp(b.center.z,f,.53f)),Vector3.up),
            new Point(3,wheels[0],Vector3.left,"Felgen Vorderachse · beide Räder"),
            new Point(4,wheels[2],Vector3.left,"Felgen Hinterachse · beide Räder"),
            new Point(5,new Vector3(b.min.x,y+h*.22f,b.center.z),Vector3.left),
            new Point(6,new Vector3(b.max.x,y+h*.22f,b.center.z),Vector3.right),
            new Point(7,new Vector3(-x,y+h*.48f,wheels[0].z),Vector3.left,"Kotflügel links / Bodykit"),
            new Point(7,new Vector3(x,y+h*.48f,wheels[1].z),Vector3.right,"Kotflügel rechts / Bodykit"),
            new Point(8,new Vector3(0,y+h*.37f,r),Vector3.back),
            new Point(9,new Vector3(x*.5f,y+h*.18f,r),Vector3.back),
            new Point(10,new Vector3(0,y+h*.65f,Mathf.Lerp(b.center.z,r,.83f)),Vector3.back),
            new Point(11,new Vector3(-x*.55f,y+h*.22f,r),Vector3.back)
        };
    }
}
