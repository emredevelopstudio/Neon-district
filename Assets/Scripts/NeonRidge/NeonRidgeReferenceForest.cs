using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Original-asset forest across the circuit. Uses the resident meadow tree
/// bank when available, with the old native-model reference as a fallback.
/// </summary>
internal sealed class NeonRidgeReferenceForest
{
    internal enum PlacementResult { Placed, SkipUnsafeOrCrowded, Fallback }
    private const string PinePath = "NeonRidgeNature/pine_sapling_small/pine_sapling_small_LOD";
    private const string FirPath = "NeonRidgeNature/fir_sapling_medium/fir_sapling_medium_LOD";
    private const string LeafPath = "NeonRidgeNature/tree_small_02/tree_small_02_LOD";
    private static readonly string[] PineNodes = { "pine_sapling_small_a", "pine_sapling_small_b", "pine_sapling_small_c" };
    private static readonly string[] FirNodes = { "fir_sapling_medium_a_LOD0", "fir_sapling_medium_b_LOD0", "fir_sapling_medium_c_LOD0" };
    private const string LeafNode = "tree_small_02_LOD0";
    private readonly Transform parent;
    private readonly NeonRidgeCircuit circuit;
    private readonly GameObject pineNear, pineFar, leafNear, leafFar, firNear, firFar;
    private readonly bool[] referenceSamples;
    private readonly List<Vector3> treePositions = new List<Vector3>();
    private readonly List<Matrix4x4> instances = new List<Matrix4x4>();
    private readonly bool instancedBank;
    private const int TreeLimit = 160;
    private const float MinimumTreeSpacing = 6f;
    private int placedPine, placedLeaf, placedFir, skipped, fallback;

    private NeonRidgeReferenceForest(Transform parent, NeonRidgeCircuit circuit,
        GameObject pineNear, GameObject pineFar, GameObject leafNear, GameObject leafFar, GameObject firNear, GameObject firFar, bool instancedBank=false)
    {
        this.parent = parent; this.circuit = circuit;
        this.pineNear = pineNear; this.pineFar = pineFar; this.leafNear = leafNear; this.leafFar = leafFar;
        this.firNear = firNear; this.firFar = firFar;
        this.instancedBank=instancedBank;
        referenceSamples = instancedBank?null:MakeReferenceRange(circuit, 200f);
    }

    public static NeonRidgeReferenceForest Create(Transform parent, NeonRidgeCircuit circuit)
    {
        try
        {
            if(NeonNaturePresentation.CanRegisterTreeInstances)
                return new NeonRidgeReferenceForest(parent,circuit,null,null,null,null,null,null,true);
            GameObject pn = Resources.Load<GameObject>(PinePath + "1");
            GameObject pf = Resources.Load<GameObject>(PinePath + "2");
            GameObject ln = Resources.Load<GameObject>(LeafPath + "1");
            GameObject lf = Resources.Load<GameObject>(LeafPath + "2");
            if (pn == null || pf == null || ln == null || lf == null) return null;
            foreach (string node in PineNodes)
                if (!UsableNode(pn, node) || !UsableNode(pf, node)) return null;
            if (!UsableNode(ln, LeafNode) || !UsableNode(lf, LeafNode)) return null;
            // Fir is optional: keep the existing species if either asset or
            // any corresponding node is unavailable.
            GameObject fn = null, ff = null;
            try
            {
                fn = Resources.Load<GameObject>(FirPath + "1");
                ff = Resources.Load<GameObject>(FirPath + "2");
                if (fn != null && ff != null)
                {
                    foreach (string node in FirNodes)
                        if (!UsableNode(fn, node) || !UsableNode(ff, node)) { fn = null; ff = null; break; }
                }
                else { fn = null; ff = null; }
            }
            catch (Exception e) { fn = null; ff = null; Debug.LogWarning("Ridge fir models unavailable: " + e.Message); }
            return new NeonRidgeReferenceForest(parent, circuit, pn, pf, ln, lf, fn, ff);
        }
        catch (Exception e) { Debug.LogWarning("Ridge reference forest unavailable: " + e.Message); return null; }
    }

    private static bool[] MakeReferenceRange(NeonRidgeCircuit circuit, float eachSideMetres)
    {
        var included = new bool[NeonRidgeCircuit.Samples]; included[0] = true;
        for (int direction = -1; direction <= 1; direction += 2)
        {
            float distance = 0; int previous = 0;
            for (int step = 1; step < NeonRidgeCircuit.Samples; step++)
            {
                int next = (direction * step + NeonRidgeCircuit.Samples) % NeonRidgeCircuit.Samples;
                distance += Vector3.Distance(circuit.Point(previous), circuit.Point(next));
                if (distance > eachSideMetres) break;
                included[next] = true; previous = next;
            }
        }
        return included;
    }

