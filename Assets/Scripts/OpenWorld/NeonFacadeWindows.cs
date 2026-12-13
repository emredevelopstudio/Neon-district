using System.Collections.Generic;
using UnityEngine;

// Existing window quads carry frames and occupied rooms in one opaque pass.
public static class NeonFacadeWindows
{
    static Material material;
    public static Material Get(Material fallback)
    {
        if (material != null) return material;
        var shader = Resources.Load<Shader>("NeonCity50/FacadeWindows");
        if (shader == null || !shader.isSupported) return fallback;
        return material = new Material(shader) { name = "City shared framed windows" };
    }

    public static void ApplyCoordinates(Mesh mesh, List<Vector3> vertices, Vector3 worldOrigin)
    {
        var uv = new List<Vector2>(vertices.Count);
        var style = new List<Vector2>(vertices.Count);
        for (int i = 0; i < vertices.Count; i += 4)
        {
            Vector3 center = (vertices[i] + vertices[i + 2]) * .5f + worldOrigin;
            // Quantize to centimetres so rebuilt chunks use exactly the same rooms.
            uint seed = unchecked((uint)(Mathf.RoundToInt(center.x * 100) * 73856093 ^
                Mathf.RoundToInt(center.y * 100) * 19349663 ^ Mathf.RoundToInt(center.z * 100) * 83492791));
            seed ^= seed >> 16;
            Vector2 variant = new Vector2((seed & 255) / 255f, ((seed >> 8) & 255) / 255f);
            uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.one); uv.Add(Vector2.right);
            for (int corner = 0; corner < 4; corner++) style.Add(variant);
        }
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, style);
    }
}
