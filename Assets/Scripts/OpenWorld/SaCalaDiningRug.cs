using UnityEngine;

// The Sa Cala reference pairs a muted-grey rug with a pale tabletop and dark
// supports. These finishes preserve the existing floor and furniture colliders.
[DisallowMultipleComponent]
public sealed class SaCalaDiningRug : MonoBehaviour
{
    private Texture2D weave;
    private Material finish;
    private Renderer rug;
    private Material previous;
    private Material tableFinish;
    private Material previousTable;
    private Renderer table;

    private void Start()
    {
        Transform part = transform.Find("Dining rug");
        rug = part != null ? part.GetComponent<Renderer>() : null;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (rug == null || shader == null) return;

        weave = new Texture2D(128, 128, TextureFormat.RGB24, true) { name = "Dining rug weave" };
        weave.wrapMode = TextureWrapMode.Repeat;
        weave.filterMode = FilterMode.Trilinear;
        var pixels = new Color32[128 * 128];
        for (int y = 0; y < 128; y++)
        for (int x = 0; x < 128; x++)
        {
            // Fine interlacing and restrained tonal variation avoid a plain slab.
            float weaveLine = ((x + y) % 3 == 0) ? .025f : 0f;
            float fleck = Mathf.PerlinNoise(x * .21f, y * .21f) * .055f;
            byte value = (byte)Mathf.RoundToInt(Mathf.Clamp01(.88f + weaveLine + fleck) * 255f);
            pixels[y * 128 + x] = new Color32(value, value, value, 255);
        }
        weave.SetPixels32(pixels);
        weave.Apply(true, true);
        finish = new Material(shader) { name = "Sa Cala dining rug", color = new Color(.52f, .52f, .50f) };
        if (finish.HasProperty("_BaseColor")) finish.SetColor("_BaseColor", new Color(.52f, .52f, .50f));
        if (finish.HasProperty("_Smoothness")) finish.SetFloat("_Smoothness", .12f);
        finish.mainTexture = weave;
        previous = rug.sharedMaterial;
        rug.sharedMaterial = finish;

        Transform tabletop = transform.Find("Dining tabletop");
        table = tabletop != null ? tabletop.GetComponent<Renderer>() : null;
        if (table != null)
        {
            previousTable = table.sharedMaterial;
            tableFinish = new Material(shader) { name = "Sa Cala pale dining surface", color = new Color(.86f, .84f, .79f) };
            if (tableFinish.HasProperty("_BaseColor")) tableFinish.SetColor("_BaseColor", new Color(.86f, .84f, .79f));
            if (tableFinish.HasProperty("_Smoothness")) tableFinish.SetFloat("_Smoothness", .36f);
            table.sharedMaterial = tableFinish;
        }
    }

    private void OnDestroy()
    {
        if (rug != null && rug.sharedMaterial == finish) rug.sharedMaterial = previous;
        if (table != null && table.sharedMaterial == tableFinish) table.sharedMaterial = previousTable;
        if (tableFinish != null) Destroy(tableFinish);
        if (finish != null) Destroy(finish);
        if (weave != null) Destroy(weave);
    }
}
