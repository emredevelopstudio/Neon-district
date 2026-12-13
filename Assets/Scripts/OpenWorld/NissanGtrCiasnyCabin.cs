using UnityEngine;
using UnityEngine.Rendering;

// The Ciasny model has no cabin. These are the original 2017 R35 cabin
// meshes from Black Snow's separately credited CC-BY model, not a drawn dashboard.
public static class NissanGtrCiasnyCabin
{
    public static void AlignBody(GameObject holder, float bottomY)
    {
        if (holder == null || holder.transform.childCount == 0) return;
        Transform body = holder.transform.GetChild(0);
        body.localRotation = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(0f, 0f, 90f) * body.localRotation;
        body.localPosition = Vector3.zero;
        var renderers = body.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        body.localPosition += holder.transform.InverseTransformVector(new Vector3(-bounds.center.x, bottomY - bounds.min.y, -bounds.center.z));
        // The source window material is almost 90% opaque. Keep the original
        // window meshes but make the cabin visible from both sides in URP.
        Material window = null;
        foreach (var r in renderers)
        {
            string n = r.name;
            if (n == "Rear Window_Window Shading_0" || n == "Back Body.001_Window Shading_0") { r.enabled = false; continue; }
            if (n != "Hood.001_Glass_0" && n != "Door Window_Glass_0" && n != "Doors.002_Glass_0" && n != "Rear Window_Glass_0" && n != "Back Body.001_Glass_0") continue;
            if (window == null)
            {
                // Use the project's serialized automotive glazing, so Unity
                // includes the transparent shader variant in Windows builds.
                var template = Resources.Load<Material>("NeonAutomotiveGlazing");
                if (template == null) { Debug.LogError("R35 glazing template is missing"); break; }
                window = new Material(template) { name = "R35 neutral transparent glass" };
                window.SetColor("_BaseColor", new Color(.68f, .82f, .90f, .12f));
                window.SetColor("_Color", new Color(.68f, .82f, .90f, .12f));
                window.SetFloat("_Cull", (float)CullMode.Off);
                holder.AddComponent<NissanGtrCiasnyOwnedMaterial>().owned = window;
            }
            r.sharedMaterial = window;
        }
    }
    public static GameObject Attach(Transform parent, float bottomY)
    {
        var asset = Resources.Load<GameObject>("GarageVehicles/nissan_gtr_r35_interior_blacksnow");
        if (asset == null) { Debug.LogWarning("R35 cabin asset is missing"); return null; }
        var cabin = VillaVehicleSelection.CreateModel(asset, bottomY, "R35 original 2017 cabin", "nissan_gtr_r35_nismo");
        if (cabin == null) return null;
        cabin.transform.SetParent(parent, false);
        foreach (var renderer in cabin.GetComponentsInChildren<Renderer>(true))
        {
            string n = renderer.name.ToLowerInvariant();
            bool keep = n.StartsWith("r35_dash_2017_") || n.StartsWith("r35_steer_2017_") ||
                n.StartsWith("r35_gauges_") || n.StartsWith("r35_needle_") ||
                n.StartsWith("r35_seat_fl_2017_") || n.StartsWith("r35_seat_fr_2017_") ||
                n.StartsWith("r35_seats_r_2017_") || n.StartsWith("r35_doorpanel_") ||
                n.StartsWith("r35_signalstalk_2017_") || n.StartsWith("r35_parkingbrake_2017_") ||
                n.StartsWith("r35_gaspedal_") || n.StartsWith("r35_brakepedal_") ||
                n.StartsWith("r35_intmirror_") || n.StartsWith("r35_speedunit_") ||
                n.StartsWith("r35_body_r35_interior_") || n.StartsWith("r35_body_r35_carpet_") ||
                n.StartsWith("r35_body_r35_leather_") || n.StartsWith("r35_body_r35_cloth_");
            renderer.enabled = keep;
        }
        return cabin;
    }
}

public sealed class NissanGtrCiasnyOwnedMaterial : MonoBehaviour
{
    public Material owned;
    void OnDestroy() { if (owned != null) Destroy(owned); }
}
