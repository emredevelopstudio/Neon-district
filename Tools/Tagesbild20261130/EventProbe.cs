// In-game city sprint probe. Runs only in the isolated player copy started by event_probe.py (own product name = own
// save folder and registry key) when NEON_EVENT_PROBE names an output folder.
// Flow: main menu -> load the prepared save (car on the staging point of a sprint) -> start marker and start prompt ->
// start -> every gate at 150 km/h -> result -> "Nochmal fahren" -> abort -> free driving. Logs EVENTPROBE lines.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

public sealed class EventProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static string output; static float lastProgress;
    Assembly game; Component car, sprint; Rigidbody body; object route; Type terrain;

    public static void Install()
    {
        output = Environment.GetEnvironmentVariable("NEON_EVENT_PROBE");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        var probe = new GameObject("EventProbe"); DontDestroyOnLoad(probe); probe.AddComponent<EventProbe>();
    }
    static void Log(string line) { lastProgress = Time.realtimeSinceStartup; Debug.Log("EVENTPROBE " + line); }
    void Update() { if (lastProgress > 0f && Time.realtimeSinceStartup - lastProgress > 240f) { lastProgress = 0f; Fail("no progress"); } }
    void Fail(string why) { Log("FAIL " + why); Application.Quit(2); }

    static object Get(object owner, string name)
    {
        var type = owner as Type ?? owner.GetType(); var target = owner is Type ? null : owner;
        for (var t = type; t != null; t = t.BaseType)
        {
            var property = t.GetProperty(name, Any); if (property != null) return property.GetValue(target);
            // Members transplanted into the game DLL carry no property metadata, only their getter.
            var getter = t.GetMethod("get_" + name, Any, null, Type.EmptyTypes, null); if (getter != null) return getter.Invoke(target, null);
            var field = t.GetField(name, Any); if (field != null) return field.GetValue(target);
        }
        return "n/a";
    }
    string State() => "active=" + Get(sprint, "IsActive") + " hud=" + Get(sprint, "HudLevel") + " text=\"" + Get(sprint, "result") + "\" offersRestart=" + Get(sprint, "OffersRestart") +
        " markers=" + Get(game.GetType("NeonEventGuide") ?? typeof(EventProbe), "StartMarkers") + " guideGates=" + Get(game.GetType("NeonEventGuide") ?? typeof(EventProbe), "GuideGates");
    Vector3 Pose(float s, out Quaternion heading)
    {
        var args = new object[] { s, null }; Vector2 p = (Vector2)route.GetType().GetMethod("At", Any).Invoke(route, args); Vector2 f = (Vector2)args[1];
        heading = Quaternion.LookRotation(new Vector3(f.x, 0, f.y));
        float y = (float)terrain.GetMethod("RoadReferenceHeight", Any).Invoke(null, new object[] { p.x, p.y });
        return new Vector3(p.x, y + .62f, p.y);
    }
    void Place(Vector3 p, Quaternion h) { body.position = p; body.rotation = h; car.transform.SetPositionAndRotation(p, h); }
    IEnumerator Shot(string name) { ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png")); yield return null; yield return null; }
    static long Credits(Type save)
    {
        try { var garage = Get(save, "LocalGarage"); var value = Get(garage, "Credits"); return Convert.ToInt64(value is string ? -1 : value); } catch { return -1; }
    }

    IEnumerator Start()
    {
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        Type menuType = game.GetType("NeonPauseMenu"), saveType = game.GetType("NeonSaveSystem"), carType = game.GetType("PrototypeCarController"),
            loadingType = game.GetType("NeonWorldLoading"), sprintType = game.GetType("NeonCitySprintController");
        terrain = game.GetType("NeonExactMapTerrain");
        Log("start");
        float deadline = Time.realtimeSinceStartup + 300f; Component menu;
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
            car = (Component)FindAnyObjectByType(carType); body = car != null ? car.GetComponent<Rigidbody>() : null;
            sprint = car != null ? car.GetComponent(sprintType) : null;
            if (body != null && sprint != null && !body.isKinematic && !(Get(saveType, "LocalGarage") is string) && Get(saveType, "LocalGarage") != null && !(bool)Get(loadingType, "IsLoading")) break;
            if (Time.realtimeSinceStartup > deadline) { Fail("world with the saved car not reached"); yield break; }
            yield return new WaitForSecondsRealtime(.5f);
        }
        Log("world ready at " + body.position);
        // NEON_EVENT_NIGHT=1: play the session at night (night-only systems after a real scene change).
        if (Environment.GetEnvironmentVariable("NEON_EVENT_NIGHT") == "1")
        {
            var lighting = FindAnyObjectByType(game.GetType("NeonCityLighting"));
            if (lighting != null) game.GetType("NeonCityLighting").GetMethod("SetNight", Any).Invoke(lighting, new object[] { true });
            Log("night set=" + (lighting != null));
        }
        var book = Get(game.GetType("NeonCitySprintData"), "Current"); var routes = (Array)Get(book, "routes");
        string wanted = Environment.GetEnvironmentVariable("NEON_EVENT_ROUTE") ?? "ostachsenlauf";
        foreach (var r in routes) if ((string)Get(r, "id") == wanted) route = r;
        float length = (float)Get(route, "Length"); Vector2 staging = (Vector2)Get(route, "Staging");
        var start = Pose(0, out var heading); var stage = new Vector3(staging.x, start.y, staging.y);
        yield return new WaitForSecondsRealtime(4f);
        long before = Credits(saveType);
        // Approach: the marker from 40 m in front of the line, then the car on the staging point with the start prompt.
        body.isKinematic = true; Place(stage - heading * Vector3.forward * 40f, heading);
        yield return new WaitForSecondsRealtime(2.5f);
        Log("approach " + State()); yield return Shot("Event-Anfahrt");
        Place(stage, heading);
        yield return new WaitForSecondsRealtime(2.5f);
        Log("on the line " + State()); yield return Shot("Event-Startlinie");
        bool accepted = (bool)sprintType.GetMethod("StartRoute", Any).Invoke(sprint, new object[] { route, false });
        Log("start accepted=" + accepted + " " + State());
        if (!accepted) { Fail("sprint did not start"); yield break; }
        float s = -14f, began = Time.time; bool shot = false; int frames = 0; float slowest = 0f;
        while (s < length + 30f && Time.time < began + 120f)
        {
            // A long frame must not make the test car jump past a gate.
            s += 41.7f * Mathf.Min(Time.deltaTime, .05f); frames++; slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
            var p = Pose(Mathf.Clamp(s, 0f, length), out var h);
            if (s < 0) p = Vector3.Lerp(stage, start, 1f + s / 14f); if (s > length) p += h * Vector3.forward * (s - length);
            Place(p, h);
            yield return null;
            if (!shot && s > length * .34f) { shot = true; Log("running s=" + s.ToString("F0") + " " + State()); yield return Shot("Event-Checkpoint"); }
            if (shot && !(bool)Get(sprint, "IsActive") && s < length - 5f) { Log("ended early at s=" + s.ToString("F0") + " " + State()); break; }
        }
        Log("after the line seconds=" + (Time.time - began).ToString("F1") + " frames=" + frames + " slowestFrameMs=" + (slowest * 1000f).ToString("F0") + " " + State());
        yield return new WaitForSecondsRealtime(1.2f);
        Log("result credits " + before + " -> " + Credits(saveType) + " " + State()); yield return Shot("Event-Ziel");
        // "Nochmal fahren"
        var again = sprintType.GetMethod("Again", Any);
        if (again != null && Get(sprint, "OffersRestart") is bool offered && offered)
        {
            float asked = Time.realtimeSinceStartup;
            ((MonoBehaviour)sprint).StartCoroutine((IEnumerator)again.Invoke(sprint, new object[] { route }));
            yield return null;
            // Where the time goes: the loading screen (world streaming round the start) versus the frames after it.
            int waitFrames = 0; float longest = 0f, last = Time.realtimeSinceStartup, loadedAt = -1f;
            while (Get(sprint, "Restarting") is bool busy && busy && Time.realtimeSinceStartup < asked + 90f)
            {
                yield return null; waitFrames++; float now = Time.realtimeSinceStartup; longest = Mathf.Max(longest, now - last); last = now;
                if (loadedAt < 0f && !(bool)Get(loadingType, "IsLoading")) loadedAt = now - asked;
            }
            Log("restart frames=" + waitFrames + " longestFrameS=" + longest.ToString("F2") + " loadingEndedS=" + loadedAt.ToString("F1"));
            yield return new WaitForSecondsRealtime(1.5f);
            Log("restart seconds=" + (Time.realtimeSinceStartup - asked).ToString("F1") + " distanceToStaging=" + new Vector2(body.position.x - staging.x, body.position.z - staging.y).magnitude.ToString("F1") +
                " loading=" + Get(loadingType, "IsLoading") + " " + State());
            yield return Shot("Event-Neustart");
        }
        else Log("restart not offered " + State());
        // Abort: gate and guidance must be gone, then the HUD returns to free driving.
        if ((bool)Get(sprint, "IsActive")) sprintType.GetMethod("End", Any).Invoke(sprint, new object[] { false });
        yield return new WaitForSecondsRealtime(1f);
        var gate = Get(sprint, "gate") as GameObject;
        Log("aborted gateVisible=" + (gate != null && gate.activeSelf) + " " + State());
        yield return new WaitForSecondsRealtime(6.5f);
        body.isKinematic = false;
        yield return new WaitForSecondsRealtime(1.5f);
        Log("free driving kinematic=" + body.isKinematic + " " + State());
        Debug.Log("EventProbe COMPLETE");
        Application.Quit(0);
    }
}
