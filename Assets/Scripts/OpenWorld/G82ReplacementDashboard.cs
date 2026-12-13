using System;
using UnityEngine;

// Updates the supplied cockpit's original display atlas from vehicle telemetry.
public sealed class G82ReplacementDashboard : MonoBehaviour
{
    private const int Size = 2048, GlyphWidth = 1024, GlyphHeight = 96, CellWidth = 64;
    private const string Characters = "0123456789NRD-";
    private PrototypeCarController car;
    private Renderer display;
    private int slot;
    private Material original, material;
    private Texture2D texture;
    private Color32[] background, pixels, glyphs;
    private float nextUpdate;
    private int previousSpeed = -1, previousRpm = -1;
    private string previousGear;
    public bool Ready => texture != null && material != null;
    public int DisplaySpeed { get; private set; }
    public int DisplayRpm { get; private set; }
    public string DisplayGear { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || Ready) return;
        foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
        {
            var materials = candidate.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null || !materials[i].name.Equals("Display", StringComparison.OrdinalIgnoreCase)) continue;
                if (display != null) { Debug.LogWarning("New G82 display is ambiguous"); return; }
                display = candidate; slot = i; original = materials[i];
            }
        }
        var atlas = Resources.Load<TextAsset>("G82Replacement/display");
        var font = Resources.Load<TextAsset>("G82Cockpit/cluster_glyphs");
        if (display == null || original == null || atlas == null || font == null)
        { Debug.LogWarning("New G82 display or cockpit artwork missing"); return; }
        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false) { name = "New G82 live original display" };
        var glyphTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        if (!ImageConversion.LoadImage(texture, atlas.bytes, false) || texture.width != Size || texture.height != Size ||
            !ImageConversion.LoadImage(glyphTexture, font.bytes, false) || glyphTexture.width != GlyphWidth || glyphTexture.height != GlyphHeight)
        {
            Debug.LogWarning("New G82 display artwork dimensions invalid");
            Destroy(glyphTexture); Destroy(texture); texture = null; return;
        }
        background = texture.GetPixels32();
        pixels = new Color32[background.Length];
        glyphs = glyphTexture.GetPixels32();
        Destroy(glyphTexture);
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        material = new Material(original) { name = "New G82 live original display" };
        material.mainTexture = texture;
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("baseColorTexture")) material.SetTexture("baseColorTexture", texture);
        if (material.HasProperty("_EmissionMap")) material.SetTexture("_EmissionMap", texture);
        if (material.HasProperty("emissiveTexture")) material.SetTexture("emissiveTexture", texture);
        if (material.HasProperty("_EmissionColor")) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", Color.white * .65f); }
        if (material.HasProperty("emissiveFactor")) { material.EnableKeyword("_EMISSIVE"); material.SetColor("emissiveFactor", Color.white * .65f); }
        var assigned = display.sharedMaterials;
        assigned[slot] = material;
        display.sharedMaterials = assigned;
        car = controller;
        UpdateReadings();
    }

    private void LateUpdate()
    {
        if (!Ready || car == null || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + .2f;
        UpdateReadings();
    }

    private void UpdateReadings()
    {
        int speed = Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh), 0, 999);
        int rpm = Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm / 100f) * 100, 0, 9999);
        string gear = car.GearLabel ?? "N";
        DisplaySpeed = speed; DisplayRpm = rpm; DisplayGear = gear;
        if (speed == previousSpeed && rpm == previousRpm && gear == previousGear) return;
        previousSpeed = speed; previousRpm = rpm; previousGear = gear;
        Array.Copy(background, pixels, pixels.Length);
        ClearRect(1255, 760, 1348, 810);
        ClearRect(1252, 877, 1288, 910);
        ClearRect(1755, 760, 1800, 810);
        ClearRect(1770, 875, 1830, 904);
        string speedText = speed.ToString();
        DrawText(speedText, 1346 - speedText.Length * 27, 763, 27, 42);
        DrawText(speedText, 1287 - speedText.Length * 12, 880, 12, 22);
        DrawText(gear, 1794 - gear.Length * 27, 763, 27, 42);
        string rpmText = rpm.ToString();
        DrawText(rpmText, 1828 - rpmText.Length * 13, 877, 13, 22);
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
    }

    private void ClearRect(int x0, int y0, int x1, int y1)
    {
        Color32 black = new Color32(0, 0, 0, 255);
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++) pixels[(Size - 1 - y) * Size + x] = black;
    }

    private void DrawText(string text, int x, int y, int width, int height)
    {
        for (int n = 0; n < text.Length; n++)
        {
            int glyph = Characters.IndexOf(text[n]);
            if (glyph < 0) continue;
            for (int dy = 0; dy < height; dy++) for (int dx = 0; dx < width; dx++)
            {
                int px = x + n * width + dx, py = y + dy;
                if ((uint)px >= Size || (uint)py >= Size) continue;
                int sx = dx * CellWidth / width, sy = dy * GlyphHeight / height;
                Color32 sample = glyphs[(GlyphHeight - 1 - sy) * GlyphWidth + glyph * CellWidth + sx];
                if (sample.a == 0) continue;
                int index = (Size - 1 - py) * Size + px;
                Color32 dst = pixels[index];
                int alpha = sample.a, inv = 255 - alpha;
                pixels[index] = new Color32((byte)((sample.r * alpha + dst.r * inv) / 255),
                    (byte)((sample.g * alpha + dst.g * inv) / 255), (byte)((sample.b * alpha + dst.b * inv) / 255), 255);
            }
        }
    }

    private void OnDestroy()
    {
        if (display != null)
        {
            var materials = display.sharedMaterials;
            if (slot < materials.Length && materials[slot] == material) { materials[slot] = original; display.sharedMaterials = materials; }
        }
        if (material != null) Destroy(material);
        if (texture != null) Destroy(texture);
    }
}
