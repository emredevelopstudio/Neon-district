using System.Collections.Generic;
using UnityEngine;

// Instance-local finish for both the driven SVJ and its parked garage model.
public sealed class SVJAppearance : MonoBehaviour
{
    private readonly List<Material> ownedMaterials = new List<Material>();

    public void Configure()
    {
        var copies = new Dictionary<Material, Material>();
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var slots = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                Material source = slots[i];
                if (source == null) continue;
                // The converted model uses two skin slots, including the
                // visible inner door and the outside of the door panels.
                bool paint = source.name == "SKIN_00" || source.name == "SKIN_01";
                bool wheel = source.name == "All_Disk_d1";
                bool aero = source.name == "extcarbonao" ||
                    (renderer.name == "chassis_a_SUB1" && source.name == "grill2") ||
                    (renderer.name == "chassis_ok_SUB5" && source.name == "radiator");
                bool trim = source.name == "extplasticao" || source.name == "carbon" ||
                    source.name == "plastic_env" || source.name == "fincolor" ||
                    source.name == "ext_plastics2" || source.name == "ext_plastics3" ||
                    source.name == "ext_plastics4" || source.name == "ext_plastics5";
                if (!paint && !wheel && !aero && !trim) continue;
                if (!copies.TryGetValue(source, out Material copy))
                {
                    copy = new Material(source);
                    copy.name = source.name + " (SVJ finish)";
                    Color color = paint ? new Color(.025f, .028f, .033f, 1f) :
                        wheel ? new Color(.72f, .74f, .77f, 1f) : new Color(.012f, .014f, .016f, 1f);
                    if (copy.HasProperty("baseColorFactor")) copy.SetColor("baseColorFactor", color);
                    if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", color);
                    if (copy.HasProperty("_Color")) copy.SetColor("_Color", color);
                    if (copy.HasProperty("metallicFactor")) copy.SetFloat("metallicFactor", paint ? .25f : wheel ? .8f : 0f);
                    if (copy.HasProperty("roughnessFactor")) copy.SetFloat("roughnessFactor", paint ? .9f : wheel ? .3f : .55f);
                    // The source trim maps contain zero/near-zero roughness and
                    // rely on KHR_materials_specular, which this importer reports
                    // as unsupported. Avoid mirror-like plastic/carbon while
                    // retaining the original diffuse/AO and normal textures.
                    if ((aero || trim) && copy.HasProperty("metallicRoughnessTexture"))
                        copy.SetTexture("metallicRoughnessTexture", null);
                    if (!wheel && copy.HasProperty("clearcoatFactor")) copy.SetFloat("clearcoatFactor", paint ? .3f : .05f);
                    if (!wheel && copy.HasProperty("clearcoatRoughnessFactor")) copy.SetFloat("clearcoatRoughnessFactor", paint ? .25f : .45f);
                    ownedMaterials.Add(copy);
                    copies.Add(source, copy);
                }
                slots[i] = copy;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = slots;
        }
    }

    private void OnDestroy()
    {
        foreach (var material in ownedMaterials)
            if (material != null) Destroy(material);
    }
}
