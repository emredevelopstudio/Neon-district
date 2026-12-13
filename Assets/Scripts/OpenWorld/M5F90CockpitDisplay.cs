using System;
using UnityEngine;

// Original 2020 M8 central display, fitted inside the imported dashboard.
// It shows live game telemetry and lighting state rather than simulated media.
public sealed class M5F90CockpitDisplay : MonoBehaviour
{
    private const int Width = 512, Height = 256;
    private static readonly Color32 Back = new Color32(7, 12, 19, 255);
    private static readonly Color32 Panel = new Color32(19, 27, 37, 255);
    private static readonly Color32 White = new Color32(226, 235, 242, 255);
    private static readonly Color32 Muted = new Color32(147, 164, 178, 255);
    private static readonly Color32 Blue = new Color32(65, 153, 218, 255);
    private PrototypeCarController car;
    private NeonVehicleLightingSystem lighting;
    private Texture2D texture;
    private Material material;
    private Mesh mesh;
    private float nextUpdate;
    private readonly Color32[] pixels = new Color32[Width * Height];
    private int lastSpeed = -1, lastRpm = -1, lastPage = -1, lastStatus = -1;
    private string lastGear;
    public int Page { get; private set; }
    public bool Ready => texture != null && mesh != null;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || texture != null) return;
        car = controller;
        lighting = controller.GetComponent<NeonVehicleLightingSystem>();
        var template = Resources.Load<Material>("NeonVillaCityWindow");
        var shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;
        texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false) {
            name = "M5 F90 iDrive live screen", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        material = template != null ? new Material(template) : new Material(shader);
        material.name = "M5 F90 iDrive live display";
        material.mainTexture = texture;
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0);
        if (material.HasProperty("_EmissionMap")) material.SetTexture("_EmissionMap", texture);
        if (material.HasProperty("_EmissionColor")) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", Color.white * .8f); }
        // The authored display has six vertices and its own material. Reuse
        // that exact sloped surface, correcting only its exported UV range.
        MeshFilter display = null;
        foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            if (filter.name.Contains("_073_hpdisplay2_001_")) { display = filter; break; }
        var renderer = display != null ? display.GetComponent<MeshRenderer>() : null;
        if (renderer == null || display.sharedMesh == null || !display.sharedMesh.isReadable) return;
        mesh = Instantiate(display.sharedMesh); mesh.name = "M5 F90 original iDrive display";
        var uv = mesh.uv;
        float minU = float.PositiveInfinity, minV = float.PositiveInfinity, maxU = float.NegativeInfinity, maxV = float.NegativeInfinity;
        foreach (var point in uv) { minU = Mathf.Min(minU, point.x); maxU = Mathf.Max(maxU, point.x); minV = Mathf.Min(minV, point.y); maxV = Mathf.Max(maxV, point.y); }
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(Mathf.InverseLerp(minU, maxU, uv[i].x), Mathf.InverseLerp(minV, maxV, uv[i].y));
        mesh.uv = uv; display.sharedMesh = mesh; renderer.sharedMaterial = material;
        Render();
    }

    public void SetPage(int page)
    {
        Page = Mathf.Clamp(page, 0, 1);
        lastPage = -1;
        if (Ready) Render();
    }

    private void LateUpdate()
    {
        if (!Ready || car == null || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + .2f; Render();
    }
    private void Render()
    {
        if (car == null || texture == null) return;
        if (lighting == null) lighting = car.GetComponent<NeonVehicleLightingSystem>();
        int speed = Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh), 0, 999);
        int rpm = Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm / 100f) * 100, 0, 9999);
        string gear = car.GearLabel ?? "N";
        bool head = lighting != null && lighting.HeadlightsOn;
        bool high = lighting != null && lighting.HighBeamOn;
        bool hazard = lighting != null && lighting.HazardOn;
        bool brake = lighting != null && lighting.BrakeLightsOn;
        int status = (head ? 1 : 0) | (high ? 2 : 0) | (hazard ? 4 : 0) |
            (brake ? 8 : 0) | (car.EngineRunning ? 16 : 0);
        if (speed == lastSpeed && rpm == lastRpm && gear == lastGear && Page == lastPage && status == lastStatus) return;
        lastSpeed = speed; lastRpm = rpm; lastGear = gear; lastPage = Page; lastStatus = status;
        var px = pixels;
        for (int i = 0; i < px.Length; i++) px[i] = Back;
        if (car.EngineRunning)
        {
            Rect(px, 0, 0, Width, 28, new Color32(21, 30, 42, 255));
            Text(px, "BMW M5", 14, 8, 2, White); Text(px, "IDRIVE", 407, 9, 2, Muted);
            Rect(px, 0, 28, Width, 3, Blue);
            Rect(px, 0, 31, 96, Height - 31, new Color32(12, 19, 28, 255));
            Text(px, "CAR", 11, 51, 2, Page == 0 ? White : Muted);
            Text(px, "STATUS", 11, 102, 2, Page == 1 ? White : Muted);
            Rect(px, 0, Page == 0 ? 43 : 94, 4, 32, Blue);
            if (Page == 0)
            {
                Text(px, "FAHRDATEN", 113, 43, 2, White);
                Rect(px, 111, 69, 121, 123, Panel); Rect(px, 238, 69, 129, 123, Panel); Rect(px, 373, 69, 124, 123, Panel);
                Text(px, "TEMPO", 122, 80, 2, Muted); Text(px, speed.ToString(), 122, 111, 5, White); Text(px, "KMH", 122, 163, 2, Muted);
                Text(px, "DREHZAHL", 249, 80, 2, Muted); Text(px, rpm.ToString(), 249, 115, 3, White); Text(px, "RPM", 249, 163, 2, Muted);
                Text(px, "GANG", 385, 80, 2, Muted); Text(px, gear, 385, 110, 5, White);
                Rect(px, 113, 211, 385, 4, new Color32(32,45,55,255)); Rect(px, 113, 211, Mathf.RoundToInt(385f * Mathf.Clamp01(rpm / Mathf.Max(1f,car.MaxEngineRpm))), 4, Blue);
                Text(px, "M PERFORMANCE", 113, 229, 2, Muted);
            }
            else
            {
                Text(px, "FAHRZEUGSTATUS", 113, 43, 2, White);
                Status(px, 79, "ABBLENDLICHT", head); Status(px, 114, "FERNLICHT", high);
                Status(px, 149, "WARNBLINKER", hazard); Status(px, 184, "BREMSE", brake);
            }
        }
        texture.SetPixels32(px); texture.Apply(false, false);
    }
    private static void Status(Color32[] p, int y, string label, bool on)
    {
        Rect(p, 111, y - 6, 386, 28, Panel); Text(p, label, 122, y, 2, White); Text(p, on ? "AN" : "AUS", 431, y, 2, on ? Blue : Muted);
    }
    private static void Rect(Color32[] p, int x, int y, int w, int h, Color32 color)
    {
        for (int yy = Mathf.Max(0,y); yy < Mathf.Min(Height,y+h); yy++)
            for (int xx = Mathf.Max(0,x); xx < Mathf.Min(Width,x+w); xx++) p[(Height-1-yy)*Width+xx] = color;
    }
    private static void Text(Color32[] p, string text, int x, int y, int scale, Color32 color)
    {
        foreach (char c in text)
        {
            string bitmap = Glyph(c);
            for (int row = 0; row < 7; row++) for (int col = 0; col < 5; col++)
                if (bitmap[row*5+col] == '1') Rect(p, x + col*scale, y + row*scale, scale, scale, color);
            x += 6*scale;
        }
    }
    private static string Glyph(char c)
    {
        switch (c)
        {
            case '0': return "01110100011001110101110011000101110"; case '1': return "00100011000010000100001000010001110";
            case '2': return "01110100010000100010001000100011111"; case '3': return "11110000010000101110000010000111110";
            case '4': return "00010001100101010010111110001000010"; case '5': return "11111100001111000001000011000101110";
            case '6': return "00110010001000011110100011000101110"; case '7': return "11111000010001000100010000100001000";
            case '8': return "01110100011000101110100011000101110"; case '9': return "01110100011000101111000010001001100";
            case 'A': return "01110100011000111111100011000110001"; case 'B': return "11110100011000111110100011000111110";
            case 'C': return "01111100001000010000100001000001111"; case 'D': return "11110100011000110001100011000111110";
            case 'E': return "11111100001000011110100001000011111"; case 'F': return "11111100001000011110100001000010000";
            case 'G': return "01111100001000010111100011000101111"; case 'H': return "10001100011000111111100011000110001";
            case 'I': return "11111001000010000100001000010011111"; case 'K': return "10001100101010011000101001001010001";
            case 'L': return "10000100001000010000100001000011111"; case 'M': return "10001110111010110101100011000110001";
            case 'N': return "10001110011010110011100011000110001"; case 'O': return "01110100011000110001100011000101110";
            case 'P': return "11110100011000111110100001000010000"; case 'R': return "11110100011000111110101001001010001";
            case 'S': return "01111100001000001110000010000111110"; case 'T': return "11111001000010000100001000010000100";
            case 'U': return "10001100011000110001100011000101110"; case 'V': return "10001100011000110001100010101000100";
            case 'W': return "10001100011000110101101011101110001"; case 'Z': return "11111000010001000100010001000011111";
            default: return "00000000000000000000000000000000000";
        }
    }
    private void OnDestroy() { if (texture != null) Destroy(texture); if (material != null) Destroy(material); if (mesh != null) Destroy(mesh); }
}
