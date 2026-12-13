using System;
using UnityEngine;
using UnityEngine.Rendering;

// Live AMG "Supersport" instrument cluster for the GT 63 S. The supplied model
// carries a static screenshot (needle at 0, "0 km/h", P selected). The GLB adds
// a grid surface "AMG_Cluster" just in front of that screen; this component
// draws the authored cluster background (static elements removed offline,
// Tools: cluster_bg.py) plus live tachometer needle, speed, gear, selector
// and clock onto it.
public sealed class MercedesAmgGt63Cluster : MonoBehaviour
{
    const int W = 832, H = 416;                     // background crop, texture pixels
    const string Glyphs = "0123456789NRD-";
    const float CX = 407.1f, CY = 235f;             // tachometer axis (top-left pixel coordinates)
    // Measured angles (degrees, counter-clockwise from +x, y up) of the 0..8 x1000 rpm labels.
    static readonly float[] LabelAngles = { 197.6f, 171f, 147f, 119.7f, 91.7f, 63.2f, 35f, 9.4f, -17.3f };
    static readonly float[] SelectorX = { 613f, 633f, 654.5f, 674.5f }; // P R N D centres
    static readonly Color32 White = new Color32(236, 240, 244, 255), Needle = new Color32(236, 34, 22, 255);

    PrototypeCarController car;
    Texture2D screen; Material material;
    Color32[] background, pixels, glyphs;
    int lastRpm = -1, lastSpeed = -1, lastMinute = -1, lastSelector = -1; string lastGear; float next;

