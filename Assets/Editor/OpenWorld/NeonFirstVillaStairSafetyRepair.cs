#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class NeonFirstVillaStairSafetyRepair
{
    const string Path = "Assets/Resources/VillaFirstStair/Staircase.prefab";
    public static void Run()
    {
        var root = PrefabUtility.LoadPrefabContents(Path);
        try
        {
            if (root.transform.Find("Stair fall protection") != null)
                throw new InvalidOperationException("Stair protection already exists; preserve authored changes.");
            if (root.transform.Find("Lower step 1") == null || root.transform.Find("Upper step 22") == null || root.transform.Find("Half-turn landing") == null)
                throw new InvalidOperationException("Unexpected stair layout; refusing unsafe changes.");
            var group = new GameObject("Stair fall protection").transform;
            group.SetParent(root.transform, false);
            float angle = Mathf.Atan2(7.28f / 44f, .28f) * Mathf.Rad2Deg;
            float length = Mathf.Sqrt(6.16f * 6.16f + 3.64f * 3.64f);
            foreach (float x in new[] { 3.97f, 5.63f })
                Guard(group, "Lower flight guard", new Vector3(x, 7.28f * .25f + .50f, 20.8f), new Vector3(.08f, 1.05f, length), -angle);
            foreach (float x in new[] { 7.02f, 8.88f })
                Guard(group, "Upper flight guard", new Vector3(x, 7.28f * .75f + .50f, 20.8f), new Vector3(.08f, 1.05f, length), angle);
            Guard(group, "Landing rear guard", new Vector3(6.35f, 3.64f + .55f, 24.98f), new Vector3(4.8f, 1.1f, .08f), 0f);
            PrefabUtility.SaveAsPrefabAsset(root, Path);
            AssetDatabase.SaveAssets();
            Debug.Log("FIRST VILLA STAIR SAFETY AUTHORED: flight and landing guards");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
    static void Guard(Transform parent, string name, Vector3 position, Vector3 size, float angle)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(angle, 0, 0);
        go.AddComponent<BoxCollider>().size = size;
    }
}
#endif
