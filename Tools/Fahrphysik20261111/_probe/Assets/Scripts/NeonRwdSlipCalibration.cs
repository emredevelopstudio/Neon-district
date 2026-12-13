using UnityEngine;

internal static class NeonRwdSlipCalibration
{
#if UNITY_EDITOR
    internal static bool ValidationBaseline;
#endif

    private static float SpeedWeight(PrototypeCarController car, float speedKmh)
    {
#if UNITY_EDITOR
        if (ValidationBaseline) return 0f;
#endif
        // The slide calibration fades out between 95 and 135 km/h, which ended
        // every drift at speed. With stability control switched off it stays
        // available above that range; with ESP on the fade is unchanged.
        return Mathf.InverseLerp(18f, 28f, speedKmh) *
            Mathf.Lerp(1f, car.HighSpeedSlideWeight, Mathf.InverseLerp(95f, 135f, speedKmh));
    }

    internal static float Countersteer(PrototypeCarController car, float input, float slipAngle, float speedKmh)
    {
#if UNITY_EDITOR
        if (ValidationBaseline) return 0f;
#endif
        if (input * slipAngle <= 0f || Mathf.Abs(slipAngle) <= 4f || !IsRearDriven(car))
            return 0f;
        // Countersteering aligns the front tyres with the travel direction.
        // It is needed during trail braking and at racing speed as well as
        // during a low-speed powered drift. Only the combined-slip calibration
        // below retains the old 95--135 km/h fade; steering authority must not.
        float onset = Mathf.Lerp(15f, 10f, Mathf.InverseLerp(95f, 160f, speedKmh));
        return Mathf.InverseLerp(18f, 28f, speedKmh) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, onset, Mathf.Abs(slipAngle)));
    }

    internal static float RearSideLoad(PrototypeCarController car, PrototypeCarController.Wheel wheel, WheelHit hit)
    {
        if (wheel.steering || !wheel.driven || car.BrakeInput)
            return 0f;
        Rigidbody body = wheel.collider.attachedRigidbody;
        if (body == null) return 0f;
        float speedWeight = SpeedWeight(car, car.SpeedKmh);
        if (speedWeight <= 0f || !IsRearDriven(car)) return 0f;
        Vector3 velocity = body.GetPointVelocity(hit.point);
        float forward = Vector3.Dot(velocity, hit.forwardDir);
        if (!(forward > 0f)) return 0f;
        float lateral = Vector3.Dot(velocity, hit.sidewaysDir);
        float angle = Mathf.Atan2(Mathf.Abs(lateral), Mathf.Max(1f, forward)) * Mathf.Rad2Deg;
        // Approximate the shared tyre budget as rear lateral demand grows.
        var profile=car.DriftProfile;
        float peak=Mathf.Lerp(profile.rwdCombinedSlipAngleDeg,profile.rwdSlidingSlipAngleDeg,car.M4DriftScrubWeight);
        return speedWeight * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, peak, angle));
    }

    private static bool IsRearDriven(PrototypeCarController car)
    {
        bool rear = false;
        if (car.wheels == null) return false;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null || !wheel.driven) continue;
            if (wheel.steering) return false;
            rear = true;
        }
        return rear;
    }

    internal static float ForwardGrip(float rearSideLoad, float floor) => Mathf.Lerp(1f, floor, rearSideLoad);
    internal static float LateralSlipScale(float rearSideLoad) => Mathf.Lerp(1f, 1.25f, rearSideLoad);
    internal static float LateralFloor(float original, float rearSideLoad) => Mathf.Lerp(original, Mathf.Min(original, .40f), rearSideLoad);
}