    // Rejected road/garage/crowded sites stay empty. Original-model placement
    // uses the same checks around the full circuit, including distant corners.
    public PlacementResult TryPlace(int sample, int sign, int row, Vector3 original, Vector3 forward, Vector3 side, bool supplemental = false)
    {
        if (!instancedBank && !referenceSamples[sample]) return PlacementResult.Fallback;
        if (treePositions.Count >= (instancedBank?1800:TreeLimit))
        { if(instancedBank){skipped++;return PlacementResult.SkipUnsafeOrCrowded;} if (!supplemental) fallback++; return PlacementResult.Fallback; }
        uint seed = Mix(unchecked((uint)(sample * 1543 + row * 103 + (sign + 1) * 9871 + 73)));
        Vector3 candidate = original + forward * (Unit(seed) * 12f - 6f) + side * (Unit(Mix(seed + 1)) * 6f - 3f);
        // Check the complete road polyline, including between sampled points.
        // Pit lane is a second surface and needs its own clearance check.
        for (int n = 0; n < NeonRidgeCircuit.Samples; n++)
        {
            if (DistanceToSegmentSquared(candidate, circuit.Point(n), circuit.Point(n + 1)) < 18f * 18f)
            { if (!supplemental) skipped++; return PlacementResult.SkipUnsafeOrCrowded; }
        }
        for (int n = 655; n < 775; n++)
        {
            if (DistanceToSegmentSquared(candidate, circuit.PitPoint(n), circuit.PitPoint(n + 1)) < 10f * 10f)
            { if (!supplemental) skipped++; return PlacementResult.SkipUnsafeOrCrowded; }
        }
        foreach (Vector3 placed in treePositions)
        {
            Vector2 delta = new Vector2(candidate.x - placed.x, candidate.z - placed.z);
            if (delta.sqrMagnitude < MinimumTreeSpacing * MinimumTreeSpacing)
            { if (!supplemental) skipped++; return PlacementResult.SkipUnsafeOrCrowded; }
        }
        if (!TryTerrainHeight(candidate, out float groundY))
        { if(instancedBank){skipped++;return PlacementResult.SkipUnsafeOrCrowded;} if (!supplemental) fallback++; return PlacementResult.Fallback; }
        candidate.y = groundY;
        if(instancedBank)
        {
            float size=Mathf.Lerp(7f,12.5f,Unit(Mix(seed+2)))/7f;
            float variety=Unit(Mix(seed+4));
            var scale=new Vector3(Mathf.Lerp(1.20f,1.48f,variety),1,Mathf.Lerp(.99f,.80f,variety))*size;
            instances.Add(Matrix4x4.TRS(candidate,Quaternion.Euler(0,Unit(Mix(seed+3))*360f,0),scale));
            treePositions.Add(candidate);placedLeaf++;return PlacementResult.Placed;
        }
        bool pine = ((seed >> 5) & 3u) != 0u;
        bool fir = pine && firNear != null && firFar != null && ((seed >> 7) & 1u) == 0u;
        float yaw = Unit(Mix(seed + 3)) * 360f;
        int variant = (int)((seed >> 8) % 3u);
        if (fir && CreateTree(candidate, yaw, Mathf.Lerp(7f, 13f, Unit(Mix(seed + 2))), firNear, firFar, FirNodes[variant]))
        {
            treePositions.Add(candidate);
            placedFir++;
            return PlacementResult.Placed;
        }
        string node = pine ? PineNodes[(int)((seed >> 8) % 3u)] : LeafNode;
        float height = pine ? Mathf.Lerp(6.5f, 11.5f, Unit(Mix(seed + 2))) : Mathf.Lerp(5.5f, 9f, Unit(Mix(seed + 2)));
        if (!CreateTree(candidate, yaw, height,
            pine ? pineNear : leafNear, pine ? pineFar : leafFar, node))
        { if (!supplemental) fallback++; return PlacementResult.Fallback; }
        treePositions.Add(candidate);
        if (pine) placedPine++; else placedLeaf++;
        return PlacementResult.Placed;
    }

    private static float DistanceToSegmentSquared(Vector3 point, Vector3 start, Vector3 end)
    {
        var p = new Vector2(point.x, point.z);
        var a = new Vector2(start.x, start.z);
        var d = new Vector2(end.x - start.x, end.z - start.z);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
        return (p - a - d * t).sqrMagnitude;
    }

    private bool TryTerrainHeight(Vector3 position, out float groundY)
    {
        groundY = float.NegativeInfinity;
        foreach (RaycastHit hit in Physics.RaycastAll(position + Vector3.up * 100f, Vector3.down, 250f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider == null || !hit.collider.transform.IsChildOf(parent)) continue;
            string name = hit.collider.name;
            if ((name == "Ridge hills" || name.EndsWith("grassy embankment", StringComparison.Ordinal)) && hit.point.y > groundY)
                groundY = hit.point.y;
        }
        return !float.IsInfinity(groundY) && !float.IsNaN(groundY);
    }

