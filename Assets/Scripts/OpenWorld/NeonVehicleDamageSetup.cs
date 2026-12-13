using System.Collections.Generic;
using UnityEngine;

// Die Fahrzeugauswahl lädt GLB-Modelle zur Laufzeit. Im Inspector konfigurierte
// Fahrzeug-Prefabs benötigen diesen Adapter nicht.
internal static class NeonVehicleDamageSetup
{
    internal static void Bind(GameObject model, string vehicleId, VehicleDamageController controller)
    {
        if (!model || !controller) return;
        var paint = new List<MeshFilter>();
        Material crackedGlass = Resources.Load<Material>("VehicleDamageCrackedGlass");
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            if (!filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
            var slots = renderer.sharedMaterials;
            // Gemischte Meshes können auch Reifen und Interieur enthalten.
            if (slots.Length != 1 || !slots[0]) continue;
            int kind = NeonTuningProfile.MaterialKind(vehicleId, slots[0].name);
            bool e92 = vehicleId == "bmw";
            bool f82 = vehicleId == "bmw_m4_f82";
            string node = filter.name;
            if (kind == 1 && (!e92 || node.Contains("M_Paint")))
            {
                paint.Add(filter);
                // Separat modellierte Außenhaut der GTS-Haube bzw. der beiden F82-Stoßfänger.
                if ((e92 && node.Contains("M_PaintNormalMap_High")) ||
                    (f82 && (node == "Mesh.059" || node == "Mesh.060")))
                    if (!filter.GetComponent<DetachablePart>()) filter.gameObject.AddComponent<DetachablePart>();
            }
            bool lens = (f82 && slots[0].name.StartsWith("Headlight glass", System.StringComparison.OrdinalIgnoreCase)) ||
                        (e92 && node.Contains("Glass_Window_High_glass_light"));
            if ((kind == 4 || lens) && crackedGlass && !filter.GetComponent<BreakableLightOrGlass>())
                filter.gameObject.AddComponent<BreakableLightOrGlass>().Configure(renderer, 0, crackedGlass);
        }
        if (paint.Count > 0 && !model.GetComponent<MeshDeformer>())
            model.AddComponent<MeshDeformer>().Configure(paint.ToArray());
        controller.RefreshModules();
    }
}
