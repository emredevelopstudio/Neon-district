using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Presentation camera for the on-foot garage vehicle menu. It borrows the
// walking camera while the menu is open and hands it back unchanged: parent,
// local pose, field of view and clip plane are restored exactly. The seated
// villa showroom in PrototypeFollowCamera remains a separate, untouched mode.
[DefaultExecutionOrder(32050)]
public sealed class NeonGarageShowroomCamera : MonoBehaviour
{
    public enum View { ThreeQuarter, Front, Side, Rear, Interior }
    internal static readonly string[] ViewNames = { "3/4", "FRONT", "SEITE", "HECK", "INNENRAUM" };

    public bool Active => active;
    public bool Leaving => leaving;
    public View CurrentView => view;
    public Camera ViewCamera => cam;

    private Camera cam;
    private Transform walker;
    private bool active, leaving;
    private Transform savedParent;
    private Vector3 savedLocalPosition;
    private Quaternion savedLocalRotation;
    private float savedFov, savedNear;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private float startFov;
    private float enter, leave;
    private const float EnterSeconds = .75f, LeaveSeconds = .45f;

    private Transform target;
    private Bounds localBounds = new Bounds(new Vector3(0f, .6f, 0f), new Vector3(2f, 1.3f, 4.6f));
    private Vector3 interiorEye;
    private bool interiorAvailable;
    private View view = View.ThreeQuarter;
    private float yaw = 145f, pitch = 9f, zoom = 1f;
    private float targetYaw = 145f, targetPitch = 9f, targetZoom = 1f;
    private float yawVelocity, pitchVelocity, zoomVelocity;
    private Vector3 center, centerVelocity;
    private bool centerValid;
    private float clearDistance = 99f;
    private float interior, interiorVelocity;
    private float lookYaw, lookPitch;
    private float idleSeconds;
    private Vector3 lastPosition;
    private Quaternion lastRotation;
    private float lastFov;

    private readonly Dictionary<Renderer, bool> hiddenWalker = new Dictionary<Renderer, bool>();
    private Light key, rim;
    private ReflectionProbe probe;
    private float lightWeight;
    private readonly RaycastHit[] hits = new RaycastHit[48];

    public void Begin(Camera camera, Transform walkerRoot)
    {
        if (camera == null) return;
        if (active && !leaving) return;
        if (leaving && cam == camera) { leaving = false; enter = 1f - leave; return; }
        cam = camera; walker = walkerRoot;
        savedParent = cam.transform.parent;
        savedLocalPosition = cam.transform.localPosition;
        savedLocalRotation = cam.transform.localRotation;
        savedFov = cam.fieldOfView; savedNear = cam.nearClipPlane;
        startPosition = cam.transform.position; startRotation = cam.transform.rotation; startFov = cam.fieldOfView;
        lastPosition = startPosition; lastRotation = startRotation; lastFov = startFov;
        active = true; leaving = false; enter = 0f; leave = 0f;
        centerValid = false; interior = 0f; interiorVelocity = 0f; idleSeconds = 0f;
        clearDistance = 99f;
        HideWalker(true);
        EnsureStudio();
    }

    // Instant end keeps an action (entering the car, direct drive) on the
    // exact walking pose the existing systems expect.
    public void End(bool animate)
    {
        if (!active) return;
        if (animate && cam != null && cam.transform.parent == savedParent && savedParent != null)
        {
            if (!leaving) { leaving = true; leave = 0f; }
            return;
        }
        Restore();
    }

    private void Restore()
    {
        if (cam != null)
        {
            if (cam.transform.parent == savedParent)
            {
                cam.transform.localPosition = savedLocalPosition;
                cam.transform.localRotation = savedLocalRotation;
            }
            cam.fieldOfView = savedFov; cam.nearClipPlane = savedNear;
        }
        HideWalker(false);
        SetStudio(0f);
        active = leaving = false;
        target = null;
    }

