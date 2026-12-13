using UnityEngine;
using UnityEngine.Rendering;

// The supplied GTS combines its windows in one opaque imported material.
// A serialized transparent material keeps the view clear in the Windows player.
public sealed class E92GtsGlass : MonoBehaviour
{
    private Material glass;

    public void Configure()
    {
        Material template = Resources.Load<Material>("NeonVillaOutlookGlass");
        if (template == null) { Debug.LogWarning("E92 GTS glass material is missing."); return; }
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.name.ToLowerInvariant().Contains("m_glass_window_high_glass_0")) continue;
            glass = new Material(template) { name = "glass" };
            glass.SetColor("_BaseColor", new Color(.25f, .30f, .34f, .16f));
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0f);
            glass.SetFloat("_Cull", (float)CullMode.Off);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.renderQueue = (int)RenderQueue.Transparent;
            renderer.sharedMaterial = glass;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return;
        }
    }

    private void OnDestroy() { if (glass != null) Destroy(glass); }
}
