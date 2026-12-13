// Start probe (Claude, 01.12.2026; owner: "das Auto springt, rollt nicht mehr - direkt nach dem Start").
// Runs only in an isolated player copy started by start_probe.sh (own product name = own save folder and registry key)
// when NEON_START_PROBE names an output folder. Flow: main menu -> load the owner's save copy unchanged -> log the
// player car every .25 s for 12 s (position, velocity, wheels, foreign colliders touching the car) -> full throttle for
// 6 s -> quit. Lines start with STARTPROBE.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

public sealed class StartProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static string output;
    Assembly game; Component car; Rigidbody body; bool gas; FieldInfo fThrottle, fBraking, fHand;

    public static void Install()
    {
        output = Environment.GetEnvironmentVariable("NEON_START_PROBE");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        Application.runInBackground = true;   // an unfocused player window pauses otherwise (owner working beside it)
        var go = new GameObject("StartProbe"); DontDestroyOnLoad(go); go.AddComponent<StartProbe>();
    }
    static void Log(string s) => Debug.Log("STARTPROBE " + s);
    static object Get(object owner, string name)
    {
        var type = owner as Type ?? owner.GetType(); var target = owner is Type ? null : owner;
        for (var t = type; t != null; t = t.BaseType)
        {
            var p = t.GetProperty(name, Any); if (p != null) return p.GetValue(target);
            var g = t.GetMethod("get_" + name, Any, null, Type.EmptyTypes, null); if (g != null) return g.Invoke(target, null);
            var f = t.GetField(name, Any); if (f != null) return f.GetValue(target);
        }
        return null;
    }
    static string Path(Transform t) { var s = t.name; for (var p = t.parent; p != null && s.Length < 200; p = p.parent) s = p.name + "/" + s; return s; }

    IEnumerator Start()
    {
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        Type menuType = game.GetType("NeonPauseMenu"), carType = game.GetType("PrototypeCarController"), loadingType = game.GetType("NeonWorldLoading");
        Log("start"); Application.runInBackground = true;
        float deadline = Time.realtimeSinceStartup + 300f; Component menu;
        while (true)
        {
            menu = (Component)FindAnyObjectByType(menuType);
            if (menu != null && (bool)Get(menu, "MainMenuOpen")) break;
            if (Time.realtimeSinceStartup > deadline) { Log("FAIL main menu"); Application.Quit(2); yield break; }
            yield return new WaitForSecondsRealtime(.5f);
        }
        yield return new WaitForSecondsRealtime(1.5f);
        menu.SendMessage("ActivateGarageItem", 0); yield return new WaitForSecondsRealtime(.5f);
        menu.SendMessage("LoadGarageSave"); Log("save loading");
        deadline = Time.realtimeSinceStartup + 400f; bool sawLoading = false;
        while (true)
        {
            sawLoading |= (bool)Get(loadingType, "IsLoading");
            car = (Component)FindAnyObjectByType(carType); body = car != null ? car.GetComponent<Rigidbody>() : null;
            // the menu scene has a car at the origin: wait for the loaded world with the saved car far from it
            if (sawLoading && body != null && !(bool)Get(loadingType, "IsLoading") && body.position.magnitude > 50f) break;
            if (Time.realtimeSinceStartup > deadline) { Log("FAIL world"); Application.Quit(2); yield break; }
            yield return null;
        }
        var sel = car.GetComponent(game.GetType("VillaVehicleSelection"));
        Log("world ready: car " + (sel != null ? Get(sel, "ActiveVehicleId") : "?") + " at " + body.position.ToString("F3") + " kinematic " + body.isKinematic);
        Seating(); Wheels();
        fThrottle = carType.GetField("throttle", Any); fBraking = carType.GetField("braking", Any); fHand = carType.GetField("handbraking", Any);
        float t0 = Time.realtimeSinceStartup; int shot = 0; float[] shots = { 1f, 4f, 10f, 16f };
        while (Time.realtimeSinceStartup - t0 < 18f)
        {
            float t = Time.realtimeSinceStartup - t0;
            Sample("stand", t, t < .3f || Mathf.Repeat(t, 2f) < .26f);
            if (shot < shots.Length && t >= shots[shot]) { ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "stand-" + shots[shot] + "s.png")); shot++; }
            yield return new WaitForSecondsRealtime(.25f);
        }
        Solids("vor Gas");
        trace = true; traceT0 = Time.realtimeSinceStartup;
        gas = true; t0 = Time.realtimeSinceStartup; Log("full throttle");
        bool pair = false;
        while (Time.realtimeSinceStartup - t0 < 10f) { float t = Time.realtimeSinceStartup - t0; Sample("gas", t, true);
            if (!pair && body.linearVelocity.magnitude > 3.5f)
            {
                pair = true; Transform wheel = null;
                foreach (var tr in car.GetComponentsInChildren<Transform>(true)) if (tr.name == "Skyline Z-Tune rolling pivot 2") wheel = tr;
                var follow = (Behaviour)FindAnyObjectByType(game.GetType("PrototypeFollowCamera")); var cam = Camera.main;
                if (wheel != null && cam != null)
                {
                    if (follow != null) follow.enabled = false; sideWheel = wheel; sideCam = cam;
                    {
                        var sb = new StringBuilder("Am Hinterrad sichtbar:"); var ci = System.Globalization.CultureInfo.InvariantCulture;
                        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                        {
                            if (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff || r.GetType().Name == "ParticleSystemRenderer") continue;
                            var bb = r.bounds; if (bb.SqrDistance(wheel.position) > .04f) continue;
                            bool rolling = false; for (var q = r.transform; q != null; q = q.parent) if (q.name.Contains("rolling pivot")) { rolling = true; break; }
                            var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
                            sb.AppendFormat(ci, " [{0} | {1} | {2} | {3} | gr ({4:F2},{5:F2},{6:F2}) | {7}]", Path(r.transform), rolling ? "drehend" : "FEST", m != null ? m.name : r.GetType().Name, r.shadowCastingMode, bb.size.x, bb.size.y, bb.size.z, r.sharedMaterial != null ? r.sharedMaterial.name : "-");
                        }
                        Log(sb.ToString());
                    }
                    for (int k = 0; k < 4; k++) { yield return null; yield return null; ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "rad-" + k + ".png")); Log("Radbild " + k + " Rad lokal " + wheel.localEulerAngles.ToString("F0")); }
                    yield return null; sideWheel = null; if (follow != null) follow.enabled = true;
                }
            } yield return new WaitForSecondsRealtime(.25f); }
        gas = false; t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 2.5f) { Sample("roll", Time.realtimeSinceStartup - t0, true); yield return new WaitForSecondsRealtime(.25f); }
        Solids("Ende");
        trace = false; File.WriteAllText(System.IO.Path.Combine(output, "frames.txt"), frames.ToString());
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "gas-6s.png")); yield return new WaitForSecondsRealtime(.5f);
        gas = false; Log("COMPLETE"); yield return new WaitForSecondsRealtime(1f); Application.Quit(0);
    }

    // tyre seating: offset of each rolling pivot from the centre of its tyre tread (eccentric wheels make the body hop)
    void Seating()
    {
        var st = game.GetType("NeonTyreSeating"); if (st == null) { Log("Seating: Typ fehlt"); return; }
        var seat = car.GetComponentInChildren(st, true); if (seat == null) { Log("Seating: keine Komponente"); return; }
        var tread = st.GetField("tread", Any)?.GetValue(seat) as Vector3[][]; var hubs = st.GetField("hubs", Any)?.GetValue(seat) as Transform[];
        if (tread == null || hubs == null) { Log("Seating: Felder fehlen"); return; }
        var sb = new StringBuilder("Seating " + Path(seat.transform) + ":"); var ci = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < 4 && i < hubs.Length; i++)
        {
            var t = tread[i]; if (t == null || t.Length == 0) { sb.Append(" [" + i + " leer]"); continue; }
            Vector3 mn = t[0], mx = t[0]; foreach (var v in t) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
            Vector3 c = (mn + mx) * .5f; float rmin = float.MaxValue, rmax = 0f;
            foreach (var v in t) { float r = new Vector2(v.y, v.z).magnitude; rmin = Mathf.Min(rmin, r); rmax = Mathf.Max(rmax, r); }
            var wc = car.GetComponentsInChildren<WheelCollider>(false);
            sb.AppendFormat(ci, " [{0} {1}: Punkte {2} Mitte lokal ({3:F3},{4:F3},{5:F3}) Groesse ({6:F3},{7:F3},{8:F3}) Radius yz {9:F3}..{10:F3} | Rad r {11:F3}]", i, hubs[i].name, t.Length, c.x, c.y, c.z, mx.x - mn.x, mx.y - mn.y, mx.z - mn.z, rmin, rmax, i < wc.Length ? wc[i].radius : -1f);
        }
        Log(sb.ToString());
    }

    // which renderers carry the wheel geometry: rotating pieces under the rolling pivots vs the static remainder
    void Wheels()
    {
        var sb = new StringBuilder("Radteile:"); var ci = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!(r.name.StartsWith("Object_25") || r.name.StartsWith("Object_26") || r.name.Contains("rotating") || r.name.Contains("Wheel") || r.name.Contains("wheel"))) continue;
            var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null; long tri = 0; if (m != null) for (int s = 0; s < m.subMeshCount; s++) tri += m.GetIndexCount(s) / 3;
            bool rolling = false; for (var t = r.transform; t != null; t = t.parent) if (t.name.Contains("rolling pivot")) { rolling = true; break; }
            var c = car.transform.InverseTransformPoint(r.bounds.center);
            sb.AppendFormat(ci, " [{0} {1} {2} Dr {3} mesh {4} mitte ({5:F2},{6:F2},{7:F2}) gr ({8:F2},{9:F2},{10:F2})]", r.name, r.enabled && r.gameObject.activeInHierarchy ? "an" : "AUS", tri, rolling ? "drehend" : "FEST", m != null ? m.name : "-", c.x, c.y, c.z, r.bounds.size.x, r.bounds.size.y, r.bounds.size.z);
        }
        Log(sb.ToString());
    }

    // every active collider of the roadside dressing pool within 40 m of the car
    void Solids(string when)
    {
        var sb = new StringBuilder("Randbebauung " + when + ":");
        foreach (var c in FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
        {
            if (!c.enabled || !c.gameObject.activeInHierarchy) continue;
            if (c.transform.parent == null || c.transform.parent.name != "Roadside prop physics") continue;
            var d = c.bounds.center - body.position; if (d.magnitude > 40f) continue;
            sb.Append(" [" + c.name + " " + c.bounds.center.ToString("F2") + " " + c.bounds.size.ToString("F2") + " d " + d.magnitude.ToString("F1") + "]");
        }
        Log(sb.ToString());
    }

    // per-frame trace while driving: physics height, visible body height, camera, wheel travel
    bool trace; float traceT0; Transform visual, holder; System.Text.StringBuilder frames = new System.Text.StringBuilder();
    void Trace()
    {
        if (!trace || car == null) return;
        if (holder == null) { var sel = car.GetComponent(game.GetType("VillaVehicleSelection")); holder = car.transform.Find("Selected car - " + Get(sel, "ActiveVehicleId")); }
        if (visual == null && holder != null && holder.childCount > 0) visual = holder.GetChild(0);
        var cam = Camera.main; var ci = System.Globalization.CultureInfo.InvariantCulture;
        frames.AppendFormat(ci, "{0:F3} y{1:F4} vy{2:F3} kmh{3:F0}", Time.realtimeSinceStartup - traceT0, body.position.y, body.linearVelocity.y, body.linearVelocity.magnitude * 3.6f);
        if (holder != null) frames.AppendFormat(ci, " h{0:F4}", car.transform.InverseTransformPoint(holder.position).y);
        if (visual != null) frames.AppendFormat(ci, " v{0:F4}", car.transform.InverseTransformPoint(visual.position).y);
        if (cam != null) frames.AppendFormat(ci, " c{0:F4}", car.transform.InverseTransformPoint(cam.transform.position).y);
        foreach (var w in car.GetComponentsInChildren<WheelCollider>(false))
        {
            if (w.GetGroundHit(out var hit)) { float d = w.transform.InverseTransformPoint(hit.point).y + w.radius; frames.AppendFormat(ci, " {0:F3}", d); } else frames.Append(" L");
        }
        if (holder != null) foreach (Transform t in holder.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Skyline Z-Tune rolling pivot", StringComparison.Ordinal)) frames.AppendFormat(ci, " rot{0:F0}", t.localEulerAngles.x);
        frames.AppendLine();
    }

    Transform sideWheel; Camera sideCam;
    void LateUpdate()
    {
        if (sideWheel != null && sideCam != null)
        {
            Vector3 side = -car.transform.right; Vector3 p = sideWheel.position + side * 2.6f + Vector3.up * .25f;
            sideCam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(sideWheel.position - p));
        }
        Trace();
        if (!gas || car == null) return;   // the car reads keys in Update; FixedUpdate of the next frame sees these
        fThrottle?.SetValue(car, 1f); fBraking?.SetValue(car, false); fHand?.SetValue(car, false);
    }

    void Sample(string phase, float t, bool detail)
    {
        var sb = new StringBuilder();
        sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0} t={1:F2} ts {11} pause {12} pos {2} v {3} ({4:F1} km/h) w {5} kin {6} sleep {7} rpm {8} gear {9} engine {10}",
            phase, t, body.position.ToString("F3"), body.linearVelocity.ToString("F2"), body.linearVelocity.magnitude * 3.6f, body.angularVelocity.ToString("F2"),
            body.isKinematic, body.IsSleeping(), Get(car, "EngineRpm"), Get(car, "GearLabel"), Get(car, "EngineRunning"), Time.timeScale, Get(game.GetType("NeonPauseMenu"), "IsPaused"));
        var wheels = car.GetComponentsInChildren<WheelCollider>(false);
        foreach (var w in wheels)
        {
            bool g = w.GetGroundHit(out var hit);
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " | {0} {1} rpm {2:F0} brake {3:F0} motor {4:F0}{5}", w.name, g ? "Boden" : "LUFT", w.rpm, w.brakeTorque, w.motorTorque,
                g && detail ? " auf " + (hit.collider != null ? hit.collider.name : "?") + " f " + hit.force.ToString("F0") : "");
        }
        if (detail)
        {
            var own = new HashSet<Collider>(car.GetComponentsInChildren<Collider>(true));
            Bounds b = new Bounds(body.position, Vector3.zero); bool any = false;
            foreach (var c in own) if (c.enabled && !c.isTrigger && !(c is WheelCollider)) { if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds); }
            sb.Append(" || Koerper " + b.center.ToString("F2") + " " + b.size.ToString("F2") + " fremd:");
            foreach (var c in Physics.OverlapBox(b.center, b.extents + Vector3.one * .05f, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
                if (!own.Contains(c)) sb.Append(" [" + Path(c.transform) + (c.isTrigger ? " trigger" : "") + " L" + c.gameObject.layer + " " + c.GetType().Name + " " + c.bounds.center.ToString("F2") + " " + c.bounds.size.ToString("F2") + "]");
        }
        Log(sb.ToString());
    }
}