    public void SetTarget(Transform vehicle, Bounds bounds, bool hasInterior, Vector3 eye)
    {
        bool changed = vehicle != target;
        target = vehicle; localBounds = bounds;
        interiorAvailable = hasInterior; interiorEye = eye;
        if (!interiorAvailable && view == View.Interior) SetView(View.ThreeQuarter);
        if (changed)
        {
            clearDistance = 99f;
            RefreshProbe();
            // A new car is presented from the current preset, re-framed.
            if (active) SetView(view == View.Interior && !interiorAvailable ? View.ThreeQuarter : view);
        }
    }

    public bool InteriorAvailable => interiorAvailable;

    public void SetView(View next)
    {
        if (next == View.Interior && !interiorAvailable) return;
        view = next; idleSeconds = 0f;
        if (next == View.Interior) { lookYaw = 0f; lookPitch = 4f; return; }
        float side = OpenSide();
        switch (next)
        {
            case View.Front: targetYaw = 180f; targetPitch = 4f; break;
            case View.Rear: targetYaw = 0f; targetPitch = 6f; break;
            case View.Side: targetYaw = side > 0f ? 270f : 90f; targetPitch = 4f; break;
            default: targetYaw = side > 0f ? 222f : 138f; targetPitch = 6f; break;
        }
        targetZoom = 1f;
        targetYaw = FreestYaw(targetYaw, targetPitch, next == View.ThreeQuarter ? 70f : 30f);
        // Always travel the short way round instead of spinning through 300°.
        targetYaw = yaw + Mathf.DeltaAngle(yaw, targetYaw);
    }

    public void Orbit(float yawDelta, float pitchDelta)
    {
        if (Mathf.Abs(yawDelta) + Mathf.Abs(pitchDelta) < .0001f) return;
        idleSeconds = 0f;
        if (view == View.Interior)
        {
            lookYaw = Mathf.Clamp(lookYaw + yawDelta, -140f, 140f);
            lookPitch = Mathf.Clamp(lookPitch - pitchDelta, -35f, 40f);
            return;
        }
        targetYaw += yawDelta;
        targetPitch = Mathf.Clamp(targetPitch + pitchDelta, -4f, 48f);
    }

    public void Zoom(float factor)
    {
        if (Mathf.Abs(factor - 1f) < .0001f) return;
        idleSeconds = 0f;
        targetZoom = Mathf.Clamp(targetZoom * factor, .62f, 1.7f);
    }

    // Within +-range of the preset, pick the direction with the most room so
    // a car in a tight bay is not shown from inside its neighbour.
    private float FreestYaw(float preset, float presetPitch, float range)
    {
        if (target == null) return preset;
        Vector3 origin = target.TransformPoint(localBounds.center);
        Vector3 e = localBounds.extents;
        // Rough framing distance for the candidate test.
        float wanted = Mathf.Max(3.5f, e.magnitude * 1.9f);
        var points = new[]
        {
            origin, target.TransformPoint(localBounds.center + new Vector3(0f, 0f, e.z * .85f)),
            target.TransformPoint(localBounds.center + new Vector3(0f, 0f, -e.z * .85f)),
            target.TransformPoint(localBounds.center + new Vector3(0f, e.y * .8f, 0f)),
            target.TransformPoint(localBounds.center + new Vector3(e.x * .8f, -e.y * .3f, e.z * .5f)),
            target.TransformPoint(localBounds.center + new Vector3(-e.x * .8f, -e.y * .3f, -e.z * .5f)),
        };
        float best = preset, bestScore = float.NegativeInfinity;
        for (float offset = 0f; offset <= range + .1f; offset += 10f)
            foreach (float sign in offset == 0f ? new[] { 1f } : new[] { 1f, -1f })
            {
                float candidate = preset + sign * offset;
                Vector3 direction = target.rotation * Quaternion.Euler(presetPitch, candidate, 0f) * Vector3.back;
                float room = Mathf.Min(Clearance(origin, direction, wanted), wanted);
                Vector3 eye = origin + direction * Mathf.Max(1.2f, room - .35f);
                int visible = 0;
                foreach (Vector3 point in points) if (LineFree(eye, point)) visible++;
                // Unblocked sight lines first, then distance, then staying
                // close to the requested preset.
                float score = visible * 1f + room / wanted * 2.5f - offset * .012f;
                if (score > bestScore + .01f) { bestScore = score; best = candidate; }
            }
        return best;
    }

