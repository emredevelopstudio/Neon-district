using System;
using UnityEngine;

// Optional artist override. This adds no physics or weather simulation.
public sealed class NeonTyreSurface : MonoBehaviour
{
    public enum Kind { Unknown, Asphalt, Gravel, Grass, Soil }
    public Kind kind = Kind.Asphalt;
    [Range(0f, 1f)] public float wetness;
    public struct SampleData { public Kind kind; public float wetness; }
    // Empirical game grip factors, shared by all player WheelColliders.
    // Unknown colliders retain their authored dry grip.
    public static float DryGrip(Kind kind)
    {
        switch (kind) {
            case Kind.Gravel: return .72f;
            case Kind.Grass: return .55f;
            case Kind.Soil: return .60f;
            default: return 1f;
        }
    }
    public static SampleData Sample(Collider collider)
    {
        if (collider == null) return default;
        var surface = collider.GetComponentInParent<NeonTyreSurface>();
        if (surface != null) return new SampleData { kind = surface.kind, wetness = surface.wetness };
        string name = collider.name;
        if (collider.sharedMaterial != null) name += " " + collider.sharedMaterial.name;
        if (Has(name,"grass") || name == "Ground" || Has(name,"roadside")) return new SampleData { kind = Kind.Grass };
        if (Has(name,"gravel") || Has(name,"schotter")) return new SampleData { kind = Kind.Gravel };
        if (Has(name,"soil") || Has(name,"dirt") || Has(name,"erde")) return new SampleData { kind = Kind.Soil };
        if (Has(name,"road") || Has(name,"asphalt") || Has(name,"street") || Has(name,"driveway") || Has(name,"track surface") || Has(name,"motorway carriageways"))
            return new SampleData { kind = Kind.Asphalt, wetness = Has(name,"wet") ? 1f : 0f };
        return default;
    }
    private static bool Has(string value, string token) => value.IndexOf(token,StringComparison.OrdinalIgnoreCase) >= 0;
}
