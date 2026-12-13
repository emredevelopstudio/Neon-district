#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
public static class NeonRidgeNatureInspect
{
    public static void Run()
    {
        foreach (string path in new[] { "NeonRidgeNature/pine_sapling_small/pine_sapling_small_LOD1", "NeonRidgeNature/pine_sapling_small/pine_sapling_small_LOD2", "NeonRidgeNature/tree_small_02/tree_small_02_LOD1", "NeonRidgeNature/tree_small_02/tree_small_02_LOD2" })
        {
            var asset = Resources.Load<GameObject>(path);
            Debug.Log("RIDGE ASSET " + path + " root=" + (asset != null ? asset.name : "NULL"));
            if (asset == null) continue;
            foreach (Transform node in asset.GetComponentsInChildren<Transform>(true))
            {
                var renderer = node.GetComponent<Renderer>(); var filter = node.GetComponent<MeshFilter>();
                Debug.Log("RIDGE NODE name=" + node.name + " render=" + (renderer != null) + " verts=" + (filter != null && filter.sharedMesh != null ? filter.sharedMesh.vertexCount : 0));
            }
        }
        EditorApplication.Exit(0);
    }
}
#endif
