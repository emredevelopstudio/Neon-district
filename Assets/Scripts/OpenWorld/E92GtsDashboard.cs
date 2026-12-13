using UnityEngine;

// The GTS has instrument faces in its cabin texture, including painted-on
// needles. Keep those original faces and animate replacement needles in the
// same UV locations, driven by the actual vehicle telemetry.
public sealed class E92GtsDashboard : MonoBehaviour
{
    private const int PatchSize = 120;
    private readonly Vector2Int[] centres = { new Vector2Int(97, 175), new Vector2Int(272, 175) };
    private readonly Color32[][] backgrounds = new Color32[2][];
    private readonly Color32[] pixels = new Color32[PatchSize * PatchSize];
    private PrototypeCarController car;
    private Renderer cabin;
    private Material original, material;
    private Texture2D texture, normalTexture;
    private float nextUpdate;
    public bool Ready => texture != null && material != null;
    public float DisplaySpeed { get; private set; }
    public float DisplayRpm { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null) return;
        foreach (Renderer item in GetComponentsInChildren<Renderer>(true))
        {
            string n = item.name.ToLowerInvariant();
            if (n.Contains("m_internal_engine_high_internal_0") && !n.Contains("steering wheel")) { cabin = item; break; }
        }
        TextAsset atlas = Resources.Load<TextAsset>("E92GtsCockpit/instrument_atlas");
        if (cabin == null || cabin.sharedMaterial == null || atlas == null || !cabin.sharedMaterial.HasProperty("baseColorTexture")) return;
        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false) { name = "E92 GTS live interior", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
        if (!ImageConversion.LoadImage(texture, atlas.bytes, false) || texture.width != 512 || texture.height != 1024)
        { Destroy(texture); texture = null; return; }
        Color32[] atlasPixels = texture.GetPixels32();
        for (int i = 0; i < 2; i++)
        {
            backgrounds[i] = new Color32[PatchSize * PatchSize];
            int left = centres[i].x - PatchSize / 2, bottom = centres[i].y - PatchSize / 2;
            for (int row = 0; row < PatchSize; row++)
                System.Array.Copy(atlasPixels, (bottom + row) * texture.width + left, backgrounds[i], row * PatchSize, PatchSize);
        }
        original = cabin.sharedMaterial;
        material = new Material(original) { name = "E92 GTS interior with live instruments" };
        material.SetTexture("baseColorTexture", texture);
        TextAsset normalAtlas = Resources.Load<TextAsset>("E92GtsCockpit/instrument_normal");
        if (normalAtlas != null && material.HasProperty("normalTexture"))
        {
            normalTexture = new Texture2D(2, 2, TextureFormat.RGBA32, true, true) { name = "E92 GTS interior normals", wrapMode = TextureWrapMode.Repeat };
            if (ImageConversion.LoadImage(normalTexture, normalAtlas.bytes, false)) material.SetTexture("normalTexture", normalTexture);
            else { Destroy(normalTexture); normalTexture = null; }
        }
        cabin.sharedMaterial = material;
        car = controller;
        Redraw();
    }

    private void Update()
    {
        if (!Ready || car == null || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + .08f;
        Redraw();
    }

    private void Redraw()
    {
        DisplaySpeed = Mathf.Clamp(car.SpeedKmh, 0f, 300f);
        DisplayRpm = Mathf.Clamp(car.EngineRpm, 0f, 9000f);
        DrawNeedle(0, DisplaySpeed / 300f);
        DrawNeedle(1, DisplayRpm / 9000f);
        texture.Apply(false, false);
    }

    private void DrawNeedle(int index, float value)
    {
        System.Array.Copy(backgrounds[index], pixels, pixels.Length);
        // Image UVs are vertically flipped. The printed zero is lower left,
        // with the scale sweeping clockwise over the top to lower right.
        float angle = (-135f - 270f * Mathf.Clamp01(value)) * Mathf.Deg2Rad;
        Vector2 direction = new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle));
        Vector2 centre = new Vector2(PatchSize * .5f, PatchSize * .5f);
        const float length = 46f;
        for (int y = 0; y < PatchSize; y++) for (int x = 0; x < PatchSize; x++)
        {
            Vector2 delta = new Vector2(x + .5f, y + .5f) - centre;
            float along = Vector2.Dot(delta, direction);
            if (along < 0f || along > length) continue;
            float across = Mathf.Abs(delta.x * direction.y - delta.y * direction.x);
            float width = Mathf.Lerp(1.9f, .65f, along / length);
            float alpha = Mathf.Clamp01(width + .8f - across);
            if (alpha <= 0f) continue;
            int pixel = y * PatchSize + x;
            Color32 old = pixels[pixel];
            pixels[pixel] = Color32.Lerp(old, new Color32(225, 28, 12, 255), alpha);
        }
        texture.SetPixels32(centres[index].x - PatchSize / 2, centres[index].y - PatchSize / 2, PatchSize, PatchSize, pixels);
    }

    private void OnDestroy()
    {
        if (cabin != null && cabin.sharedMaterial == material) cabin.sharedMaterial = original;
        if (material != null) Destroy(material);
        if (texture != null) Destroy(texture);
        if (normalTexture != null) Destroy(normalTexture);
    }
}
