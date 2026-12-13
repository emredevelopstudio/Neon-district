#if UNITY_EDITOR
// ENTWURF, nicht kompiliert oder ausgeführt.
// Für den gemeinsamen Projektstand mit VillaVehicleSelection.ApplyModelInternal(string,bool).
// Nur temporär als Assets/Editor/OpenWorld/F82KeyboardProbe.cs integrieren.
// Im Editor im Edit-Modus "F82 Tastaturprobe" (ohne Fahrzustandsänderung)
// oder "F82 Tastaturprobe mit Straßenaufbau" (einmalig auf Straße setzen,
// Menü freigeben und Motor einschalten) auswählen. Danach Game-Fenster
// anklicken und selbst fahren; nach dem Aufbau werden keine Eingaben injiziert.
// GetKeyDown/GetKeyUp werden zusätzlich direkt und pro beobachtetem Frame im
// Editor-Log ausgegeben. Fokusverluste und Ereignisse außerhalb von Unity-Frames
// können nicht ausgeschlossen werden; das Log zeigt nur beobachtete Flanken.
// Probe zeichnet 120 Sekunden auf, danach läuft der Playmode normal weiter.
// Playmode manuell beenden. Ausgabe: neue CSV in Projektmaterial, Editor-Log.
// Kein Test automatisierter FPS-Sollwerte; Fokus, Autosave-Isolation und die
// tatsächliche Fahrzeugauswahl werden protokolliert bzw. vorab geprüft.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class F82KeyboardProbe
{
    // Der bestehende Bootstrap sucht nach Flag/Running/RunningKey. Absichtlich
    // anderer Name; erst nach dessen erfolgreicher Vorprüfung aktivieren.
    private const string Pending = "F82KeyboardProbe.Pending";
    private const string RoadSetup = "F82KeyboardProbe.RoadSetup";
    static F82KeyboardProbe() { EditorApplication.playModeStateChanged += OnPlayMode; }

    [MenuItem("Neon District/Test/F82 Tastaturprobe")]
    public static void Run() { StartProbe(false); }
    [MenuItem("Neon District/Test/F82 Tastaturprobe mit Straßenaufbau")]
    public static void RunRoadSetup() { StartProbe(true); }
    private static void StartProbe(bool roadSetup)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("F82 Tastaturprobe: zuerst Playmode verlassen."); return; }
        SessionState.SetBool(Pending, false);
        SessionState.SetBool(RoadSetup, false);
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("F82 Tastaturprobe: isolierter Spielstart wurde verweigert."); return; }
        SessionState.SetBool(RoadSetup, roadSetup);
        SessionState.SetBool(Pending, true);
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Pending, false); SessionState.SetBool(RoadSetup, false); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false);
        bool setup = SessionState.GetBool(RoadSetup, false);
        SessionState.SetBool(RoadSetup, false);
        var probe = new GameObject("TEMP F82 keyboard observation").AddComponent<F82KeyboardObservation>();
        probe.useRoadSetup = setup;
    }
}

