#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// A real FMOD event test, with isolated PlayerPrefs and injected key input.
// Run without -quit: -executeMethod NeonSvjResponseValidation.Run
// Add -svj-response-strict after establishing the bank's measured baseline.
[InitializeOnLoad]
public static class NeonSvjResponseValidation
{
    const string Running = "NeonSvjResponseValidation.Running";
    static NeonSvjResponseValidation() => EditorApplication.playModeStateChanged += OnState;

    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    static void OnState(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
            new GameObject("SVJ audio response validation").AddComponent<NeonSvjResponseValidationRunner>();
    }

    public static void Finish(bool ok, string detail)
    {
        NeonInputBindings.EndValidationInput();
        SessionState.SetBool(Running, false);
        Debug.Log("SVJ RESPONSE " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

[DefaultExecutionOrder(32200)]
public sealed class NeonSvjResponseValidationRunner : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static FieldInfo Field(Type type, string name) =>
        type.GetField(name, Private) ?? throw new Exception("Missing field " + type.Name + "." + name);
    static T Read<T>(object target, string field) => (T)Field(target.GetType(), field).GetValue(target);
    static void Write(object target, string field, object value) => Field(target.GetType(), field).SetValue(target, value);
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Check(FMOD.RESULT result, string message) { Require(result == FMOD.RESULT.OK, message + ": " + result); }
    static readonly float[] SampleTimes = { .04f, .08f, .15f, .30f, .60f, 1.20f };
    bool strict;
    PrototypeCarController car;
    SVJFmodEngine adapter;
    SimulationMode originalPhysics;
    float originalFixedDelta;
    bool physicsChanged;
    bool observing;
    float observedExpected;
    int pedalFrame, outsideFrame, insideFrame;
    string observerError;

    IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(CheckResponse());
        while (stack.Count > 0)
        {
            bool more; object current = null;
            try
            {
                IEnumerator steps = stack.Peek();
                more = steps.MoveNext();
                if (more) current = steps.Current;
            }
            catch (Exception error) { Finish(false, error.ToString()); yield break; }
            if (!more) { stack.Pop(); continue; }
            if (current is IEnumerator child) { stack.Push(child); continue; }
            yield return current;
        }
    }

    IEnumerator CheckResponse()
    {
        strict = Array.IndexOf(Environment.GetCommandLineArgs(), "-svj-response-strict") >= 0;
        Require(NeonAudioOutput.TestMuted && NeonAudioOutput.OutputMuted, "diagnostic output must be muted");
        car = FindFirstObjectByType<PrototypeCarController>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        adapter = car != null ? car.GetComponent<SVJFmodEngine>() : null;
        Require(car != null && selection != null && adapter != null, "car, selection or adapter missing");
        Require(car.enabled, "controller must read injected keys");
        originalPhysics = Physics.simulationMode;
        originalFixedDelta = Time.fixedDeltaTime;
        // SimulationMode.Script stops PhysX simulation, but not MonoBehaviour
        // FixedUpdate callbacks. Suspend fixed ticks while retaining the actual
        // Update/input path so controlled RPM and limiter values stay fixed.
        Physics.simulationMode = SimulationMode.Script;
        Time.fixedDeltaTime = 1000f;
        physicsChanged = true;
        Write(selection, "activeId", "lamborghini_svj");
        car.EngineRunning = true;
        Write(car, "engineRpm", 3500f);
        NeonInputBindings.BeginValidationInput();
        NeonInputBindings.SetValidationKeys();
        float deadline = Time.realtimeSinceStartup + 20f;
        while (!adapter.PlaybackReady && Time.realtimeSinceStartup < deadline) yield return null;
        Require(adapter.PlaybackReady, "SVJ FMOD events did not start");
        var core = Read<FMOD.System>(adapter, "coreSystem");
        Check(core.getDSPBufferSize(out uint bufferLength, out int bufferCount), "DSP buffer size");
        Check(core.getSoftwareFormat(out int sampleRate, out FMOD.SPEAKERMODE speakerMode, out int rawSpeakers), "software format");
        Require(bufferLength > 0 && bufferCount > 0 && sampleRate > 0, "invalid DSP configuration");
        if (strict) Require(bufferLength == 512 && bufferCount == 4,
            "requested SVJ mixer buffer was not applied: " + bufferLength + "x" + bufferCount);
        var studio = Read<FMOD.Studio.System>(adapter, "soundSystem");
        Check(studio.getAdvancedSettings(out var advanced), "studio settings");
        if (strict) Require(advanced.studioupdateperiod == 10,
            "requested SVJ Studio update period was not applied: " + advanced.studioupdateperiod);
        Debug.Log("SVJ RESPONSE STUDIO updatePeriodMs=" + advanced.studioupdateperiod);
        Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "SVJ RESPONSE DSP bufferFrames={0} buffers={1} rateHz={2} oneBufferMs={3:F2} totalBufferMs={4:F2} mode={5} rawSpeakers={6}; theoretical buffer duration, not measured input-to-sound latency",
            bufferLength, bufferCount, sampleRate, 1000.0 * bufferLength / sampleRate,
            1000.0 * bufferLength * bufferCount / sampleRate, speakerMode, rawSpeakers));
        yield return new WaitForSecondsRealtime(1.5f);
        Require(Mathf.Abs(car.ThrottleInput) < .01f, "initial throttle is not zero");
        Dump("baseline", 0f);
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        yield return SampleTransition("pedal-down", 1f);
        NeonInputBindings.SetValidationKeys();
        yield return SampleTransition("pedal-up", 0f);
        for (int i = 0; i < 2; i++)
        {
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
            yield return SampleShort("blip-" + i + "-down", 1f);
            NeonInputBindings.SetValidationKeys();
            yield return SampleShort("blip-" + i + "-up", 0f);
        }