    private bool CreateTree(Vector3 ground, float yaw, float desiredHeight, GameObject nearAsset, GameObject farAsset, string nodeName)
    {
        GameObject holder = null;
        try
        {
            holder = new GameObject("Ridge reference tree " + nodeName);
            holder.transform.SetParent(parent, false); holder.transform.SetPositionAndRotation(ground, Quaternion.Euler(0f, yaw, 0f));
            GameObject near = UnityEngine.Object.Instantiate(nearAsset, holder.transform, false);
            GameObject far = UnityEngine.Object.Instantiate(farAsset, holder.transform, false);
            if (!SelectNode(near, nodeName, out Renderer[] high) || !SelectNode(far, nodeName, out Renderer[] low))
            { Dispose(holder); return false; }
            Bounds nearBounds = RendererBounds(high), farBounds = RendererBounds(low);
            if (nearBounds.size.y < .1f || farBounds.size.y < .1f || !Finite(nearBounds.size.y) || !Finite(farBounds.size.y))
            { Dispose(holder); return false; }
            float scale = desiredHeight / nearBounds.size.y;
            holder.transform.localScale = Vector3.one * scale;
            nearBounds = RendererBounds(high); farBounds = RendererBounds(low);
            // Keep the roots on the same plane across LOD switches. Each glTF
            // root is retained, preserving glTFast's handedness transforms.
            far.transform.position += Vector3.up * (nearBounds.min.y - farBounds.min.y);
            holder.transform.position += Vector3.up * (ground.y - nearBounds.min.y);
            foreach (Renderer r in high) r.shadowCastingMode = ShadowCastingMode.On;
            foreach (Renderer r in low) r.shadowCastingMode = ShadowCastingMode.Off;
            var lod = holder.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.12f, high), new LOD(.025f, low) });
            lod.RecalculateBounds();
            return true;
        }
        catch (Exception e)
        {
            if (holder != null) Dispose(holder);
            Debug.LogWarning("Ridge reference tree skipped: " + e.Message);
            return false;
        }
    }

    private static bool UsableNode(GameObject asset, string name)
    {
        Transform node = FindUniqueNode(asset.transform, name);
        return node != null && node.GetComponentsInChildren<Renderer>(true).Length > 0;
    }

    private static Transform FindUniqueNode(Transform root, string name)
    {
        // glTFast merges a single scene node into the imported asset root and
        // names that root after the file. Instantiated roots gain "(Clone)".
        // Keep both primitive renderers of the broadleaf under that root.
        if (name == LeafNode && root.name.StartsWith("tree_small_02_LOD", StringComparison.Ordinal)) return root;
        Transform match = null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) { if (match != null) return null; match = t; }
        return match;
    }

    private static bool SelectNode(GameObject instance, string name, out Renderer[] renderers)
    {
        renderers = Array.Empty<Renderer>();
        Transform node = FindUniqueNode(instance.transform, name);
        if (node == null) return false;
        // The three pine and fir nodes are distributed along x in the source.
        // Keep any importer root transform but place the selected node at the
        // common origin; the broadleaf has a zero translation already.
        node.localPosition = Vector3.zero;
        renderers = node.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return false;
        foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
            if (r.transform != node && !r.transform.IsChildOf(node)) r.enabled = false;
        foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        return true;
    }

    private static Bounds RendererBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static uint Mix(uint x) { unchecked { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; return x ^ (x >> 16); } }
    private static float Unit(uint value) => (value & 0x00ffffffu) / 16777215f;
    private static void Dispose(GameObject go) { if (Application.isPlaying) UnityEngine.Object.Destroy(go); else UnityEngine.Object.DestroyImmediate(go); }
    public void Report()
    {
        if(instancedBank)
        {
            if(!NeonNaturePresentation.RegisterTreeInstances(parent,instances,denseForest:true))throw new InvalidOperationException("Ridge original-tree bank became unavailable during construction.");
            Debug.Log($"RIDGE MEADOW TREES: {instances.Count} original broadleaf instances across the full circuit, {skipped} unsafe/crowded sites excluded; shared 3-LOD bank, 700-900 m fade, spacing >= {MinimumTreeSpacing} m.");
        }
        else Debug.Log("Neon Ridge reference forest: " + placedPine + " pines, " + placedFir + " firs, " + placedLeaf + " broadleaf, " + skipped + " unsafe or crowded sites skipped, " + fallback + " original-tree fallbacks; " + treePositions.Count + "/" + TreeLimit + " model groups, minimum anchor spacing " + MinimumTreeSpacing + "m; approx. 400 m around start/finish");
    }
}
