using System;
using System.Collections.Generic;
using UnityEngine;

// Replaces only the selected 3D Cars Studio F82's wheel with the extracted
// F82 wheel. Shared logo geometry is copied and filtered; the exterior badge
// in the same mesh is retained. Parked instances are not modified.
public sealed class F82SteeringWheelReplacement : MonoBehaviour
{
    private const string ResourcePath = "F82Cockpit/f82-m-lenkrad";
    private static readonly string[] OriginalParts =
        { "object.055", "object.056", "object.057", "object.065", "object.029" };
    private PrototypeCarController car;
    private Transform pivot;
    private Quaternion restRotation;
    private Vector3 axis;
    private float direction;
    private float angle;
    private Mesh logoCopy;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || transform.childCount == 0 || pivot != null) return;
        Transform body = transform.GetChild(0);
        var originals = new Renderer[OriginalParts.Length];
        for (int i = 0; i < OriginalParts.Length; ++i)
        {
            Transform part = FindUnique(body, OriginalParts[i]);
            originals[i] = part != null ? part.GetComponent<Renderer>() : null;
            if (originals[i] == null) { Warn("original wheel parts missing or ambiguous"); return; }
        }
        Transform logoPart = FindUnique(body, "object.035");
        MeshFilter logo = logoPart != null ? logoPart.GetComponent<MeshFilter>() : null;
        if (logo == null || logo.sharedMesh == null || !logo.sharedMesh.isReadable)
        { Warn("shared logo mesh is not readable"); return; }
        Bounds rimBounds = LocalBounds(body, originals[0]);
        if (rimBounds.size.x < .25f || rimBounds.size.x > .55f ||
            rimBounds.size.y < .2f || rimBounds.size.y > .5f || rimBounds.size.z > .3f)
        { Warn("unexpected original wheel dimensions"); return; }

        // The source mesh combines two disconnected BMW badges. Remove only
        // triangles close to the steering wheel and require both groups to be
        // nonempty before replacing anything.
        Vector3[] vertices = logo.sharedMesh.vertices;
        var triangles = new List<int[]>();
        Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        int removed = 0, retained = 0;
        float radius = rimBounds.size.x * .22f;
        for (int s = 0; s < logo.sharedMesh.subMeshCount; s++)
        {
            if (logo.sharedMesh.GetTopology(s) != MeshTopology.Triangles) { Warn("unexpected logo topology"); return; }
            int[] indices = logo.sharedMesh.GetTriangles(s);
            var keep = new List<int>(indices.Length);
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                Vector3 a = body.InverseTransformPoint(logo.transform.TransformPoint(vertices[indices[i]]));
                Vector3 b = body.InverseTransformPoint(logo.transform.TransformPoint(vertices[indices[i + 1]]));
                Vector3 c = body.InverseTransformPoint(logo.transform.TransformPoint(vertices[indices[i + 2]]));
                if ((a - rimBounds.center).sqrMagnitude < radius * radius &&
                    (b - rimBounds.center).sqrMagnitude < radius * radius &&
                    (c - rimBounds.center).sqrMagnitude < radius * radius)
                {
                    min = Vector3.Min(min, Vector3.Min(a, Vector3.Min(b, c)));
                    max = Vector3.Max(max, Vector3.Max(a, Vector3.Max(b, c)));
                    removed++;
                }
                else { keep.Add(indices[i]); keep.Add(indices[i + 1]); keep.Add(indices[i + 2]); retained++; }
            }
            triangles.Add(keep.ToArray());
        }
        if (removed < 100 || retained < 100 || (max - min).x > rimBounds.size.x * .3f)
        { Warn("cannot isolate interior badge safely"); return; }
        Vector3 oldLogoCentre = (min + max) * .5f;
        GameObject asset = Resources.Load<GameObject>(ResourcePath);
        if (asset == null) { Warn("replacement asset missing"); return; }
        GameObject donor = Instantiate(asset, body, false);
        donor.name = "F82 original M steering wheel";
        Transform ringPart = FindUnique(donor.transform, "ARm4_steer_carbon_ARm4_common_black.003_0");
        Transform badgePart = FindUnique(donor.transform, "ARm4_steer_carbon_ARm4_common_bmw_logo_0");
        Transform assembly = FindUnique(donor.transform, "ARm4_steer_carbon");
        Renderer ring = ringPart != null ? ringPart.GetComponent<Renderer>() : null;
        Renderer badge = badgePart != null ? badgePart.GetComponent<Renderer>() : null;
        if (ring == null || badge == null || assembly == null)
        { Destroy(donor); Warn("replacement hierarchy differs from expected"); return; }
        Bounds donorRim = LocalBounds(body, ring);
        float scale = rimBounds.size.x / donorRim.size.x;
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale < .7f || scale > 1.4f)
        { Destroy(donor); Warn("replacement wheel size mismatch"); return; }
        donor.transform.localScale *= scale;
        Bounds donorBadge = LocalBounds(body, badge);
        donor.transform.localPosition += oldLogoCentre - donorBadge.center;

        Vector3 shaftWorld = assembly.TransformDirection(Vector3.up).normalized;
        float turnSign = Vector3.Dot(Vector3.Cross(shaftWorld, transform.up), transform.right);
        if (Mathf.Abs(turnSign) < .5f)
        { Destroy(donor); Warn("replacement wheel axis mismatch"); return; }
        // Prepare all changes before hiding original meshes.
        logoCopy = Instantiate(logo.sharedMesh);
        logoCopy.name = "F82 badges without steering wheel logo";
        for (int s = 0; s < triangles.Count; s++) logoCopy.SetTriangles(triangles[s], s, false);
        logo.sharedMesh = logoCopy;
        foreach (Renderer original in originals) original.enabled = false;
        pivot = new GameObject("F82 steering wheel pivot").transform;
        pivot.SetParent(body, false);
        pivot.localPosition = oldLogoCentre;
        restRotation = pivot.localRotation;
        axis = pivot.InverseTransformDirection(shaftWorld).normalized;
        direction = Mathf.Sign(turnSign);
        donor.transform.SetParent(pivot, true);
        car = controller;
        Debug.Log("F82 steering wheel connected; preserved exterior badge, removed " + removed + " interior logo triangles");
    }

    private void LateUpdate()
    {
        if (pivot == null || car == null) return;
        angle = Mathf.Lerp(angle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
        pivot.localRotation = restRotation * Quaternion.AngleAxis(angle * direction, axis);
    }

    private static Transform FindUnique(Transform root, string name)
    {
        Transform match = null;
        foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
        {
            if (part.name != name) continue;
            if (match != null) return null;
            match = part;
        }
        return match;
    }

    private static Bounds LocalBounds(Transform root, Renderer part)
    {
        Bounds bounds = part.localBounds;
        Vector3 first = root.InverseTransformPoint(part.transform.TransformPoint(bounds.min));
        Bounds result = new Bounds(first, Vector3.zero);
        for (int corner = 1; corner < 8; corner++)
        {
            Vector3 p = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f,
                (corner & 4) == 0 ? -1f : 1f));
            result.Encapsulate(root.InverseTransformPoint(part.transform.TransformPoint(p)));
        }
        return result;
    }

    private static void Warn(string message) { Debug.LogWarning("F82 steering wheel replacement skipped: " + message); }
    private void OnDestroy() { if (logoCopy != null) Destroy(logoCopy); }
}
