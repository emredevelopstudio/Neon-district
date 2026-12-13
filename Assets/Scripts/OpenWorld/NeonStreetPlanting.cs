using UnityEngine;
using UnityEngine.Rendering;

internal static class NeonStreetPlanting
{
    // Source meshes have different pivots and proportions. Fit their photographed
    // foliage to the inside of a bed, with the lowest stems just below its rim.
    internal static void Place(Transform parent, NeonForestBank.Part part, Vector3 soil,
        Vector3 span, float yaw)
    {
        var bounds = part.mesh.bounds;
        var scale = new Vector3(span.x / bounds.size.x, span.y / bounds.size.y, span.z / bounds.size.z);
        var pivot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        var rotation = Quaternion.Euler(0, yaw, 0);
        var plant = new GameObject(part.mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
        plant.transform.SetParent(parent, false);
        plant.transform.SetLocalPositionAndRotation(soil - rotation * Vector3.Scale(pivot, scale), rotation);
        plant.transform.localScale = scale;
        plant.GetComponent<MeshFilter>().sharedMesh = part.mesh;
        var renderer = plant.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = part.material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }
}
