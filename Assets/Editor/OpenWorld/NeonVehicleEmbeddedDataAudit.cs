#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

public static class NeonVehicleEmbeddedDataAudit
{
    public static void Run()
    {
        int data = 0, wrong = 0;
        foreach (string id in new[] { "bmw_e92_gts", "bmw_m4_f82_vorsteiner", "bmw_m4_g82_neues_modell", "c63_coupe", "lamborghini_svj", "porsche_911_turbo_s" })
        {
            var prefab = Resources.Load<GameObject>("GarageVehicles/" + id);
            if (prefab == null) throw new System.Exception("vehicle absent: " + id);
            var seen = new HashSet<Material>();
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || !seen.Add(m)) continue;
                foreach (string property in new[] { "normalTexture", "metallicRoughnessTexture", "occlusionTexture", "clearcoatNormalTexture", "clearcoatRoughnessTexture" })
                {
                    if (!m.HasProperty(property)) continue;
                    Texture t = m.GetTexture(property);
                    if (t == null) continue;
                    bool srgb = GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat);
                    data++; if (srgb) wrong++;
                    Debug.Log("EMBEDDED VEHICLE DATA " + id + " material=" + m.name + " slot=" + property + " texture=" + t.name + " format=" + t.graphicsFormat + " srgb=" + srgb);
                }
            }
        }
        Debug.Log("EMBEDDED VEHICLE DATA SUMMARY space=" + QualitySettings.activeColorSpace + " dataSlots=" + data + " srgbDataSlots=" + wrong);
        EditorApplication.Exit(0);
    }
}
#endif
