using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One shared low-poly mesh for cars outside the detailed online view.
internal sealed class NeonRemoteVehicleSilhouette
{
    private static Mesh mesh;
    private static Material glass, tires;
    private static readonly Material[] paint = new Material[5];

    private readonly MeshRenderer renderer;
    private readonly Material[] materials = new Material[3];
    internal GameObject Root { get; }
    private bool shadowOnly;
    internal void SetShadowOnly(bool value)
    {
        if(value==shadowOnly)return;shadowOnly=value;
        renderer.shadowCastingMode=value?ShadowCastingMode.ShadowsOnly:ShadowCastingMode.Off;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        mesh = null;
        glass = tires = null;
        System.Array.Clear(paint, 0, paint.Length);
    }

    internal NeonRemoteVehicleSilhouette(Transform parent, int style)
    {
        if (mesh == null) mesh = BuildMesh();
        Root = new GameObject("Online-Auto · Ferndarstellung");
        Root.transform.SetParent(parent, false);
        Root.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = Root.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        glass ??= Surface("Online glass", new Color(.08f, .115f, .14f), .6f);
        tires ??= Surface("Online tires", new Color(.038f, .038f, .039f), .15f);
        materials[1] = glass;
        materials[2] = tires;
        Repaint(style);
    }

    internal void Repaint(int style)
    {
        int index = Mathf.Max(0, style) % paint.Length;
        paint[index] ??= Surface("Online paint " + index,
            index == 0 ? new Color(.34f, .38f, .43f) : NeonTuningProfile.OnlinePaintColor(index), .42f);
        materials[0] = paint[index];
        renderer.sharedMaterials = materials;
    }

    private static Material Surface(string name, Color color, float smoothness)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, color = color };
        material.SetFloat("_Smoothness", smoothness);
        return material;
    }

    private static Mesh BuildMesh()
    {
        var verts = new List<Vector3>(256);
        var parts = new[] { new List<int>(), new List<int>(), new List<int>() };
        void Quad(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int at = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            parts[part].Add(at); parts[part].Add(at + 1); parts[part].Add(at + 2);
            parts[part].Add(at); parts[part].Add(at + 2); parts[part].Add(at + 3);
        }
        void Shell(float halfWidth, float bottom, float back, float front,
            float roofWidth, float top, float roofBack, float roofFront, int side, int roof)
        {
            var a = new Vector3(-halfWidth, bottom, back);
            var b = new Vector3(halfWidth, bottom, back);
            var c = new Vector3(halfWidth, bottom, front);
            var d = new Vector3(-halfWidth, bottom, front);
            var e = new Vector3(-roofWidth, top, roofBack);
            var f = new Vector3(roofWidth, top, roofBack);
            var g = new Vector3(roofWidth, top, roofFront);
            var h = new Vector3(-roofWidth, top, roofFront);
            Quad(side, a, e, f, b); Quad(side, b, f, g, c);
            Quad(side, c, g, h, d); Quad(side, d, h, e, a);
            Quad(roof, e, h, g, f);
        }
        Shell(.87f, -.45f, -2.16f, 2.19f, .92f, .04f, -2.06f, 2.05f, 0, 0);
        Shell(.76f, .038f, -1.53f, 1.18f, .64f, .57f, -.85f, .42f, 1, 0);
        foreach (int side in new[] { -1, 1 })
        foreach (float z in new[] { -1.36f, 1.38f })
        {
            const int segments = 8;
            float outside = side * .94f, inside = side * .72f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * (2f * Mathf.PI / segments), b = (i + 1) * (2f * Mathf.PI / segments);
                var from = new Vector3(outside, -.38f + Mathf.Cos(a) * .32f, z + Mathf.Sin(a) * .32f);
                var to = new Vector3(outside, -.38f + Mathf.Cos(b) * .32f, z + Mathf.Sin(b) * .32f);
                var innerFrom = new Vector3(inside, from.y, from.z);
                var innerTo = new Vector3(inside, to.y, to.z);
                var center = new Vector3(outside, -.38f, z);
                if (side > 0) { Quad(2, from, innerFrom, innerTo, to); Quad(2, center, from, to, center); }
                else { Quad(2, to, innerTo, innerFrom, from); Quad(2, center, to, from, center); }
            }
        }
        var result = new Mesh { name = "Shared online car silhouette" };
        result.SetVertices(verts);
        result.subMeshCount = parts.Length;
        for (int i = 0; i < parts.Length; i++) result.SetTriangles(parts[i], i);
        result.RecalculateNormals();
        result.UploadMeshData(true);
        return result;
    }
}
