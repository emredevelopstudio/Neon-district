using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Closes the open sides of ground roads into the actual triangulated landscape.
/// The existing driving meshes, colliders, terrain and elevated motorway stay authoritative.</summary>
public static class NeonRoadGrounding
{
    public const string ChildName = "Road bed to terrain";
    public const float EmbedDepth = .025f;

    // Explicit ground-surface identities. Never infer ground ownership from asphalt:
    // the same material is also used by motorway decks, furniture and private plots.
    public static bool IsGroundRoad(string name) => name.StartsWith("Roads ", StringComparison.Ordinal) ||
        name.StartsWith("Regional road ", StringComparison.Ordinal) || name == "Mountain roadway" ||
        name == "Phase 5A road surface";

    public static int Build(Transform chunk)
    {
        int count = 0;
        foreach (MeshFilter source in chunk.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!IsGroundRoad(source.name) || source.sharedMesh == null || source.transform.Find(ChildName) != null) continue;
            var renderer = source.GetComponent<MeshRenderer>();
            if (renderer == null || renderer.sharedMaterial != NeonRoadSurface.Shared) continue;
            Mesh bed = CreateMesh(source);
            if (bed.vertexCount == 0) { Dispose(bed); continue; }
            var child = new GameObject(ChildName);
            child.transform.SetParent(source.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = bed;
            child.AddComponent<MeshRenderer>().sharedMaterial = renderer.sharedMaterial;
            child.AddComponent<OpenWorldGeneratedMesh>().mesh = bed;
            count++;
        }
        return count;
    }

    struct Edge : IEquatable<Edge>
    {
        public int A, B;
        public Edge(int a, int b) { A = Mathf.Min(a,b); B = Mathf.Max(a,b); }
        public bool Equals(Edge other) => A == other.A && B == other.B;
        public override bool Equals(object other) => other is Edge edge && Equals(edge);
        public override int GetHashCode() => unchecked(A * 397 ^ B);
    }
    sealed class Boundary { public Vector3 A, B; public int Count; }

    public static Mesh CreateMesh(MeshFilter source)
    {
        Vector3[] vertices = source.sharedMesh.vertices;
        int[] triangles = source.sharedMesh.triangles;
        var weld = new Dictionary<Vector3Int,int>();
        var ids = new int[vertices.Length];
        // Generators duplicate vertices at triangle/quad edges. Position welding
        // removes internal diagonals and shared edges rather than walling every triangle.
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = source.transform.TransformPoint(vertices[i]);
            Vector3 v = vertices[i];
            var key = new Vector3Int(Mathf.RoundToInt(v.x*1000f), Mathf.RoundToInt(v.y*1000f), Mathf.RoundToInt(v.z*1000f));
            if (!weld.TryGetValue(key, out int id)) { id = weld.Count; weld.Add(key,id); }
            ids[i] = id;
        }
        var edges = new Dictionary<Edge,Boundary>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
            float up = Vector3.Cross(vertices[b]-vertices[a], vertices[c]-vertices[a]).y;
            if (Mathf.Abs(up) < .0000001f) continue;
            if (up < 0f) { int swap = b; b = c; c = swap; }
            AddEdge(a,b); AddEdge(b,c); AddEdge(c,a);
        }
        void AddEdge(int a, int b)
        {
            if (ids[a] == ids[b]) return;
            var key = new Edge(ids[a],ids[b]);
            if (edges.TryGetValue(key,out Boundary edge)) edge.Count++;
            else edges.Add(key,new Boundary { A=vertices[a], B=vertices[b], Count=1 });
        }

        var positions = new List<Vector3>(); var uv = new List<Vector2>(); var indices = new List<int>();
        var cuts = new List<float>(); var fine = new List<float>();
        var ground = new Dictionary<Vector2,float>();
        foreach (Boundary edge in edges.Values)
        {
            if (edge.Count != 1) continue;
            Vector3 a = edge.A, b = edge.B;
            cuts.Clear(); cuts.Add(0f); cuts.Add(1f);
            GridCuts(cuts,a,b,4f); cuts.Sort();
            // The Ring uses 2 m terrain inside selected coarse cells. Subdivide
            // only there, including the terrain diagonals and coarse/fine joins.
            fine.Clear();
            for (int i = 1; i < cuts.Count; i++)
            {
                float from = cuts[i-1], to = cuts[i];
                if (to-from < .000001f) continue;
                Vector3 middle = Vector3.Lerp(a,b,(from+to)*.5f);
                if (!NeonRingSite.RefinesTerrainCell(Mathf.Floor(middle.x/20f)*20f,Mathf.Floor(middle.z/20f)*20f)) continue;
                var local = new List<float>();
                GridCuts(local,Vector3.Lerp(a,b,from),Vector3.Lerp(a,b,to),2f);
                foreach (float t in local) fine.Add(Mathf.Lerp(from,to,t));
            }
            cuts.AddRange(fine); cuts.Sort();
            float previous = 0f;
            for (int i = 1; i < cuts.Count; i++)
            {
                float next = cuts[i];
                if (next-previous < .000001f) continue;
                Vector3 ta = Vector3.Lerp(a,b,previous), tb = Vector3.Lerp(a,b,next);
                Vector3 ba = ta, bb = tb;
                ba.y = Mathf.Min(ta.y,GroundAt(ta))-EmbedDepth;
                bb.y = Mathf.Min(tb.y,GroundAt(tb))-EmbedDepth;
                int first = positions.Count;
                positions.Add(source.transform.InverseTransformPoint(ta));
                positions.Add(source.transform.InverseTransformPoint(ba));
                positions.Add(source.transform.InverseTransformPoint(tb));
                positions.Add(source.transform.InverseTransformPoint(bb));
                float length = Vector3.Distance(ta,tb);
                uv.Add(new Vector2(0f,ta.y)); uv.Add(new Vector2(0f,ba.y));
                uv.Add(new Vector2(length,tb.y)); uv.Add(new Vector2(length,bb.y));
                indices.Add(first); indices.Add(first+1); indices.Add(first+2);
                indices.Add(first+2); indices.Add(first+1); indices.Add(first+3);
                previous = next;
            }
        }
        float GroundAt(Vector3 p)
        {
            var key = new Vector2(p.x,p.z);
            if (!ground.TryGetValue(key,out float height)) { height=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z); ground.Add(key,height); }
            return height;
        }
        var mesh = new Mesh { name="Ground road closed edges", indexFormat=positions.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16 };
        mesh.SetVertices(positions); mesh.SetUVs(0,uv); mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;
    }
    static void GridCuts(List<float> cuts,Vector3 a,Vector3 b,float step)
    { AxisCuts(cuts,a.x,b.x,step); AxisCuts(cuts,a.z,b.z,step); AxisCuts(cuts,a.x+a.z,b.x+b.z,step); }
    static void AxisCuts(List<float> cuts,float a,float b,float step)
    {
        if (Mathf.Abs(b-a)<.000001f) return;
        int first=Mathf.FloorToInt(Mathf.Min(a,b)/step)+1, last=Mathf.CeilToInt(Mathf.Max(a,b)/step)-1;
        for(int i=first;i<=last;i++) { float t=(i*step-a)/(b-a); if(t>0f&&t<1f)cuts.Add(t); }
    }
    static void Dispose(Mesh mesh)
    { if(Application.isPlaying)UnityEngine.Object.Destroy(mesh);else UnityEngine.Object.DestroyImmediate(mesh); }
}
