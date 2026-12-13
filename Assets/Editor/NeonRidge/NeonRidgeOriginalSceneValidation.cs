#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonRidgeOriginalSceneValidation
{
    public static void Run()
    {
        try
        {
            var scene=EditorSceneManager.OpenScene(NeonOpenWorldEditor.Original,OpenSceneMode.Single);
            var car=UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
            if(!scene.IsValid()||!scene.isLoaded||car==null||car.wheels==null||car.wheels.Length!=4)throw new Exception("scene or four wheels missing");
            foreach(var wheel in car.wheels) if(wheel==null||wheel.collider==null)throw new Exception("wheel collider missing");
            if(car.GetComponent<NeonRidgeSession>()!=null)throw new Exception("race session embedded in original scene");
            Debug.Log("NEON RIDGE ORIGINAL SCENE PASS scene opens with vehicle and four wheel colliders; no race component embedded");
        }
        catch(Exception e){Debug.LogError("NEON RIDGE ORIGINAL SCENE FAIL "+e);EditorApplication.Exit(1);return;}
        EditorApplication.Exit(0);
    }
}
#endif
