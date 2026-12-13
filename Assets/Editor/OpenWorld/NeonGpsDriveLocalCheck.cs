#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Real WheelCollider driving with scripted controller input. The car is placed
// once per independent route, after its destination chunks have streamed in.
[InitializeOnLoad]
public static class NeonGpsDriveLocalCheck
{
    private const string Running = "NeonDistrict.GpsDriveLocalCheck";
    static NeonGpsDriveLocalCheck() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity", OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
            new GameObject("GPS physics drive check").AddComponent<NeonGpsDriveLocalRunner>();
    }
    public static void Finish(bool passed, string reason)
    {
        Debug.Log("GPS PHYSICS DRIVE " + (passed ? "PASS: " : "FAIL: ") + reason);
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        EditorApplication.Exit(passed ? 0 : 1);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonGpsDriveLocalRunner : MonoBehaviour
{
    private PrototypeCarController car;
    private Rigidbody body;
    private NeonWorldStreamer streamer;
    private FieldInfo throttle, steering, brake, handbrake;
    private Vector3[] path;
    private int segment, routeIndex, samples, grounded, fixedSteps, gpsChecks;
    private float distance, lastLog, lastSample, lastGps, lastMoved, lastProgress;
    private Vector3 previous;
    private bool driving, done;
    private readonly string[] names = { "motorway eastbound", "mountain forward" };
    private IEnumerator Start()
    {
        for (int i = 0; i < 10; i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        throttle = typeof(PrototypeCarController).GetField("throttle", flags);
        steering = typeof(PrototypeCarController).GetField("steering", flags);
        brake = typeof(PrototypeCarController).GetField("braking", flags);
        handbrake = typeof(PrototypeCarController).GetField("handbraking", flags);
        if (body == null || streamer == null || throttle == null || steering == null || brake == null || handbrake == null)
        { Fail("car, streamed world or controller input missing"); yield break; }
        int firstRoute = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-gps-mountain-only") >= 0 ? 1 : 0;
        for (routeIndex = firstRoute; routeIndex < names.Length; routeIndex++)
        {
            if (routeIndex == 0)
            {
                var points = new List<Vector3>();
                for (float x = -2850f; x <= 1850f; x += 10f) points.Add(NeonPhase5A3Highway.LanePoint(x, -1, 1));
                path = points.ToArray();
            }
            else path = NeonPhase5A3MountainRoad.GetLane(true);
            var anchor = new GameObject("GPS test streaming anchor");
            streamer.player = anchor.transform; anchor.transform.position = path[0];
            body.isKinematic = true; car.enabled = false;
            var ready = typeof(NeonWorldMap).GetMethod("NeighborhoodReady", BindingFlags.Static | BindingFlags.NonPublic);
            if (ready == null) { Fail("stream readiness check missing"); yield break; }
            float deadline = Time.realtimeSinceStartup + 120f;
            while (!(bool)ready.Invoke(null, new object[] { streamer, path[0] }) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!(bool)ready.Invoke(null, new object[] { streamer, path[0] })) { Fail(names[routeIndex] + " stream timeout"); yield break; }
            Vector3 direction = path[1] - path[0]; direction.y = 0f;
            body.position = path[0] + Vector3.up * .8f; body.rotation = Quaternion.LookRotation(direction);
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms(); streamer.player = car.transform; Destroy(anchor);
            body.isKinematic = false; car.enabled = true; car.EngineRunning = true;
            segment = samples = grounded = fixedSteps = gpsChecks = 0; distance = 0f; previous = body.position;
            lastMoved = lastProgress = Time.time; lastGps = lastSample = lastLog = 0f;
            Time.timeScale = 3f; driving = true;
            Debug.Log("GPS PHYSICS DRIVE START: " + names[routeIndex] + "; one initial placement, real WheelColliders and scripted controller inputs");
            while (driving && !done) yield return null;
            if (done) yield break;
        }
        Time.timeScale = 1f;
        NeonGpsDriveLocalCheck.Finish(true, (firstRoute == 0 ? "both complete routes" : "mountain route") + "; real vehicle physics with scripted inputs, one setup placement per route; not manual keyboard driving");
    }
    private void FixedUpdate()
    {
        if (!driving || done) return;
        fixedSteps++;
        foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { grounded++; break; }
    }
    private void LateUpdate()
    {
        if (!driving || done) return;
        Vector3 p = body.position;
        distance += Vector3.Distance(previous, p); previous = p;
        if (car.SpeedKmh > 1f) lastMoved = Time.time;
        Vector2 pos = new Vector2(p.x, p.z);
        Vector2 a = new Vector2(path[segment].x, path[segment].z), b = new Vector2(path[segment+1].x, path[segment+1].z);
        Vector2 step = b-a; float length = step.magnitude; Vector2 dir = step/length;
        float progress = Vector2.Dot(pos-a, dir);
        while (segment+2 < path.Length && progress >= length - 1f)
        {
            segment++; lastProgress = Time.time;
            a = new Vector2(path[segment].x, path[segment].z); b = new Vector2(path[segment+1].x, path[segment+1].z);
            step = b-a; length = step.magnitude; dir = step/length; progress = Vector2.Dot(pos-a, dir);
        }
        float remainingLook = Mathf.Clamp(7f + car.SpeedKmh*.1f, 9f, 15f);
        Vector2 target = a + dir * Mathf.Max(0f, progress);
        int idx = segment; float along = Mathf.Max(0f, progress);
        while (remainingLook > 0f && idx + 1 < path.Length)
        {
            Vector2 start = new Vector2(path[idx].x,path[idx].z), end = new Vector2(path[idx+1].x,path[idx+1].z);
            float len = Vector2.Distance(start,end), available = Mathf.Max(0f,len-along), take = Mathf.Min(available,remainingLook);
            target = start + (end-start).normalized * (along+take); remainingLook -= take;
            if (remainingLook > 0f) { idx++; along=0f; }
        }
        Vector2 delta = target-pos;
        float desired = Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
        float alpha = Mathf.DeltaAngle(body.rotation.eulerAngles.y,desired)*Mathf.Deg2Rad;
        float angle = Mathf.Atan2(2f*2.56f*Mathf.Sin(alpha),Mathf.Max(1f,delta.magnitude))*Mathf.Rad2Deg;
        float limit = car.maximumSteeringAngle/(1f+.00012f*car.SpeedKmh*car.SpeedKmh);
        float turn = Mathf.Clamp(angle/Mathf.Max(1f,limit),-1f,1f);
        float desiredSpeed = routeIndex == 0 ? 65f : 35f;
        throttle.SetValue(car,car.SpeedKmh < desiredSpeed-2f ? .7f : 0f);
        steering.SetValue(car,turn); brake.SetValue(car,car.SpeedKmh > desiredSpeed+2f); handbrake.SetValue(car,false);
        if (Time.time >= lastSample + .5f)
        {
            lastSample = Time.time; samples++;
            bool supported = false;
            foreach (RaycastHit hit in Physics.RaycastAll(p+Vector3.up,Vector3.down,4f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if (hit.collider != null && (routeIndex == 0 ? hit.collider.GetComponentInParent<NeonPhase5A3HighwayOwner>() != null :
                    hit.collider.GetComponentInParent<NeonPhase5A3MountainMeshOwner>() != null ||
                    (p.x < 3008f && hit.collider.GetComponentInParent<NeonRoadMeshLifetime>() != null))) { supported = true; break; }
            if (!supported) { Fail("left expected road at " + p.ToString("F1") + " segment=" + segment); return; }
        }
        if (Time.time >= lastGps + 30f)
        {
            lastGps = Time.time; gpsChecks++;
            Vector3 end = path[path.Length-5];
            if (!new NeonGpsRoute().Calculate(p,new Vector2(end.x,end.z),NeonGpsRoute.TargetLevel.Upper))
            { Fail("GPS unavailable while on " + names[routeIndex] + " at " + p.ToString("F1")); return; }
        }
        if (Time.time >= lastLog+30f)
        { lastLog=Time.time; Debug.Log($"GPS PHYSICS DRIVE progress {names[routeIndex]} segment={segment}/{path.Length-1} distance={distance:F0}m speed={car.SpeedKmh:F1} position={p.ToString("F1")}"); }
        if (Time.time-lastMoved > 30f || Time.time-lastProgress > 60f) { Fail("vehicle stopped or lost route at " + p.ToString("F1")); return; }
        if (segment >= path.Length-5)
        {
            if (samples < 10 || gpsChecks < 2 || fixedSteps == 0 || grounded < fixedSteps*.75f) { Fail("insufficient actual drive or wheel contact"); return; }
            Debug.Log($"GPS PHYSICS DRIVE ROUTE PASS: {names[routeIndex]} distance={distance:F0}m samples={samples} GPS={gpsChecks} grounded={grounded}/{fixedSteps}");
            throttle.SetValue(car,0f); steering.SetValue(car,0f); brake.SetValue(car,true); driving=false;
        }
    }
    private void Fail(string reason)
    { if (done) return; done=true; driving=false; Time.timeScale=1f; NeonGpsDriveLocalCheck.Finish(false, names[Mathf.Clamp(routeIndex,0,names.Length-1)] + ": " + reason); }
}
#endif
