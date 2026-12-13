using System.Collections.Generic;
using UnityEngine;

// Optional CC0 details for the private rooms. Models are visual-only; all
// original room geometry and collision remain authoritative.
[DisallowMultipleComponent]
public sealed class SaCalaRoomDetails : MonoBehaviour
{
    private const string ResourceRoot = "SaCalaRoomDetails/";
    private readonly List<Material> surfaceMaterials = new List<Material>();

    private void Start()
    {
        ApplyStoneSurfaces();
        TryPlacePlant("potted_plant_02/potted_plant_02_1k", "Bedroom potted plant",
                      new Vector3(-4.7f, .06f, 39.5f), 1.25f, .62f);
        TryPlacePlant("potted_plant_04/potted_plant_04_1k", "Bathroom potted plant",
                      new Vector3(9.7f, .06f, 39.7f), .85f, .55f);
        Place("ceramic_vase_01/ceramic_vase_01_1k", "Bathroom ceramic vase",
              new Vector3(9.38f, 1.04f, 41.2f), .32f, .24f);
        // A real CC0 ceramic model sits on the existing coffee-table footprint.
        Place("ceramic_vase_01/ceramic_vase_01_1k", "Living coffee table vase",
              new Vector3(-7.25f, .53f, 24.5f), .28f, .20f);
    }

    // Apply CC0 natural-stone textures only to the existing house surfaces.
    // The retained meshes and colliders remain the physical authority. Cloned
    // materials avoid changing the garage or any other shared material.
    private void ApplyStoneSurfaces()
    {
        var color = Resources.Load<Texture2D>(ResourceRoot + "Marble01/marble_01_diff_1k");
        if (color == null) { Debug.LogWarning("Villa marble finish unavailable; retaining original surfaces."); return; }
        var normal = Resources.Load<Texture2D>(ResourceRoot + "Marble01/marble_01_nor_gl_1k");
        // The physical stair opening split the old floor into three meshes.
        // Finish each one at a consistent scale before hiding the old grid.
        bool livingLeft = Finish("Villa living floor left", color, normal, new Vector2(9.415f, 9f), .32f);
        bool livingRight = Finish("Villa living floor right", color, normal, new Vector2(1.475f, 9f), .32f);
        bool livingRear = Finish("Villa living floor behind stair", color, normal, new Vector2(1.15f, 4.85f), .32f);
        bool living = livingLeft && livingRight && livingRear;
        Finish("Private wing floor", color, normal, new Vector2(6f, 2.5f), .32f);
        Finish("Villa front vestibule floor", color, normal, new Vector2(1f, 1f), .32f);
        Finish("Kitchen stone counter", color, normal, new Vector2(1f, 2f), .42f);
        bool bathroomFloor = Finish("Bathroom porcelain floor", color, normal, new Vector2(2.4f, 2.4f), .30f);
        bool bathroomWall = Finish("Bathroom tiled rear wall", color, normal, new Vector2(2.4f, 1f), .26f);
        Finish("Bathroom counter", color, normal, new Vector2(1f, 1f), .42f);
        // The texture has its own fine joints; suppress only the old visual
        // grid where the replacement succeeded, never physical colliders.
        foreach (Transform child in transform)
        {
            bool hide = (living && child.name == "Living stone floor seam") ||
                        (bathroomFloor && child.name == "Bathroom floor grout") ||
                        (bathroomWall && (child.name == "Bathroom wall grout vertical" || child.name == "Bathroom wall grout horizontal"));
            if (!hide) continue;
            foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        }
    }

    private bool Finish(string name, Texture2D color, Texture2D normal, Vector2 repeat, float smoothness)
    {
        Transform surface = transform.Find(name);
        Renderer renderer = surface != null ? surface.GetComponent<Renderer>() : null;
        if (renderer == null || renderer.sharedMaterial == null) return false;
        // Referencing the serialized normal-mapped template preserves its URP
        // shader variant in the Windows Player as well as the Editor.
        var template = Resources.Load<Material>("VillaPremiumAssets/VillaMarbleFinish");
        if (template == null) { Debug.LogWarning("Villa marble material template unavailable: " + name); return false; }
        var material = new Material(template) { name = "Sa Cala marble " + name };
        if (material.HasProperty("_BaseMap"))
        {
            material.SetTexture("_BaseMap", color);
            material.SetTextureScale("_BaseMap", repeat);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(.97f, .96f, .93f));
        }
        else if (material.HasProperty("_MainTex"))
        {
            material.SetTexture("_MainTex", color);
            material.SetTextureScale("_MainTex", repeat);
            if (material.HasProperty("_Color")) material.SetColor("_Color", new Color(.97f, .96f, .93f));
        }
        else { Destroy(material); return false; }
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (normal != null && material.HasProperty("_BumpMap"))
        {
            material.SetTexture("_BumpMap", normal);
            material.SetTextureScale("_BumpMap", repeat);
            if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", .35f);
            material.EnableKeyword("_NORMALMAP");
        }
        renderer.sharedMaterial = material;
        surfaceMaterials.Add(material);
        return true;
    }

    private void OnDestroy()
    {
        foreach (Material material in surfaceMaterials) if (material != null) Destroy(material);
        surfaceMaterials.Clear();
    }
    private void TryPlacePlant(string resource, string label, Vector3 localFloor, float height, float footprint)
    {
        // Do not obscure an existing object or a player standing at the site.
        Physics.SyncTransforms();
        Vector3 center = transform.TransformPoint(localFloor + Vector3.up * (height * .5f));
        if (Physics.CheckBox(center, new Vector3(footprint * .5f, height * .45f, footprint * .5f),
                             transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
        Place(resource, label, localFloor, height, footprint);
    }

    private void Place(string resource, string label, Vector3 localFloor, float height, float footprint)
    {
        GameObject source = Resources.Load<GameObject>(ResourceRoot + resource);
        if (source == null) { Debug.LogWarning("Villa room detail unavailable: " + resource); return; }
        GameObject model = Instantiate(source, transform);
        model.name = label;
        model.transform.localPosition = Vector3.zero;
        foreach (Collider item in model.GetComponentsInChildren<Collider>(true)) item.enabled = false;
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Destroy(model); return; }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer item in renderers) bounds.Encapsulate(item.bounds);
        if (bounds.size.x < .001f || bounds.size.y < .001f || bounds.size.z < .001f) { Destroy(model); return; }
        float factor = Mathf.Min(height / bounds.size.y,
                                 Mathf.Min(footprint / bounds.size.x, footprint / bounds.size.z));
        if (float.IsNaN(factor) || float.IsInfinity(factor) || factor <= 0f) { Destroy(model); return; }
        model.transform.localScale *= factor;
        bounds = renderers[0].bounds;
        foreach (Renderer item in renderers) bounds.Encapsulate(item.bounds);
        Vector3 target = transform.TransformPoint(localFloor);
        model.transform.position += new Vector3(target.x - bounds.center.x,
                                                target.y - bounds.min.y,
                                                target.z - bounds.center.z);
    }
}
