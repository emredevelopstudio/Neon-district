using System;
using UnityEngine;

// The C63 instrument cluster is an image on the shared interior atlas, not
// separate needle meshes. Replace that atlas only on the selected car with a
// private readable copy and draw the current speed and RPM over a clean dial.
public sealed class C63DashboardVisuals : MonoBehaviour
{
    private const int Size = 512;
    private const float MaxSpeed = 280f;
    private const float MaxRpm = 8000f;
    private static readonly string[] Digits = {
        "111101101101111", "010110010010111", "111001111100111",
        "111001111001111", "101101111001001", "111100111001111",
        "111100111101111", "111001001001001", "111101111101111", "111101111001111"
    };

    private PrototypeCarController car;
    private Texture2D atlas;
    private Material material;
    private Color32[] cleanPixels;
    private Color32[] pixels;
    private float nextUpdate;
    private int previousSpeed = -1, previousRpm = -1;
    public bool Ready => atlas != null && material != null;
    public float DisplaySpeed { get; private set; }
    public float DisplayRpm { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        car = controller;
        TextAsset image = Resources.Load<TextAsset>("C63Cockpit/dashboard_clean");
        if (car == null || image == null) { Debug.LogWarning("C63 instruments unavailable: atlas or controller missing."); return; }
        atlas = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
        if (!ImageConversion.LoadImage(atlas, image.bytes, false) || atlas.width != Size || atlas.height != Size)
        { Debug.LogWarning("C63 instruments unavailable: invalid atlas."); Destroy(atlas); atlas = null; return; }
        cleanPixels = atlas.GetPixels32();
        pixels = new Color32[cleanPixels.Length];

        // Every interior renderer using the atlas shares one private material.
        // Other cars and the parked copy keep the original imported material.
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                Material source = slots[i];
                if (source == null || source.name.IndexOf("MAT_Details_INT1", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (material == null)
                {
                    material = new Material(source) { name = "C63 dynamic dashboard" };
                    Texture original = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : source.mainTexture;
                    if (original != null) { atlas.filterMode = original.filterMode; atlas.wrapMode = original.wrapMode; atlas.anisoLevel = original.anisoLevel; }
                    if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", atlas);
                    else material.mainTexture = atlas;
                }
                slots[i] = material;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = slots;
        }
        if (material == null) { Debug.LogWarning("C63 instruments unavailable: interior material missing."); Destroy(atlas); atlas = null; return; }
        UpdateReadings(car.SpeedKmh, car.EngineRpm);
    }

    private void LateUpdate()
    {
        if (!Ready || car == null || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + 0.05f;
        UpdateReadings(car.SpeedKmh, car.EngineRpm);
    }

    // Exposed for validation; normal gameplay reads the actual controller.
    public void UpdateReadings(float speedKmh, float rpm)
    {
        if (!Ready) return;
        DisplaySpeed = Mathf.Clamp(float.IsNaN(speedKmh) ? 0f : speedKmh, 0f, MaxSpeed);
        DisplayRpm = Mathf.Clamp(float.IsNaN(rpm) ? 0f : rpm, 0f, MaxRpm);
        int speed = Mathf.RoundToInt(DisplaySpeed);
        int revolutions = Mathf.RoundToInt(DisplayRpm / 25f) * 25;
        if (speed == previousSpeed && revolutions == previousRpm) return;
        previousSpeed = speed;
        previousRpm = revolutions;
        Array.Copy(cleanPixels, pixels, pixels.Length);
        // Image coordinates are top-down. The model maps this atlas upside
        // down vertically, so the sweep goes through the bottom of the image.
        DrawNeedle(67f, 432f, 42f, -140f - 260f * DisplaySpeed / MaxSpeed);
        DrawNeedle(293f, 432f, 42f, -140f - 260f * DisplayRpm / MaxRpm);
        DrawSpeed(speed);
        atlas.SetPixels32(pixels);
        atlas.Apply(true, false);
    }

    private void DrawNeedle(float cx, float cy, float length, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad;
        Vector2 end = new Vector2(cx + Mathf.Cos(a) * length, cy + Mathf.Sin(a) * length);
        Color32 bright = new Color32(242, 48, 76, 255);
        int steps = Mathf.CeilToInt(length * 2f);
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float x = Mathf.Lerp(cx, end.x, t), y = Mathf.Lerp(cy, end.y, t);
            Plot(Mathf.RoundToInt(x), Mathf.RoundToInt(y), bright);
            if (t < .68f) Plot(Mathf.RoundToInt(x + 1f), Mathf.RoundToInt(y), bright);
        }
        // The hub hides any aliasing at the needle root.
        for (int y = -3; y <= 3; y++) for (int x = -3; x <= 3; x++)
            if (x * x + y * y <= 9) Plot(Mathf.RoundToInt(cx) + x, Mathf.RoundToInt(cy) + y, new Color32(18, 22, 28, 255));
    }

    private void DrawSpeed(int speed)
    {
        string value = speed.ToString();
        const int scale = 2, digitWidth = 4 * scale;
        int x0 = 184 - (value.Length * digitWidth - scale) / 2;
        for (int n = 0; n < value.Length; n++)
        {
            string glyph = Digits[value[n] - '0'];
            for (int row = 0; row < 5; row++) for (int col = 0; col < 3; col++)
                if (glyph[row * 3 + col] == '1')
                    for (int dy = 0; dy < scale; dy++) for (int dx = 0; dx < scale; dx++)
                        // Flip glyph vertically to match the display's UVs.
                        Plot(x0 + n * digitWidth + col * scale + dx, 458 - row * scale - dy, new Color32(222, 242, 255, 255));
        }
    }

    private void Plot(int x, int topY, Color32 color)
    {
        if ((uint)x >= Size || (uint)topY >= Size) return;
        pixels[(Size - 1 - topY) * Size + x] = color;
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (atlas != null) Destroy(atlas);
    }
}
