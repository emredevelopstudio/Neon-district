#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System.Runtime.InteropServices;
#endif
using UnityEngine;

// Shared keyboard bindings. Menus keep Escape, Enter, arrows, Tab and F10
// reserved; gameplay actions are checked for conflicts in their active contexts.
public static class NeonInputBindings
{
    public enum Action
    {
        DriveForward, DriveReverse, SteerLeft, SteerRight, ShiftUp, ShiftDown,
        Nitro, Handbrake, Interact, Horn, Headlights, HighBeam, IndicatorLeft,
        IndicatorRight, Hazard, Map, Engine, Camera, Assist, Transmission,
        Reset, GarageExit, Doors, Lift, SelectVehicle, TimeTrial, Showroom, Dyno,
        ShowroomFront, ShowroomRear, ShowroomAngle,
        ShopPreset1, ShopPreset2, ShopPreset3, ShopPreset4, ShopPreset5, ShopCompare, Wipers, FlashHighBeam, ParkingLights, RearFog, Drs, Story
    }
    private const string Prefix = "NeonDistrict.Input.v1.";
    private const int Driving = 1, Walking = 2, Shop = 4, Both = Driving | Walking;
    private const int Movement = Both | Shop;
    public static readonly Action[] Actions = (Action[])Enum.GetValues(typeof(Action));
    private static readonly KeyCode[] Defaults = {
        KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.LeftShift, KeyCode.LeftControl,
        KeyCode.LeftAlt, KeyCode.Space, KeyCode.E, KeyCode.H, KeyCode.L, KeyCode.K, KeyCode.Q,
        KeyCode.I, KeyCode.X, KeyCode.M, KeyCode.R, KeyCode.C, KeyCode.V, KeyCode.U,
        KeyCode.Backspace, KeyCode.J, KeyCode.O, KeyCode.G, KeyCode.Q, KeyCode.T, KeyCode.O, KeyCode.H,
        KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3,
        KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.B, KeyCode.P, KeyCode.F6, KeyCode.F4, KeyCode.F5, KeyCode.F7, KeyCode.Y
    };
    private static readonly string[] Names = {
        "Beschleunigen / Gehen", "Bremsen / Rückwärts", "Links", "Rechts", "Hochschalten", "Runterschalten",
        "Nitro", "Handbremse", "Interagieren", "Hupe", "Lichtschalter (Stand-/Abblendlicht)", "Fernlicht", "Blinker links",
        "Blinker rechts", "Warnblinker", "Weltkarte", "Motor", "Kamera", "Fahrhilfen", "Getriebemodus",
        "Fahrzeug zurücksetzen", "Garagenausfahrt", "Fahrzeugtüren", "Hebebühne", "Fahrzeug auswählen", "Zeitfahren", "Showroom", "Prüfstand",
        "Showroom vorne", "Showroom hinten", "Showroom Perspektive",
        "Tuning Ansicht 1", "Tuning Ansicht 2", "Tuning Ansicht 3", "Tuning Ansicht 4", "Tuning Ansicht 5", "Tuning Vergleich", "Scheibenwischer", "Lichthupe (halten)", "Standlicht", "Nebelschlusslicht", "DRS (halten)", "Fahrtenbuch / Ansprechen"
    };
    private static readonly int[] Contexts = {
        Movement, Movement, Movement, Movement, Driving, Driving, Driving, Driving, Both, Driving, Driving, Driving, Driving,
        Driving, Driving, Driving, Both, Driving, Driving, Driving, Driving, Driving, Walking, Both, Walking, Driving, Driving, Walking,
        Driving, Driving, Driving, Shop, Shop, Shop, Shop, Shop, Shop, Driving, Driving, Driving, Driving, Driving, Both
    };
    private static KeyCode[] bindings;

#if UNITY_EDITOR || NEON_CAREER_QA
    // A key backend, not an action or gearbox override. The normal binding
    // resolution and Controller.Update remain the only path into the drivetrain.
    // Enabled exclusively by the isolated editor or career test harness.
    private static bool validationInput;
    private static int validationFrame = -1;
    private static readonly System.Collections.Generic.HashSet<KeyCode> validationPending = new System.Collections.Generic.HashSet<KeyCode>();
    private static readonly System.Collections.Generic.HashSet<KeyCode> validationHeld = new System.Collections.Generic.HashSet<KeyCode>();
    private static readonly System.Collections.Generic.HashSet<KeyCode> validationDown = new System.Collections.Generic.HashSet<KeyCode>();
    public static bool ValidationInputActive => validationInput;

