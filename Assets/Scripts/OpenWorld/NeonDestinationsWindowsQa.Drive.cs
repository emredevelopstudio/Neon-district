using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

internal sealed partial class NeonDestinationsWindowsQa
{
    private IReadOnlyList<Vector3> path;
    private float[] stations;
    private bool activeDrive, driveFailed, driftMode;
    private float started, lastProgressAt, progress, requestedSpeed, topSpeed, peakError, peakSlip;
    private float driftTimeLeft, slipRun, longestSlip;
    private int segment, steps, wheelContact, driftSteps, nextInitiation;
    private string driveError;

    private IEnumerator Drive(IReadOnlyList<Vector3> route, string label, float speed, bool drift)
    {
        path = route;
        stations = new float[route.Count];
        for (int i = 1; i < route.Count; i++) stations[i] = stations[i - 1] + Vector3.Distance(route[i - 1], route[i]);
        progress = topSpeed = peakError = peakSlip = driftTimeLeft = slipRun = longestSlip = 0;
        segment = steps = wheelContact = driftSteps = nextInitiation = 0;
        driveFailed = false;
        driveError = null;
        driftMode = drift;
        requestedSpeed = speed;
        Vector3 first = route[0] + Vector3.up * .8f;
        Quaternion orientation = Quaternion.LookRotation(route[1] - route[0]);
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = first; body.rotation = orientation;
        car.transform.SetPositionAndRotation(first, orientation);
        car.ResetDrivetrainForVehicleSelection();
        car.EngineRunning = true;
        Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(first);
        Require(NeonWorldLoading.Succeeded, "Loading failed at " + label + ": " + NeonWorldLoading.Error);
        int surfaces = CheckSurfaces(route, label);
        body.constraints = drivingConstraints;
        body.WakeUp();
        var assists = car.GetComponent<VehicleAssistSystem>();
        var savedHandling = car.CurrentHandlingMode;
        bool esp = assists != null && assists.EspEnabled, tcs = assists != null && assists.TcsEnabled;
        if (drift)
        {
            if (assists != null) assists.SetAssists(false, false);
            car.SetHandlingMode(PrototypeCarController.HandlingMode.Simulation);
        }
        started = lastProgressAt = Time.realtimeSinceStartup;
        activeDrive = true;
        if (drift) yield return Capture("Driftkai-Strecke");
        while (activeDrive)
        {
            if (drift && nextInitiation > 0 && driftSteps > 2 && progress < 150 && !capturedSlip)
            {
                capturedSlip = true;
                yield return Capture("Driftkai-Querfahrt");
            }
            yield return null;
        }
        bool passed = !driveFailed && wheelContact >= steps * .95f && (!drift || peakSlip >= 5f);
        Report(FormattableString.Invariant($"{(passed ? "PASS" : "FAIL")} DRIVE {label}: {progress:F1}/{stations[stations.Length - 1]:F1} m, top={topSpeed:F1} km/h, wheelContact={wheelContact}/{steps}, routeProbes={surfaces}, maxError={peakError:F2} m, slip={peakSlip:F1}°, slipSteps={driftSteps}, longestSlip={longestSlip:F2}s, timeScale={Time.timeScale:F2} {driveError}"));
        if (drift)
        {
            car.SetHandlingMode(savedHandling);
            if (assists != null) assists.SetAssists(esp, tcs);
        }
        driveFailed = !passed;
        if (!passed) failed = true;
    }

    private bool capturedSlip;