    private bool LineFree(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float length = d.magnitude;
        if (length < .05f) return true;
        int count = Physics.RaycastNonAlloc(from, d / length, hits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var c = hits[i].collider;
            if (c != null && !Ignored(c.transform)) return false;
        }
        return true;
    }

    // Which side of the car (local +X = 1, -X = -1) has more open space; the
    // garage bays flank a central aisle and the presets should face it.
    private float OpenSide()
    {
        if (target == null) return -1f;
        Vector3 origin = target.TransformPoint(localBounds.center);
        float right = FreeDistance(origin, target.right, 9f), left = FreeDistance(origin, -target.right, 9f);
        return right > left + .25f ? 1f : -1f;
    }

    private float FreeDistance(Vector3 origin, Vector3 direction, float max)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, hits, max, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = max;
        for (int i = 0; i < count; i++)
        {
            var c = hits[i].collider;
            if (c == null || Ignored(c.transform)) continue;
            best = Mathf.Min(best, hits[i].distance);
        }
        return best;
    }

    private bool Ignored(Transform t) =>
        (target != null && (t == target || t.IsChildOf(target))) || (walker != null && (t == walker || t.IsChildOf(walker)));

    private void LateUpdate()
    {
        if (!active || cam == null) return;
        if (target == null && !leaving) { HoldLastPose(); return; }
        float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
        idleSeconds += dt;
        yaw = Mathf.SmoothDamp(yaw, targetYaw, ref yawVelocity, .32f, Mathf.Infinity, dt);
        pitch = Mathf.SmoothDamp(pitch, targetPitch, ref pitchVelocity, .32f, Mathf.Infinity, dt);
        zoom = Mathf.SmoothDamp(zoom, targetZoom, ref zoomVelocity, .22f, Mathf.Infinity, dt);
        interior = Mathf.SmoothDamp(interior, view == View.Interior ? 1f : 0f, ref interiorVelocity, .42f, Mathf.Infinity, dt);

        Vector3 pos; Quaternion rot; float fov;
        if (target != null)
        {
            ExteriorPose(dt, out Vector3 outPos, out Quaternion outRot, out float outFov);
            if (interior > .001f && interiorAvailable)
            {
                Vector3 eye = target.TransformPoint(interiorEye);
                Quaternion inRot = target.rotation * Quaternion.Euler(lookPitch, lookYaw, 0f);
                float w = Smooth(interior);
                pos = Vector3.Lerp(outPos, eye, w);
                rot = Quaternion.Slerp(outRot, inRot, w);
                fov = Mathf.Lerp(outFov, 64f, w);
                cam.nearClipPlane = Mathf.Lerp(.05f, .02f, w);
            }
            else { pos = outPos; rot = outRot; fov = outFov; cam.nearClipPlane = .05f; }
        }
        else { pos = lastPosition; rot = lastRotation; fov = lastFov; }

        if (enter < 1f)
        {
            enter = Mathf.Min(1f, enter + dt / EnterSeconds);
            float w = Smooth(enter);
            pos = Vector3.Lerp(startPosition, pos, w);
            rot = Quaternion.Slerp(startRotation, rot, w);
            fov = Mathf.Lerp(startFov, fov, w);
        }
        if (leaving)
        {
            leave = Mathf.Min(1f, leave + dt / LeaveSeconds);
            if (cam.transform.parent != savedParent || savedParent == null) { Restore(); return; }
            Vector3 home = savedParent.TransformPoint(savedLocalPosition);
            Quaternion homeRot = savedParent.rotation * savedLocalRotation;
            float w = Smooth(leave);
            pos = Vector3.Lerp(lastPosition, home, w);
            rot = Quaternion.Slerp(lastRotation, homeRot, w);
            fov = Mathf.Lerp(lastFov, savedFov, w);
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
            SetStudio(1f - w);
            if (leave >= 1f) Restore();
            return;
        }
        cam.transform.SetPositionAndRotation(pos, rot);
        cam.fieldOfView = fov;
        lastPosition = pos; lastRotation = rot; lastFov = fov;
        lightWeight = Mathf.MoveTowards(lightWeight, 1f, dt * 2.5f);
        SetStudio(lightWeight);
        UpdateStudio(pos, rot);
    }

    private void HoldLastPose()
    {
        cam.transform.SetPositionAndRotation(lastPosition, lastRotation);
        cam.fieldOfView = lastFov;
    }

    private void ExteriorPose(float dt, out Vector3 position, out Quaternion rotation, out float fov)
    {
        fov = 46f;
        Vector3 desiredCenter = target.TransformPoint(localBounds.center + new Vector3(0f, -localBounds.extents.y * .12f, 0f));
        if (!centerValid) { center = desiredCenter; centerValid = true; centerVelocity = Vector3.zero; }
        else center = Vector3.SmoothDamp(center, desiredCenter, ref centerVelocity, .45f, Mathf.Infinity, dt);
        Quaternion orbit = target.rotation * Quaternion.Euler(pitch, yaw, 0f);
        Vector3 outward = orbit * Vector3.back, right = orbit * Vector3.right;
        Vector3 e = localBounds.extents;
        float vTan = Mathf.Tan(fov * Mathf.Deg2Rad * .5f), hTan = vTan * Mathf.Max(.5f, cam.aspect);
        // Frame the bounding corners with room for the side panels: the car
        // sits slightly left of centre and the frame keeps a margin.
        float distance = .8f;
        Quaternion local = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 lOut = local * Vector3.back, lRight = local * Vector3.right, lUp = local * Vector3.up;
        for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
        {
            Vector3 corner = new Vector3(e.x * x, e.y * y, e.z * z);
            float depth = Vector3.Dot(corner, lOut);
            float h = Mathf.Abs(Vector3.Dot(corner, lRight)) / (hTan * .98f);
            float v = Mathf.Abs(Vector3.Dot(corner, lUp)) / (vTan * 1.02f);
            distance = Mathf.Max(distance, depth + Mathf.Max(h, v));
        }
        distance *= zoom;
        // Walls and neighbouring cars limit the orbit; react fast when
        // blocked and ease back out so the camera never pops. When it has
        // to come closer, the lens widens so the whole car stays framed.
        float free = Clearance(center, outward, distance + .4f) - .35f;
        clearDistance = free < clearDistance ? free : Mathf.MoveTowards(clearDistance, free, dt * 3f);
        float limited = Mathf.Max(1.2f, Mathf.Min(distance, clearDistance));
        if (limited < distance - .01f)
        {
            fov = Mathf.Min(74f, 2f * Mathf.Atan(vTan * distance / limited) * Mathf.Rad2Deg);
            hTan = Mathf.Tan(fov * Mathf.Deg2Rad * .5f) * Mathf.Max(.5f, cam.aspect);
        }
        distance = limited;
        // A slight shift keeps the car centred in the free space between
        // the menu (left) and the wider data panel (right).
        Vector3 lookShift = right * (distance * hTan * .20f) - (orbit * Vector3.up) * (distance * vTan * .10f);
        position = center + outward * distance + lookShift;
        rotation = Quaternion.LookRotation((center + lookShift) - position, Vector3.up);
    }

    private float Clearance(Vector3 origin, Vector3 direction, float max)
    {
        int count = Physics.SphereCastNonAlloc(origin, .22f, direction, hits, max, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = max;
        for (int i = 0; i < count; i++)
        {
            var c = hits[i].collider;
            if (c == null || Ignored(c.transform) || hits[i].distance <= 0f) continue;
            best = Mathf.Min(best, hits[i].distance);
        }
        return best;
    }

    private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    private void HideWalker(bool hide)
    {
        if (hide)
        {
            if (walker == null) return;
            foreach (var r in walker.GetComponentsInChildren<Renderer>(true))
                if (!hiddenWalker.ContainsKey(r)) { hiddenWalker.Add(r, r.forceRenderingOff); r.forceRenderingOff = true; }
            return;
        }
        foreach (var entry in hiddenWalker) if (entry.Key != null) entry.Key.forceRenderingOff = entry.Value;
        hiddenWalker.Clear();
    }

    // Soft studio light: a key from the camera's upper left and a rim from
    // behind the car. No shadows; disabled outside the menu.
    private void EnsureStudio()
    {
        if (key == null)
        {
            var go = new GameObject("Showroom key light");
            go.transform.SetParent(transform, false);
            key = go.AddComponent<Light>();
            key.type = LightType.Spot; key.color = new Color(1f, .97f, .93f);
            key.range = 14f; key.spotAngle = 70f; key.innerSpotAngle = 35f; key.shadows = LightShadows.None;
            key.renderMode = LightRenderMode.ForcePixel;
        }
        if (rim == null)
        {
            var go = new GameObject("Showroom rim light");
            go.transform.SetParent(transform, false);
            rim = go.AddComponent<Light>();
            rim.type = LightType.Spot; rim.color = new Color(.78f, .9f, 1f);
            rim.range = 12f; rim.spotAngle = 80f; rim.innerSpotAngle = 45f; rim.shadows = LightShadows.None;
            rim.renderMode = LightRenderMode.ForcePixel;
        }
        if (probe == null)
        {
            var go = new GameObject("Showroom reflection");
            go.transform.SetParent(null, false);
            probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = 128; probe.hdr = true; probe.importance = 20;
            probe.boxProjection = true; probe.blendDistance = 1.2f;
            probe.nearClipPlane = .2f; probe.farClipPlane = 30f;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.enabled = false;
        }
        lightWeight = 0f;
        SetStudio(0f);
    }

    private void RefreshProbe()
    {
        if (probe == null || target == null) return;
        // Capture the garage around the presented car from above the roof,
        // so the paint reflects the room's lights rather than the city sky.
        Vector3 c = target.TransformPoint(localBounds.center);
        probe.transform.position = c + Vector3.up * (localBounds.extents.y + 1.1f);
        probe.size = new Vector3(16f, 6f, 16f);
        probe.center = new Vector3(0f, -1.6f, 0f);
        probe.enabled = true;
        probe.RenderProbe();
    }

    private void UpdateStudio(Vector3 cameraPosition, Quaternion cameraRotation)
    {
        if (target == null || key == null || rim == null) return;
        Vector3 c = target.TransformPoint(localBounds.center);
        Vector3 k = cameraPosition + cameraRotation * new Vector3(-1.6f, 1.8f, -.4f);
        key.transform.SetPositionAndRotation(k, Quaternion.LookRotation(c - k, Vector3.up));
        Vector3 behind = c + Vector3.ProjectOnPlane(c - cameraPosition, Vector3.up).normalized * (localBounds.extents.z + 1.6f) + Vector3.up * 2.4f;
        rim.transform.SetPositionAndRotation(behind, Quaternion.LookRotation(c - behind, Vector3.up));
    }

    private void SetStudio(float weight)
    {
        float interiorDim = 1f - .75f * Smooth(interior);
        if (key != null) { key.intensity = 1.35f * weight * interiorDim; key.enabled = weight > .001f; }
        if (rim != null) { rim.intensity = 1.1f * weight * interiorDim; rim.enabled = weight > .001f; }
        if (probe != null && weight <= .001f) probe.enabled = false;
    }

    private void OnDisable() { if (active) Restore(); }
    private void OnDestroy()
    {
        if (probe != null) Destroy(probe.gameObject);
    }
}