        // Actual engine RPM is deliberately set, rather than altering physics or
        // synthesizing RPM from throttle. This isolates FMOD's own response.
        Write(car, "engineRpm", 5200f);
        yield return SampleRpm("rpm-rise", 5200f);
        Write(car, "engineRpm", 3500f);
        yield return SampleRpm("rpm-fall", 3500f);

        // Freeze the physics step and simulate one ignition cut using the same
        // limiter state consumed by the production audio adapter.
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        yield return new WaitForSecondsRealtime(.30f);
        Require(Mathf.Abs(car.ThrottleInput - 1f) < .02f, "limiter test needs full accelerator");
        var limiterField = Field(car.GetType(), "ignitionLimiter");
        object limiter = limiterField.GetValue(car);
        Field(limiter.GetType(), "RevActive").SetValue(limiter, true);
        Field(limiter.GetType(), "Cutting").SetValue(limiter, true);
        Field(limiter.GetType(), "Envelope").SetValue(limiter, 1f);
        limiterField.SetValue(car, limiter);
        Require(car.IsLimiterActive && car.LimiterCutAmount > .99f, "limiter state not set");
        yield return new WaitForSecondsRealtime(.30f);
        Dump("limiter-cut", .30f);
        RequireTarget("throttle", .60f, .02f, "limiter cut");
        limiterField.SetValue(car, Activator.CreateInstance(limiterField.FieldType));
        yield return new WaitForSecondsRealtime(.30f);
        Dump("limiter-release", .30f);
        RequireTarget("throttle", 1f, .02f, "limiter release");
        NeonInputBindings.SetValidationKeys();

