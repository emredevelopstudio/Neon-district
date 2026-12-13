using UnityEngine;

// Adds only the F80 M3 instrument, climate and infotainment panels to the
// selected F82; the original F82 body and its parked copies remain unchanged.
// The asset retains the F80 donor's source coordinate system. Placement uses
// the donor's original full-vehicle bounds, normalized to the shared chassis.
public sealed class F82CockpitPanels : MonoBehaviour
{
    private const string ResourcePath = "F82Cockpit/f80_panels";
    private const float DonorLength = 115.7083f;
    private const float ChassisLength = 4.58f;

    public void Configure()
    {
        GameObject asset = Resources.Load<GameObject>(ResourcePath);
        if (asset == null) { Debug.LogWarning("F82 cockpit panels missing: " + ResourcePath); return; }
        var panels = Instantiate(asset, transform, false);
        panels.name = "F82 instrument and console panels";
        float scale = ChassisLength / DonorLength;
        // Imported GLB arrives with donor Z-up conversion baked differently
        // than the runtime donor preview. Rotate its panel plane upright.
        panels.transform.localRotation = Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(0f, 90f, 0f);
        panels.transform.localScale = Vector3.one * scale;
        // Bounds of complete F80 after glTF axis conversion and this rotation:
        // x=[11.4784,61.7349], y=[74.5971,110.3652], z=[-138.1347,-22.4264].
        // Shared chassis bottom is about -0.8m after F82 body alignment.
        panels.transform.localPosition = new Vector3(-36.60665f * scale,
            -0.80f - 74.5971f * scale, 80.28055f * scale);

        // The F82's existing dashboard is shaped differently from the F80
        // donor. Place the details individually on its visible surfaces.
        PlacePanel(panels, "Object_3", new Vector3(-0.105f, 0.33f, 0.48f));
        PlacePanel(panels, "Object_4", new Vector3(-0.075f, 0.218f, 0.46f), 0.80f);
        PlacePanel(panels, "Object_6", new Vector3(-0.35f, 0.29f, 0.49f), 0.74f);
    }

    private void PlacePanel(GameObject panels, string name, Vector3 target, float size = 1f)
    {
        Renderer match = null;
        foreach (Renderer renderer in panels.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name != name) continue;
            if (match != null) { Debug.LogWarning("Ambiguous F82 cockpit panel: " + name); return; }
            match = renderer;
        }
        if (match == null) { Debug.LogWarning("F82 cockpit panel missing: " + name); return; }
        match.transform.localScale *= size;
        Vector3 current = transform.InverseTransformPoint(match.bounds.center);
        match.transform.position += transform.TransformVector(target - current);
    }
}
