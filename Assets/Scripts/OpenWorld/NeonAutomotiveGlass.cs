using UnityEngine;
using UnityEngine.Rendering;

// Thin dielectric car glazing. The template is already included in the player;
// no extra reflection cameras, textures, lights or global material edits.
public static class NeonAutomotiveGlass
{
    public static Material Create(string name, Color tint, float smoothness, CullMode faces)
    {
        var template = Resources.Load<Material>("NeonAutomotiveGlazing");
        if (template == null) return null;
        var result = new Material(template) { name = name, renderQueue = (int)RenderQueue.Transparent };
        result.SetColor("_BaseColor", tint);
        result.SetFloat("_Metallic", 0);
        result.SetFloat("_Smoothness", smoothness);
        result.SetFloat("_Surface", 1);
        result.SetFloat("_Blend", 0);
        result.SetFloat("_BlendModePreserveSpecular", 1);
        result.SetFloat("_SrcBlend", (float)BlendMode.One);
        result.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        result.SetFloat("_ZWrite", 0);
        result.SetFloat("_Cull", (float)faces);
        result.SetFloat("_SpecularHighlights", 1);
        result.SetFloat("_EnvironmentReflections", 1);
        result.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        result.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        result.DisableKeyword("_ALPHATEST_ON");
        result.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        result.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
        result.SetOverrideTag("RenderType", "Transparent");
        result.SetShaderPassEnabled("ShadowCaster", false);
        return result;
    }
}
