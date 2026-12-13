using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Only the original, authored garage street is affected. URP's additional
// lights are evaluated at vertices on this project, so replacing just its
// visual cube mesh with a finer, coplanar top surface lets existing point
// lights illuminate the pavement. The original BoxCollider is never touched.
public sealed class NeonPhase43RoadLightingMesh : MonoBehaviour
{
    private MeshFilter filter;
    private Mesh original;
    private Mesh refined;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-phase43-skip-road-refine") >= 0) return;
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var road = GameObject.Find("Original workshop road");
        if (road == null || road.GetComponent<NeonPhase43RoadLightingMesh>() != null) return;
        road.AddComponent<NeonPhase43RoadLightingMesh>();
    }

    private void Start()
    {
        filter = GetComponent<MeshFilter>();
        var collider = GetComponent<BoxCollider>();
        if (filter == null || filter.sharedMesh == null || collider == null)
        {
            Debug.LogWarning("PHASE43 ROAD LIGHT: expected original road mesh or collider missing; unchanged.");
            return;
        }
        original = filter.sharedMesh;
        if (!original.isReadable || original.subMeshCount != 1)
        {
            Debug.LogWarning("PHASE43 ROAD LIGHT: original road mesh is not readable or has multiple submeshes; unchanged.");
            return;
        }

        Vector3[] sourceVertices = original.vertices;
        Vector3[] sourceNormals = original.normals;
        Vector2[] sourceUV = original.uv;
        Vector4[] sourceTangents = original.tangents;
        int[] sourceTriangles = original.triangles;
        if (sourceVertices.Length != sourceNormals.Length || sourceVertices.Length != sourceUV.Length)
        {
            Debug.LogWarning("PHASE43 ROAD LIGHT: original mesh has incomplete attributes; unchanged.");
            return;
        }

        // This is intentionally limited to the known cube with top at y=.5.
        // Preserve its exact four corner UVs, sides, bottom and BoxCollider.
        var corners = new Vector2[4];
        var found = new bool[4];
        Vector4 topTangent = new Vector4(1f, 0f, 0f, -1f);
        for (int i = 0; i < sourceVertices.Length; i++)
        {
            Vector3 v = sourceVertices[i];
            if (sourceNormals[i].y < .99f || Mathf.Abs(v.y - .5f) > .001f ||
                Mathf.Abs(Mathf.Abs(v.x) - .5f) > .001f || Mathf.Abs(Mathf.Abs(v.z) - .5f) > .001f) continue;
            int index = (v.x > 0f ? 1 : 0) + (v.z > 0f ? 2 : 0);
            corners[index] = sourceUV[i]; found[index] = true;
            if (sourceTangents.Length == sourceVertices.Length) topTangent = sourceTangents[i];
        }
        if (!found[0] || !found[1] || !found[2] || !found[3])
        {
            Debug.LogWarning("PHASE43 ROAD LIGHT: unexpected top-face topology; unchanged.");
            return;
        }

        var vertices = new List<Vector3>(sourceVertices);
        var normals = new List<Vector3>(sourceNormals);
        var uv = new List<Vector2>(sourceUV);
        var tangents = new List<Vector4>();
        for (int i = 0; i < sourceVertices.Length; i++)
            tangents.Add(sourceTangents.Length == sourceVertices.Length ? sourceTangents[i] : new Vector4(1f, 0f, 0f, -1f));
        var triangles = new List<int>(sourceTriangles.Length);
        int removed = 0;
        for (int i = 0; i + 2 < sourceTriangles.Length; i += 3)
        {
            int a = sourceTriangles[i], b = sourceTriangles[i + 1], c = sourceTriangles[i + 2];
            bool top = sourceNormals[a].y > .99f && sourceNormals[b].y > .99f && sourceNormals[c].y > .99f &&
                Mathf.Abs(sourceVertices[a].y - .5f) < .001f && Mathf.Abs(sourceVertices[b].y - .5f) < .001f && Mathf.Abs(sourceVertices[c].y - .5f) < .001f;
            if (top) { removed++; continue; }
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
        if (removed != 2)
        {
            Debug.LogWarning("PHASE43 ROAD LIGHT: unexpected top-face triangles; unchanged.");
            return;
        }

        // Bound the runtime cost and avoid high-density geometry elsewhere.
        int xSteps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(transform.lossyScale.x) / 2f), 1, 16);
        int zSteps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(transform.lossyScale.z) / 2f), 1, 100);
        int start = vertices.Count;
        for (int z = 0; z <= zSteps; z++)
        for (int x = 0; x <= xSteps; x++)
        {
            float fx = (float)x / xSteps, fz = (float)z / zSteps;
            vertices.Add(new Vector3(fx - .5f, .5f, fz - .5f));
            normals.Add(Vector3.up);
            uv.Add(Vector2.Lerp(Vector2.Lerp(corners[0], corners[1], fx), Vector2.Lerp(corners[2], corners[3], fx), fz));
            tangents.Add(topTangent);
        }
        for (int z = 0; z < zSteps; z++)
        for (int x = 0; x < xSteps; x++)
        {
            int a = start + z * (xSteps + 1) + x, b = a + xSteps + 1;
            triangles.Add(a); triangles.Add(b); triangles.Add(b + 1);
            triangles.Add(a); triangles.Add(b + 1); triangles.Add(a + 1);
        }
        refined = new Mesh { name = "Phase43 vertex-lit workshop road", indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        refined.SetVertices(vertices); refined.SetNormals(normals); refined.SetUVs(0, uv);
        refined.SetTangents(tangents); refined.SetTriangles(triangles, 0); refined.RecalculateBounds();
        filter.sharedMesh = refined;
        Debug.Log("PHASE43 ROAD LIGHT: workshop road visual top refined " + xSteps + "x" + zSteps + "; original BoxCollider unchanged; visual illumination requires player verification.");
    }

    private void OnDestroy()
    {
        if (filter != null && filter.sharedMesh == refined) filter.sharedMesh = original;
        if (refined != null) Destroy(refined);
    }
}