    public static void BeginValidationInput()
    {
        if (!NeonCareerTestFiles.Isolated)
            throw new InvalidOperationException("Key validation requires isolated temporary preferences");
        if (validationInput) throw new InvalidOperationException("A key validation backend is already active");
        EndValidationInput(); validationInput = true;
    }
    // Pending keys take effect together on the next observed Unity frame. A
    // coroutine may schedule them after Update without losing the Down edge.
    public static void SetValidationKeys(params KeyCode[] keys)
    {
        if (!validationInput || !NeonCareerTestFiles.Isolated)
            throw new InvalidOperationException("Key validation backend is not isolated and active");
        validationPending.Clear();
        if (keys != null) foreach (KeyCode key in keys)
            if (key != KeyCode.None) validationPending.Add(key);
    }
    public static void EndValidationInput()
    {
        validationInput = false; validationFrame = -1;
        validationPending.Clear(); validationHeld.Clear(); validationDown.Clear();
    }
    private static void SynchronizeValidationFrame()
    {
        if (validationFrame == Time.frameCount) return;
        validationFrame = Time.frameCount;
        validationDown.Clear();
        foreach (KeyCode key in validationPending)
            if (!validationHeld.Contains(key)) validationDown.Add(key);
        validationHeld.Clear(); validationHeld.UnionWith(validationPending);
    }
#endif

    internal static bool ReadKey(KeyCode key, bool down)
    {
#if UNITY_EDITOR || NEON_CAREER_QA
        if (validationInput)
        {
            if (!NeonCareerTestFiles.Isolated) EndValidationInput();
            else
            {
                SynchronizeValidationFrame();
                return down ? validationDown.Contains(key) : validationHeld.Contains(key);
            }
        }
#endif
#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
        if (NeonHandlingRoadReviewRunner.TryReadWindowsKey(key, down, out bool pressed)) return pressed;
#endif
        return down ? Input.GetKeyDown(key) : Input.GetKey(key);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        bindings = null;
#if UNITY_EDITOR || NEON_CAREER_QA
        EndValidationInput();
#endif
    }

    private static void EnsureLoaded()
    {
        if (bindings != null) return;
        var loaded = (KeyCode[])Defaults.Clone();
        for (int i = 0; i < loaded.Length; i++)
        {
            var value = (KeyCode)PlayerPrefs.GetInt(Prefix + Actions[i], (int)Defaults[i]);
            if (!Allowed(value)) { bindings = (KeyCode[])Defaults.Clone(); return; }
            loaded[i] = value;
        }
        // Find free defaults for new actions without rewriting user bindings.
        ResolveNewDefault(loaded, Action.Wipers, new[] { KeyCode.P, KeyCode.N, KeyCode.F6, KeyCode.F7 });
        ResolveNewDefault(loaded, Action.FlashHighBeam, new[] { KeyCode.F6, KeyCode.Y, KeyCode.N, KeyCode.F9 });
        ResolveNewDefault(loaded, Action.ParkingLights, new[] { KeyCode.F4, KeyCode.F3, KeyCode.N });
        ResolveNewDefault(loaded, Action.RearFog, new[] { KeyCode.F5, KeyCode.F3, KeyCode.N });
        ResolveNewDefault(loaded, Action.Drs, new[] { KeyCode.F7, KeyCode.F8, KeyCode.N });
        ResolveNewDefault(loaded, Action.Story, new[] { KeyCode.Y, KeyCode.N, KeyCode.F3, KeyCode.PageUp });
        // Invalid or incompatible old preferences are ignored without rewriting
        // them. The standard mapping remains playable and can be changed again.
        bindings = Conflicts(loaded, out _, out _) ? (KeyCode[])Defaults.Clone() : loaded;
    }

    private static void ResolveNewDefault(KeyCode[] map, Action action, KeyCode[] preferred)
    {
        if (PlayerPrefs.HasKey(Prefix + action) || !ConflictsFor(map, action)) return;
        int index = (int)action;
        foreach (KeyCode candidate in preferred)
        {
            if (!Allowed(candidate)) continue;
            map[index] = candidate;
            if (!ConflictsFor(map, action)) return;
        }
        foreach (KeyCode candidate in Enum.GetValues(typeof(KeyCode)))
        {
            if (!Allowed(candidate)) continue;
            map[index] = candidate;
            if (!ConflictsFor(map, action)) return;
        }
    }
    private static bool ConflictsFor(KeyCode[] map, Action action)
    {
        int i = (int)action;
        for (int j = 0; j < map.Length; j++)
            if (j != i && (Contexts[i] & Contexts[j]) != 0 && SharesKey(action, map[i], Actions[j], map[j])) return true;
        return false;
    }