    private static int CheckSurfaces(IReadOnlyList<Vector3> route, string label)
    {
        int count = 0;
        var candidates = new RaycastHit[32];
        for (int i = 1; i < route.Count; i++)
        {
            Vector3 a = route[i - 1], b = route[i];
            Vector3 lateral = Vector3.Cross(Vector3.up, (b - a).normalized);
            int samples = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 4f));
            for (int j = 0; j < samples; j++)
            {
                Vector3 p = Vector3.Lerp(a, b, j / (float)samples);
                for (int side = -1; side <= 1; side++)
                {
                    Vector3 sample = p + lateral * (side * 1.16f);
                    int hits = Physics.RaycastNonAlloc(sample + Vector3.up * 1.5f, Vector3.down, candidates, 2.4f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    RaycastHit hit = default;
                    float closest = float.PositiveInfinity;
                    for (int k = 0; k < hits; k++)
                        if (candidates[k].collider.attachedRigidbody == null && candidates[k].distance < closest)
                        { hit = candidates[k]; closest = hit.distance; }
                    if (hits == candidates.Length || !NeonRoadFastTravel.IsRoadSurface(hit.collider) ||
                        Mathf.Abs(hit.point.y - p.y) > .055f)
                        throw new InvalidOperationException($"{label}: unsuitable surface at {sample}, hit {hit.collider?.name} ({hit.point.y:F3})");
                    count++;
                }
            }
        }
        return count;
    }

    private void FixedUpdate()
    {
        if (!activeDrive) return;
        Vector3 p = body.position;
        float best = float.PositiveInfinity, closestProgress = progress;
        for (int i = Mathf.Max(0, segment - 2); i < Mathf.Min(path.Count - 1, segment + 23); i++)
        {
            Vector3 a = path[i], d = path[i + 1] - a, offset = p - a;
            d.y = offset.y = 0;
            if (d.sqrMagnitude < .0001f) continue;
            float t = Mathf.Clamp01(Vector3.Dot(offset, d) / d.sqrMagnitude);
            float error = (offset - d * t).sqrMagnitude;
            if (error >= best) continue;
            best = error;
            closestProgress = Mathf.Lerp(stations[i], stations[i + 1], t);
            segment = i;
        }
        float clock = Time.realtimeSinceStartup;
        if (closestProgress > progress + .025f) lastProgressAt = clock;
        progress = Mathf.Max(progress, closestProgress);
        peakError = Mathf.Max(peakError, Mathf.Sqrt(best));
        float currentSpeed = car.SpeedKmh;
        topSpeed = Mathf.Max(topSpeed, currentSpeed);
        int wheels = 0;
        foreach (var wheel in car.wheels)
            if (wheel?.collider != null && wheel.collider.isGrounded) wheels++;
        if (wheels >= 3) wheelContact++;
        steps++;
        Vector3 velocity = body.linearVelocity; velocity.y = 0;
        if (currentSpeed > 22f)
        {
            float slip = Vector3.Angle(body.transform.forward, velocity);
            peakSlip = Mathf.Max(peakSlip, slip);
            if (slip >= 5f)
            {
                driftSteps++;
                slipRun += Time.fixedDeltaTime;
                longestSlip = Mathf.Max(longestSlip, slipRun);
            }
            else slipRun = 0;
        }
        else slipRun = 0;
        float remaining = stations[stations.Length - 1] - progress;
        if (remaining < 3.3f && currentSpeed < 2.4f)
        {
            StopDrive(null);
            return;
        }
        if (best > (driftMode ? 12f * 12f : 4.4f * 4.4f) || p.y < -.5f ||
            clock - started > 88f || clock - lastProgressAt > 8f)
        {
            StopDrive(FormattableString.Invariant($"position={p}, speed={currentSpeed:F1}, remaining={remaining:F1}"));
            return;
        }
        if (driftMode && nextInitiation < 2 && progress >= (nextInitiation == 0 ? 43f : 283f))
        {
            driftTimeLeft = .34f;
            nextInitiation++;
        }
        bool handbrake = driftTimeLeft > 0f && currentSpeed > 30f;
        driftTimeLeft -= Time.fixedDeltaTime;
        float look = Mathf.Clamp(currentSpeed * .22f, 3.6f, 13f);
        Vector3 aim = PositionOnRoute(Mathf.Min(stations[stations.Length - 1], progress + look));
        Vector3 direction = aim - p; direction.y = 0;
        float heading = Vector3.SignedAngle(body.transform.forward, direction, Vector3.up) * Mathf.Deg2Rad;
        float wheelAngle = Mathf.Atan2(2 * car.Wheelbase * Mathf.Sin(heading), Mathf.Max(1, direction.magnitude)) * Mathf.Rad2Deg;
        if (handbrake) wheelAngle = Mathf.Sign(wheelAngle) * Mathf.Max(Mathf.Abs(wheelAngle), 12f);
        float goal = Mathf.Min(requestedSpeed, Mathf.Sqrt(7.6f * Mathf.Max(.8f, remaining - .8f)) * 3.6f);
        SetInput(!handbrake && currentSpeed < goal - 1f ? 1 : 0, car.SteeringInputForAngle(wheelAngle),
            currentSpeed > goal + 1.1f || (remaining < 2.7f && currentSpeed > 1.5f), handbrake);
    }

    private Vector3 PositionOnRoute(float distance)
    {
        int i = segment;
        while (i < stations.Length - 2 && stations[i + 1] < distance) i++;
        return Vector3.Lerp(path[i], path[i + 1], Mathf.InverseLerp(stations[i], stations[i + 1], distance));
    }

    private void StopDrive(string error)
    {
        activeDrive = false;
        driveError = error;
        driveFailed = error != null;
        SetInput(0, 0, true, false);
    }

    private void SetInput(float gas, float turn, bool brake, bool handbrake)
    {
        throttle.SetValue(car, gas);
        steering.SetValue(car, turn);
        braking.SetValue(car, brake);
        handbraking.SetValue(car, handbrake);
    }
}
