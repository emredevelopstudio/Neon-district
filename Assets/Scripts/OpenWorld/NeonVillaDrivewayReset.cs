using UnityEngine;

internal static class NeonVillaDrivewayReset
{
    // Measured from the door towards the road, beyond the automatic entry zone.
    private static readonly Vector2[] ApproachOffsets =
    {
        new Vector2(12f, 0f),
        new Vector2(17f, 0f),
        new Vector2(9f, 0f),
        new Vector2(12f, -1.5f),
        new Vector2(12f, 1.5f)
    };

    internal static bool TryReset(PrototypeCarController car, Rigidbody body, VillaGarageTransition villa)
    {
        if (villa == null || !NeonExactPoiLayout.Enabled) return false;

        Vector3 entrance = VillaInteriorEnvironment.GarageExitCenter;
        Vector3 fromEntrance = body.position - entrance;
        if (fromEntrance.x < -8f || fromEntrance.x > 32f || Mathf.Abs(fromEntrance.z) > 8f ||
            fromEntrance.y < -3f || fromEntrance.y > 4f) return false;

        if (body.isKinematic || villa.IsEntrySequencePlaying || villa.IsDirectDrivePending) return true;

        Physics.SyncTransforms();
        // Prefer the nearest real driving lane; the area in front of the garage
        // door is a pedestrian arcade, so the car must never be parked there.
        if (NeonRoadFastTravel.TrySelect(new Vector2(entrance.x, entrance.z), NeonGpsRoute.TargetLevel.Ground, 80f, out var road, out _))
        {
            Quaternion laneRotation = Quaternion.Euler(0f, road.Heading, 0f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 target = road.Position - Vector3.up * .8f + laneRotation * Vector3.forward * (i * 4f);
                if (!TryGetSurfaceHeight(target, body, out float height, true)) continue;
                target.y = height + .8f;
                if (NeonSavedPositionRestore.SafeSurface(car, body, target, laneRotation))
                { Place(car, body, target, laneRotation); return true; }
            }
        }

        Quaternion rotation = VillaInteriorEnvironment.WorldRotation;
        foreach (Vector2 offset in ApproachOffsets)
        {
            Vector3 target = entrance + new Vector3(offset.x, 0f, offset.y);
            if (!TryGetSurfaceHeight(target, body, out float height, true)) continue;
            target.y = height + .8f;
            if (!NeonSavedPositionRestore.SafeSurface(car, body, target, rotation)) continue;
            Place(car, body, target, rotation);
            return true;
        }

        // Every nearby spot is occupied or unsupported. Keep the car where it is.
        return true;
    }

    private static void Place(PrototypeCarController car, Rigidbody body, Vector3 target, Quaternion rotation)
    {
        {
            car.ClearDriverInput();
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = target;
            body.rotation = rotation;
            car.transform.SetPositionAndRotation(target, rotation);
            Physics.SyncTransforms();
            body.WakeUp();

            var camera = (PrototypeFollowCamera)Object.FindAnyObjectByType(typeof(PrototypeFollowCamera));
            if (camera != null && camera.target == car.transform) camera.RecenterAfterVehicleReset();
            var trial = (PrototypeTimeTrial)car.GetComponent(typeof(PrototypeTimeTrial));
            if (trial != null) trial.ResetTrial();
        }
    }

    private static bool TryGetSurfaceHeight(Vector3 target, Rigidbody body, out float height, bool roadOnly)
    {
        float distance = float.PositiveInfinity;
        height = target.y;
        Collider top = null;
        foreach (var hit in Physics.RaycastAll(target + Vector3.up * 2f, Vector3.down, 3f,
                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.attachedRigidbody == body || hit.distance >= distance) continue;
            distance = hit.distance;
            height = hit.point.y;
            top = hit.collider;
        }
        if (distance == float.PositiveInfinity || Mathf.Abs(height - target.y) > .5f) return false;
        return !roadOnly || NeonRoadFastTravel.IsRoadSurface(top);
    }
}