    public static KeyCode Key(Action action) { EnsureLoaded(); return bindings[(int)action]; }
    public static string DisplayName(Action action) => Names[(int)action];
    public static string Label(Action action) => FormatKey(Key(action));
    public static string FormatKey(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.LeftShift: return "SHIFT";
            case KeyCode.RightShift: return "SHIFT RECHTS";
            case KeyCode.LeftControl: return "STRG";
            case KeyCode.RightControl: return "STRG RECHTS";
            case KeyCode.LeftAlt: return "ALT";
            case KeyCode.RightAlt: return "ALT RECHTS";
            case KeyCode.Space: return "LEERTASTE";
            case KeyCode.Backspace: return "RÜCKTASTE";
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            case KeyCode.Y: return WindowsLetterLabel(0x15, "Y");
            case KeyCode.Z: return WindowsLetterLabel(0x2C, "Z");
#endif
            default:
                string name = key.ToString();
                return name.StartsWith("Alpha", StringComparison.Ordinal) ? name.Substring(5) : name.ToUpperInvariant();
        }
    }
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint MapVirtualKeyExW(uint code, uint mapType, IntPtr layout);

    private static string WindowsLetterLabel(uint scanCode, string fallback)
    {
        // Unity's physical-key mode uses QWERTY positions. Translate only the label.
        const uint ScanCodeToVirtualKey = 3;
        switch (MapVirtualKeyExW(scanCode, ScanCodeToVirtualKey, GetKeyboardLayout(0)))
        {
            case 'Y': return "Y";
            case 'Z': return "Z";
            default: return fallback;
        }
    }
#endif
    public static bool Get(Action action)
    {
        KeyCode primary = Key(action);
        if (ReadKey(primary, false)) return true;
        KeyCode alternate = Alternate(action, primary);
        return alternate != KeyCode.None && ReadKey(alternate, false);
    }
    public static bool GetDown(Action action)
    {
        KeyCode primary = Key(action);
        if (ReadKey(primary, true)) return true;
        KeyCode alternate = Alternate(action, primary);
        return alternate != KeyCode.None && ReadKey(alternate, true);
    }
    private static KeyCode Alternate(Action action, KeyCode primary)
    {
        // Arrow keys remain fixed movement alternatives even after rebinding.
        switch (action)
        {
            case Action.DriveForward: return KeyCode.UpArrow;
            case Action.DriveReverse: return KeyCode.DownArrow;
            case Action.SteerLeft: return KeyCode.LeftArrow;
            case Action.SteerRight: return KeyCode.RightArrow;
        }
        if (primary != Defaults[(int)action]) return KeyCode.None;
        switch (action)
        {
            case Action.ShiftUp: return KeyCode.RightShift;
            case Action.ShiftDown: return KeyCode.RightControl;
            case Action.Nitro: return KeyCode.RightAlt;
            case Action.Handbrake: return KeyCode.B;
            case Action.Interact: return KeyCode.F;
            default: return KeyCode.None;
        }
    }
    private static bool Allowed(KeyCode key)
    {
        if (!Enum.IsDefined(typeof(KeyCode), key) || key == KeyCode.None) return false;
        string name = key.ToString();
        if (name.StartsWith("Mouse", StringComparison.Ordinal) || name.StartsWith("Joystick", StringComparison.Ordinal)) return false;
        switch (key)
        {
            case KeyCode.Escape: case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Tab:
            case KeyCode.UpArrow: case KeyCode.DownArrow: case KeyCode.LeftArrow: case KeyCode.RightArrow:
            case KeyCode.F10: case KeyCode.LeftWindows: case KeyCode.RightWindows:
                return false;
            default: return true;
        }
    }
    private static bool SharesKey(Action a, KeyCode ak, Action b, KeyCode bk)
    {
        KeyCode aa = Alternate(a, ak), ba = Alternate(b, bk);
        return ak == bk || (aa != KeyCode.None && (aa == bk || aa == ba)) || (ba != KeyCode.None && ba == ak);
    }
    private static bool Conflicts(KeyCode[] map, out int first, out int second)
    {
        for (int i = 0; i < map.Length; i++) for (int j = i + 1; j < map.Length; j++)
            if ((Contexts[i] & Contexts[j]) != 0 && SharesKey(Actions[i], map[i], Actions[j], map[j]))
            { first = i; second = j; return true; }
        first = second = -1; return false;
    }
    public static bool TryRebind(Action action, KeyCode key, out string error)
    {
        EnsureLoaded();
        if (!Allowed(key)) { error = "Diese Taste ist für Menüs reserviert oder nicht unterstützt."; return false; }
        int index = (int)action;
        if (index < 0 || index >= bindings.Length) { error = "Unbekannte Aktion."; return false; }
        var candidate = (KeyCode[])bindings.Clone();
        candidate[index] = key;
        if (Conflicts(candidate, out int first, out int second))
        {
            int other = first == index ? second : first;
            error = "Taste bereits belegt: " + Names[other]; return false;
        }
        bindings = candidate;
        PlayerPrefs.SetInt(Prefix + action, (int)key);
        PlayerPrefs.Save();
        error = null; return true;
    }
    public static void ResetDefaults()
    {
        bindings = (KeyCode[])Defaults.Clone();
        foreach (Action action in Actions) PlayerPrefs.DeleteKey(Prefix + action);
        PlayerPrefs.Save();
    }
}
