using UnityEngine;
using UnityEngine.Rendering;

// A decorative panorama, inspired by the long artwork in the Sa Cala garage.
// It reuses the villa's procedural sea texture; it is not a view of the live world.
[DisallowMultipleComponent]
public sealed class SaCalaGaragePanorama : MonoBehaviour
{
    private GameObject artwork;
    private Material imageMaterial;
    private Material frameMaterial;

    private void Start()
    {
        Texture viewTexture = null;
        foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
        {
            if (candidate.gameObject.name != "Living window panel" || candidate.sharedMaterial == null) continue;
            viewTexture = candidate.sharedMaterial.mainTexture;
            if (viewTexture != null) break;
        }
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (viewTexture == null || shader == null) return;

        imageMaterial = new Material(shader) { name = "Sa Cala garage artwork", color = Color.white };
        imageMaterial.mainTexture = viewTexture;
        // Match the orientation of the villa's inward-facing cube panels,
        // while displaying the complete panorama rather than one window slice.
        imageMaterial.mainTextureScale = new Vector2(1f, -1f);
        imageMaterial.mainTextureOffset = new Vector2(0f, 1f);
        if (imageMaterial.HasProperty("_Smoothness")) imageMaterial.SetFloat("_Smoothness", .18f);
        frameMaterial = new Material(shader) { name = "Sa Cala garage artwork frame", color = new Color(.045f, .036f, .032f) };
        if (frameMaterial.HasProperty("_Smoothness")) frameMaterial.SetFloat("_Smoothness", .25f);

        artwork = new GameObject("Sa Cala garage panoramic artwork");
        artwork.transform.SetParent(transform, false);
        // Against the existing house-end red wall, on its garage-facing side.
        // The artwork is above the floor and outside the central passage.
        artwork.transform.localPosition = new Vector3(7.5f, 2.65f, 13.585f);
        Box("Panoramic image", Vector3.zero, new Vector3(5.65f, 1.14f, .02f), imageMaterial);
        Box("Panorama frame top", new Vector3(0f, .60f, -.012f), new Vector3(5.76f, .06f, .04f), frameMaterial);
        Box("Panorama frame bottom", new Vector3(0f, -.60f, -.012f), new Vector3(5.76f, .06f, .04f), frameMaterial);
        Box("Panorama frame left", new Vector3(-2.855f, 0f, -.012f), new Vector3(.06f, 1.14f, .04f), frameMaterial);
        Box("Panorama frame right", new Vector3(2.855f, 0f, -.012f), new Vector3(.06f, 1.14f, .04f), frameMaterial);
    }

    private void Box(string label, Vector3 position, Vector3 size, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = label;
        part.transform.SetParent(artwork.transform, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;
        Collider collider = part.GetComponent<Collider>();
        // Disable immediately: no transient obstacle during the first frame.
        collider.enabled = false;
        Destroy(collider);
        Renderer renderer = part.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
    }

    private void OnDestroy()
    {
        if (artwork != null) Destroy(artwork);
        if (imageMaterial != null) Destroy(imageMaterial);
        if (frameMaterial != null) Destroy(frameMaterial);
    }
}
