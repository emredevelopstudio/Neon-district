using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Bounded graphics-worktree pilot. No regeneration or physics mutation.
public sealed class NeonCity40 : MonoBehaviour
{
    public const string Version = "CityEnvironment40-20261102";
    public static bool Enabled {
        get {
#if NEON_CITY40_BASELINE
            return false;
#else
            return true;
#endif
        }
    }
    private static readonly Dictionary<string,Material> materials = new Dictionary<string,Material>();
    public static Material Material(string key)
    {
        if (key == "Asphalt" || key == "AsphaltPatch") return NeonRoadSurface.Shared;
        if (key == "Grass" && NeonLandscapeSurface.Ground != null) return NeonLandscapeSurface.Ground;
        if (key == "Paving" && NeonLandscapeSurface.Paving != null) return NeonLandscapeSurface.Paving;
        if (NeonCity50.Enabled) { var candidate = NeonCity50Materials.Get(key); if (candidate != null) return candidate; }
        if (!materials.TryGetValue(key, out var result) || result == null)
            materials[key] = result = Resources.Load<Material>("NeonCity40/" + key);
        return result;
    }
    // Keep original envelopes visible when an incomplete integration omits assets.
    public static bool ArchitectureReady
    {
        get
        {
            foreach (string key in new[] { "BrickRed","BrickPale","StoneWarm","StoneCool","PlasterCream","PlasterSage","MetalDark","Bronze","GlassBlue","GlassSlate","GlassWarm","ShopGlass","Roof","Wood","SignDark" })
                if (Material(key) == null) return false;
            return true;
        }
    }
    private Transform owningChunk;
    private GameObject detailRoot;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(NeonMapRebuildMode.Enabled)return;
        if (!Enabled || SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        new GameObject("City 4.0 local graphics controller").AddComponent<NeonCity40>();
    }
    private IEnumerator Start()
    {
        yield return null;
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || Material("Asphalt") == null) yield break;
        while (true)
        {
            var chunk = streamer.transform.Find("Chunk 05-05");
            // City50 copies surfaces across x=0. On a return from the east,
            // chunk 5,5 exists before 4,5; wait for both source owners before
            // taking the one-time surface snapshot. City40 keeps its old path.
            if (NeonCity50.Enabled && chunk != null && streamer.transform.Find("Chunk 04-05") == null)
            {
                yield return new WaitForSecondsRealtime(.25f);
                continue;
            }
            if (owningChunk != chunk || (chunk != null && detailRoot == null))
            {
                if (detailRoot != null) Destroy(detailRoot);
                owningChunk = chunk;
                if (chunk != null)
                {
                    detailRoot = new GameObject("City 4.0 public realm");
                    detailRoot.transform.SetParent(chunk, false);
                    NeonCity40Streets.Build(detailRoot.transform);
                    NeonCity40Landscape.Build(detailRoot.transform);
                    int triangles = 0;
                    foreach (var filter in detailRoot.GetComponentsInChildren<MeshFilter>())
                        if (filter.sharedMesh != null) triangles += filter.sharedMesh.triangles.Length/3;
                    Debug.Log($"CITY40 REALM: {triangles} triangles, {detailRoot.GetComponentsInChildren<Renderer>().Length} renderers, {detailRoot.GetComponentsInChildren<Collider>().Length} colliders");
                }
            }
            yield return new WaitForSeconds(.75f);
        }
    }
}
