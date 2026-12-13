using UnityEngine;

// Vehicle-specific actuator for the separate original upper carbon wing mesh.
// Loads and drag are applied by the existing PrototypeCarController, not here.
[DisallowMultipleComponent]
public sealed class PorscheGt3RsAero : MonoBehaviour
{
    private PrototypeCarController car;
    private Transform flapPivot;
    private float drs, airbrake;
    public float DrsBlend => drs;
    public float AirbrakeBlend => airbrake;
    public bool FlapReady => flapPivot != null;
    // Approximate coefficients; Porsche does not publish DRS/airbrake multipliers.
    public float DownforceMultiplier => Mathf.Lerp(1f, .55f, drs) * Mathf.Lerp(1f, 1.2f, airbrake);
    public float DragMultiplier => Mathf.Lerp(1f, .78f, drs) * Mathf.Lerp(1f, 1.3f, airbrake);

    public void Configure(PrototypeCarController controller)
    {
        car = controller;
        Transform flap = null;
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
            if (part.name == "TwiXeR_992_gt3rs_carbon_Wing_TwiXeR_992_carbon_roof.001_0") { flap = part; break; }
        if (flap == null) { Debug.LogWarning("GT3 RS upper wing flap mesh missing"); return; }
        var filter = flap.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return;
        Vector3[] vertices = filter.sharedMesh.vertices;
        if (vertices.Length == 0) return;
        Matrix4x4 toModel = transform.worldToLocalMatrix * flap.localToWorldMatrix;
        Vector3 first = toModel.MultiplyPoint3x4(vertices[0]);
        Bounds bounds = new Bounds(first, Vector3.zero);
        foreach (Vector3 vertex in vertices) bounds.Encapsulate(toModel.MultiplyPoint3x4(vertex));
        flapPivot = new GameObject("GT3 RS upper wing actuator").transform;
        flapPivot.SetParent(transform, false);
        // The leading edge is the high-Z edge toward the passenger cabin.
        flapPivot.localPosition = new Vector3(bounds.center.x, bounds.center.y, bounds.max.z);
        flap.SetParent(flapPivot, true);
    }

    private void Update()
    {
        if (car == null) return;
        bool air = car.BrakeDemand01 >= .65f && car.SpeedKmh >= 120f;
        bool open = !air && car.EngineRunning && car.SpeedKmh >= 60f &&
            NeonInputBindings.Get(NeonInputBindings.Action.Drs);
        drs = Mathf.MoveTowards(drs, open ? 1f : 0f, Time.deltaTime * 4f);
        airbrake = Mathf.MoveTowards(airbrake, air ? 1f : 0f, Time.deltaTime * 5f);
        if (flapPivot != null) flapPivot.localRotation = Quaternion.AngleAxis(-8f * drs + 25f * airbrake, Vector3.right);
    }
}
