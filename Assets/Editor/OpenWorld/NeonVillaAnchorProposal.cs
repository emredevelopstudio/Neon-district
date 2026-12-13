#if UNITY_EDITOR
using System;
using UnityEngine;

// PROPOSAL ONLY: this editor-only rigid mapping is not an approved building
// placement and must not drive live geometry, movement, state, or saves.
// InteriorLocal coordinates are relative to the villa interior root. Existing
// InteriorWorld coordinates include VillaInteriorEnvironment.Level. Exterior
// points are in the actual world; ProposedWorld points are only predictions.
internal static class NeonVillaAnchorProposal
{
    internal static readonly Vector3 ProposedOrigin = new Vector3(-26f, -.005f, 2f);
    internal static readonly Quaternion ProposedRotation = Quaternion.Euler(0f, -90f, 0f);
    private static readonly Quaternion InverseRotation = Quaternion.Inverse(ProposedRotation);

    internal struct OrientedBox
    {
        internal Vector3 Center;
        internal Vector3 HalfExtents;
        internal Quaternion Rotation;

        internal OrientedBox(Vector3 center, Vector3 halfExtents, Quaternion rotation)
        {
            RequireFinite(center, "center");
            RequireFinite(halfExtents, "halfExtents");
            if (halfExtents.x <= 0f || halfExtents.y <= 0f || halfExtents.z <= 0f)
                throw new ArgumentOutOfRangeException("halfExtents");
            Center = center;
            HalfExtents = halfExtents;
            Rotation = Normalize(rotation);
        }
    }

    internal static Vector3 InteriorWorldToLocal(Vector3 point)
    {
        RequireFinite(point, "point");
        return point - new Vector3(0f, VillaInteriorEnvironment.Level, 0f);
    }

    internal static Vector3 LocalToInteriorWorld(Vector3 point)
    {
        RequireFinite(point, "point");
        return point + new Vector3(0f, VillaInteriorEnvironment.Level, 0f);
    }

    internal static Vector3 LocalToProposedWorld(Vector3 point)
    {
        RequireFinite(point, "point");
        return ProposedOrigin + ProposedRotation * point;
    }

    internal static Vector3 ProposedWorldToLocal(Vector3 point)
    {
        RequireFinite(point, "point");
        return InverseRotation * (point - ProposedOrigin);
    }

    internal static Vector3 LocalDirectionToProposed(Vector3 direction)
    {
        RequireFinite(direction, "direction");
        return ProposedRotation * direction;
    }

    internal static Vector3 ProposedDirectionToLocal(Vector3 direction)
    {
        RequireFinite(direction, "direction");
        return InverseRotation * direction;
    }

    internal static Quaternion LocalRotationToProposed(Quaternion rotation)
    {
        return Normalize(ProposedRotation * Normalize(rotation));
    }

    internal static Quaternion ProposedRotationToLocal(Quaternion rotation)
    {
        return Normalize(InverseRotation * Normalize(rotation));
    }

    internal static OrientedBox LocalBoxToProposed(OrientedBox box)
    {
        // Half-extents remain in box-local axes, not world-aligned AABB axes.
        return new OrientedBox(LocalToProposedWorld(box.Center), box.HalfExtents,
            LocalRotationToProposed(box.Rotation));
    }

    internal static OrientedBox ProposedBoxToLocal(OrientedBox box)
    {
        return new OrientedBox(ProposedWorldToLocal(box.Center), box.HalfExtents,
            ProposedRotationToLocal(box.Rotation));
    }

    private static Quaternion Normalize(Quaternion rotation)
    {
        if (!Finite(rotation.x) || !Finite(rotation.y) || !Finite(rotation.z) || !Finite(rotation.w))
            throw new ArgumentException("Rotation must be finite.", "rotation");
        float norm = rotation.x * rotation.x + rotation.y * rotation.y +
                     rotation.z * rotation.z + rotation.w * rotation.w;
        if (!Finite(norm) || norm < 1e-12f)
            throw new ArgumentException("Rotation must be nonzero and finite.", "rotation");
        float inverse = 1f / Mathf.Sqrt(norm);
        return new Quaternion(rotation.x * inverse, rotation.y * inverse,
                              rotation.z * inverse, rotation.w * inverse);
    }

    private static void RequireFinite(Vector3 value, string name)
    {
        if (!Finite(value.x) || !Finite(value.y) || !Finite(value.z))
            throw new ArgumentException("Vector must be finite.", name);
    }

    private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
}
#endif
