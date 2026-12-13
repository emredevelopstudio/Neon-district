using UnityEngine;

// Optional Poly Haven furniture for the villa. The original furniture and its
// colliders remain available if a resource is absent or cannot be rendered.
[DisallowMultipleComponent]
public sealed class SaCalaFurniture : MonoBehaviour
{
    private const string Root = "SaCalaFurniture/";
    private Material diningFinish;

    private void Start()
    {
        // Keep the table's existing physical colliders, including on failure.
        // Hide its original visual parts only after the replacement was built.
        if (Place("modern_coffee_table_01/modern_coffee_table_01_1k", "Villa detailed coffee table",
                  new Vector3(-7.2f, .06f, 24.5f), new Vector2(2.0f, 1.0f), Quaternion.Euler(0f, 90f, 0f), .47f))
        {
            foreach (Transform child in transform)
            {
                if (child.name != "Coffee table" && child.name != "Coffee table leg" &&
                    child.name != "Coffee table book" && child.name != "Coffee table decorative bowl") continue;
                foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            }
        }
        // The CC0 source chair is brown; a shared pale material gives it the
        // light Ibiza finish. If the shader/model is missing, keep the old seats.
        Shader diningShader = Shader.Find("Universal Render Pipeline/Lit");
        if (diningShader == null) diningShader = Shader.Find("Standard");
        if (diningShader != null)
        {
            diningFinish = new Material(diningShader) { name = "Villa ivory dining upholstery", color = new Color(.88f, .86f, .81f) };
            if (diningFinish.HasProperty("_BaseColor")) diningFinish.SetColor("_BaseColor", new Color(.88f, .86f, .81f));
            if (diningFinish.HasProperty("_Smoothness")) diningFinish.SetFloat("_Smoothness", .25f);
            foreach (float x in new[] { 5f, 6.5f, 8f })
                foreach (float z in new[] { 23.95f, 27.05f })
                {
                    bool south = z < 25.5f;
                    if (!Place("dining_chair_02/dining_chair_02_1k", "Villa detailed dining chair",
                               new Vector3(x, .06f, z), new Vector2(.70f, .70f),
                               Quaternion.Euler(0f, south ? 0f : 180f, 0f), 1f, diningFinish)) continue;
                    foreach (Transform child in transform)
                    {
                        bool seat = child.name == "Dining chair seat" && Mathf.Abs(child.localPosition.z - z) < .01f;
                        bool back = child.name == "Dining chair back" && Mathf.Abs(child.localPosition.z - (z + (south ? -.32f : .32f))) < .01f;
                        if (Mathf.Abs(child.localPosition.x - x) > .01f || (!seat && !back)) continue;
                        foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                    }
                }
        }
        // Models are visual only; reserve their footprint against existing
        // geometry before placing them and leave the central corridor open.
        if (IsClear(new Vector3(-8.4f, .55f, 20.7f), new Vector3(.8f, .45f, .8f)))
            Place("modern_arm_chair_01/modern_arm_chair_01_1k", "Villa detailed lounge chair",
                  new Vector3(-8.4f, .06f, 20.7f), new Vector2(1.15f, 1.15f), Quaternion.Euler(0f, 180f, 0f));
        if (IsClear(new Vector3(-10.4f, .55f, 25.1f), new Vector3(.5f, .45f, .5f)))
            Place("side_table_01/side_table_01_1k", "Villa detailed side table",
                  new Vector3(-10.4f, .06f, 25.1f), new Vector2(.65f, .65f), Quaternion.identity);
    }

    private void OnDestroy() { if (diningFinish != null) Destroy(diningFinish); }

    private bool IsClear(Vector3 localCenter, Vector3 halfExtents)
    {
        Physics.SyncTransforms();
        return !Physics.CheckBox(transform.TransformPoint(localCenter), halfExtents, transform.rotation,
                                 Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private bool Place(string resource, string label, Vector3 localFloor, Vector2 footprint, Quaternion localRotation, float targetHeight = 0f, Material overrideMaterial = null)
    {
        var source = Resources.Load<GameObject>(Root + resource);
        if (source == null) { Debug.LogWarning("Villa furniture unavailable: " + resource); return false; }
        var model = Instantiate(source, transform);
        model.name = label;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = localRotation;
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        var renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Destroy(model); return false; }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        if (bounds.size.x < .001f || bounds.size.z < .001f ||
            float.IsNaN(bounds.size.x) || float.IsNaN(bounds.size.z))
        { Destroy(model); return false; }
        bool swapped = Mathf.Abs(Vector3.Dot(transform.right, Vector3.forward)) > .7f;
        float scale = Mathf.Min(footprint.x / (swapped ? bounds.size.z : bounds.size.x),
                                footprint.y / (swapped ? bounds.size.x : bounds.size.z));
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) { Destroy(model); return false; }
        model.transform.localScale *= scale;
        bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        // The original table model is oriented along Z and is unusually low.
        // Match the retained collider height while preserving its X/Z footprint.
        if (targetHeight > 0f && bounds.size.y > .001f)
        {
            Vector3 size = model.transform.localScale;
            size.y *= targetHeight / bounds.size.y;
            model.transform.localScale = size;
            bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        }
        if (overrideMaterial != null)
            foreach (Renderer renderer in renderers)
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = overrideMaterial;
                renderer.sharedMaterials = materials;
            }
        Vector3 target = transform.TransformPoint(localFloor);
        model.transform.position += new Vector3(target.x - bounds.center.x, target.y - bounds.min.y, target.z - bounds.center.z);
        return true;
    }
}
