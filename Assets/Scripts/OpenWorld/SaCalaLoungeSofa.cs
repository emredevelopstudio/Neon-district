using System;
using UnityEngine;

// Visual replacement only. The original sofa and its colliders remain the
// fallback if either half of the detailed lounge sofa cannot be instantiated.
[DisallowMultipleComponent]
public sealed class SaCalaLoungeSofa : MonoBehaviour
{
    private Material upholstery;

    private void Start()
    {
        GameObject source = Resources.Load<GameObject>("SaCalaLounge/sa_cala_sofa");
        if (source == null)
        {
            Debug.LogWarning("Sa Cala detailed sofa unavailable; keeping original sofa.");
            return;
        }

        GameObject first = null;
        GameObject second = null;
        try
        {
            // The original seat spans x -9.7 to -4.7 and z 26.2 to 27.8.
            // Two equal sections occupy that existing footprint and do not
            // change any collider, seat interaction or pedestrian route.
            first = Place(source, new Vector3(-8.45f, .05f, 27f));
            second = Place(source, new Vector3(-5.95f, .05f, 27f));
            if (first == null || second == null) throw new InvalidOperationException("Incomplete sofa model");
            SetUpholstery(first);
            SetUpholstery(second);

            foreach (Transform child in transform)
            {
                string name = child.name;
                if (name != "Sofa base" && name != "Sofa back" && name != "Sofa arm" &&
                    name != "Lounge seat cushion" && name != "Lounge back cushion") continue;
                foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = false;
            }
        }
        catch (Exception error)
        {
            if (first != null) Destroy(first);
            if (second != null) Destroy(second);
            Debug.LogWarning("Sa Cala sofa replacement skipped: " + error.Message);
        }
    }

    private GameObject Place(GameObject source, Vector3 floor)
    {
        GameObject instance = Instantiate(source, transform);
        instance.name = "Sa Cala detailed sofa section";
        instance.transform.localPosition = Vector3.zero;
        // The source faces +Z; this lounge faces the table towards -Z.
        instance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Destroy(instance); return null; }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        if (!FinitePositive(bounds.size.x) || !FinitePositive(bounds.size.y) || !FinitePositive(bounds.size.z))
        { Destroy(instance); return null; }
        Vector3 scale = instance.transform.localScale;
        // World AABB axes swap when the physically anchored house is rotated.
        bool swapped = Mathf.Abs(Vector3.Dot(transform.right, Vector3.forward)) > .7f;
        scale.x *= 2.45f / (swapped ? bounds.size.z : bounds.size.x);
        scale.y *= 1.20f / bounds.size.y;
        scale.z *= 1.45f / (swapped ? bounds.size.x : bounds.size.z);
        instance.transform.localScale = scale;
        bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        Vector3 target = transform.TransformPoint(floor);
        instance.transform.position += new Vector3(target.x - bounds.center.x,
                                                   target.y - bounds.min.y,
                                                   target.z - bounds.center.z);
        return instance;
    }

    private static bool FinitePositive(float value)
    {
        return value > .001f && !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private void SetUpholstery(GameObject instance)
    {
        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material original = materials[i];
                if (original == null || original.name.IndexOf("fabricBlue", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (upholstery == null)
                {
                    upholstery = new Material(original) { name = "Sa Cala ivory sofa fabric" };
                    Color ivory = new Color(.85f, .83f, .77f, 1f);
                    upholstery.color = ivory;
                    if (upholstery.HasProperty("_BaseColor")) upholstery.SetColor("_BaseColor", ivory);
                }
                materials[i] = upholstery;
            }
            renderer.sharedMaterials = materials;
        }
    }

    private void OnDestroy()
    {
        if (upholstery != null) Destroy(upholstery);
    }
}
