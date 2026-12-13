using System;
using UnityEngine;

// Live Nismo-style pointers on the detailed R34 donor cabin's instrument atlas.
public sealed class SkylineZTuneDashboard : MonoBehaviour
{
    const int Size = 416;
    // Unity's texture coordinates start at the bottom of the PNG.
    // First donor dial is on the driver's left: tachometer, then speedometer.
    static readonly Vector2Int[] Centres = { new Vector2Int(208, 772), new Vector2Int(212, 354) };
    readonly Color32[][] background = new Color32[2][];
    readonly Color32[] patch = new Color32[Size * Size];
    PrototypeCarController car;
    Renderer cabin;
    Material original, instance;
    Texture2D atlas;
    float nextUpdate;
    public bool Ready => atlas != null && instance != null;
    public float DisplaySpeed { get; private set; }
    public float DisplayRpm { get; private set; }

    public void Configure(PrototypeCarController controller, Renderer detailedCabin)
    {
        if (controller == null) return;
        cabin = detailedCabin;
        var source = Resources.Load<TextAsset>("SkylineZTuneCockpit/donor_interior_atlas");
        if (cabin == null || source == null || !cabin.sharedMaterial.HasProperty("baseColorTexture"))
        { Debug.LogWarning("R34 original instrument atlas unavailable"); return; }
        atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false, false) {
            name = "R34 original cockpit with live gauges", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat
        };
        if (!ImageConversion.LoadImage(atlas, source.bytes, false) || atlas.width != 1024 || atlas.height != 1024)
        { Destroy(atlas); atlas = null; Debug.LogWarning("R34 cockpit atlas has unexpected dimensions"); return; }
        var pixels = atlas.GetPixels32();
        for (int i = 0; i < 2; i++)
        {
            background[i] = new Color32[Size * Size];
            int left = Centres[i].x - Size / 2, bottom = Centres[i].y - Size / 2;
            for (int y = 0; y < Size; y++) Array.Copy(pixels, (bottom + y) * atlas.width + left, background[i], y * Size, Size);
        }
        original = cabin.sharedMaterial;
        instance = new Material(original) { name = "R34 original cabin and live instruments" };
        instance.SetTexture("baseColorTexture", atlas);
        cabin.sharedMaterial = instance;
        car = controller;
        Redraw();
    }

    void Update()
    {
        if (!Ready || car == null || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + .08f;
        float speed = Mathf.Clamp(car.SpeedKmh, 0f, 320f);
        float rpm = Mathf.Clamp(car.EngineRpm, 0f, 11000f);
        if (Mathf.Abs(speed - DisplaySpeed) < .3f && Mathf.Abs(rpm - DisplayRpm) < 15f) return;
        Redraw();
    }

    void Redraw()
    {
        DisplaySpeed = Mathf.Clamp(car.SpeedKmh, 0f, 320f);
        DisplayRpm = Mathf.Clamp(car.EngineRpm, 0f, 11000f);
        // Nismo's 11,000-rpm face has a compressed final section.
        float sweep = DisplayRpm <= 8000f ? 200f * DisplayRpm / 8000f : 200f + 40f * (DisplayRpm - 8000f) / 3000f;
        DrawNeedle(0, sweep);
        DrawNeedle(1, 240f * DisplaySpeed / 320f);
        atlas.Apply(false, false);
    }

    void DrawNeedle(int index, float sweep)
    {
        Array.Copy(background[index], patch, patch.Length);
        // This model's UVs reflect the texture vertically on the dashboard.
        float a = (150f + sweep) * Mathf.Deg2Rad;
        Vector2 direction = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        var center = new Vector2(Size * .5f, Size * .5f);
        const float length = 170f;
        // Rasterize only a narrow band around the pointer, not the full atlas.
        for (float along = 9f; along <= length; along += .5f)
        {
            Vector2 p = center + direction * along;
            int px = Mathf.FloorToInt(p.x), py = Mathf.FloorToInt(p.y);
            float width = Mathf.Lerp(3.1f, 1.0f, along / length);
            for (int y = py - 4; y <= py + 4; y++) for (int x = px - 4; x <= px + 4; x++)
            {
                if (x < 0 || x >= Size || y < 0 || y >= Size) continue;
                Vector2 d = new Vector2(x + .5f, y + .5f) - center;
                float projected = Vector2.Dot(d, direction);
                if (projected < 9f || projected > length) continue;
                float across = Mathf.Abs(d.x * direction.y - d.y * direction.x);
                float opacity = Mathf.Clamp01(width + .55f - across);
                if (opacity > 0f) patch[y * Size + x] = Color32.Lerp(background[index][y * Size + x], new Color32(223, 28, 17, 255), opacity);
            }
        }
        atlas.SetPixels32(Centres[index].x - Size / 2, Centres[index].y - Size / 2, Size, Size, patch);
    }

    void OnDestroy()
    {
        if (cabin != null && cabin.sharedMaterial == instance) cabin.sharedMaterial = original;
        if (instance != null) Destroy(instance);
        if (atlas != null) Destroy(atlas);
    }
}