        var outside = Read<FMOD.Studio.EventInstance>(adapter, "outside");
        var inside = Read<FMOD.Studio.EventInstance>(adapter, "inside");
        adapter.SetGamePaused(true);
        Check(outside.getPaused(out bool a), "outside pause");
        Check(inside.getPaused(out bool b), "inside pause");
        Require(a && b, "pause did not reach both events");
        adapter.SetGamePaused(false);
        Check(outside.getPaused(out a), "outside resume");
        Check(inside.getPaused(out b), "inside resume");
        Require(!a && !b, "resume did not reach both events");
        Finish(true, "real Gabe FMOD events, injected accelerator down/up, RPM steps and pause; final-value timing logged; muted");
    }

    IEnumerator SampleTransition(string label, float expected)
    {
        float start = Time.realtimeSinceStartup;
        observedExpected = expected;
        pedalFrame = outsideFrame = insideFrame = -1;
        observerError = null;
        observing = true;
        foreach (float seconds in SampleTimes)
        {
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
            float elapsed = Time.realtimeSinceStartup - start;
            Dump(label, elapsed);
            if (seconds >= .08f) Require(Mathf.Abs(Mathf.Abs(car.ThrottleInput) - expected) < .02f,
                label + " key did not reach controller: " + car.ThrottleInput);
            if (strict && seconds >= .15f && seconds < .30f)
                RequireFinal("throttle", expected, .12f, label);
        }
        observing = false;
        Require(observerError == null, label + " observation failed: " + observerError);
        Require(pedalFrame >= 0 && outsideFrame >= 0 && insideFrame >= 0, label + " did not propagate");
        Debug.Log("SVJ RESPONSE FRAMES " + label + " pedal=" + pedalFrame +
            " outside=" + outsideFrame + " inside=" + insideFrame +
            " lag=" + (outsideFrame - pedalFrame) + "/" + (insideFrame - pedalFrame));
        if (strict) Require(outsideFrame == pedalFrame && insideFrame == pedalFrame,
            label + " was not propagated to both events within the input frame");
    }

    // Coroutines resumed with yield null run before LateUpdate. Capture after
    // the SVJ adapter's LateUpdate instead; WaitForEndOfFrame is unavailable
    // in the Unity Editor batch mode used by this diagnostic.
    void LateUpdate()
    {
        if (!observing || observerError != null) return;
        try
        {
            var outside = Read<FMOD.Studio.EventInstance>(adapter, "outside");
            var inside = Read<FMOD.Studio.EventInstance>(adapter, "inside");
            Check(outside.getParameterByName("throttle", out float ot), "outside throttle target");
            Check(inside.getParameterByName("throttle", out float it), "inside throttle target");
            if (pedalFrame < 0 && Mathf.Abs(Mathf.Abs(car.ThrottleInput) - observedExpected) < .02f) pedalFrame = Time.frameCount;
            if (outsideFrame < 0 && Mathf.Abs(ot - observedExpected) < .02f) outsideFrame = Time.frameCount;
            if (insideFrame < 0 && Mathf.Abs(it - observedExpected) < .02f) insideFrame = Time.frameCount;
        }
        catch (Exception error) { observerError = error.ToString(); }
    }

    IEnumerator SampleRpm(string label, float expected)
    {
        float start = Time.realtimeSinceStartup;
        foreach (float seconds in SampleTimes)
        {
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
            float elapsed = Time.realtimeSinceStartup - start;
            Dump(label, elapsed);
            if (strict && seconds >= .15f && seconds < .30f)
                RequireFinal("rpms", expected, 100f, label);
        }
    }

    IEnumerator SampleShort(string label, float expected)
    {
        float start = Time.realtimeSinceStartup;
        foreach (float seconds in new[] { .04f, .08f, .15f })
        {
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
            Dump(label, Time.realtimeSinceStartup - start);
            if (seconds >= .08f) Require(Mathf.Abs(Mathf.Abs(car.ThrottleInput) - expected) < .02f,
                label + " key did not reach controller: " + car.ThrottleInput);
            if (strict && seconds == .15f) RequireFinal("throttle", expected, .12f, label);
        }
    }

    void RequireFinal(string parameter, float expected, float tolerance, string label)
    {
        foreach (string name in new[] { "outside", "inside" })
        {
            var evt = Read<FMOD.Studio.EventInstance>(adapter, name);
            Check(evt.getParameterByName(parameter, out float target, out float actual), name + " " + parameter);
            Require(Mathf.Abs(target - expected) <= tolerance && Mathf.Abs(actual - expected) <= tolerance,
                label + " " + name + " " + parameter + " target=" + target + " final=" + actual);
        }
    }

    void RequireTarget(string parameter, float expected, float tolerance, string label)
    {
        foreach (string name in new[] { "outside", "inside" })
        {
            var evt = Read<FMOD.Studio.EventInstance>(adapter, name);
            Check(evt.getParameterByName(parameter, out float target, out float actual), name + " " + parameter);
            Require(Mathf.Abs(target - expected) <= tolerance,
                label + " " + name + " " + parameter + " target=" + target + " final=" + actual);
        }
    }

    void Dump(string label, float elapsed)
    {
        var outside = Read<FMOD.Studio.EventInstance>(adapter, "outside");
        var inside = Read<FMOD.Studio.EventInstance>(adapter, "inside");
        Check(outside.getParameterByName("throttle", out float ot, out float of), "outside throttle");
        Check(inside.getParameterByName("throttle", out float it, out float inf), "inside throttle");
        Check(outside.getParameterByName("rpms", out float ort, out float orf), "outside RPM");
        Check(inside.getParameterByName("rpms", out float irt, out float irf), "inside RPM");
        Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "SVJ RESPONSE {0} t={1:F3}s frame={2} pedal={3:F3} throttleOutside={4:F3}/{5:F3} throttleInside={6:F3}/{7:F3} rpmOutside={8:F1}/{9:F1} rpmInside={10:F1}/{11:F1}",
            label, elapsed, Time.frameCount, car.ThrottleInput, ot, of, it, inf, ort, orf, irt, irf));
    }

    void Finish(bool ok, string detail)
    {
        observing = false;
        if (physicsChanged)
        {
            Time.fixedDeltaTime = originalFixedDelta;
            Physics.simulationMode = originalPhysics;
        }
        NeonSvjResponseValidation.Finish(ok, detail);
    }
}
#endif
