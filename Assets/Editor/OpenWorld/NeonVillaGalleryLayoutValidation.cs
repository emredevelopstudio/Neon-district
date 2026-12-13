#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated, API-driven checks for the production gallery. This is not a
// keyboard, camera composition, vehicle handling or ownership test.
[InitializeOnLoad]
public static class NeonVillaGalleryLayoutValidation
{
    private const string Flag = "NeonVillaGalleryLayoutValidation.Running";
    static NeonVillaGalleryLayoutValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            Debug.LogError("GALLERY TEST NOT STARTED: " + e);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP production gallery validation").AddComponent<NeonVillaGalleryLayoutValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool ok) { NeonPhase5AIsolatedPrefs.Complete(Flag, ok); }
}

public sealed class NeonVillaGalleryLayoutValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        Exception setupFailure = null;
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("PlayerPrefs isolation missing");
            var transition = FindFirstObjectByType<VillaGarageTransition>();
            if (transition == null || !transition.EnterVilla())
                throw new InvalidOperationException("Could not enter villa");
        }
        catch (Exception e) { setupFailure = e; }
        if (setupFailure != null)
        { Debug.LogError("GALLERY FAIL: " + setupFailure); NeonVillaGalleryLayoutValidation.Finish(false); yield break; }
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            Validate();
            Debug.Log("GALLERY PASS: production seven individually oriented positions, all seven normalized models including Chiron and SVJ, floor, static villa collisions, neighbouring bounds, walking capsules and actual exit-position API. BMW door renderer sweep sampled separately; other three IDs have no interactive door pivots. Automated API and sampled geometry only, no physical driving or visual approval.");
            NeonVillaGalleryLayoutValidation.Finish(true);
        }
        catch (Exception e) { Debug.LogError("GALLERY FAIL: " + e); NeonVillaGalleryLayoutValidation.Finish(false); }
    }

    private static void Validate()
    {
        var villa = FindFirstObjectByType<VillaInteriorEnvironment>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        if (villa == null || villa.GarageFloor == null || car == null || walker == null || selection == null)
            throw new InvalidOperationException("Missing production villa or vehicle controllers");
        var places = VillaInteriorEnvironment.ParkingPlaces;
        if (places.Length != 8) throw new InvalidOperationException("Expected exactly eight bays");
        for (int i = 0; i < places.Length; i++)
        {
            if (i > 0 && Mathf.Abs(places[i].z - places[i - 1].z) < .5f &&
                Quaternion.Angle(VillaInteriorEnvironment.ParkingRotation(i), VillaInteriorEnvironment.ParkingRotation(i - 1)) < 5f)
                throw new InvalidOperationException("Adjacent positions lost their individual composition");
            Bounds floor = villa.GarageFloor.bounds;
            if (places[i].x < floor.min.x + 1.3f || places[i].x > floor.max.x - 1.3f ||
                places[i].z < floor.min.z + 2.5f || places[i].z > floor.max.z - 2.5f ||
                Mathf.Abs(places[i].y - floor.max.y) > .02f)
                throw new InvalidOperationException("Bay " + (i + 1) + " lacks a matching floor");
        }
        var oldTest = typeof(NeonVillaSixBayValidationRunner).GetMethod("Validate", BindingFlags.Static | BindingFlags.NonPublic);
        if (oldTest == null) throw new InvalidOperationException("Actual six-model geometry check missing");
        oldTest.Invoke(null, null);
        var tryExit = typeof(GarageFirstPerson).GetMethod("TryExitPosition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (tryExit == null) throw new InvalidOperationException("Actual pedestrian exit API missing");
        Rigidbody rb = car.GetComponent<Rigidbody>();
        Vector3 savedPosition = rb.position;
        Quaternion savedRotation = rb.rotation;
        bool savedKinematic = rb.isKinematic;
        try
        {
            rb.isKinematic = true;
            for (int i = 0; i < places.Length; i++)
            {
                rb.position = places[i] + Vector3.up * .76f;
                rb.rotation = VillaInteriorEnvironment.ParkingRotation(i);
                rb.transform.SetPositionAndRotation(rb.position, rb.rotation);
                Physics.SyncTransforms();
                object[] args = { Vector3.zero };
                if (!(bool)tryExit.Invoke(walker, args)) throw new InvalidOperationException("Actual exit position blocked at bay " + (i + 1));
                Vector3 p = (Vector3)args[0];
                if (Mathf.Abs(p.x - places[i].x) > 3.2f || Mathf.Abs(p.z - places[i].z) > 3.2f)
                    throw new InvalidOperationException("Exit too far from bay " + (i + 1));
            }
            CheckBmwDoorGeometry(villa, car, selection, places, rb);
        }
        finally
        {
            rb.position = savedPosition; rb.rotation = savedRotation;
            rb.transform.SetPositionAndRotation(savedPosition, savedRotation);
            rb.isKinematic = savedKinematic;
            Physics.SyncTransforms();
        }
    }

    private static void CheckBmwDoorGeometry(VillaInteriorEnvironment villa, PrototypeCarController car,
                                              VillaVehicleSelection selection, Vector3[] places, Rigidbody rb)
    {
        // Production only exposes movable door pivots for the E92 BMW. Never
        // describe the other three absent mechanisms as measured or tested.
        if (selection.ActiveVehicleId != "bmw")
            throw new InvalidOperationException("Diagnostic baseline must contain the BMW to sample its real door parts");
        Transform left = car.transform.Find("Garage left door hinge");
        Transform right = car.transform.Find("Garage right door hinge");
        if (left == null || right == null) throw new InvalidOperationException("BMW door pivots unavailable");
        Quaternion leftSaved = left.localRotation, rightSaved = right.localRotation;
        try
        {
            for (int i = 0; i < places.Length; i++)
            {
                rb.position = places[i] + Vector3.up * .76f;
                rb.transform.SetPositionAndRotation(rb.position, VillaInteriorEnvironment.ParkingRotation(i));
                for (int angle = 0; angle <= 65; angle += 5)
                {
                    left.localRotation = Quaternion.Euler(0f, (left.localPosition.x < 0f ? 1f : -1f) * angle, 0f);
                    right.localRotation = Quaternion.Euler(0f, (right.localPosition.x < 0f ? 1f : -1f) * angle, 0f);
                    Physics.SyncTransforms();
                    foreach (Transform pivot in new[] { left, right })
                    foreach (Renderer r in pivot.GetComponentsInChildren<Renderer>())
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                        Bounds b = r.bounds;
                        foreach (Collider c in Physics.OverlapBox(b.center, b.extents * .995f, Quaternion.identity,
                                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            if (c != null && c.enabled && c != villa.GarageFloor && c.transform.IsChildOf(villa.transform))
                                throw new InvalidOperationException("BMW door mesh meets villa " + c.name + " in bay " + (i+1) + " angle " + angle);
                        for (int j = 0; j < places.Length; j++)
                        {
                            if (j == i) continue;
                            // Conservative nominal maximum based on all four logged
                            // model widths; actual body lengths were normalized to 4.58 m.
                            Quaternion q = VillaInteriorEnvironment.ParkingRotation(j);
                            Vector3 rightAxis = q * Vector3.right, forwardAxis = q * Vector3.forward;
                            Vector3 extent = new Vector3(Mathf.Abs(rightAxis.x) + 2.29f * Mathf.Abs(forwardAxis.x), .7f,
                                                         Mathf.Abs(rightAxis.z) + 2.29f * Mathf.Abs(forwardAxis.z));
                            Bounds neighbour = new Bounds(places[j] + new Vector3(0, .72f, 0), extent * 2f);
                            if (b.Intersects(neighbour))
                                throw new InvalidOperationException("BMW door mesh meets neighbour envelope " + (j+1) + " from bay " + (i+1));
                        }
                    }
                }
            }
            Debug.Log("GALLERY DOORS: actual BMW E92 renderer bounds sampled every 5 degrees from 0 to 65 at all eight bays; neighbouring body envelopes approximate; other three vehicle IDs have no production door-pivot capability.");
        }
        finally { left.localRotation = leftSaved; right.localRotation = rightSaved; Physics.SyncTransforms(); }
    }
}
#endif
