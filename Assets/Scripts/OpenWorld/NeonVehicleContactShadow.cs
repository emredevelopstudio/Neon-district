using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Soft contact shadow (ambient occlusion footprint) under a static vehicle.
/// Garages, villas and showrooms either have no sun or exhibit cars without
/// shadow casting, so parked cars appeared to float above glossy floors.
/// One quad and one shared material per car; negligible render cost.
/// </summary>
public sealed class NeonVehicleContactShadow : MonoBehaviour
{
    const string ShaderPath = "NeonGraphics/VehicleContactShadow";
    static Material sharedMaterial;
    static Texture2D falloff;
    static Mesh quad;
    GameObject footprint;

    /// <summary>Adds (or refreshes) the footprint under a vehicle model root. Returns false if no floor was found.</summary>
    public static bool Attach(GameObject vehicle, float strength = .72f)
    {
        if (vehicle == null || !Application.isPlaying || NeonGraphicsQuality.LegacyProfile) return false;
        var existing = vehicle.GetComponent<NeonVehicleContactShadow>();
        if (existing != null && existing.footprint != null) return true;
        if (!EnsureResources()) return false;
        if (!LocalFootprint(vehicle.transform, out Vector3 centre, out Vector2 size)) return false;
        // Find the floor directly below the body centre, ignoring the vehicle itself.
        Vector3 origin = vehicle.transform.TransformPoint(centre) + Vector3.up * .5f;
        var hits = Physics.RaycastAll(origin, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; RaycastHit floor = default; bool found = false;
        foreach (var hit in hits)
        {
            if (hit.collider.transform.IsChildOf(vehicle.transform) || hit.collider.attachedRigidbody != null) continue;
            if (hit.distance < best) { best = hit.distance; floor = hit; found = true; }
        }
        if (!found || Vector3.Dot(floor.normal, Vector3.up) < .9f) return false;
        if (existing == null) existing = vehicle.AddComponent<NeonVehicleContactShadow>();
        var go = MakeFootprint(vehicle.transform, size, strength);
        Align(go.transform, vehicle.transform.forward, floor);
        existing.footprint = go;
        return true;
    }

    static GameObject MakeFootprint(Transform owner, Vector2 size, float strength)
    {
        var go = new GameObject("Contact shadow footprint");
        go.transform.SetParent(owner, false);
        // Slightly larger than the body so the falloff reaches past the sills.
        go.transform.localScale = new Vector3(size.x * 1.18f, 1f, size.y * 1.12f);
        go.AddComponent<MeshFilter>().sharedMesh = quad;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = sharedMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        var block = new MaterialPropertyBlock(); block.SetFloat("_Strength", strength); renderer.SetPropertyBlock(block);
        return go;
    }

    static void Align(Transform footprint, Vector3 forward, RaycastHit floor)
    {
        footprint.SetPositionAndRotation(floor.point + floor.normal * .018f,
            Quaternion.LookRotation(Vector3.ProjectOnPlane(forward,floor.normal),floor.normal));
    }

    // The moving footprint shares the parked cars' mesh and falloff. Sample the actual
    // road below each nearby chassis so a crest, jump or bank never leaves a floating quad.
    internal struct Driving
    {
        static readonly RaycastHit[] hits = new RaycastHit[12];
        static Camera camera;
        static int cameraFrame = -1;
        Transform patch;
        MeshRenderer renderer;

        internal void Update(Transform owner, Vector2 size, float centreZ, bool visible, bool checkDistance)
        {
            if (visible && checkDistance)
            {
                if (cameraFrame != Time.frameCount) { camera = Camera.main; cameraFrame = Time.frameCount; }
                visible = camera && (camera.transform.position - owner.position).sqrMagnitude < 65f*65f;
            }
            if (visible)
            {
                Vector3 centre = owner.TransformPoint(new Vector3(0,0,centreZ));
                int count = Physics.RaycastNonAlloc(centre + Vector3.up*.65f,Vector3.down,hits,2f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                int nearest = -1;
                for (int i = 0; i < count; i++)
                {
                    if (hits[i].normal.y < .72f || hits[i].rigidbody || hits[i].transform.IsChildOf(owner)) continue;
                    if (nearest < 0 || hits[i].distance < hits[nearest].distance) nearest = i;
                }
                visible = nearest >= 0 && hits[nearest].distance < 1.75f;
                if (visible)
                {
                    if (!patch)
                    {
                        if (!EnsureResources()) return;
                        patch = MakeFootprint(owner,size,.51f).transform;
                        renderer = patch.GetComponent<MeshRenderer>();
                    }
                    patch.localScale = new Vector3(size.x * 1.18f, 1f, size.y * 1.12f);
                    Align(patch,owner.forward,hits[nearest]);
                }
            }
            if (renderer && renderer.enabled != visible) renderer.enabled = visible;
        }
        internal void Hide() { if (renderer) renderer.enabled = false; }
    }

    public static void Detach(GameObject vehicle)
    {
        var existing = vehicle != null ? vehicle.GetComponent<NeonVehicleContactShadow>() : null;
        if (existing == null) return;
        if (existing.footprint != null) Destroy(existing.footprint);
        Destroy(existing);
    }

    static readonly List<MeshFilter> filters = new List<MeshFilter>(256);
    static bool LocalFootprint(Transform root, out Vector3 centre, out Vector2 size)
    {
        centre = Vector3.zero; size = Vector2.zero;
        root.GetComponentsInChildren(false, filters);
        bool any = false; Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (var filter in filters)
        {
            var mesh = filter.sharedMesh; var r = filter.GetComponent<Renderer>();
            if (mesh == null || r == null || !r.enabled || r is ParticleSystemRenderer) continue;
            Bounds b = mesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 p = b.center + Vector3.Scale(b.extents, new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                p = root.InverseTransformPoint(filter.transform.TransformPoint(p));
                min = Vector3.Min(min, p); max = Vector3.Max(max, p); any = true;
            }
        }
        filters.Clear();
        if (!any) return false;
        size = new Vector2(max.x - min.x, max.z - min.z);
        // Plausible passenger-car footprint only; never stretch over a whole room.
        if (size.x < 1.2f || size.x > 3.2f || size.y < 2.8f || size.y > 7.5f) return false;
        centre = new Vector3((min.x + max.x) * .5f, min.y, (min.z + max.z) * .5f);
        return true;
    }

    static bool EnsureResources()
    {
        if (sharedMaterial != null) return true;
        var shader = Resources.Load<Shader>(ShaderPath);
        if (shader == null || !shader.isSupported) return false;
        const int n = 64;
        falloff = new Texture2D(n, n, TextureFormat.Alpha8, false, true) { name = "Vehicle contact shadow falloff", wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            // Rounded-rectangle distance: dense under the body, soft at the edges.
            float u = Mathf.Abs((x + .5f) / n * 2 - 1), v = Mathf.Abs((y + .5f) / n * 2 - 1);
            float dx = Mathf.Max(0, u - .55f) / .45f, dy = Mathf.Max(0, v - .62f) / .38f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
            pixels[y * n + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255));
        }
        falloff.SetPixels32(pixels); falloff.Apply(false, true);
        sharedMaterial = new Material(shader) { name = "Vehicle contact shadow", enableInstancing = true };
        sharedMaterial.SetTexture("_MainTex", falloff);
        quad = new Mesh { name = "Contact shadow quad" };
        quad.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(.5f, 0, -.5f), new Vector3(-.5f, 0, .5f), new Vector3(.5f, 0, .5f) };
        quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        quad.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        quad.RecalculateBounds();
        return true;
    }

    static bool hiddenForDiagnostic;
    /// <summary>Diagnostics only: hide or show every footprint for A/B images.</summary>
    public static void SetVisibleForDiagnostic(bool visible)
    {
        hiddenForDiagnostic = !visible;
        foreach (var shadow in FindObjectsByType<NeonVehicleContactShadow>(FindObjectsSortMode.None))
            if (shadow.footprint != null) shadow.footprint.GetComponent<MeshRenderer>().forceRenderingOff = hiddenForDiagnostic;
    }

    void OnDestroy() { if (footprint != null) Destroy(footprint); }
}
