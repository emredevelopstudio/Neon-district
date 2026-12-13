#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Uses only volatile test preferences; never touches the user's real keys.
public static class NeonInputBindingsValidation
{
    public static void Run()
    {
        bool previousIsolation = SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        Type type = typeof(NeonInputBindings);
        var cache = type.GetField("bindings", BindingFlags.Static | BindingFlags.NonPublic);
        var reset = type.GetMethod("ResetCache", BindingFlags.Static | BindingFlags.NonPublic);
        object previousCache = cache != null ? cache.GetValue(null) : null;
        bool passed = false;
        try
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode && !previousIsolation, "another test or play session is active");
            Check(cache != null && reset != null, "binding cache unavailable");
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            reset.Invoke(null, null);
            Check(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward) == KeyCode.W, "W default");
            Check(NeonInputBindings.Key(NeonInputBindings.Action.Nitro) == KeyCode.LeftAlt, "Alt default");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Map, KeyCode.Escape, out _), "Escape must remain reserved");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Map, KeyCode.UpArrow, out _), "arrow must remain reserved");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Map, KeyCode.W, out _), "same-context conflict");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Map, KeyCode.F, out _), "secondary interaction key conflict");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Interact, KeyCode.B, out _), "secondary handbrake key conflict");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Map, KeyCode.RightAlt, out _), "right modifier conflict");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.DriveForward, KeyCode.Alpha1, out _), "shop camera/preset conflict");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Headlights, KeyCode.Alpha1, out _), "showroom preset conflict");
            Check(NeonInputBindings.TryRebind(NeonInputBindings.Action.Map, KeyCode.Z, out _), "free mapping");
            Check(NeonInputBindings.TryRebind(NeonInputBindings.Action.SelectVehicle, KeyCode.Z, out _), "distinct walking context");
            Check(!NeonInputBindings.TryRebind(NeonInputBindings.Action.Horn, KeyCode.Z, out _), "driving context conflict");
            reset.Invoke(null, null);
            Check(NeonInputBindings.Key(NeonInputBindings.Action.Map) == KeyCode.Z &&
                  NeonInputBindings.Key(NeonInputBindings.Action.SelectVehicle) == KeyCode.Z, "persisted mappings reloaded");
            NeonInputBindings.ResetDefaults();
            reset.Invoke(null, null);
            Check(NeonInputBindings.Key(NeonInputBindings.Action.Map) == KeyCode.M &&
                  NeonInputBindings.Key(NeonInputBindings.Action.SelectVehicle) == KeyCode.Q, "restore defaults");
            Debug.Log("INPUT BINDINGS PASS: defaults, reserved keys, conflicts including alternate modifiers, shared separate contexts, persistence and restore defaults using isolated preferences; no real key events or UI test");
            passed = true;
        }
        catch (Exception ex) { Debug.LogError("INPUT BINDINGS FAIL: " + ex); }
        finally
        {
            if (!previousIsolation) NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, previousIsolation);
            if (cache != null) cache.SetValue(null, previousCache);
        }
        EditorApplication.Exit(passed ? 0 : 1);
    }
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
#endif
