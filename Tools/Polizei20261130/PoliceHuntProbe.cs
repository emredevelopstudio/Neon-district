// In-game police chase probe (Claude, 30.11.2026). Runs only in an isolated player copy started by polizei_probe.sh
// (own product name = own save folder and registry key) when NEON_POLICE_PROBE names an output folder.
// Flow: main menu -> load the prepared save (Heat 3 at the police QA spot) -> move the car onto open ground near the
// road -> phase "stand": the patrols must cross the grass and arrest the standing car -> phase "run": Heat 3 again,
// a short straight run over open ground, then stop; the patrols must follow. Logs POLICEHUNT lines once per second.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

public sealed class PoliceHuntProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static string output;
    Assembly game;
    Type patrolType, roadType;
    Component car, heat;
    Rigidbody body;
    Vector3 runDirection;
    float runFree;
    bool driving, holdBrake, stopForBlock;
    int seenMoves, maxUnits;
    Vector3 roadStart;
    Vector3 spot;
    Component damage;
    float driveSpeed;
    readonly StringBuilder summary = new StringBuilder();
    readonly Dictionary<int, float> closest = new Dictionary<int, float>();
    readonly Dictionary<int, float> farthestAfter = new Dictionary<int, float>();

    public static void Install()
    {
        output = Environment.GetEnvironmentVariable("NEON_POLICE_PROBE");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        var probe = new GameObject("PoliceHuntProbe");
        DontDestroyOnLoad(probe);
        probe.AddComponent<PoliceHuntProbe>();
    }

    static float lastProgress;
    static void Log(string line) { lastProgress = Time.realtimeSinceStartup; Debug.Log("POLICEHUNT " + line); }

    // Watchdog: a failed coroutine (exception) leaves the game running; end it when no progress is logged for 6 minutes.
    void Update()
    {
        if (lastProgress > 0f && Time.realtimeSinceStartup - lastProgress > 360f) { lastProgress = 0f; Fail("no progress"); }
    }

    void Fail(string why)
    {
        Log("FAIL " + why);
        Debug.Log("PoliceHuntProbe COMPLETE");
        Application.Quit(2);
    }

    static object Get(object owner, string name)
    {
        var type = owner as Type ?? owner.GetType();
        var target = owner is Type ? null : owner;
        for (var t = type; t != null; t = t.BaseType)
        {
            var property = t.GetProperty(name, Any);
            if (property != null) return property.GetValue(target);
            // Methods transplanted into the game DLL carry no property metadata, only their getter.
            var getter = t.GetMethod("get_" + name, Any, null, Type.EmptyTypes, null);
            if (getter != null) return getter.Invoke(target, null);
            var field = t.GetField(name, Any);
            if (field != null) return field.GetValue(target);
        }
        throw new MissingMemberException(type.Name, name);
    }

    IEnumerator Start()
    {
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        patrolType = game.GetType("NeonPolicePatrol");
        roadType = game.GetType("NeonRoadFastTravel");
        Type menuType = game.GetType("NeonPauseMenu"), saveType = game.GetType("NeonSaveSystem"),
            carType = game.GetType("PrototypeCarController"), loadingType = game.GetType("NeonWorldLoading");
        Log("start");
        float deadline = Time.realtimeSinceStartup + 300f;
        Component menu;
        while (true)
        {
            menu = (Component)FindAnyObjectByType(menuType);
            if (menu != null && (bool)Get(menu, "MainMenuOpen")) break;
            if (Time.realtimeSinceStartup > deadline) { Fail("main menu not reached"); yield break; }
            yield return new WaitForSecondsRealtime(.5f);
        }
        yield return new WaitForSecondsRealtime(1.5f);
        menu.SendMessage("ActivateGarageItem", 0);
        yield return new WaitForSecondsRealtime(.5f);
        menu.SendMessage("LoadGarageSave");
        Log("menu: save loading");
        deadline = Time.realtimeSinceStartup + 300f;
        while (true)
        {
            car = (Component)FindAnyObjectByType(carType);
            body = car != null ? car.GetComponent<Rigidbody>() : null;
            heat = car != null ? car.GetComponent(game.GetType("NeonCityHeatSystem")) : null;
            if (body != null && heat != null && !body.isKinematic && Get(saveType, "LocalGarage") != null &&
                !(bool)Get(loadingType, "IsLoading")) break;
            if (Time.realtimeSinceStartup > deadline) { Fail("world with the saved car not reached"); yield break; }
            yield return new WaitForSecondsRealtime(.5f);
        }
        Log($"world ready at {body.position}");
        roadStart = body.position;
        yield return new WaitForSecondsRealtime(3f);

        damage = car.GetComponent(game.GetType("VehicleDamageController"));
        if (!FindOpenGround(body.position, out spot, out runDirection, out runFree))
        { Fail("no open ground near the QA spot"); yield break; }
        Teleport(spot, runDirection);
        Log($"open ground {spot} run direction {runDirection} free {runFree:F0} m");
        yield return new WaitForSecondsRealtime(2f);
        holdBrake = true;
        SetHeat(3);

        yield return Phase("stand", 60f, true);
        Capture("stand-end");

        // Road chase at Heat 3: straight along the road at 90 km/h, so patrols can ram and a roadblock can appear
        // ahead; the car stops in front of a roadblock (or at the end of the straight) and waits for the arrest.
        if (!Ground(roadStart, roadStart.y, out var roadGround) || !FindRoadRun(roadGround.point, out var roadDirection, out float roadFree))
        { Fail("no straight road at the QA spot"); yield break; }
        Teleport(roadGround.point, roadDirection);
        Log($"road run direction {roadDirection} free {roadFree:F0} m");
        yield return new WaitForSeconds(1f);
        SetHeat(3);
        closest.Clear();
        farthestAfter.Clear();
        yield return Phase("road-wait", 40f, false, 120f);
        closest.Clear();
        farthestAfter.Clear();
        runDirection = roadDirection;
        Log($"road run starts, nearest patrol {Nearest():F0} m");
        driveSpeed = 25f;
        holdBrake = false;
        stopForBlock = true;
        driving = true;
        yield return Phase("road", Mathf.Clamp((roadFree - 60f) / 25f, 3f, 24f), false);
        driving = false;
        driveSpeed = 0f;
        holdBrake = true;
        yield return Phase("road-stop", 40f, true);
        Capture("road-end");
        string moves = ((seenMoves & 2) != 0 ? "PIT " : "") + ((seenMoves & 4) != 0 ? "Block " : "") +
                       ((seenMoves & 8) != 0 ? "Ram " : "") + ((seenMoves & 16) != 0 ? "Roadblock " : "");
        summary.Append(" moves seen: " + moves + "max patrols " + maxUnits + ";");

        Log("RESULT " + summary.ToString().Trim());
        Debug.Log("PoliceHuntProbe COMPLETE");
        yield return new WaitForSecondsRealtime(1f);
        Application.Quit(0);
    }

    void Hold()
    {
        if (holdBrake && !driving && car != null) car.GetType().GetField("handbraking", Any)?.SetValue(car, true);
    }

    void LateUpdate() => Hold();

    void FixedUpdate()
    {
        if (body == null) return;
        Hold();
        if (driving)
        {
            var v = runDirection * driveSpeed;
            v.y = body.linearVelocity.y;
            body.linearVelocity = v;
            body.angularVelocity = Vector3.zero;
        }
    }

    IEnumerator Phase(string name, float seconds, bool stopOnArrest, float untilNear = 0f)
    {
        object pursuit = Get(heat, "pursuit");
        float end = Time.time + seconds, nextLog = 0f, started = Time.time;
        bool capturedNear = false, capturedBlock = false, arrested = false;
        float arrestAt = -1f;
        while (Time.time < end)
        {
            pursuit = Get(heat, "pursuit");
            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 1f;
                var line = new StringBuilder($"{name} t={Time.time - started:F0}s car={body.linearVelocity.magnitude * 3.6f:F0}km/h" +
                    (damage != null ? $" zustand={(float)Get(damage, "HealthFraction") * 100f:F0}%" : ""));
                if (pursuit != null)
                    line.Append($" state={Get(pursuit, "State")} arrest={(float)Get(pursuit, "ArrestProgress"):F2} contact={Get(pursuit, "HasContact")}");
                int active = 0;
                foreach (Component unit in FindObjectsByType(patrolType, FindObjectsSortMode.None))
                {
                    var road = (Vector3)Get(unit, "RoadPosition");
                    int moveNow = (int)Get(unit, "Move");
                    seenMoves |= 1 << moveNow;
                    var gap = road - body.position;
                    gap.y = 0f;
                    float d = gap.magnitude;
                    int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(unit);
                    bool retiring = (bool)Get(unit, "Retiring");
                    if (!retiring) active++;
                    if (!retiring)
                    {
                        closest[id] = closest.TryGetValue(id, out var c) ? Mathf.Min(c, d) : d;
                        farthestAfter[id] = Mathf.Max(farthestAfter.TryGetValue(id, out var f) ? f : 0f, d - closest[id]);
                    }
                    line.Append($" | #{id % 1000} {d:F0}m {(float)Get(unit, "Speed") * 3.6f:F0}km/h {(OnRoad(road) ? "road" : "OFFROAD")}" +
                                $" move={Get(unit, "Move")}{(retiring ? " retiring" : "")}");
                    if (!capturedNear && !retiring && d < 45f && !OnRoad(road)) { capturedNear = true; Capture(name + "-offroad"); }
                    if (moveNow == 4 && !capturedBlock && d < 120f) { capturedBlock = true; Capture(name + "-roadblock"); }
                }
                maxUnits = Mathf.Max(maxUnits, active);
                Log(line.ToString());
            }
            if (pursuit != null && (bool)Get(pursuit, "Detained") && !arrested) { arrested = true; arrestAt = Time.time - started; }
            if (stopOnArrest && pursuit != null && (float)Get(pursuit, "ArrestProgress") > .5f && !capturedNear)
            { capturedNear = true; Capture(name + "-arrest"); }
            if (stopOnArrest && (arrested || HeatLevel() == 0)) break;
            if (untilNear > 0f && Nearest() < untilNear) break;
            if (stopForBlock && driving && RoadblockAhead(90f)) { driving = false; holdBrake = true; Log("roadblock ahead: braking"); }
            yield return null;
        }
        float best = closest.Count > 0 ? closest.Values.Min() : float.PositiveInfinity;
        float away = farthestAfter.Count > 0 ? farthestAfter.Values.Max() : 0f;
        summary.Append($" {name}: closest={best:F0}m arrested={(arrested || HeatLevel() == 0)}" +
                       $"{(arrestAt >= 0 ? $" after {arrestAt:F0}s" : "")} maxDriftAway={away:F0}m;");
        Log($"phase {name} done: closest {best:F0} m, largest distance gain after closest approach {away:F0} m");
    }

    bool RoadblockAhead(float within)
    {
        foreach (Component unit in FindObjectsByType(patrolType, FindObjectsSortMode.None))
        {
            if ((int)Get(unit, "Move") != 4) continue;
            var gap = (Vector3)Get(unit, "RoadPosition") - body.position;
            gap.y = 0f;
            float along = Vector3.Dot(gap, runDirection);
            if (along > 0f && along < within && Mathf.Abs(Vector3.Dot(gap, Vector3.Cross(Vector3.up, runDirection))) < 15f) return true;
        }
        return false;
    }

    // Longest straight run along road surface from a point on the road.
    bool FindRoadRun(Vector3 start, out Vector3 direction, out float free)
    {
        direction = Vector3.forward; free = 0f;
        for (int d = 0; d < 36; d++)
        {
            var dir = Quaternion.Euler(0f, d * 10f, 0f) * Vector3.forward;
            float run = FreeRun(start, dir, 700f, true);
            if (run > free) { free = run; direction = dir; }
        }
        return free >= 120f;
    }

    float Nearest()
    {
        float best = float.PositiveInfinity;
        foreach (Component unit in FindObjectsByType(patrolType, FindObjectsSortMode.None))
        {
            if ((bool)Get(unit, "Retiring")) continue;
            var gap = (Vector3)Get(unit, "RoadPosition") - body.position;
            gap.y = 0f;
            best = Mathf.Min(best, gap.magnitude);
        }
        return best;
    }

    int HeatLevel()
    {
        var garage = Get(game.GetType("NeonSaveSystem"), "LocalGarage");
        if (garage == null) return -1;
        var state = Get(garage, "NightHeat");
        return (int)state.GetType().GetField("level", Any).GetValue(state);
    }

    void SetHeat(int level)
    {
        var garage = Get(game.GetType("NeonSaveSystem"), "LocalGarage");
        var property = garage.GetType().GetProperty("NightHeat", Any);
        object state = Activator.CreateInstance(property.PropertyType);
        state.GetType().GetField("level", Any).SetValue(state, level);
        state.GetType().GetField("peak", Any).SetValue(state, level);
        property.SetValue(garage, state);
        Log("heat set to " + level);
    }

    bool OnRoad(Vector3 road)
    {
        float nearest = 4f;
        Collider surface = null;
        foreach (var hit in Physics.RaycastAll(road + Vector3.up * 1.5f, Vector3.down, nearest, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.attachedRigidbody == null && hit.distance < nearest) { nearest = hit.distance; surface = hit.collider; }
        return surface != null && (bool)roadType.GetMethod("IsRoadSurface", Any).Invoke(null, new object[] { surface });
    }

    bool Ground(Vector3 point, float reference, out RaycastHit ground)
    {
        ground = default;
        float nearest = 14f;
        bool found = false;
        foreach (var hit in Physics.RaycastAll(new Vector3(point.x, reference + 6f, point.z), Vector3.down, nearest, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.attachedRigidbody == null && hit.distance < nearest) { nearest = hit.distance; ground = hit; found = true; }
        return found;
    }

    // Open, flat, non-road ground near the start with the longest straight free run.
    bool FindOpenGround(Vector3 origin, out Vector3 spot, out Vector3 direction, out float free)
    {
        spot = origin; direction = Vector3.forward; free = 0f;
        bool any = false;
        foreach (float radius in new[] { 25f, 40f, 60f, 85f, 115f, 150f, 200f })
        {
            for (int a = 0; a < 24; a++)
            {
                float angle = a * 15f * Mathf.Deg2Rad;
                var point = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (!Ground(point, origin.y, out var hit) || hit.normal.y < .95f || Mathf.Abs(hit.point.y - origin.y) > 5f ||
                    (bool)roadType.GetMethod("IsRoadSurface", Any).Invoke(null, new object[] { hit.collider })) continue;
                if (Physics.CheckBox(hit.point + Vector3.up * 1.3f, new Vector3(3f, .75f, 5f), Quaternion.identity, ~0,
                        QueryTriggerInteraction.Ignore)) continue;
                for (int d = 0; d < 16; d++)
                {
                    var dir = Quaternion.Euler(0f, d * 22.5f, 0f) * Vector3.forward;
                    float run = FreeRun(hit.point, dir, 160f);
                    if (run <= free) continue;
                    free = run; spot = hit.point; direction = dir; any = true;
                }
                if (free >= 120f) return true;
            }
            if (any && free >= 70f) return true;
        }
        return any;
    }

    float FreeRun(Vector3 start, Vector3 direction, float look, bool road = false)
    {
        float clear = look;
        foreach (var hit in Physics.BoxCastAll(start + Vector3.up * 1.1f, new Vector3(1.4f, .5f, .2f), direction,
                     Quaternion.LookRotation(direction), look, ~0, QueryTriggerInteraction.Ignore))
            if (hit.distance > 0f && hit.normal.y < .55f && hit.collider.attachedRigidbody == null) clear = Mathf.Min(clear, hit.distance);
        float level = start.y;
        for (float s = 5f; s < clear; s += 5f)
        {
            if (!Ground(start + direction * s, level, out var ground) || ground.normal.y < .85f || Mathf.Abs(ground.point.y - level) > 1.2f ||
                road && !(bool)roadType.GetMethod("IsRoadSurface", Any).Invoke(null, new object[] { ground.collider }))
                return s - 5f;
            level = ground.point.y;
        }
        return clear;
    }

    void Teleport(Vector3 ground, Vector3 direction)
    {
        var rotation = Quaternion.LookRotation(direction);
        var position = ground + Vector3.up * .9f;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        car.transform.SetPositionAndRotation(position, rotation);
        body.position = position;
        body.rotation = rotation;
        Physics.SyncTransforms();
    }

    void Capture(string name)
    {
        string path = Path.Combine(output, name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        Log("screenshot " + path);
        StartCoroutine(Overhead(name + "-top"));
    }

    // A second picture from high above the car, so the patrols around it are visible.
    IEnumerator Overhead(string name)
    {
        var camera = Camera.main;
        if (camera == null) yield break;
        var follow = camera.GetComponents<MonoBehaviour>().Where(b => b.enabled && b.GetType().Name.Contains("Follow")).ToList();
        foreach (var b in follow) b.enabled = false;
        var keep = camera.transform.position;
        var keepRotation = camera.transform.rotation;
        float far = camera.farClipPlane;
        camera.transform.position = body.position + Vector3.up * 70f - runDirection * 35f;
        camera.transform.rotation = Quaternion.LookRotation(body.position - camera.transform.position);
        camera.farClipPlane = Mathf.Max(far, 400f);
        yield return null;
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
        yield return null;
        yield return null;
        camera.transform.SetPositionAndRotation(keep, keepRotation);
        camera.farClipPlane = far;
        foreach (var b in follow) b.enabled = true;
    }
}
