using UnityEngine;

/// <summary>Shared passive chassis/contact tuning for player and traffic vehicles.
/// No upright target, pose correction, yaw assist, speed clamp or extra gravity.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
[DefaultExecutionOrder(550)]
public sealed class NeonVehicleContactStability : MonoBehaviour
{
    public const string BodyLayerName = "VehicleBody";
    private static PhysicsMaterial chassisMaterial;
    private Rigidbody body;
    private WheelCollider[] wheels;
    private PrototypeCarController driver;
    private const float ArcadeGroundedRollRate = 6f;

    public static NeonVehicleContactStability Attach(Rigidbody vehicle)
    {
        var result = vehicle.GetComponent<NeonVehicleContactStability>();
        if (result == null) result = vehicle.gameObject.AddComponent<NeonVehicleContactStability>();
        result.Configure();
        return result;
    }

    private void Configure()
    {
        body = GetComponent<Rigidbody>();
        driver = GetComponent<PrototypeCarController>();
        wheels = GetComponentsInChildren<WheelCollider>(true);
        int layer = LayerMask.NameToLayer(BodyLayerName);
        if (layer < 0) throw new System.InvalidOperationException("Missing VehicleBody collision layer");
        int wheelOnlyExclusions = (1 << layer) | LayerMask.GetMask(NeonSuzukaScenery.BarrierLayerName);
        if (chassisMaterial == null)
            chassisMaterial = new PhysicsMaterial("Vehicle chassis sliding contact")
            {
                staticFriction = .12f, dynamicFriction = .12f, bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
        foreach (var collider in GetComponentsInChildren<Collider>(true))
        {
            if (collider.attachedRigidbody != body || collider.isTrigger || collider is WheelCollider) continue;
            collider.gameObject.layer = layer;
            collider.sharedMaterial = chassisMaterial;
        }
        foreach (var wheel in wheels)
        {
            if (wheel.attachedRigidbody != body) continue;
            // Chassis and safety walls are side obstacles, not tyre support.
            // Solid chassis contacts, road hits and terrain hits stay enabled.
            // Preserve existing exclusions (including yielding roadside props).
            wheel.excludeLayers |= wheelOnlyExclusions;
        }
        body.solverIterations = Mathf.Max(body.solverIterations, 12);
        body.solverVelocityIterations = Mathf.Max(body.solverVelocityIterations, 4);
        // Only penetration recovery is bounded, not legitimate impact velocity.
        body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, 2f);
    }

    private void FixedUpdate() => Step(Time.fixedDeltaTime);

    public void Step(float dt)
    {
        if (body == null || body.isKinematic || dt <= 0f) return;
        int grounded = 0;
        foreach (var wheel in wheels)
            if (wheel != null && wheel.attachedRigidbody == body && wheel.isGrounded) grounded++;
        // Game-calibrated passive pitch/roll damping. A crest can still launch
        // the car ballistically, but the take-off rotation does not accumulate
        // into repeated flips. Yaw is intentionally untouched, including ESP OFF.
        float pitchRate = grounded >= 2 ? .45f : 1.8f;
        float rollRate = grounded >= 2 ? .8f : 2.2f;
        if (grounded >= 3 && driver != null && driver.CurrentHandlingMode == PrototypeCarController.HandlingMode.Arcade)
            rollRate = Mathf.Lerp(rollRate, ArcadeGroundedRollRate, grounded == 3 ? .5f : 1f);
        Vector3 right = body.rotation * Vector3.right, forward = body.rotation * Vector3.forward;
        float pitch = Vector3.Dot(body.angularVelocity, right);
        float roll = Vector3.Dot(body.angularVelocity, forward);
        Vector3 torque = -right * (pitch * AxisInertia(right) * Mathf.Min(pitchRate, .5f / dt))
                         -forward * (roll * AxisInertia(forward) * Mathf.Min(rollRate, .5f / dt));
        // torque dot angularVelocity <= 0: this can only dissipate energy.
        body.AddTorque(torque, ForceMode.Force);
    }

    private float AxisInertia(Vector3 axis)
    {
        Vector3 principal = Quaternion.Inverse(body.rotation * body.inertiaTensorRotation) * axis;
        return Vector3.Dot(Vector3.Scale(principal, body.inertiaTensor), principal);
    }
}
