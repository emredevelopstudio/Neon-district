using System.Collections.Generic;
using UnityEngine;

/// <summary>Track-owned visual markings; all collision surfaces stay untouched.</summary>
public sealed class NeonRidgePitDecor : MonoBehaviour
{
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> materials = new List<Material>();
    private NeonRidgeCircuit circuit;

    public void Build(NeonRidgeCircuit track)
    {
        circuit = track;
        Physics.SyncTransforms();
        var white = Material(new Color(.89f, .88f, .82f));
        var dark = Material(new Color(.055f, .06f, .065f));
        var yellow = Material(new Color(.82f, .65f, .13f));
        var lines = new List<Vector3>(); var whiteTriangles = new List<int>();
        var yellowLines = new List<Vector3>(); var yellowTriangles = new List<int>();

        // Only the parallel portion of the pit lane is painted. In particular,
        // its merging ends and the paddock opening are not painted shut.
        for (int i = 690; i < 740; i++)
        {
            int n = i % NeonRidgeCircuit.Samples, next = (n + 1) % NeonRidgeCircuit.Samples;
            Vector3 p = track.PitPoint(n), q = track.PitPoint(next), a = Side(n), b = Side(next);
            AddStrip(lines, whiteTriangles, p, q, a, b, 4.42f, .09f, "Pit lane");
            if (!(n >= 716 || n <= 3))
                AddStrip(yellowLines, yellowTriangles, p, q, a, b, -4.42f, .09f, "Pit lane");
        }

        // Parking/working bay dividers sit on the real paddock collider.
        // Missing surface hits skip a decorative quad rather than placing a
        // floating mark or altering any vehicle collision.
        for (int garage = -1; garage <= 1; garage++)
        {
            int n = (garage * 4 + NeonRidgeCircuit.Samples) % NeonRidgeCircuit.Samples;
            Vector3 p = track.Point(n), side = Side(n), forward = FlatForward(n);
            for (int boundary = 0; boundary <= 4; boundary++)
            {
                Vector3 along = forward * ((boundary - 2f) * 2.7f);
                Vector3 a = p + along + side * -25.6f, b = p + along + side * -28.3f;
                AddGroundQuad(lines, whiteTriangles,
                    a - forward*.055f, a + forward*.055f, b - forward*.055f, b + forward*.055f, "Paddock floor");
            }
        }
        CreateMesh("Pit and paddock white markings", lines, whiteTriangles, white);
        CreateMesh("Pit lane outer yellow marking", yellowLines, yellowTriangles, yellow);

        var checks = new List<Vector3>(); var lightChecks = new List<int>(); var darkChecks = new List<int>();
        Vector3 start = track.Point(0), sf = FlatForward(0), ss = Side(0);
        const int columns = 22; const float width = 10.6f;
        for (int row = 0; row < 2; row++) for (int column = 0; column < columns; column++)
        {
            float left = -width*.5f + width*column/columns, right = -width*.5f + width*(column+1)/columns;
            float back = (row-1)*.38f, front = row*.38f;
            AddGroundQuad(checks, (row+column)%2 == 0 ? lightChecks : darkChecks,
                start+ss*left+sf*back, start+ss*right+sf*back,
                start+ss*left+sf*front, start+ss*right+sf*front, "Road");
        }
        bool completeStart = checks.Count == columns * 2 * 4;
        if (completeStart)
        {
            CreateMesh("Start finish chequered light", checks, lightChecks, white);
            CreateMesh("Start finish chequered dark", checks, darkChecks, dark);
            // Replace only the previous visual stripe after all cells are
            // grounded. The original remains visible if any probe failed.
            var oldStripe = transform.Find("Start finish stripe");
            var renderer = oldStripe != null ? oldStripe.GetComponent<Renderer>() : null;
            if (renderer != null) renderer.enabled = false;
        }
        else Debug.LogWarning("Neon Ridge chequered start skipped; original stripe preserved (ground probes failed)");
        BuildPitSign(675, white, dark);
        Debug.Log("Neon Ridge pit decor: whiteQuads=" + (whiteTriangles.Count/6) + " yellowQuads=" + (yellowTriangles.Count/6) +
            " chequeredStart=" + completeStart + " visual 60 km/h board");
    }

