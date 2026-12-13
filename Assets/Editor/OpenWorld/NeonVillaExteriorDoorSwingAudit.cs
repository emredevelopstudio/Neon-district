#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Discrete geometry diagnosis only. Uses the existing exterior door collider
// and scene colliders at hypothetical poses; never rotates the live door or
// moves the existing player/car. PlayerPrefs and saves are isolated by the
// project's existing Playmode test guard.
[InitializeOnLoad]
public static class NeonVillaExteriorDoorSwingAudit
{
    private const string Flag = "NeonVillaExteriorDoorSwingAudit.Running";
    static NeonVillaExteriorDoorSwingAudit() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA EXTERIOR DOOR SWING AUDIT NOT STARTED: " + error);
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
            new GameObject("TEMP exterior door swing diagnostic").AddComponent<NeonVillaExteriorDoorSwingAuditRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }

    public static void Finish(bool success) { NeonPhase5AIsolatedPrefs.Complete(Flag, success); }
}

public sealed class NeonVillaExteriorDoorSwingAuditRunner : MonoBehaviour
{
    private const float MinimumPenetration = .0001f;

    private sealed class Hit
    {
        internal float FirstAngle;
        internal float LastAngle;
        internal float GreatestDepth;
    }

    private IEnumerator Start()
    {
        // Exterior builds its actual hierarchy after one frame. Temporary
        // render-only primitive colliders are destroyed at frame end.
        yield return null;
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("PlayerPrefs/save isolation missing.");
            Diagnose();
            Debug.Log("VILLA DOOR SWING AUDIT COMPLETED: sampled geometry diagnosis only; conflicts and unknowns above are not a safe-opening or gameplay approval.");
            NeonVillaExteriorDoorSwingAudit.Finish(true);
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA DOOR SWING AUDIT ERROR: " + error);
            NeonVillaExteriorDoorSwingAudit.Finish(false);
        }
    }

    private static void Diagnose()
    {
        var hingeObject = GameObject.Find("Villa front exterior door hinge");
        var leafObject = GameObject.Find("Villa front door");
        var exterior = FindFirstObjectByType<NeonVillaExterior>();
        if (hingeObject == null || leafObject == null || exterior == null)
            throw new InvalidOperationException("Actual exterior door or facade was not initialized.");
        Transform hinge = hingeObject.transform;
        Transform leaf = leafObject.transform;
        Collider leafCollider = leaf.GetComponent<Collider>();
        if (leafCollider == null || !leafCollider.enabled || !leaf.IsChildOf(hinge))
            throw new InvalidOperationException("The real, active door leaf collider is unavailable.");
        Physics.SyncTransforms();
        Vector3 oldHingePosition = hinge.position;
        Quaternion oldHingeRotation = hinge.rotation;
        Vector3 oldLeafPosition = leaf.position;
        Quaternion oldLeafRotation = leaf.rotation;

        float outerZ = GetPedestrianConstant("OuterZ");
        float outerExitX = GetPedestrianConstant("OuterExitX");
        var rayOrigin = new Vector3(outerExitX, 4f, outerZ);
        if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit floor, 8f,
                             Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            floor.collider == null || floor.collider.attachedRigidbody != null || floor.normal.y < .85f)
            throw new InvalidOperationException("The existing exterior target's actual walkable floor ray failed.");
        Vector3 target = new Vector3(rayOrigin.x, floor.point.y + .06f, outerZ);
        Debug.Log("VILLA DOOR SWING ACTUALS: hinge=" + hinge.position.ToString("F3") +
                  ", leaf=" + leaf.position.ToString("F3") + ", collider=" + leafCollider.GetType().Name +
                  ", closed bounds=" + leafCollider.bounds.size.ToString("F3") +
                  ", existing exit target=" + target.ToString("F3") +
                  ", floor=" + floor.collider.name + " at " + floor.point.ToString("F3") + ".");

        // Both probes exist only in this isolated test and sit far outside the
        // scene; ComputePenetration receives the actual target hypothetically.
        var physicalProbe = new GameObject("TEMP physical pedestrian capsule");
        var safetyProbe = new GameObject("TEMP safety-check capsule");
        physicalProbe.transform.position = new Vector3(10000f, 10000f, 10000f);
        safetyProbe.transform.position = new Vector3(10010f, 10000f, 10000f);
        var physical = physicalProbe.AddComponent<CapsuleCollider>();
        physical.radius = .30f; physical.height = 1.8f; physical.center = new Vector3(0f, .9f, 0f);
        var safety = safetyProbe.AddComponent<CapsuleCollider>();
        // Exactly matches CheckCapsule target + .31/1.49 and radius .28.
        safety.radius = .28f; safety.height = 1.74f; safety.center = new Vector3(0f, .9f, 0f);
        try
        {
            Physics.SyncTransforms();
            ReportTargetOccupants(hinge, target);
            Collider[] nearby = Physics.OverlapSphere(hinge.position + Vector3.up * 1.4f, 4.5f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var candidates = new List<Collider>();
            foreach (Collider item in nearby)
            {
                if (item == null || !item.enabled || item.isTrigger || item == leafCollider ||
                    item.transform == hinge || item.transform.IsChildOf(hinge) ||
                    item == physical || item == safety) continue;
                if (!candidates.Contains(item)) candidates.Add(item);
            }
            Debug.Log("VILLA DOOR SWING CANDIDATES: " + candidates.Count +
                      " existing non-trigger colliders within 4.5 m of the hinge; self/hinge and probes excluded.");
            SampleDirection(-1, hinge, leaf, leafCollider, candidates, target, physical, safety);
            SampleDirection(1, hinge, leaf, leafCollider, candidates, target, physical, safety);
            if ((hinge.position - oldHingePosition).sqrMagnitude > 1e-8f ||
                Quaternion.Angle(hinge.rotation, oldHingeRotation) > .001f ||
                (leaf.position - oldLeafPosition).sqrMagnitude > 1e-8f ||
                Quaternion.Angle(leaf.rotation, oldLeafRotation) > .001f)
                throw new InvalidOperationException("An existing door transform changed during the diagnostic.");
            Debug.Log("VILLA DOOR SWING RESTORATION: live hinge and leaf were never transformed and retain their original poses; temporary probes will be destroyed.");
        }
        finally
        {
            Destroy(physicalProbe);
            Destroy(safetyProbe);
        }
    }

    private static float GetPedestrianConstant(string name)
    {
        FieldInfo field = typeof(NeonVillaPedestrianAccess).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
        if (field == null || !field.IsLiteral) throw new InvalidOperationException("Actual pedestrian constant missing: " + name);
        return (float)field.GetRawConstantValue();
    }

    private static void ReportTargetOccupants(Transform hinge, Vector3 target)
    {
        Collider[] hits = Physics.OverlapCapsule(target + Vector3.up * .31f, target + Vector3.up * 1.49f, .28f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        int count = 0;
        foreach (Collider item in hits)
        {
            if (item == null || !item.enabled || item.transform == hinge || item.transform.IsChildOf(hinge)) continue;
            count++;
            Debug.Log("VILLA DOOR SWING TARGET OCCUPANT: " + Describe(item));
        }
        Debug.Log("VILLA DOOR SWING TARGET CHECK: " + count +
                  " existing occupants excluding door itself; this is one sampled current scene, not future clearance.");
    }

    private static void SampleDirection(int sign, Transform hinge, Transform leaf, Collider leafCollider,
                                        List<Collider> candidates, Vector3 target,
                                        CapsuleCollider physical, CapsuleCollider safety)
    {
        var hits = new Dictionary<Collider, Hit>();
        Hit targetPhysical = null, targetSafety = null;
        Vector3 hingePosition = hinge.position;
        Quaternion hingeRotation = hinge.rotation;
        Quaternion parentRotation = hinge.parent != null ? hinge.parent.rotation : Quaternion.identity;
        Vector3 initialLeafPosition = leaf.position;
        Quaternion initialLeafRotation = leaf.rotation;
        Vector3 lastLeafPosition = initialLeafPosition;
        for (int degree = 0; degree <= 90; degree++)
        {
            float angle = sign * degree;
            Quaternion desiredHinge = parentRotation * Quaternion.Euler(0f, angle, 0f);
            Quaternion delta = desiredHinge * Quaternion.Inverse(hingeRotation);
            Vector3 candidatePosition = hingePosition + delta * (initialLeafPosition - hingePosition);
            Quaternion candidateRotation = delta * initialLeafRotation;
            lastLeafPosition = candidatePosition;
            foreach (Collider item in candidates)
            {
                if (item == null || !item.enabled) continue;
                if (Physics.ComputePenetration(leafCollider, candidatePosition, candidateRotation,
                    item, item.transform.position, item.transform.rotation, out _, out float depth) && depth > MinimumPenetration)
                    Register(hits, item, angle, depth);
            }
            if (Physics.ComputePenetration(leafCollider, candidatePosition, candidateRotation,
                physical, target, Quaternion.identity, out _, out float physicalDepth) && physicalDepth > MinimumPenetration)
                Register(ref targetPhysical, angle, physicalDepth);
            if (Physics.ComputePenetration(leafCollider, candidatePosition, candidateRotation,
                safety, target, Quaternion.identity, out _, out float safetyDepth) && safetyDepth > MinimumPenetration)
                Register(ref targetSafety, angle, safetyDepth);
        }
        string side = lastLeafPosition.x > hingePosition.x ? "+X/outside side" : "-X/interior side";
        Debug.Log("VILLA DOOR SWING DIRECTION " + (sign > 0 ? "+Y" : "-Y") +
                  ": leaf center at 90°=" + lastLeafPosition.ToString("F3") + " (" + side + "); " +
                  hits.Count + " distinct physical world blockers over 91 one-degree samples.");
        foreach (KeyValuePair<Collider, Hit> item in hits)
            Debug.Log("VILLA DOOR SWING BLOCKER " + (sign > 0 ? "+Y" : "-Y") + ": " + Describe(item.Key) +
                      "; angles=" + item.Value.FirstAngle.ToString("F0") + ".." + item.Value.LastAngle.ToString("F0") +
                      "°, max penetration=" + item.Value.GreatestDepth.ToString("F3") + " m.");
        ReportProbe(sign, "physical avatar (.30 m radius / 1.8 m high)", targetPhysical);
        ReportProbe(sign, "existing transfer safety capsule (.28 m radius)", targetSafety);
    }

    private static void Register(Dictionary<Collider, Hit> hits, Collider collider, float angle, float depth)
    {
        if (!hits.TryGetValue(collider, out Hit hit))
        { hit = new Hit { FirstAngle = angle }; hits.Add(collider, hit); }
        hit.LastAngle = angle;
        hit.GreatestDepth = Mathf.Max(hit.GreatestDepth, depth);
    }

    private static void Register(ref Hit hit, float angle, float depth)
    {
        if (hit == null) hit = new Hit { FirstAngle = angle };
        hit.LastAngle = angle;
        hit.GreatestDepth = Mathf.Max(hit.GreatestDepth, depth);
    }

    private static void ReportProbe(int sign, string label, Hit hit)
    {
        string direction = sign > 0 ? "+Y" : "-Y";
        if (hit == null) Debug.Log("VILLA DOOR SWING TARGET " + direction + ": no sampled overlap with " + label + ".");
        else Debug.Log("VILLA DOOR SWING TARGET " + direction + ": overlap with " + label +
                       " at angles " + hit.FirstAngle.ToString("F0") + ".." + hit.LastAngle.ToString("F0") +
                       "°, max penetration=" + hit.GreatestDepth.ToString("F3") + " m.");
    }

    private static string Describe(Collider item)
    {
        Bounds b = item.bounds;
        return item.name + " (" + item.GetType().Name + ", " +
               (item.attachedRigidbody != null ? "dynamic" : "static") + ") center=" + b.center.ToString("F2") +
               " size=" + b.size.ToString("F2");
    }
}
#endif
