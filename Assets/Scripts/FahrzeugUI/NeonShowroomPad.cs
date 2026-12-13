using System;
using System.Runtime.InteropServices;
using UnityEngine;

// Menu-side XInput reading for the garage showroom: edge-triggered buttons,
// repeating D-pad/left-stick navigation and analogue right stick/triggers for
// the camera. Driving input keeps using NeonGamepad; nothing here is shared
// state, so the walking and driving controls are unaffected.
internal sealed class NeonShowroomPad
{
    internal const ushort DpadUp = 0x0001, DpadDown = 0x0002, DpadLeft = 0x0004, DpadRight = 0x0008;
    internal const ushort Start = 0x0010, Back = 0x0020, LeftShoulder = 0x0100, RightShoulder = 0x0200;
    internal const ushort A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    internal bool Connected { get; private set; }
    internal int Vertical { get; private set; }
    internal int Horizontal { get; private set; }
    internal Vector2 Look { get; private set; }
    internal float Zoom { get; private set; }
    private ushort buttons, pressed;
    private int heldX, heldY;
    private float nextX, nextY, nextScan;
    private int index = -1;
    private bool unavailable;

    internal bool Pressed(ushort mask) => (pressed & mask) != 0;

    internal void Poll()
    {
        pressed = 0; Vertical = Horizontal = 0; Look = Vector2.zero; Zoom = 0f;
        ushort current = 0; float lx = 0f, ly = 0f, rx = 0f, ry = 0f, lt = 0f, rt = 0f;
        Connected = false;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        if (!unavailable && Application.isFocused)
        {
            try
            {
                if (index >= 0 && XInputGetState((uint)index, out State state) == 0) Read(state);
                else
                {
                    index = -1;
                    if (Time.unscaledTime >= nextScan)
                    {
                        nextScan = Time.unscaledTime + .75f;
                        for (uint i = 0; i < 4; i++)
                            if (XInputGetState(i, out State found) == 0) { index = (int)i; Read(found); break; }
                    }
                }
            }
            catch (DllNotFoundException) { unavailable = true; }
            catch (EntryPointNotFoundException) { unavailable = true; }
        }
        void Read(State s)
        {
            Connected = true; current = s.Pad.Buttons;
            lx = Axis(s.Pad.LeftX, 7849); ly = Axis(s.Pad.LeftY, 7849);
            rx = Axis(s.Pad.RightX, 8689); ry = Axis(s.Pad.RightY, 8689);
            lt = Mathf.InverseLerp(30f, 255f, s.Pad.LeftTrigger); rt = Mathf.InverseLerp(30f, 255f, s.Pad.RightTrigger);
        }
#endif
        pressed = (ushort)(current & ~buttons);
        buttons = current;
        if (!Connected) { heldX = heldY = 0; return; }
        float now = Time.unscaledTime;
        int y = (current & DpadUp) != 0 ? -1 : (current & DpadDown) != 0 ? 1 : Mathf.Abs(ly) > .55f ? (ly > 0f ? -1 : 1) : 0;
        int x = (current & DpadLeft) != 0 ? -1 : (current & DpadRight) != 0 ? 1 : Mathf.Abs(lx) > .55f ? (lx > 0f ? 1 : -1) : 0;
        Vertical = Repeat(y, ref heldY, ref nextY, now);
        Horizontal = Repeat(x, ref heldX, ref nextX, now);
        Look = new Vector2(rx, ry);
        Zoom = lt - rt;
    }

    private static float Axis(short raw, int deadZone)
    {
        float magnitude = Mathf.InverseLerp(deadZone, 32767f, Mathf.Abs((int)raw));
        return Mathf.Sign(raw) * magnitude;
    }

    private static int Repeat(int direction, ref int held, ref float next, float now)
    {
        if (direction == 0) { held = 0; return 0; }
        if (direction != held) { held = direction; next = now + .34f; return direction; }
        if (now < next) return 0;
        next = now + .13f; return direction;
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    [StructLayout(LayoutKind.Sequential)]
    private struct Gamepad
    {
        internal ushort Buttons;
        internal byte LeftTrigger, RightTrigger;
        internal short LeftX, LeftY, RightX, RightY;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct State { internal uint Packet; internal Gamepad Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint user, out State state);
#endif
}
