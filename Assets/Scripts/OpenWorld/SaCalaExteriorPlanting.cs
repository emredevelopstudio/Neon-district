using System.Collections.Generic;
using UnityEngine;

// Visual-only replacement of primitive planting at the entrance and surrounding
// beds. Existing colliders and all of the villa's portals remain intact.
[DisallowMultipleComponent]
public sealed class SaCalaExteriorPlanting : MonoBehaviour
{
    private const string PlantResource = "SaCalaRoomDetails/potted_plant_04/potted_plant_04_1k";

    private void Start()
    {
        GameObject source = Resources.Load<GameObject>(PlantResource);
        if (source == null) return; // Retain the original planting if unavailable.

        var planters = new List<Transform>();
        var oldPlanting = new List<Transform>();
        var gardenPlanting = new List<Transform>();
        foreach (Transform child in transform)
        {
            if (child.name == "Villa planter") planters.Add(child);
            else if (child.name == "Villa clipped planting") oldPlanting.Add(child);
            else if (child.name == "Villa garden planting") gardenPlanting.Add(child);
        }

        Physics.SyncTransforms();
        foreach (Transform planter in planters)
        {
            Collider planterCollider = planter.GetComponent<Collider>();
            if (planterCollider == null || !planterCollider.enabled) continue;
            Bounds planterBounds = planterCollider.bounds;
            var originals = new List<Renderer>();
            foreach (Transform old in oldPlanting)
            {
                if (Mathf.Abs(old.position.x - planterBounds.center.x) > planterBounds.extents.x ||
                    Mathf.Abs(old.position.z - planterBounds.center.z) > planterBounds.extents.z) continue;
                Renderer r = old.GetComponent<Renderer>();
                if (r != null) originals.Add(r);
            }
            if (originals.Count == 0) continue;

            var replacements = new List<GameObject>();
            bool ready = true;
            foreach (float offset in new[] { -.48f, .48f })
            {
                Vector3 basePosition = new Vector3(planterBounds.center.x, planterBounds.max.y,
                                                   planterBounds.center.z + offset);
                GameObject detail = CreatePlant(source, basePosition, offset < 0f ? 20f : 150f);
                if (detail == null) { ready = false; break; }
                replacements.Add(detail);
            }
            if (!ready)
            {
                foreach (GameObject replacement in replacements) Destroy(replacement);
                continue;
            }
            foreach (Renderer original in originals) original.enabled = false;
        }
        // Replace the low-poly spheres only after a detailed existing CC0
        // foliage model was successfully built; no new colliders are added.
        foreach (Transform old in gardenPlanting)
        {
            Renderer original = old.GetComponent<Renderer>();
            if (original == null || !original.enabled) continue;
            Vector3 basePosition = new Vector3(old.position.x, .05f, old.position.z);
            GameObject detail = CreatePlant(source, basePosition, old.position.x * 17f);
            if (detail != null) original.enabled = false;
        }
    }

    private GameObject CreatePlant(GameObject source, Vector3 basePosition, float yaw)
    {
        GameObject detail = Instantiate(source, transform);
        detail.name = "Villa entrance detailed planting";
        detail.transform.position = Vector3.zero;
        detail.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        foreach (Collider item in detail.GetComponentsInChildren<Collider>(true)) item.enabled = false;

        // Only the foliage is used: its imported pot and ground are hidden inside
        // neither a second pot nor the original white planter.
        Renderer[] all = detail.GetComponentsInChildren<Renderer>(true);
        var foliage = new List<Renderer>();
        foreach (Renderer item in all)
        {
            bool isFoliage = item.name.ToLowerInvariant().Contains("potted_plant_04_plant");
            item.enabled = isFoliage;
            if (isFoliage) foliage.Add(item);
        }
        if (foliage.Count == 0)
        {
            Debug.LogWarning("Villa foliage mesh not found; available: " +
                string.Join(", ", System.Array.ConvertAll(all, item => item.name)));
            Destroy(detail);
            return null;
        }
        Bounds bounds = foliage[0].bounds;
        foreach (Renderer item in foliage) bounds.Encapsulate(item.bounds);
        if (bounds.size.x < .001f || bounds.size.y < .001f || bounds.size.z < .001f)
        { Destroy(detail); return null; }
        float scale = Mathf.Min(1.05f / bounds.size.y,
                                Mathf.Min(.78f / bounds.size.x, .78f / bounds.size.z));
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
        { Destroy(detail); return null; }
        detail.transform.localScale *= scale;
        bounds = foliage[0].bounds;
        foreach (Renderer item in foliage) bounds.Encapsulate(item.bounds);
        detail.transform.position += new Vector3(basePosition.x - bounds.center.x,
                                                 basePosition.y - bounds.min.y,
                                                 basePosition.z - bounds.center.z);
        return detail;
    }
}
