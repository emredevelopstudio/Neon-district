using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class BmwM3E46WheelVisuals : MonoBehaviour
{
    private const string WheelPrefix = "bmw_e46m3_05_lod0_wheel_rim_";
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<NeonWheelVisualPose> poses = new List<NeonWheelVisualPose>(4);

    internal void Configure(PrototypeCarController car)
    {
        if (car.wheels == null || car.wheels.Length != 4) return;
        var colliders = new WheelCollider[4];
        foreach (var wheel in car.wheels)
        {
            if (wheel?.collider == null) return;
            int side = transform.InverseTransformPoint(wheel.collider.transform.position).x < 0f ? 0 : 1;
            colliders[(wheel.steering ? 0 : 2) + side] = wheel.collider;
        }
        if (Array.Exists(colliders, collider => collider == null)) return;

        var steering = new Transform[4];
        var rolling = new Transform[4];
        var hubs = new Vector3?[4];
        var parts = GetComponentsInChildren<MeshRenderer>();
        for (int i = 0; i < colliders.Length; i++)
        {
            steering[i] = new GameObject("E46 steering pivot " + i).transform;
            steering[i].SetParent(transform, false);
            steering[i].position = colliders[i].transform.TransformPoint(colliders[i].center);
            rolling[i] = new GameObject("E46 rolling pivot " + i).transform;
            rolling[i].SetParent(steering[i], false);
        }

        // On this export each rim, tyre and trim mesh contains both sides of one axle.
        foreach (var part in parts)
        {
            if (!part.name.StartsWith(WheelPrefix, StringComparison.Ordinal)) continue;
            int axle = part.name.StartsWith(WheelPrefix + "001_", StringComparison.Ordinal) ? 2 : 0;
            SplitAxleMesh(part, axle, rolling, hubs);
        }
        if (Array.Exists(hubs, hub => !hub.HasValue))
            Debug.LogWarning("BMW M3 E46 wheel rig is missing a tyre mesh.", this);

        foreach (var part in parts)
        {
            bool rotor = part.name.StartsWith("bmw_e46m3_05_rotor", StringComparison.Ordinal);
            if (!rotor && !part.name.StartsWith("bmw_e46m3_05_caliper", StringComparison.Ordinal)) continue;
            Vector3 center = transform.InverseTransformPoint(part.bounds.center);
            int corner = (center.z > 0f ? 0 : 2) + (center.x < 0f ? 0 : 1);
            part.transform.SetParent(rotor ? rolling[corner] : steering[corner], true);
        }

        for (int i = 0; i < colliders.Length; i++)
        {
            if (!hubs[i].HasValue) continue;
            poses.Add(new NeonWheelVisualPose(colliders[i], steering[i], rolling[i],
                alignToCollider: true, preparedAxis: Vector3.right,
                preparedCentre: steering[i].InverseTransformPoint(hubs[i].Value)));
        }
    }

    private void SplitAxleMesh(MeshRenderer part, int axle, Transform[] rolling, Vector3?[] hubs)
    {
        var filter = part.GetComponent<MeshFilter>();
        var source = filter != null ? filter.sharedMesh : null;
        if (source == null || !source.isReadable || source.subMeshCount != 1) return;

        var vertices = source.vertices;
        var indices = source.GetTriangles(0);
        var sides = new[] { new List<int>(), new List<int>() };
        Matrix4x4 toCar = transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
        for (int i = 0; i < indices.Length; i += 3)
        {
            Vector3 center = (vertices[indices[i]] + vertices[indices[i + 1]] + vertices[indices[i + 2]]) / 3f;
            int side = toCar.MultiplyPoint3x4(center).x < 0f ? 0 : 1;
            sides[side].Add(indices[i]);
            sides[side].Add(indices[i + 1]);
            sides[side].Add(indices[i + 2]);
        }
        if (sides[0].Count == 0 || sides[1].Count == 0) return;

        bool tyre = part.name.EndsWith("_tire_0", StringComparison.Ordinal);
        for (int side = 0; side < sides.Length; side++)
        {
            var mesh = Instantiate(source);
            mesh.SetTriangles(sides[side], 0, false);
            // The unused vertices of the other wheel still exist in the copy.
            Bounds bounds = new Bounds(vertices[sides[side][0]], Vector3.zero);
            foreach (int index in sides[side]) bounds.Encapsulate(vertices[index]);
            mesh.bounds = bounds;
            meshes.Add(mesh);

            int corner = axle + side;
            var piece = Instantiate(part.gameObject, part.transform.parent, false);
            piece.name = part.name + " " + corner;
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            piece.transform.SetParent(rolling[corner], true);
            if (tyre) hubs[corner] = part.transform.TransformPoint(bounds.center);
        }
        part.enabled = false;
    }

    private void LateUpdate()
    {
        foreach (var pose in poses) pose.Update();
    }

    private void OnDestroy()
    {
        foreach (var mesh in meshes)
        {
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
