#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Read-only scene audit. This checks serialized objects, not runtime operation.
public static class NeonSceneAudit
{
    [MenuItem("Neon District/Open World/Szene auf Referenzen pruefen")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var errors = new List<string>();
        int objects = 0, components = 0, missingScripts = 0, missingReferences = 0;
        var cars = new List<PrototypeCarController>();
        var cameras = new List<PrototypeFollowCamera>();
        var streamers = new List<NeonWorldStreamer>();
        GameObject garage = null, road = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            GameObject go = t.gameObject;
            objects++;
            int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            missingScripts += missing;
            if (missing > 0) errors.Add("Missing script(s): " + Path(t));
            if (go.name == "Garage floor") garage = go;
            if (go.name == "Original workshop road") road = go;
            foreach (Component component in go.GetComponents<Component>())
            {
                if (component == null) continue; // Counted via GameObjectUtility above.
                components++;
                if (component is PrototypeCarController car) cars.Add(car);
                if (component is PrototypeFollowCamera camera) cameras.Add(camera);
                if (component is NeonWorldStreamer streamer) streamers.Add(streamer);
                // A null reference is often intentional. A nonzero instance ID
                // with no resolved object identifies a broken serialized reference.
                var serialized = new SerializedObject(component);
                var property = serialized.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference &&
                        property.objectReferenceValue == null && !property.objectReferenceEntityIdValue.Equals(default(EntityId)))
                    {
                        missingReferences++;
                        errors.Add("Unresolved reference: " + Path(t) + " / " + component.GetType().Name + " / " + property.propertyPath);
                    }
                }
            }
        }
        Require(cars.Count == 1, "Expected exactly one PrototypeCarController, found " + cars.Count, errors);
        Require(cameras.Count == 1, "Expected exactly one follow camera, found " + cameras.Count, errors);
        Require(streamers.Count == 1, "Expected exactly one world streamer, found " + streamers.Count, errors);
        if (cars.Count == 1)
        {
            PrototypeCarController car = cars[0];
            Require(car.GetComponent<Rigidbody>() != null, "Car Rigidbody missing", errors);
            Require(car.GetComponent<PrototypeDrivingHUD>() != null, "Driving HUD missing", errors);
            var trial = car.GetComponent<PrototypeTimeTrial>();
            Require(trial != null, "Time trial missing", errors);
            Require(trial != null && trial.gateMaterial != null, "Time trial gate material missing", errors);
            Require(car.wheels != null && car.wheels.Length == 4, "Four vehicle wheel entries required", errors);
            if (car.wheels != null)
                for (int i = 0; i < car.wheels.Length; i++)
                    Require(car.wheels[i] != null && car.wheels[i].collider != null && car.wheels[i].collider.enabled,
                        "Wheel collider missing or disabled at index " + i, errors);
            if (cameras.Count == 1)
                Require(cameras[0].target == car.transform && cameras[0].GetComponent<Camera>() != null,
                    "Follow camera or car target missing", errors);
            if (streamers.Count == 1)
                Require(streamers[0].player == car.transform && streamers[0].roadMaterial != null && streamers[0].markingMaterial != null,
                    "Streamer player or materials missing", errors);
        }
        Require(garage != null && garage.activeInHierarchy && garage.GetComponent<Collider>() != null,
            "Active garage floor and collider required", errors);
        Require(road != null && road.activeInHierarchy && road.GetComponent<Collider>() != null,
            "Active original workshop road and collider required", errors);
        Debug.Log("NEON SCENE AUDIT: " + (errors.Count == 0 ? "PASS" : "FAIL") + "; objects=" + objects +
            "; components=" + components + "; missing scripts=" + missingScripts + "; unresolved references=" + missingReferences +
            "; errors=" + errors.Count);
        int reportCount = Math.Min(errors.Count, 50);
        for (int i = 0; i < reportCount; i++) Debug.LogError("NEON SCENE AUDIT: " + errors[i]);
        if (errors.Count > reportCount) Debug.LogError("NEON SCENE AUDIT: " + (errors.Count - reportCount) + " more errors omitted");
        if (errors.Count > 0) throw new InvalidOperationException("Scene audit failed; see Unity log");
    }

    private static void Require(bool condition, string message, List<string> errors)
    {
        if (!condition) errors.Add(message);
    }

    private static string Path(Transform t)
    {
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }
}
#endif


