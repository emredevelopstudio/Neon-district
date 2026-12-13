using UnityEngine;

// Animates the donor's original wheel and needle meshes; no replacement dial.
public sealed class NissanGtrCiasnyCockpitMotion : MonoBehaviour
{
    PrototypeCarController car;
    Transform wheel, tachometer, speedometer;
    readonly Renderer[] gearSegments = new Renderer[7];
    string lastGear;
    static readonly Vector3 GaugeAxis = new Vector3(0f, .35f, -.94f).normalized;

    public void Configure(PrototypeCarController controller, Transform cabin)
    {
        car = controller;
        if (cabin == null || controller == null) return;
        foreach (var part in cabin.GetComponentsInChildren<Transform>(true))
        {
            if (part.name == "r35_steer_2017") wheel = Pivot(part, false);
            else if (part.name == "r35_needle_tacho") tachometer = Pivot(part, true);
            else if (part.name == "r35_needle_speedo") speedometer = Pivot(part, true);
        }
        foreach (var renderer in cabin.GetComponentsInChildren<Renderer>(true))
        {
            string n = renderer.name.ToLowerInvariant();
            if (!n.StartsWith("r35_gauges_r35_display_segment_")) continue;
            string[] names = { "top", "upperright", "lowerright", "bottom", "lowerleft", "upperleft", "center" };
            for (int i = 0; i < names.Length; i++)
                if (n.Contains("_segment_" + names[i] + "_")) gearSegments[i] = renderer;
        }
    }

    Transform Pivot(Transform part, bool needle)
    {
        var renderers = part.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return null;
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        Vector3 center = b.center;
        if (needle) center.y = b.min.y + b.size.y * .16f;
        var p = new GameObject(part.name + " animation pivot").transform;
        p.SetParent(transform, false); p.position = center;
        part.SetParent(p, true);
        return p;
    }

    void LateUpdate()
    {
        if (car == null) return;
        if (wheel != null) wheel.localRotation = Quaternion.AngleAxis(-car.SteeringAngle * 14f, GaugeAxis);
        if (tachometer != null) tachometer.localRotation = Quaternion.AngleAxis(-150f + 300f * Mathf.Clamp01(car.EngineRpm / 8000f), GaugeAxis);
        if (speedometer != null) speedometer.localRotation = Quaternion.AngleAxis(-150f + 300f * Mathf.Clamp01(car.SpeedKmh / 340f), GaugeAxis);
        string gear = car.GearLabel;
        if (gear != lastGear)
        {
            lastGear = gear;
            int[] digits = {63,6,91,79,102,109,125,7,127,111};
            int mask = int.TryParse(gear, out int number) && number >= 0 && number <= 9 ? digits[number] : gear == "N" ? 84 : gear == "R" ? 80 : 0;
            for (int i = 0; i < gearSegments.Length; i++) if (gearSegments[i] != null) gearSegments[i].enabled = (mask & (1 << i)) != 0;
        }
    }
}
