using UnityEngine;

// The supplied GTS assigns a metallic phong11 material to its tire-only mesh.
// Correct that instance before wheel splitting, including the parked model.
public sealed class E92GtsTireMaterial : MonoBehaviour
{
    private Material rubber;
    public bool IsConfigured => rubber != null;

    public void Configure()
    {
        if (rubber != null) return;
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name.IndexOf("m_tire_high_", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            var materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var source = materials[i];
                if (source == null || source.name != "phong11") continue;
                if (rubber == null)
                {
                    rubber = new Material(source) { name = "phong11 (E92 tire rubber)" };
                    if (rubber.HasProperty("metallicFactor")) rubber.SetFloat("metallicFactor", 0f);
                    if (rubber.HasProperty("roughnessFactor")) rubber.SetFloat("roughnessFactor", .85f);
                    if (rubber.HasProperty("_Metallic")) rubber.SetFloat("_Metallic", 0f);
                    if (rubber.HasProperty("_Smoothness")) rubber.SetFloat("_Smoothness", .15f);
                }
                materials[i] = rubber;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = materials;
        }
    }

    private void OnDestroy()
    {
        if (rubber != null) Destroy(rubber);
    }
}
