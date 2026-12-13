using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Diagnostic-only candidate. The caller must first build the unchanged Phase43
// row, and must invoke this method only for an explicitly requested experiment.
// LOD0 is the original row; LOD1 retains the original three-dimensional
// windows, doors and cornices while simplifying exactly planar wall modules.
// LOD2/3 are intentionally not claimed: a validated texture bake is still needed.
// This implementation loads the source catalogue and combines meshes at run
// time; even if its visuals pass, it is not a finished streaming optimization.
public static class NeonPhase44RowLodCandidate
{
    private const string RowName = "Phase 4.3 northern street frontage";
    private const string CataloguePath = "Phase4Facade/modular_urban_apartments_facade_1k";
    private static readonly float[] Centers = { 30.4f, 45.4f, 60.7f };
    private static readonly float[] Widths = { 14.4f, 15.6f, 15f };
    private static readonly float[] SourceZ = { 21f, 41f, 61f };
    private static readonly int[] Floors = { 3, 4, 3 };

    public static bool TryInstall(Transform parent)
    {
        if (parent == null) return false;
        Transform row = parent.Find(RowName);
        if (row == null || row.GetComponent<LODGroup>() != null)
        { Debug.LogWarning("PHASE44 ROW LOD: original row absent or already grouped; unchanged"); return false; }
        var baked = Resources.Load<GameObject>("Phase4Baked/ShowcaseBuildings");
        var catalogueAsset = Resources.Load<GameObject>(CataloguePath);
        if (baked == null || catalogueAsset == null)
        { Debug.LogWarning("PHASE44 ROW LOD: required original assets absent; unchanged"); return false; }

        GameObject catalogue = null, candidateRoot = null;
        LODGroup createdGroup = null;
        var originalRenderers = new List<Renderer>();
        var originalEnabled = new List<bool>();
        var reducedMeshes = new Dictionary<Mesh, Mesh>();
        var createdMeshes = new List<Mesh>();
        try
        {
            var shellMaterials = new HashSet<Material>();
            for (int i = 1; i <= 3; i++)
            {
                var house = baked.transform.Find("Modular house " + i);
                var volume = house == null ? null : house.Find("Building volume");
                var renderer = volume == null ? null : volume.GetComponent<MeshRenderer>();
                if (renderer == null || renderer.sharedMaterial == null)
                    throw new InvalidOperationException("original shell material missing");
                shellMaterials.Add(renderer.sharedMaterial);
            }
            foreach (var renderer in row.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name.StartsWith("Phase43 frontage batch", StringComparison.Ordinal) &&
                    renderer.sharedMaterial != null && !shellMaterials.Contains(renderer.sharedMaterial))
                { originalRenderers.Add(renderer); originalEnabled.Add(renderer.enabled); }
            if (originalRenderers.Count == 0) throw new InvalidOperationException("original facade batches missing");

            catalogue = UnityEngine.Object.Instantiate(catalogueAsset);
            catalogue.name = "Temporary Phase44 LOD source catalogue";
            catalogue.SetActive(false);
            var modules = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var node in catalogue.GetComponentsInChildren<Transform>(true))
                if (!modules.ContainsKey(node.name)) modules.Add(node.name, node);
            string[] required = { "wall_standard_standard_01", "wall_door_centered_small_01",
                "door_centered_small_01", "wall_window_centered_small_01", "window_centered_small_01",
                "wall_window_centered_large_01", "window_centered_large_01",
                "wall_window_centered_double_01", "window_centered_double_01",
                "cornice_standard_standard_01", "crown_standard_standard_01" };
            foreach (string name in required)
                if (!modules.ContainsKey(name)) throw new InvalidOperationException("catalogue module missing: " + name);
            var reference = modules["wall_standard_standard_01"].GetComponentInChildren<MeshFilter>(true);
            if (reference == null || reference.sharedMesh == null) throw new InvalidOperationException("reference wall missing");
            float moduleOffset = -reference.sharedMesh.bounds.max.x;
            var groups = new Dictionary<Material, List<CombineInstance>>();
            Quaternion facingRoad = Quaternion.Euler(0f, -90f, 0f);

            void AddPart(Transform module, Matrix4x4 placement, bool simplifyWall)
            {
                var filters = module.GetComponentsInChildren<MeshFilter>(true);
                if (filters.Length == 0) throw new InvalidOperationException("module has no meshes: " + module.name);
                foreach (var filter in filters)
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    Mesh mesh = filter.sharedMesh;
                    if (mesh == null || renderer == null || !mesh.isReadable)
                        throw new InvalidOperationException("unreadable or missing module mesh: " + module.name);
                    if (simplifyWall)
                    {
                        if (!reducedMeshes.TryGetValue(mesh, out Mesh reduced))
                        {
                            if (!NeonPhase44PlanarWallReducer.TryReduce(mesh, out reduced, out string why))
                                throw new InvalidOperationException("wall reduction rejected " + module.name + ": " + why);
                            reducedMeshes.Add(mesh, reduced);
                        }
                        mesh = reduced;
                    }
                    var materials = renderer.sharedMaterials;
                    if (materials.Length < mesh.subMeshCount) throw new InvalidOperationException("material count mismatch: " + module.name);
                    Matrix4x4 relative = module.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        Material material = materials[sub];
                        if (material == null) throw new InvalidOperationException("module material missing: " + module.name);
                        if (!groups.TryGetValue(material, out var list)) groups.Add(material, list = new List<CombineInstance>());
                        list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = placement * relative });
                    }
                }
            }
            for (int i = 0; i < 3; i++)
            {
                Matrix4x4 lot = Matrix4x4.TRS(new Vector3(Centers[i], 0f, 125f),
                    Quaternion.Euler(0f, -90f, 0f), new Vector3(1f, 1f, Widths[i] / 15f));
                Matrix4x4 recenter = Matrix4x4.Translate(new Vector3(-17.1f, 0f, -SourceZ[i]));
                var faces = new List<Matrix4x4> { lot * recenter,
                    lot * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f)) * recenter };
                if (i == 2)
                    faces.Add(lot * Matrix4x4.TRS(new Vector3(0f, 0f, -1.6f), Quaternion.Euler(0f, -90f, 0f),
                        new Vector3(1f, 1f, 11.8f / 15f)) * recenter);
                float startZ = SourceZ[i] - 7.5f;
                foreach (var face in faces)
                for (int column = 0; column < 5; column++)
                {
                    float along = (column + 1) * 3f + moduleOffset;
                    for (int floor = 0; floor < Floors[i]; floor++)
                    {
                        string wall, opening;
                        if (floor == 0 && column == 2) { wall = "wall_door_centered_small_01"; opening = "door_centered_small_01"; }
                        else if ((column + i + floor) % 3 == 0) { wall = "wall_window_centered_double_01"; opening = "window_centered_double_01"; }
                        else if ((column + i) % 2 == 0) { wall = "wall_window_centered_large_01"; opening = "window_centered_large_01"; }
                        else { wall = "wall_window_centered_small_01"; opening = "window_centered_small_01"; }
                        Vector3 at = new Vector3(10.65f, .04f + floor * 3f, startZ) + facingRoad * new Vector3(along, 0f, 0f);
                        AddPart(modules[wall], face * Matrix4x4.TRS(at, facingRoad, Vector3.one), true);
                        AddPart(modules[opening], face * Matrix4x4.TRS(at, facingRoad, Vector3.one), false);
                        if (floor < Floors[i] - 1)
                            AddPart(modules["cornice_standard_standard_01"], face * Matrix4x4.TRS(at + Vector3.up * 2.94f, facingRoad, Vector3.one), false);
                    }
                    Vector3 crown = new Vector3(10.65f, .04f + Floors[i] * 3f, startZ) + facingRoad * new Vector3(along, 0f, 0f);
                    AddPart(modules["crown_standard_standard_01"], face * Matrix4x4.TRS(crown, facingRoad, Vector3.one), false);
                }
            }
            candidateRoot = new GameObject("Phase44 experimental row LOD1");
            candidateRoot.transform.SetParent(row, false);
            var midRenderers = new List<Renderer>();
            int midTriangles = 0;
            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = "Phase44 experimental mid " + midRenderers.Count, indexFormat = IndexFormat.UInt32 };
                createdMeshes.Add(mesh);
                mesh.CombineMeshes(pair.Value.ToArray(), true, true, false);
                mesh.RecalculateBounds();
                var go = new GameObject(mesh.name); go.transform.SetParent(candidateRoot.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = pair.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                midRenderers.Add(renderer);
                midTriangles += (int)mesh.GetIndexCount(0) / 3;
            }
            if (midRenderers.Count == 0) throw new InvalidOperationException("candidate had no renderers");
            int originalTriangles = 0;
            foreach (var renderer in originalRenderers)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) throw new InvalidOperationException("original facade mesh missing");
                originalTriangles += (int)filter.sharedMesh.GetIndexCount(0) / 3;
            }
            if (midTriangles >= originalTriangles) throw new InvalidOperationException("mid geometry did not reduce triangles");
            createdGroup = row.gameObject.AddComponent<LODGroup>();
            // Experimental threshold only; zero keeps LOD1 visible at distance.
            // Thresholds and quality must be evaluated in the actual player.
            createdGroup.SetLODs(new[] { new LOD(.12f, originalRenderers.ToArray()), new LOD(0f, midRenderers.ToArray()) });
            createdGroup.RecalculateBounds();
            foreach (var mesh in createdMeshes) candidateRoot.AddComponent<Phase44OwnedMesh>().mesh = mesh;
            Debug.Log($"PHASE44 ROW LOD CANDIDATE: original={originalTriangles} triangles; mid={midTriangles}; shell and colliders unchanged; two levels only, experimental runtime generation; no visual or FPS approval");
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("PHASE44 ROW LOD: candidate rejected; original row remains: " + error.Message);
            // Destroy is deferred in play mode. Disable our group and candidate
            // immediately, then restore each original renderer's prior state so
            // a partial installation cannot hide the original for one frame.
            if (createdGroup != null) { createdGroup.enabled = false; DestroyObject(createdGroup); }
            if (candidateRoot != null) { candidateRoot.SetActive(false); DestroyObject(candidateRoot); }
            for (int i = 0; i < originalRenderers.Count; i++)
                if (originalRenderers[i] != null) originalRenderers[i].enabled = originalEnabled[i];
            foreach (var mesh in createdMeshes) if (mesh != null) DestroyObject(mesh);
            return false;
        }
        finally
        {
            if (catalogue != null) DestroyObject(catalogue);
            foreach (var pair in reducedMeshes) if (pair.Value != null) DestroyObject(pair.Value);
        }
    }

    private static void DestroyObject(UnityEngine.Object value)
    { if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value); }
    public sealed class Phase44OwnedMesh : MonoBehaviour
    {
        public Mesh mesh;
        private void OnDestroy() { if (mesh != null) NeonPhase44RowLodCandidate.DestroyObject(mesh); }
    }
}
