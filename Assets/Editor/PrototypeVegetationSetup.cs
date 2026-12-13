#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Replace the simple planter blocks with a CC0 shrub model in the new scene.
public static class PrototypeVegetationSetup
{
    public static void Apply()
    {
        const string path = "Assets/EnvironmentModels/shrub_02/shrub_02.glb";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        GameObject root = GameObject.Find("Neon District Environment");
        if (prefab == null || root == null) throw new InvalidOperationException("Shrub asset or environment unavailable.");
        var variants = new Transform[4];
        foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
            for (int i = 0; i < variants.Length; i++)
                if (t.name == "shrub_02_" + (char)('a' + i)) variants[i] = t;
        foreach (Transform t in variants)
            if (t == null) throw new InvalidOperationException("A shrub variant is missing from " + path);

        int count = 0;
        foreach (Transform old in root.GetComponentsInChildren<Transform>(true))
        {
            if (old.name != "Planter shrub") continue;
            Vector3 target = old.position;
            GameObject shrub = UnityEngine.Object.Instantiate(variants[count % variants.Length].gameObject, root.transform, false);
            shrub.name = "Realistic planter shrub " + (count + 1);
            shrub.transform.position = target;
            var renderers = shrub.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("Imported shrub contains no renderers.");
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            float width = Mathf.Max(bounds.size.x, bounds.size.z);
            if (width < 0.01f) throw new InvalidOperationException("Imported shrub has invalid bounds.");
            shrub.transform.localScale *= 1.55f / width;
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            // The top of the existing planter is 0.55m above the road.
            shrub.transform.position += new Vector3(target.x - bounds.center.x, 0.55f - bounds.min.y, target.z - bounds.center.z);
            UnityEngine.Object.DestroyImmediate(old.gameObject);
            count++;
        }
        Debug.Log("Planter shrubs placed: " + count);
    }
}
#endif
