using System;
using System.Collections.Generic;
using UnityEngine;

// Connects only original, explicitly identified wheel meshes from the
// supplied 2015 NISMO GLB to the existing vehicle wheel visual system.
public sealed class NissanGtrNismoVisuals : MonoBehaviour
{
    private static readonly HashSet<string> WheelMeshes = new HashSet<string> {
        "Object_8", "Object_45", "Object_46", "Object_47", "Object_48", "Object_49",
        "Object_52", "Object_53", "Object_54", "Object_56", "Object_58", "Object_59",
        "Object_60", "Object_61", "Object_62", "Object_63", "Object_64", "Object_67"
    };
    private readonly List<Mesh> generated = new List<Mesh>();
    private readonly List<NeonWheelVisualPose> poses = new List<NeonWheelVisualPose>();
    private readonly int[] wheelTriangleIndices = new int[4];
    private PrototypeCarController car;
    private Transform steeringWheel;
    private Quaternion steeringRest;
    private float steeringAngle;
    public int BoundWheelCount => poses.Count;
    public int TriangleIndicesForWheel(int index) => index >= 0 && index < 4 ? wheelTriangleIndices[index] : 0;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4) return;
        var parts = GetComponentsInChildren<MeshRenderer>(true);
        bool marker = false;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == "Nissan_GT-R_Nismo_2015.obj.cleaner.materialmerger.gles") marker = true;
        if (!marker) return;
        var pivots = new Transform[4]; var centres = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            var collider = controller.wheels[i]?.collider;
            if (collider == null) return;
            centres[i] = controller.transform.InverseTransformPoint(collider.transform.TransformPoint(collider.center));
            var steer = new GameObject("Nismo steering pivot " + i).transform;
            steer.SetParent(transform, false); steer.position = collider.transform.TransformPoint(collider.center);
            var roll = new GameObject("Nismo rolling pivot " + i).transform; roll.SetParent(steer, false); pivots[i] = roll;
            poses.Add(new NeonWheelVisualPose(collider, steer, roll));
        }
        foreach (var renderer in parts)
        {
            if (renderer.name == "Object_6") { steeringWheel = renderer.transform; continue; }
            if (!WheelMeshes.Contains(renderer.name)) continue;
            var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            var vertices = mesh.vertices;
            var groups = new List<int>[5, mesh.subMeshCount];
            for (int w = 0; w < 5; w++) for (int s = 0; s < mesh.subMeshCount; s++) groups[w,s] = new List<int>();
            Matrix4x4 toCar = controller.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                int[] triangles = mesh.GetTriangles(s);
                for (int k = 0; k + 2 < triangles.Length; k += 3)
                {
                    Vector3 p = toCar.MultiplyPoint3x4((vertices[triangles[k]] + vertices[triangles[k+1]] + vertices[triangles[k+2]]) / 3f);
                    int best = 4; float score = float.MaxValue;
                    for (int w = 0; w < 4; w++)
                    {
                        Vector3 delta = p - centres[w];
                        if (Mathf.Abs(delta.x) > .22f || Mathf.Abs(delta.z) > .40f || Mathf.Abs(delta.y) > .40f) continue;
                        float dist = delta.sqrMagnitude; if (dist < score) { score = dist; best = w; }
                    }
                    groups[best,s].Add(triangles[k]); groups[best,s].Add(triangles[k+1]); groups[best,s].Add(triangles[k+2]);
                }
            }
            for (int w = 0; w < 5; w++)
            {
                int count = 0; for (int s = 0; s < mesh.subMeshCount; s++) count += groups[w,s].Count;
                if (count == 0) continue;
                var piece = Instantiate(mesh); piece.name = mesh.name + " Nismo piece " + w; generated.Add(piece);
                for (int s = 0; s < mesh.subMeshCount; s++) piece.SetTriangles(groups[w,s], s, false);
                if (w == 4) filter.sharedMesh = piece;
                else
                {
                    var clone = Instantiate(renderer.gameObject, renderer.transform.parent, false);
                    clone.name = renderer.name + " rotating piece " + w;
                    clone.GetComponent<MeshFilter>().sharedMesh = piece;
                    clone.transform.SetParent(pivots[w], true); wheelTriangleIndices[w] += count;
                }
            }
            int remaining = 0; for (int s = 0; s < mesh.subMeshCount; s++) remaining += groups[4,s].Count;
            if (remaining == 0) renderer.enabled = false;
        }
        if (steeringWheel != null) steeringRest = Quaternion.Inverse(transform.rotation) * steeringWheel.rotation;
        for (int i = 0; i < 4; i++) if (wheelTriangleIndices[i] == 0) Debug.LogWarning("Nismo wheel has no visual triangles: " + i);
        car = controller;
    }
    private void LateUpdate()
    {
        if (car == null) return;
        foreach (var pose in poses) pose.Update();
        if (steeringWheel == null) return;
        steeringAngle = Mathf.Lerp(steeringAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
        steeringWheel.rotation = transform.rotation * Quaternion.AngleAxis(steeringAngle, new Vector3(0f,.35f,-.94f).normalized) * steeringRest;
    }
    private void OnDestroy() { foreach (var mesh in generated) if (mesh != null) Destroy(mesh); }
}
