using System;
using UnityEngine;

// A live, simplified display on the GLB's original PCM screen mesh. This is
// a game interface inspired by the car, not Porsche's original software.
[DisallowMultipleComponent]
public sealed class PorscheGt3RsCockpit : MonoBehaviour
{
    private const string Characters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-:%/. ";
    private const int Width = 512, Height = 256, GlyphWidth = 48, GlyphHeight = 96;
    private PrototypeCarController car;
    private Renderer display;
    private Material original, runtimeMaterial;
    private Texture2D screen;
    private Color32[] glyphs, pixels;
    private int glyphAtlasWidth, lastSpeed = -1, lastRpm = -1, lastPage = -1, lastStatus = -1;
    private string lastGear;
    private float nextRefresh;
    public int Page { get; private set; }
    public bool Ready => car != null && display != null && screen != null && glyphs != null;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || screen != null) return;
        foreach (var item in GetComponentsInChildren<MeshRenderer>(true))
            if (item.name == "TwiXeR_992_dash_9000_TwiXeR_992_gps_screen.003_0")
            {
                if (display != null) { Debug.LogWarning("GT3 RS PCM screen is not unique"); return; }
                display = item;
            }
        var data = Resources.Load<TextAsset>("GT2Cockpit/glyphs");
        var template = Resources.Load<Material>("NeonVillaCityWindow");
        if (display == null || data == null || template == null) { Debug.LogWarning("GT3 RS PCM resources unavailable"); return; }
        var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        if (!ImageConversion.LoadImage(atlas, data.bytes, false) || atlas.width != Characters.Length * GlyphWidth || atlas.height != GlyphHeight)
        { Destroy(atlas); Debug.LogWarning("GT3 RS PCM glyph atlas invalid"); return; }
        glyphAtlasWidth = atlas.width; glyphs = atlas.GetPixels32(); Destroy(atlas);
        pixels = new Color32[Width * Height];
        screen = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false)
        { name = "GT3 RS live PCM", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        original = display.sharedMaterial;
        runtimeMaterial = new Material(template) { name = "GT3 RS live PCM surface" };
        runtimeMaterial.mainTexture = screen;
        if (runtimeMaterial.HasProperty("_BaseMap")) runtimeMaterial.SetTexture("_BaseMap", screen);
        if (runtimeMaterial.HasProperty("_BaseColor")) runtimeMaterial.SetColor("_BaseColor", Color.white);
        if (runtimeMaterial.HasProperty("_Cull")) runtimeMaterial.SetFloat("_Cull", 0f);
        if (runtimeMaterial.HasProperty("_EmissionMap")) runtimeMaterial.SetTexture("_EmissionMap", screen);
        if (runtimeMaterial.HasProperty("_EmissionColor")) { runtimeMaterial.EnableKeyword("_EMISSION"); runtimeMaterial.SetColor("_EmissionColor", Color.white * .8f); }
        display.sharedMaterial = runtimeMaterial; car = controller; Refresh();
    }

    public void SetPage(int page) { Page = Mathf.Clamp(page, 0, 1); lastPage = -1; if (Ready) Refresh(); }
    private void LateUpdate()
    {
        if (!Ready || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + .1f; Refresh();
    }

    private void Refresh()
    {
        if (!Ready) return;
        int speed = Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh), 0, 999);
        int rpm = Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm / 100f) * 100, 0, 9000);
        string gear = car.GearLabel ?? "N";
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        int status = (car.EngineRunning ? 1 : 0) | (lights != null && lights.HeadlightsOn ? 2 : 0) | (lights != null && lights.HighBeamOn ? 4 : 0);
        // Skip only when the pixels visible on the current page are unchanged.
        // CAR displays speed/RPM/gear; STATUS displays engine/light status.
        // Page changes and SetPage's explicit invalidation still force a redraw.
        if (Page == lastPage && (Page == 0
            ? speed == lastSpeed && rpm == lastRpm && gear == lastGear
            : status == lastStatus)) return;
        lastSpeed = speed; lastRpm = rpm; lastGear = gear; lastStatus = status; lastPage = Page;
        Fill(0, 0, Width, Height, new Color32(7, 11, 15, 255));
        Fill(0, 0, Width, 38, new Color32(31, 36, 40, 255));
        var white = new Color32(231, 235, 236, 255); var muted = new Color32(141, 152, 158, 255); var yellow = new Color32(224, 193, 73, 255);
        Text("PORSCHE", 20, 8, 17, 22, white); Text(Page == 0 ? "CAR" : "STATUS", 375, 8, 16, 22, white);
        if (Page == 0)
        {
            Text("SPEED", 28, 61, 15, 21, muted); Text(speed + " KM/H", 28, 88, 25, 36, white);
            Text("ENGINE", 28, 158, 15, 21, muted); Text(rpm + " RPM", 28, 185, 22, 31, white);
            Text("GEAR", 366, 61, 15, 21, muted); Text(gear, 402, 103, 34, 48, yellow);
        }
        else
        {
            Text("ENGINE", 28, 65, 18, 25, muted); Text((status & 1) != 0 ? "ON" : "OFF", 375, 65, 18, 25, white);
            Text("LIGHTS", 28, 120, 18, 25, muted); Text((status & 2) != 0 ? "ON" : "OFF", 375, 120, 18, 25, white);
            Text("HIGH BEAM", 28, 175, 18, 25, muted); Text((status & 4) != 0 ? "ON" : "OFF", 375, 175, 18, 25, white);
        }
        screen.SetPixels32(pixels); screen.Apply(false, false);
    }
    private void Fill(int x0, int y0, int x1, int y1, Color32 color)
    {
        for (int y = Mathf.Max(0, y0); y < Mathf.Min(Height, y1); y++)
            for (int x = Mathf.Max(0, x0); x < Mathf.Min(Width, x1); x++) pixels[y * Width + x] = color;
    }
    private void Text(string value, int x, int y, int width, int height, Color32 color)
    {
        for (int n = 0; n < value.Length; n++)
        {
            int glyph = Characters.IndexOf(value[n]); if (glyph < 0) continue;
            for (int dy = 0; dy < height; dy++) for (int dx = 0; dx < width; dx++)
            {
                int xx = x + n * width + dx, yy = y + dy;
                if ((uint)xx >= Width || (uint)yy >= Height) continue;
                int sx = dx * GlyphWidth / width, sy = dy * GlyphHeight / height;
                Color32 mask = glyphs[(GlyphHeight - 1 - sy) * glyphAtlasWidth + glyph * GlyphWidth + sx];
                if (mask.a == 0) continue;
                int index = yy * Width + xx;
                pixels[index] = Color32.Lerp(pixels[index], color, mask.a / 255f);
            }
        }
    }
    private void OnDestroy()
    {
        if (display != null && original != null) display.sharedMaterial = original;
        if (runtimeMaterial != null) Destroy(runtimeMaterial);
        if (screen != null) Destroy(screen);
    }
}
