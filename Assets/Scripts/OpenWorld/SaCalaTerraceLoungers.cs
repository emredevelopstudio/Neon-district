using System;
using UnityEngine;

// The detailed lounger is visual-only. Existing box colliders and routes remain
// authoritative, and the original chairs stay visible if the model is unavailable.
[DisallowMultipleComponent]
public sealed class SaCalaTerraceLoungers : MonoBehaviour
{
    private const string ResourcePath = "SaCalaTerraceFurniture/sun_lounger";
    private static readonly float[] PositionsZ = { 21.65f, 24.05f };

    private void Start()
    {
        GameObject source = Resources.Load<GameObject>(ResourcePath);
        if (source == null) return;
        var instances = new GameObject[PositionsZ.Length];
        try
        {
            for (int i = 0; i < PositionsZ.Length; i++)
            {
                instances[i] = CreateLounger(source, PositionsZ[i]);
                if (instances[i] == null) throw new InvalidOperationException("Invalid lounger model");
            }
            foreach (Transform child in transform)
            {
                if (child.name != "Pool lounger frame" && child.name != "Pool lounger cushion" &&
                    child.name != "Pool lounger raised back" && child.name != "Pool lounger leg") continue;
                foreach (Renderer item in child.GetComponentsInChildren<Renderer>(true)) item.enabled = false;
            }
        }
        catch (Exception error)
        {
            foreach (GameObject item in instances) if (item != null) Destroy(item);
            Debug.LogWarning("Sa Cala loungers: retaining original furniture (" + error.Message + ")");
        }
    }

    private GameObject CreateLounger(GameObject source, float z)
    {
        GameObject result = Instantiate(source, transform);
        result.name = "Sa Cala detailed pool lounger";
        result.transform.localPosition = Vector3.zero;
        // The backrest of the original furniture is at the negative-Z end.
        result.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        foreach (Collider item in result.GetComponentsInChildren<Collider>(true)) item.enabled = false;
        Renderer[] renderers = result.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Destroy(result); return null; }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer item in renderers) bounds.Encapsulate(item.bounds);
        if (!Valid(bounds.size.x) || !Valid(bounds.size.y) || !Valid(bounds.size.z))
        { Destroy(result); return null; }
        // Stay within the footprint of the pre-existing .92 x 1.95m obstacle.
        bool swapped = Mathf.Abs(Vector3.Dot(transform.right, Vector3.forward)) > .7f;
        result.transform.localScale = Vector3.Scale(result.transform.localScale,
            new Vector3(.86f / (swapped ? bounds.size.z : bounds.size.x), .85f / bounds.size.y,
                        1.90f / (swapped ? bounds.size.x : bounds.size.z)));
        bounds = renderers[0].bounds;
        foreach (Renderer item in renderers) bounds.Encapsulate(item.bounds);
        Vector3 target = transform.TransformPoint(new Vector3(14.65f, .05f, z));
        result.transform.position += new Vector3(target.x - bounds.center.x,
                                                  target.y - bounds.min.y,
                                                  target.z - bounds.center.z);
        return result;
    }

    private static bool Valid(float size)
    {
        return size > .001f && !float.IsNaN(size) && !float.IsInfinity(size);
    }
}