    private Vector3 FlatForward(int n)
    {
        Vector3 forward = circuit.Forward(n); forward.y = 0f; return forward.normalized;
    }
    private Vector3 Side(int n) { Vector3 f = FlatForward(n); return new Vector3(-f.z, 0f, f.x); }
    private void AddStrip(List<Vector3> vertices, List<int> triangles, Vector3 p, Vector3 q,
        Vector3 a, Vector3 b, float offset, float halfWidth, string surface)
    {
        AddGroundQuad(vertices, triangles, p+a*(offset-halfWidth), p+a*(offset+halfWidth),
            q+b*(offset-halfWidth), q+b*(offset+halfWidth), surface);
    }
    private void AddGroundQuad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d, string surface)
    {
        if (!Surface(ref a, surface) || !Surface(ref b, surface) || !Surface(ref c, surface) || !Surface(ref d, surface)) return;
        int index = vertices.Count;
        vertices.Add(transform.InverseTransformPoint(a)); vertices.Add(transform.InverseTransformPoint(b));
        vertices.Add(transform.InverseTransformPoint(c)); vertices.Add(transform.InverseTransformPoint(d));
        triangles.Add(index); triangles.Add(index+1); triangles.Add(index+2);
        triangles.Add(index+1); triangles.Add(index+3); triangles.Add(index+2);
    }
    private bool Surface(ref Vector3 point, string expected)
    {
        foreach (var hit in Physics.RaycastAll(point + Vector3.up*8f, Vector3.down, 16f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider != null && hit.collider.name == expected && hit.collider.transform.IsChildOf(transform))
            { point.y = hit.point.y + .045f; return true; }
        return false;
    }
    private void BuildPitSign(int n, Material white, Material dark)
    {
        Vector3 forward = FlatForward(n), side = Side(n);
        var root = new GameObject("Pit lane speed sign (visual only)"); root.transform.SetParent(transform, false);
        root.transform.SetPositionAndRotation(circuit.PitPoint(n) - side*5.7f + Vector3.up*.15f, Quaternion.LookRotation(forward, Vector3.up));
        AddSignQuad(root.transform, "Pit sign post", -.055f, .055f, 0f, 2.3f, dark);
        AddSignQuad(root.transform, "Pit sign face", -.9f, .9f, 1.6f, 2.45f, white);
        var label = new GameObject("Pit speed lettering"); label.transform.SetParent(root.transform, false);
        label.transform.localPosition = new Vector3(0, 2.03f, -.025f);
        var text = label.AddComponent<TextMesh>(); text.text = "PIT LANE\nMAX 60 km/h";
        text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
        text.characterSize = .060f; text.fontSize = 42; text.color = new Color(.04f, .04f, .04f);
    }
    private void AddSignQuad(Transform parent, string name, float left, float right, float bottom, float top, Material material)
    {
        var mesh = new Mesh { name = name }; meshes.Add(mesh);
        mesh.vertices = new[] { new Vector3(left,bottom,0), new Vector3(right,bottom,0), new Vector3(left,top,0), new Vector3(right,top,0) };
        mesh.triangles = new[] { 0,2,1,1,2,3 }; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
    }
    private Material Material(Color color)
    {
        var result = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (result.HasProperty("_BaseColor")) result.SetColor("_BaseColor", color);
        if (result.HasProperty("_Color")) result.SetColor("_Color", color);
        materials.Add(result); return result;
    }
    private void CreateMesh(string name, List<Vector3> vertices, List<int> triangles, Material material)
    {
        if (triangles.Count == 0) return;
        var mesh = new Mesh { name = name }; meshes.Add(mesh);
        mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var go = new GameObject(name); go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
    }
    private void OnDestroy()
    {
        foreach (var mesh in meshes) if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
        foreach (var material in materials) if (material != null) { if (Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
    }
}
