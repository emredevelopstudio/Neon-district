using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// F82-only material instance. The existing tuning/lighting systems retain their
// material names, colour/roughness properties and renderer ownership.
public sealed class NeonF82Phase2Visuals : MonoBehaviour
{
    readonly List<Renderer> paint = new List<Renderer>();
    readonly List<Material> owned = new List<Material>();
    readonly List<Renderer> microGeometry = new List<Renderer>();
    NeonF82GraphicsLod lod;
    Transform self;
    float visibility = 1, target = 1, nextSample, appliedVisibility = -1, nextReassert;
    static readonly int Sky = Shader.PropertyToID("_EnvironmentVisibility");
    public int PaintRendererCount => paint.Count;
    public void Configure(GameObject model)
    {
        lod = GetComponent<NeonF82GraphicsLod>();
        var car = GetComponentInParent<PrototypeCarController>(); self = car != null ? car.transform : transform;
        var shader = Resources.Load<Shader>("F82GraphicsPhase2/F82Phase2Paint");
        var flake = Resources.Load<Texture2D>("F82GraphicsPhase2/F82P2_FlakeNormal_1K");
        if (shader == null || !shader.isSupported || flake == null)
        { Debug.LogError("F82 Phase2 paint shader/texture unavailable"); return; }
        var replacements = new Dictionary<Material, Material>();
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.name.StartsWith("ND_P2_Stitch_", StringComparison.Ordinal)) microGeometry.Add(renderer);
            var materials = renderer.sharedMaterials; bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var original = materials[i];
                if (original == null || !original.name.StartsWith("Carpaint", StringComparison.OrdinalIgnoreCase)) continue;
                if (!replacements.TryGetValue(original, out var material))
                {
                    material = new Material(shader) { name = original.name };
                    foreach (string property in new[] { "baseColorFactor", "metallicFactor", "roughnessFactor" })
                        if (original.HasProperty(property))
                        { if (property == "baseColorFactor") material.SetColor(property, original.GetColor(property)); else material.SetFloat(property, original.GetFloat(property)); }
                    material.SetFloat("clearcoatFactor", .78f); material.SetFloat("clearcoatRoughnessFactor", .085f);
                    material.SetTexture("_FlakeNormal", flake); material.SetFloat("_FlakeTiling", 32); material.SetFloat("_FlakeStrength", .22f);
                    if (original.HasProperty("_Cull")) material.SetFloat("_Cull", original.GetFloat("_Cull"));
                    else if (original.HasProperty("_CullMode")) material.SetFloat("_Cull", original.GetFloat("_CullMode"));
                    owned.Add(material); replacements.Add(original, material);
                }
                materials[i] = material; changed = true;
            }
            if (changed) { renderer.sharedMaterials = materials; paint.Add(renderer); }
        }
        Debug.Log("F82 PHASE2 paint ready renderers=" + paint.Count + "; object-attached filtered microflakes and dielectric clearcoat");
    }
    void LateUpdate()
    {
        if (paint.Count == 0) return;
        if (Time.unscaledTime >= nextSample)
        {
            nextSample = Time.unscaledTime + .35f;
            bool tunnel = NeonAutobahnScenery.TryTunnel(transform.position, out _);
            bool roof = false;
            var hits = Physics.RaycastAll(transform.position + Vector3.up * 1.3f, Vector3.up, 12, ~0, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits) if (hit.transform != null && !hit.transform.IsChildOf(self)) { roof = true; break; }
            // Occlude the car's sky reflection only. Existing tunnel lighting,
            // global probes and all world settings remain with their owners.
            target = tunnel ? .23f : roof ? .58f : 1;
        }
        visibility = Mathf.MoveTowards(visibility, target, Time.unscaledDeltaTime * .8f);
        if (Mathf.Abs(visibility - appliedVisibility) > .002f || Time.unscaledTime >= nextReassert)
        {
            appliedVisibility = visibility; nextReassert = Time.unscaledTime + 1;
            // These are exclusively the runtime materials created above (or
            // their per-car tuning copies). Keep the SRP batcher compatible;
            // do not dirty 24 renderer property blocks every outdoor frame.
            foreach (var renderer in paint)
                if (renderer != null) foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.HasProperty(Sky)) material.SetFloat(Sky, visibility);
        }
        PrepareMicroGeometry(Camera.main);
    }
    void OnEnable() { RenderPipelineManager.beginCameraRendering += BeforeCamera; }
    void BeforeCamera(ScriptableRenderContext context, Camera camera) { if (camera == Camera.main) PrepareMicroGeometry(camera); }
    void PrepareMicroGeometry(Camera camera)
    {
        // The 0.6 mm thread cross-sections are subpixel in the chase view.
        // Original seam ribbons remain at every distance; new round threads
        // are retained for cockpit and genuine close inspections only.
        bool detailed = camera != null && (camera.transform.position - transform.position).sqrMagnitude < 2.2f * 2.2f && (lod == null || lod.ActiveLevel == 0);
        foreach (var renderer in microGeometry) if (renderer != null) renderer.forceRenderingOff = !detailed;
    }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= BeforeCamera; foreach (var renderer in microGeometry) if (renderer != null) renderer.forceRenderingOff = false; }
    void OnDestroy() { foreach (var material in owned) if (material != null) Destroy(material); }
}
