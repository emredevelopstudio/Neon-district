#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class NeonStairSafetyPhysicsCheck
{
    public static void Run()
    {
        GameObject instance = null;
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/VillaFirstStair/Staircase.prefab");
            if (prefab == null) throw new Exception("stair prefab missing");
            instance = UnityEngine.Object.Instantiate(prefab);
            Physics.SyncTransforms();
            var guards = instance.transform.Find("Stair fall protection");
            if (guards == null || guards.GetComponentsInChildren<BoxCollider>().Length != 5) throw new Exception("guards missing");
            foreach (float z in new[] {18.5f, 20.5f, 22.5f})
            {
                float lowerY = (z - 17.72f) * (3.64f / 6.16f) + .7f;
                float upperY = 3.64f + (23.88f-z) * (3.64f / 6.16f) + .7f;
                foreach (var x in new[] { 3.97f, 5.63f })
                    if (!Physics.Raycast(new Vector3(4.8f, lowerY, z), new Vector3(x-4.8f,0,0), 1f)) throw new Exception("lower side unprotected");
                foreach (var x in new[] { 7.02f, 8.88f })
                    if (!Physics.Raycast(new Vector3(7.95f, upperY, z), new Vector3(x-7.95f,0,0), 1.1f)) throw new Exception("upper side unprotected");
            }
            Debug.Log("VILLA STAIR SAFETY PHYSICS PASS: both flight sides and landing guards present");
            UnityEngine.Object.DestroyImmediate(instance);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { if (instance != null) UnityEngine.Object.DestroyImmediate(instance); Debug.LogError("VILLA STAIR SAFETY PHYSICS FAIL: " + e); EditorApplication.Exit(1); }
    }
}
#endif
