using System.Collections.Generic;
using UnityEngine;

// The original workshop street retains its authored colliders. This component
// temporarily swaps just the three existing street-facing building visuals for
// a baked, material-batched modular facade. The swap follows chunk (5,5).
public sealed class NeonPhase4StreetBlock : MonoBehaviour
{
    private readonly List<Renderer> hidden = new List<Renderer>();
    private bool visualsCommitted;

    public static void Build(Transform parent, bool deferVisualSwap = false)
    {
        // Opt-in benchmark only. Normal gameplay always uses the established
        // Phase 4 prefab until the candidate has passed visual and FPS review.
        bool testLodCandidate = Application.isPlaying &&
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-phase4-lod-candidate") >= 0;
        var prefab = testLodCandidate
            ? Resources.Load<GameObject>("Phase4BakedLod/ShowcaseBuildingsLOD")
            : Resources.Load<GameObject>("Phase4Baked/ShowcaseBuildings");
        if (testLodCandidate && prefab == null)
        {
            Debug.LogError("PHASE4 LOD CANDIDATE: requested candidate prefab missing; using original prefab instead. Do not treat this run as an LOD comparison.");
            prefab = Resources.Load<GameObject>("Phase4Baked/ShowcaseBuildings");
        }
        else if (testLodCandidate) Debug.Log("PHASE4 LOD CANDIDATE: explicitly selected for this test run");
        if (prefab == null)
        {
            Debug.LogWarning("PHASE4 BLOCK: baked showcase prefab missing; keeping original street buildings.");
            return;
        }
        var root = new GameObject("Phase 4 modular workshop street");
        root.transform.SetParent(parent, false);
        var controller = root.AddComponent<NeonPhase4StreetBlock>();
        var instance = Instantiate(prefab, root.transform, false);
        instance.name = "Baked modular buildings";
        if (!deferVisualSwap) controller.CommitVisualSwap();
        AddNorthernFrontages(instance.transform, root.transform);
        if (NeonCity40.Enabled) NeonCity40Architecture.UpgradeWorkshopStreet(root.transform);
        // Explicit A/B diagnostic only: normal gameplay and editor checks
        // always build the Phase 4.3 row unless the player flag is supplied.
        if (Application.isPlaying && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-phase43-skip-row") >= 0)
            Debug.Log("PHASE43 DIAGNOSTIC: northern row omitted by explicit skip-row flag");
        else
        {
            NeonPhase43CityBlock.Build(root.transform);
            // Explicit experimental comparison only. Normal gameplay keeps
            // the original row until all requested LODs and visual checks pass.
            if (Application.isPlaying && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-phase44-row-lod") >= 0 &&
                !NeonPhase44RowLodCandidate.TryInstall(root.transform))
                Debug.LogError("PHASE44 ROW LOD: requested candidate unavailable; comparison is invalid");
        }
        NeonExactBuildingLayout.ReconcileSpecialFrontages(root.transform);
        Debug.Log("PHASE4 BLOCK: baked modular buildings active; original colliders retained; hidden renderers=" + controller.hidden.Count);
    }

    // Two deliberately placed lots complete the crossing's northern frontage.
    // Each reuses the existing baked 12 m house; no catalogue objects or new
    // materials are generated. The original prefab's geometry is authored in
    // block coordinates, so a wrapper recentres it before mirroring the west lot.
    private static void AddNorthernFrontages(Transform source, Transform parent)
    {
        Transform house = source.Find("Modular house 2");
        if (house == null)
        {
            Debug.LogWarning("PHASE4 BLOCK: northern frontages omitted; source house missing.");
            return;
        }
        foreach (int side in new[] { -1, 1 })
        {
            var lot = new GameObject(side < 0 ? "Northern west frontage" : "Northern east frontage");
            lot.transform.SetParent(parent, false);
            lot.transform.localPosition = new Vector3(side * 17.1f, 0f, 130f);
            lot.transform.localRotation = Quaternion.Euler(0f, side < 0 ? 180f : 0f, 0f);
            var copy = Instantiate(house.gameObject, lot.transform, false);
            copy.name = "Reused modular house";
            copy.transform.localPosition = new Vector3(-17.1f, 0f, -41f);
            // The source shell is a scaled Unity cube with 0..1 UVs on each
            // face. Tile its shared URP base map locally, so a full texture
            // does not stretch across twelve metres of brickwork. URP Lit
            // uses BaseMap_ST for its base, normal and metallic map UVs.
            var volume = copy.transform.Find("Building volume");
            var volumeRenderer = volume == null ? null : volume.GetComponent<Renderer>();
            if (volumeRenderer != null)
            {
                var tiling = new MaterialPropertyBlock();
                volumeRenderer.GetPropertyBlock(tiling);
                tiling.SetVector("_BaseMap_ST", new Vector4(6f, 6f, 0f, 0f));
                volumeRenderer.SetPropertyBlock(tiling);
            }
            else Debug.LogWarning("PHASE4 BLOCK: reused house volume missing; brick scale not adjusted.");
            // The visual building is a solid volume; the collider covers it and
            // remains over 4 m beyond the 14 m road's outer edge.
            var collision = lot.AddComponent<BoxCollider>();
            collision.center = new Vector3(0f, 6f, 0f);
            collision.size = new Vector3(11.8f, 12f, 15f);
        }
        Debug.Log("PHASE4 BLOCK: two northern modular houses at x=±17.1,z=130 with separate lot colliders");
    }

    // Called by the streamer only after the complete replacement owner is
    // active. Cancellation must never hide an authored building prematurely.
    public void CommitVisualSwap()
    {
        if (visualsCommitted) return;
        visualsCommitted = true;
        HideOriginalVisuals();
    }

    private void HideOriginalVisuals()
    {
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (renderer == null || !renderer.enabled || renderer.transform.IsChildOf(transform)) continue;
            if (NeonExactBuildingLayout.IsReconciledSceneFrontage(renderer.transform))
            { renderer.enabled=false;hidden.Add(renderer);continue; }
            string name = renderer.gameObject.name;
            bool target = name == "Street building" || name == "Building roof" ||
                name == "Building lower facade" || name == "Facade accent" ||
                name == "Facade base" || name == "Facade cornice" || name == "Shop canopy" ||
                name.StartsWith("Storefront ") || name.StartsWith("Upper window");
            if (!target) continue;
            Vector3 p = renderer.transform.position;
            bool inOneOfThreePlots = Mathf.Abs(p.z - 21f) <= 7.8f || Mathf.Abs(p.z - 41f) <= 7.8f || Mathf.Abs(p.z - 61f) <= 7.8f;
            if (p.x < 10f || p.x > 23.5f || !inOneOfThreePlots) continue;
            renderer.enabled = false;
            hidden.Add(renderer);
        }
    }

    private void OnDestroy()
    {
        foreach (var renderer in hidden) if (renderer != null) renderer.enabled = true;
        hidden.Clear();
    }
}