[DefaultExecutionOrder(32000)]
public sealed class F82KeyboardObservation : MonoBehaviour
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private NeonBakedWorldStreamer streamer;
    private FieldInfo steering;
    private StreamWriter writer;
    private readonly List<float> frameMs = new List<float>();
    private double started, nextSample;
    private int fixedSinceSample, fixedTotal, fixedSinceFrame, maxFixedPerFrame;
    private bool recording;
    public bool useRoadSetup;

    private IEnumerator Start()
    {
        // Allow scene Start() and the existing isolated bootstrap to complete.
        yield return null;
        yield return null;
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
        { Debug.LogError("F82 Tastaturprobe: Präferenz-Isolation fehlt; abgebrochen."); Destroy(gameObject); yield break; }
        car = FindFirstObjectByType<PrototypeCarController>();
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        streamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        steering = typeof(PrototypeCarController).GetField("steering", PrivateInstance);
        MethodInfo select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", PrivateInstance, null,
            new[] { typeof(string), typeof(bool) }, null);
        if (car == null || selection == null || steering == null || select == null)
        { Debug.LogError("F82 Tastaturprobe: Controller oder flüchtige Auswahlmethode fehlt."); Destroy(gameObject); yield break; }
        if (selection.ActiveVehicleId != "bmw_m4_f82")
        {
            bool selected = false;
            try { selected = (bool)select.Invoke(selection, new object[] { "bmw_m4_f82", false }); }
            catch (Exception e) { Debug.LogException(e); }
            if (!selected) { Debug.LogError("F82-Auswahl fehlgeschlagen."); Destroy(gameObject); yield break; }
        }
        if (selection.ActiveVehicleId != "bmw_m4_f82")
        { Debug.LogError("F82 Tastaturprobe: falsches Fahrzeug; abgebrochen."); Destroy(gameObject); yield break; }
        if (useRoadSetup)
        {
            // Explicit isolated setup only: no equivalent in ordinary gameplay.
            var menu = FindFirstObjectByType<NeonPauseMenu>();
            if (NeonPauseMenu.IsPaused)
            {
                if (menu == null || !menu.MainMenuOpen)
                { Debug.LogError("F82 Aufbau: unerwartete Pause; nicht freigegeben."); Destroy(gameObject); yield break; }
                MethodInfo resume = typeof(NeonPauseMenu).GetMethod("Resume", PrivateInstance);
                if (resume == null)
                { Debug.LogError("F82 Aufbau: private Resume-Methode fehlt."); Destroy(gameObject); yield break; }
                try { resume.Invoke(menu, null); }
                catch (Exception e) { Debug.LogException(e); }
                if (NeonPauseMenu.IsPaused)
                { Debug.LogError("F82 Aufbau: Hauptmenü bleibt pausiert."); Destroy(gameObject); yield break; }
            }
            var body = car.GetComponent<Rigidbody>();
            var walker = car.GetComponent<GarageFirstPerson>();
            var villa = car.GetComponent<VillaGarageTransition>();
            if (Time.timeScale <= 0f || !car.enabled || body == null || body.isKinematic ||
                (walker != null && (walker.IsOnFoot || walker.VehicleMenuOpen)) || (villa != null && villa.InVilla))
            { Debug.LogError("F82 Aufbau: Fahrzustand nicht verfügbar; kein Teleport."); Destroy(gameObject); yield break; }
            // One setup placement, not a gameplay operation. Never touch constraints;
            // the world streamer may still hold the car until its roads are ready.
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = new Vector3(0f, .8f, 200f);
            body.rotation = Quaternion.identity;
            car.ClearDriverInput();
            car.EngineRunning = true;
            Physics.SyncTransforms();
            double deadline = Time.realtimeSinceStartupAsDouble + 20.0;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                int road = 0;
                foreach (var w in car.wheels)
                    if (w != null && w.collider != null && w.collider.GetGroundHit(out WheelHit hit) &&
                        hit.collider != null && hit.collider.name.IndexOf("road", StringComparison.OrdinalIgnoreCase) >= 0) road++;
                bool held = streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld;
                if (!held && road == 4 && car.SpeedKmh < .5f) break;
                yield return null;
            }
            int groundedRoad = 0;
            foreach (var w in car.wheels)
                if (w != null && w.collider != null && w.collider.GetGroundHit(out WheelHit hit) &&
                    hit.collider != null && hit.collider.name.IndexOf("road", StringComparison.OrdinalIgnoreCase) >= 0) groundedRoad++;
            if (groundedRoad != 4 || car.SpeedKmh >= .5f ||
                (streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld))
            { Debug.LogError("F82 Aufbau: nicht stationär mit vier Straßenkontakten; keine Messung."); Destroy(gameObject); yield break; }
            Debug.Log("F82 TASTATURPROBE: isolierter Straßenaufbau abgeschlossen; ab jetzt nur reale Eingaben.");
        }
        // In the default observation path no vehicle state was altered beyond
        // volatile model selection. No path injects driving input.
        try
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string path = Path.Combine(root, "Projektmaterial", "F82-Tastatur-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", Culture) + ".csv");
            writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
            writer.WriteLine("elapsed_s,frame,focused,key_w,key_a,key_d,bound_forward,bound_left,bound_right,controller_throttle,controller_steering,steering_angle_deg,speed_kmh,frame_ms,fixed_steps_since_sample,stream_hold,engine_running,vehicle_id");
            started = nextSample = Time.realtimeSinceStartupAsDouble;
            recording = true;
            Debug.Log("F82 TASTATURPROBE START: " + path + "; 120 s; Game-Fenster fokussieren und selbst fahren; keine Eingaben injiziert.");
        }
        catch (Exception e) { Debug.LogException(e); Destroy(gameObject); }
    }

    private void FixedUpdate()
    {
        if (!recording) return;
        fixedSinceSample++; fixedSinceFrame++; fixedTotal++;
    }

    private void Update()
    {
        if (!recording) return;
        float ms = Time.unscaledDeltaTime * 1000f;
        frameMs.Add(ms);
        maxFixedPerFrame = Math.Max(maxFixedPerFrame, fixedSinceFrame);
        fixedSinceFrame = 0;
        double now = Time.realtimeSinceStartupAsDouble;
        LogObservedTransition(KeyCode.W, now);
        LogObservedTransition(KeyCode.A, now);
        LogObservedTransition(KeyCode.D, now);
        if (now >= nextSample)
        {
            bool hold = streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld;
            writer.WriteLine(string.Join(",", new[] {
                (now-started).ToString("F3", Culture), Time.frameCount.ToString(Culture),
                B(Application.isFocused), B(Input.GetKey(KeyCode.W)), B(Input.GetKey(KeyCode.A)), B(Input.GetKey(KeyCode.D)),
                B(NeonInputBindings.Get(NeonInputBindings.Action.DriveForward)),
                B(NeonInputBindings.Get(NeonInputBindings.Action.SteerLeft)),
                B(NeonInputBindings.Get(NeonInputBindings.Action.SteerRight)),
                F(car.ThrottleInput), F((float)steering.GetValue(car)), F(car.SteeringAngle), F(car.SpeedKmh), F(ms),
                fixedSinceSample.ToString(Culture), B(hold), B(car.EngineRunning), selection.ActiveVehicleId }));
            fixedSinceSample = 0;
            nextSample = now + .10;
        }
        if (now - started >= 120.0) Finish();
    }

    private void LogObservedTransition(KeyCode key, double now)
    {
        if (Input.GetKeyDown(key)) LogKeyEvent(key, "DOWN", now);
        if (Input.GetKeyUp(key)) LogKeyEvent(key, "UP", now);
    }
    private void LogKeyEvent(KeyCode key, string edge, double now)
    {
        var actions = new List<string>();
        foreach (var action in NeonInputBindings.Actions)
            if (NeonInputBindings.Key(action) == key)
                actions.Add(action + "=" + B(NeonInputBindings.Get(action)));
        Debug.Log("F82 TASTE t=" + (now-started).ToString("F3", Culture) + " frame=" + Time.frameCount
            + " key=" + key + " edge=" + edge + " focused=" + B(Application.isFocused)
            + " gebunden=" + (actions.Count == 0 ? "keine" : string.Join("|", actions))
            + " forward=" + B(NeonInputBindings.Get(NeonInputBindings.Action.DriveForward))
            + " left=" + B(NeonInputBindings.Get(NeonInputBindings.Action.SteerLeft))
            + " right=" + B(NeonInputBindings.Get(NeonInputBindings.Action.SteerRight))
            + " throttle=" + F(car.ThrottleInput) + " steering=" + F((float)steering.GetValue(car))
            + " steerAngle=" + F(car.SteeringAngle) + " speed=" + F(car.SpeedKmh)
            + " carEnabled=" + B(car.enabled) + " paused=" + B(NeonPauseMenu.IsPaused));
    }
    private static string B(bool value) => value ? "1" : "0";
    private static string F(float value) => value.ToString("F3", Culture);
    private void Finish()
    {
        if (!recording) return;
        recording = false;
        if (writer != null) { writer.Flush(); writer.Dispose(); writer = null; }
        frameMs.Sort();
        if (frameMs.Count > 0)
        {
            double sum = 0; foreach (float value in frameMs) sum += value;
            float p95 = frameMs[Mathf.Clamp(Mathf.CeilToInt(frameMs.Count * .95f)-1, 0, frameMs.Count-1)];
            Debug.Log("F82 TASTATURPROBE ENDE: frames=" + frameMs.Count + " meanFrameMs=" + (sum/frameMs.Count).ToString("F2", Culture)
                + " p95FrameMs=" + F(p95) + " maxFrameMs=" + F(frameMs[frameMs.Count-1])
                + " fixedSteps=" + fixedTotal + " maxFixedPerFrame=" + maxFixedPerFrame
                + " fixedDelta=" + F(Time.fixedDeltaTime) + "; nur beobachtet, keine subjektive Fahrabnahme.");
        }
    }
    private void OnDestroy() { Finish(); if (writer != null) { writer.Dispose(); writer = null; } }
}
#endif