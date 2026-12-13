using System;
using UnityEngine;

// The Vorsteiner F82 combines all four original red instrument needles in
// one mesh. Animate a private mesh copy: leave the fuel and temperature
// needles alone and rotate only the speed and engine-speed needles.
public sealed class F82DashboardVisuals : MonoBehaviour
{
    private const float KmPerMile = 1.609344f;
    private const float MaxMph = 200f;
    private const float MaxRpm = 8000f;
    private static readonly Vector3 Axis = new Vector3(0f, -.16f, 1f).normalized;
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private Mesh mesh;
    private Vector3[] originalVertices, vertices;
    private Vector3[] originalNormals, normals;
    private byte[] groups;
    private Vector3 speedPivot, rpmPivot;
    private int previousMph = -1, previousRpm = -1;

    public bool Ready => mesh != null && groups != null;
    public float DisplaySpeedKmh { get; private set; }
    public float DisplayRpm { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        car = controller;
        tuning = controller != null ? controller.GetComponent<VehicleTuning>() : null;
        MeshFilter filter = null;
        foreach (MeshFilter candidate in GetComponentsInChildren<MeshFilter>(true))
        {
            if (candidate.name != "Mesh.295") continue;
            if (filter != null) { Debug.LogWarning("F82 dashboard needles are ambiguous."); return; }
            filter = candidate;
        }
        if (car == null || filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
        { Debug.LogWarning("F82 dashboard needle geometry unavailable."); return; }
        originalVertices = filter.sharedMesh.vertices;
        originalNormals = filter.sharedMesh.normals;
        if (originalVertices.Length == 0) return;
        groups = new byte[originalVertices.Length];
        int speedCount = 0, rpmCount = 0;
        for (int i = 0; i < groups.Length; i++)
        {
            float x = originalVertices[i].x;
            // Coordinates belong to this exact imported F82 mesh. The two
            // larger needles occupy disjoint X ranges; the small edge needles
            // are outside both intervals and remain untouched.
            if (x > -.46f && x < -.40f) { groups[i] = 1; speedCount++; }
            else if (x > -.34f && x < -.28f) { groups[i] = 2; rpmCount++; }
        }
        if (speedCount < 8 || rpmCount < 8)
        { groups = null; Debug.LogWarning("F82 dashboard needle groups do not match the expected mesh."); return; }
        speedPivot = FindPivot(1);
        rpmPivot = FindPivot(2);
        vertices = (Vector3[])originalVertices.Clone();
        normals = originalNormals.Length == originalVertices.Length ? (Vector3[])originalNormals.Clone() : null;
        mesh = Instantiate(filter.sharedMesh);
        mesh.name = "F82 animated instrument needles";
        mesh.MarkDynamic();
        filter.sharedMesh = mesh;
        UpdateReadings(car.SpeedKmh, car.EngineRpm);
    }

    // At rest the gauges point downwards-left. Their shared pivot is the
    // highest end of each needle, near the centre of the printed dial.
    private Vector3 FindPivot(byte group)
    {
        float highest = float.NegativeInfinity;
        for (int i = 0; i < groups.Length; i++)
            if (groups[i] == group) highest = Mathf.Max(highest, originalVertices[i].y);
        Vector3 sum = Vector3.zero;
        int count = 0;
        for (int i = 0; i < groups.Length; i++)
            if (groups[i] == group && originalVertices[i].y >= highest - .001f)
            { sum += originalVertices[i]; count++; }
        return count > 0 ? sum / count : Vector3.zero;
    }

    private void LateUpdate()
    {
        if (!Ready || car == null) return;
        float rpm = tuning != null && tuning.ShopOpen ? tuning.AudioRpm : car.EngineRpm;
        UpdateReadings(car.SpeedKmh, rpm);
    }

    // The speedometer is labelled mph; the game reports km/h. Absolute
    // speed makes the gauge work in reverse, and a stopped engine reads 0.
    public void UpdateReadings(float speedKmh, float rpm)
    {
        if (!Ready) return;
        DisplaySpeedKmh = float.IsNaN(speedKmh) ? 0f : Mathf.Clamp(Mathf.Abs(speedKmh), 0f, MaxMph * KmPerMile);
        DisplayRpm = float.IsNaN(rpm) ? 0f : Mathf.Clamp(rpm, 0f, MaxRpm);
        int mph = Mathf.RoundToInt(DisplaySpeedKmh / KmPerMile);
        int revolutions = Mathf.RoundToInt(DisplayRpm / 25f) * 25;
        if (mph == previousMph && revolutions == previousRpm) return;
        previousMph = mph;
        previousRpm = revolutions;
        Quaternion speedRotation = Quaternion.AngleAxis(-240f * DisplaySpeedKmh / (KmPerMile * MaxMph), Axis);
        Quaternion rpmRotation = Quaternion.AngleAxis(-225f * DisplayRpm / MaxRpm, Axis);
        for (int i = 0; i < groups.Length; i++)
        {
            if (groups[i] == 1)
            {
                // The printed dial is slightly curved: keep the animated
                // needle in front of its surface throughout the sweep.
                vertices[i] = speedPivot + speedRotation * (originalVertices[i] - speedPivot) - Axis * .01f;
                if (normals != null) normals[i] = speedRotation * originalNormals[i];
            }
            else if (groups[i] == 2)
            {
                vertices[i] = rpmPivot + rpmRotation * (originalVertices[i] - rpmPivot) - Axis * .01f;
                if (normals != null) normals[i] = rpmRotation * originalNormals[i];
            }
        }
        mesh.vertices = vertices;
        if (normals != null) mesh.normals = normals;
        mesh.RecalculateBounds();
    }

    private void OnDestroy() { if (mesh != null) Destroy(mesh); }
}