    public bool Ready => car != null && screen != null;
    public int DisplaySpeed { get; private set; }
    public int DisplayRpm { get; private set; }
    public string DisplayGear { get; private set; } = "";

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || car != null) return;
        Renderer target = null;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            for (Transform t = r.transform; t != null && t != transform; t = t.parent)
                if (t.name == "AMG_Cluster") { target = r; break; }
        var bgAsset = Resources.Load<TextAsset>("VehicleDisplays/AmgGt63S-Cluster");
        var glyphAsset = Resources.Load<TextAsset>("G82Cockpit/cluster_glyphs");
        var template = Resources.Load<Material>("NeonVillaCityWindow");
        if (target == null || bgAsset == null || glyphAsset == null || template == null) return;

        var bg = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        var font = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        bool ok = ImageConversion.LoadImage(bg, bgAsset.bytes, false) && bg.width == W && bg.height == H &&
                  ImageConversion.LoadImage(font, glyphAsset.bytes, false) && font.width == 1024 && font.height == 96;
        if (ok) { background = bg.GetPixels32(); glyphs = font.GetPixels32(); }
        Destroy(bg); Destroy(font);
        if (!ok) return;

        pixels = new Color32[W * H];
        screen = new Texture2D(W, H, TextureFormat.RGBA32, true, false)
        { name = "AMG GT 63 S live cluster", filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp };
        material = new Material(template) { name = "AMG GT 63 S live cluster", mainTexture = screen };
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", screen);
        // Unlit template: the display shows its own light, independent of the cabin shadow.
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(1.25f, 1.25f, 1.25f, 1f));
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .35f);
        if (material.HasProperty("_EmissionMap")) material.SetTexture("_EmissionMap", screen);
        if (material.HasProperty("_EmissionColor")) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", Color.white); }
        target.sharedMaterial = material;
        target.shadowCastingMode = ShadowCastingMode.Off;
        car = controller;
        Draw(true);
    }

    void LateUpdate()
    {
        if (!Ready || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 1f / 25f;
        Draw(false);
    }

    void Draw(bool force)
    {
        bool running = car.EngineRunning;
        int rpm = running ? Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm / 20f) * 20, 0, 8400) : 0;
        int speed = Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh), 0, 999);
        string gear = running ? car.GearLabel ?? "N" : "";
        int selector = !running ? 0 : gear == "R" ? 1 : gear == "N" && speed < 1 ? 2 : 3;
        int minute = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
        DisplaySpeed = speed; DisplayRpm = rpm; DisplayGear = gear;
        if (!force && rpm == lastRpm && speed == lastSpeed && gear == lastGear && selector == lastSelector && minute == lastMinute) return;
        lastRpm = rpm; lastSpeed = speed; lastGear = gear; lastSelector = selector; lastMinute = minute;

        Array.Copy(background, pixels, pixels.Length);
        // Tachometer needle: radial, red with a soft glow, over the authored scale.
        float a = RpmAngle(rpm) * Mathf.Deg2Rad; var dir = new Vector2(Mathf.Cos(a), -Mathf.Sin(a));
        var c = new Vector2(CX, CY);
        Segment(c + dir * 62f, c + dir * 128f, 5.5f, new Color32(255, 60, 30, 70));
        Segment(c + dir * 62f, c + dir * 128f, 1.7f, rpm >= 6600 ? new Color32(255, 70, 40, 255) : Needle);
        // Digital speed in the dial centre, AMG style italic.
        string s = speed.ToString();
        GlyphText(s, 405f, 268f, 40f, White, true);
        // Engaged gear where the authored screen showed the TRACK PACE hint.
        if (gear.Length > 0) GlyphText(gear, 671f, 236f, 34f, White, true);
        // P R N D selector frame.
        Box(SelectorX[selector] - 9f, 331f, SelectorX[selector] + 9f, 350f, White);
        // Clock (local time).
        string hh = (minute / 60).ToString("00"), mm = (minute % 60).ToString("00");
        GlyphText(hh, 646f, 97f, 15f, White, false);
        Dot(659f, 93f); Dot(659f, 101f);
        GlyphText(mm, 672f, 97f, 15f, White, false);

        screen.SetPixels32(pixels);
        screen.Apply(true, false);
    }

    static float RpmAngle(float rpm)
    {
        float k = Mathf.Clamp(rpm / 1000f, 0f, 8.3f);
        int i = Mathf.Min((int)k, 7);
        return Mathf.LerpUnclamped(LabelAngles[i], LabelAngles[i + 1], k - i);
    }

    void Blend(int x, int yTop, Color32 col, float alpha)
    {
        if ((uint)x >= W || (uint)yTop >= H || alpha <= 0f) return;
        int i = (H - 1 - yTop) * W + x;
        alpha = Mathf.Clamp01(alpha * col.a / 255f);
        var d = pixels[i];
        pixels[i] = new Color32((byte)(d.r + (col.r - d.r) * alpha), (byte)(d.g + (col.g - d.g) * alpha), (byte)(d.b + (col.b - d.b) * alpha), 255);
    }

    // Anti-aliased thick segment.
    void Segment(Vector2 p0, Vector2 p1, float width, Color32 col)
    {
        int x0 = Mathf.FloorToInt(Mathf.Min(p0.x, p1.x) - width - 1), x1 = Mathf.CeilToInt(Mathf.Max(p0.x, p1.x) + width + 1);
        int y0 = Mathf.FloorToInt(Mathf.Min(p0.y, p1.y) - width - 1), y1 = Mathf.CeilToInt(Mathf.Max(p0.y, p1.y) + width + 1);
        Vector2 d = p1 - p0; float len2 = Mathf.Max(d.sqrMagnitude, 1e-4f);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + .5f, y + .5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - p0, d) / len2);
                float dist = (p - (p0 + d * t)).magnitude;
                Blend(x, y, col, width - dist + .5f);
            }
    }

    void Box(float x0, float y0, float x1, float y1, Color32 col)
    {
        Segment(new Vector2(x0, y0), new Vector2(x1, y0), .8f, col); Segment(new Vector2(x1, y0), new Vector2(x1, y1), .8f, col);
        Segment(new Vector2(x1, y1), new Vector2(x0, y1), .8f, col); Segment(new Vector2(x0, y1), new Vector2(x0, y0), .8f, col);
    }

    void Dot(float x, float y) => Segment(new Vector2(x, y), new Vector2(x, y + .01f), 1.1f, White);

    // Text from the shared 64x96 digit atlas, centred on (cx, cy); italic shears
    // the glyphs like the AMG cluster typeface.
    void GlyphText(string text, float cx, float cy, float height, Color32 col, bool italic)
    {
        float width = height * .62f, advance = width * .92f, shear = italic ? .2f : 0f;
        float left = cx - advance * text.Length / 2f, top = cy - height / 2f;
        foreach (char ch in text)
        {
            int g = Glyphs.IndexOf(ch);
            if (g >= 0)
            {
                int bx0 = Mathf.FloorToInt(left - 2), bx1 = Mathf.CeilToInt(left + width + height * shear + 2);
                for (int y = Mathf.FloorToInt(top); y <= Mathf.CeilToInt(top + height); y++)
                {
                    float v = (y + .5f - top) / height; if (v < 0f || v >= 1f) continue;
                    float slant = (1f - v) * height * shear;
                    for (int x = bx0; x <= bx1; x++)
                    {
                        float u = (x + .5f - left - slant) / width; if (u < 0f || u >= 1f) continue;
                        Blend(x, y, col, GlyphAlpha(g, u, v));
                    }
                }
            }
            left += advance;
        }
    }

    float GlyphAlpha(int g, float u, float v)
    {
        // 2x2 supersampled lookup; atlas row 0 is the bottom of the image.
        float sum = 0f;
        for (int k = 0; k < 4; k++)
        {
            int sx = Mathf.Clamp(Mathf.FloorToInt((u * 64f) + (k & 1) * .5f), 0, 63);
            int sy = Mathf.Clamp(Mathf.FloorToInt((v * 96f) + (k >> 1) * .5f), 0, 95);
            sum += glyphs[(95 - sy) * 1024 + g * 64 + sx].a;
        }
        return sum / (4f * 255f);
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (screen != null) Destroy(screen);
    }
}
