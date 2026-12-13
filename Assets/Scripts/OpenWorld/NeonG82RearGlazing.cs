using UnityEngine;
using UnityEngine.Rendering;

public sealed class NeonG82RearGlazing : MonoBehaviour
{
    private Material outer, inner;

    public void Configure(GameObject model)
    {
        // The replacement model uses two rear windshield shells. The material
        // named "Rear glass" in the source belongs to the rear lamp assembly.
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            bool isOuter = renderer.name == "Mesh.232";
            if (!isOuter && renderer.name != "Mesh.233") continue;
            Material original = renderer.sharedMaterial;
            if (original == null || original.name != "window_new_g82") continue;
            Material glazing = null;
            if (NeonWorldQualityPackage.Enabled)
            {
                // The source contains separately oriented inner/outer panes.
                // Double-sided shading rendered both reflections on each pane.
                glazing = NeonAutomotiveGlass.Create(isOuter ? "G82 rear windscreen" : "G82 rear windscreen inner",
                    new Color(.10f, .14f, .17f, isOuter ? .11f : .065f), .91f, CullMode.Back);
            }
            if (glazing == null)
            {
                glazing = new Material(original) { name = isOuter ? "G82 rear windscreen" : "G82 rear windscreen inner" };
                Color tint = original.GetColor("baseColorFactor");
                tint.a = isOuter ? .17f : .065f;
                glazing.SetColor("baseColorFactor", tint);
                glazing.SetFloat("roughnessFactor", isOuter ? .24f : .34f);
            }
            if (NeonWorldQualityPackage.Enabled) renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = glazing;
            if (isOuter) outer = glazing; else inner = glazing;
        }
        if(NeonWorldQualityPackage.Enabled)Debug.Log("G82 REAR GLAZING: outer="+(outer!=null)+" inner="+(inner!=null)+"; independently oriented thin panes");
    }

    private void OnDestroy()
    {
        if (outer != null) Destroy(outer);
        if (inner != null) Destroy(inner);
    }
}
