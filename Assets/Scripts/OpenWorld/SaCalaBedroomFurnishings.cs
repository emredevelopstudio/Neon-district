using System;
using UnityEngine;

// CC0 visual upgrades; the original furniture and its collision remain intact
// and visible whenever a model cannot be loaded or lacks valid geometry.
[DisallowMultipleComponent]
public sealed class SaCalaBedroomFurnishings : MonoBehaviour
{
    private void Start()
    {
        GameObject bed = Resources.Load<GameObject>("SaCalaBedroom/king_bed");
        if (bed != null && Place(bed, "Sa Cala detailed bed", new Vector3(-7f, .05f, 40.3f),
                                 new Vector3(2.02f, 1.50f, 2.28f), 180f))
        {
            foreach (Transform child in transform)
            {
                switch (child.name)
                {
                    case "Bedroom bed frame":
                    case "Bedroom mattress":
                    case "Bedroom headboard":
                    case "Bedroom pillow":
                    case "Bed linen duvet":
                    case "Bed folded throw":
                    case "Bedroom cushion":
                        HideVisual(child);
                        break;
                }
            }
        }
        else Debug.LogWarning("Sa Cala bed unavailable; retaining existing furniture.");

        GameObject plant = Resources.Load<GameObject>("SaCalaRoomDetails/potted_plant_02/potted_plant_02_1k");
        if (plant == null) return;
        foreach (float x in new[] { -10.5f, 10.5f })
        {
            if (!Place(plant, "Sa Cala detailed living plant", new Vector3(x, .05f, 29.3f),
                       new Vector3(.78f, 1.7f, .78f), 0f)) continue;
            foreach (Transform child in transform)
            {
                if (child.name != "Planter" && child.name != "Planter stem" && child.name != "Planter foliage") continue;
                if (Mathf.Abs(child.localPosition.x - x) > .65f || Mathf.Abs(child.localPosition.z - 29.3f) > .1f) continue;
                HideVisual(child);
            }
        }
    }

    private static void HideVisual(Transform original)
    {
        foreach (Renderer renderer in original.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
    }

    private bool Place(GameObject source, string label, Vector3 floor, Vector3 targetSize, float yaw)
    {
        GameObject instance = null;
        try
        {
            instance = Instantiate(source, transform);
            instance.name = label;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("No renderers");
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            if (!Valid(bounds.size.x) || !Valid(bounds.size.y) || !Valid(bounds.size.z))
                throw new InvalidOperationException("Invalid model bounds");
            Vector3 scale = instance.transform.localScale;
            bool swapped = Mathf.Abs(Vector3.Dot(transform.right, Vector3.forward)) > .7f;
            scale.x *= targetSize.x / (swapped ? bounds.size.z : bounds.size.x);
            scale.y *= targetSize.y / bounds.size.y;
            scale.z *= targetSize.z / (swapped ? bounds.size.x : bounds.size.z);
            instance.transform.localScale = scale;
            bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            Vector3 target = transform.TransformPoint(floor);
            instance.transform.position += new Vector3(target.x - bounds.center.x,
                                                       target.y - bounds.min.y,
                                                       target.z - bounds.center.z);
            return true;
        }
        catch (Exception error)
        {
            if (instance != null) Destroy(instance);
            Debug.LogWarning("Sa Cala furniture replacement skipped: " + error.Message);
            return false;
        }
    }

    private static bool Valid(float value)
    {
        return value > .001f && !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
