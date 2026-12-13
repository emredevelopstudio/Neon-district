using UnityEngine;

// Optional visual upgrades using the project's existing CC0 Poly Haven assets.
// The original planter and kitchen counter colliders remain authoritative.
[DisallowMultipleComponent]
public sealed class SaCalaTerraceDetails : MonoBehaviour
{
    private const string ResourceRoot = "SaCalaRoomDetails/";

    private void Start()
    {
        // Replace primitive foliage and planter visually only after successful
        // import of the detailed plant. The existing collider is preserved.
        if (Place("potted_plant_04/potted_plant_04_1k", "Terrace detailed plant",
                  new Vector3(14.2f, .04f, 31.15f), 1.30f, .78f))
        {
            foreach (Transform child in transform)
            {
                if (child.name != "Terrace planter" && child.name != "Terrace planter foliage") continue;
                foreach (Renderer item in child.GetComponentsInChildren<Renderer>(true)) item.enabled = false;
            }
        }

        // The vase sits on the existing worktop, away from sink and cooktop.
        Place("ceramic_vase_01/ceramic_vase_01_1k", "Kitchen ceramic vase",
              new Vector3(10.85f, 1.22f, 23.85f), .28f, .22f);
    }

    private bool Place(string resource, string label, Vector3 localBase, float height, float footprint)
    {
        GameObject source = Resources.Load<GameObject>(ResourceRoot + resource);
        if (source == null) { Debug.LogWarning("Villa terrace detail unavailable: " + resource); return false; }
        GameObject model = Instantiate(source, transform);
        model.name = label;
        model.transform.localPosition = Vector3.zero;
        foreach (Collider item in model.GetComponentsInChildren<Collider>(true)) item.enabled = false;
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Destroy(model); return false; }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer item in renderers) bounds.Encapsulate(item.bounds);
        if (bounds.size.x < .001f || bounds.size.y < .001f || bounds.size.z < .001f)
        { Destroy(model); return false; }
        float factor = Mathf.Min(height / bounds.size.y,
                                 Mathf.Min(footprint / bounds.size.x, footprint / bounds.size.z));
        if (float.IsNaN(factor) || float.IsInfinity(factor) || factor <= 0f)
        { Destroy(model); return false; }
        model.transform.localScale *= factor;
        bounds = renderers[0].bounds;
        foreach (Renderer item in renderers) bounds.Encapsulate(item.bounds);
        Vector3 target = transform.TransformPoint(localBase);
        model.transform.position += new Vector3(target.x - bounds.center.x,
                                                target.y - bounds.min.y,
                                                target.z - bounds.center.z);
        return true;
    }
}
