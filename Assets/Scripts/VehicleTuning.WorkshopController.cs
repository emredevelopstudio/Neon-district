using System;
using System.Runtime.InteropServices;
using UnityEngine;

public sealed partial class VehicleTuning
{
    private bool workshopUsingPad;
    private int workshopPadX, workshopPadY;
    private float workshopPadRepeatX, workshopPadRepeatY;
    private ushort workshopPadButtons;
    internal readonly struct WorkshopPadInput
    {
        internal readonly int Horizontal, Vertical;
        internal readonly bool Accept, Back, Compare, Parts;
        internal bool Any => Horizontal != 0 || Vertical != 0 || Accept || Back || Compare || Parts;
        internal WorkshopPadInput(int horizontal, int vertical, ushort buttons)
        {
            Horizontal = horizontal; Vertical = vertical;
            Accept = (buttons & 0x1000) != 0; Back = (buttons & 0x2000) != 0;
            Compare = (buttons & 0x4000) != 0; Parts = (buttons & 0x8000) != 0;
        }
    }

    private WorkshopPadInput ReadWorkshopPad()
    {
        float horizontal = 0f, vertical = 0f;
        ushort buttons = 0;
        bool connected = false;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try
        {
            for (uint user = 0; user < 4; user++)
            {
                if (WorkshopXInputGetState(user, out var state) != 0) continue;
                connected = true; buttons = state.Gamepad.Buttons;
                horizontal = (buttons & 0x0008) != 0 ? 1f : (buttons & 0x0004) != 0 ? -1f : state.Gamepad.LeftX / 32767f;
                vertical = (buttons & 0x0002) != 0 ? 1f : (buttons & 0x0001) != 0 ? -1f : -state.Gamepad.LeftY / 32767f;
                break;
            }
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
#endif
        if (!connected && Array.Exists(Input.GetJoystickNames(), name => !string.IsNullOrEmpty(name)))
        {
            horizontal = Input.GetAxisRaw("Horizontal"); vertical = -Input.GetAxisRaw("Vertical");
            if (NeonInputBindings.ReadKey(KeyCode.JoystickButton0, false)) buttons |= 0x1000;
            if (NeonInputBindings.ReadKey(KeyCode.JoystickButton1, false)) buttons |= 0x2000;
            if (NeonInputBindings.ReadKey(KeyCode.JoystickButton2, false)) buttons |= 0x4000;
            if (NeonInputBindings.ReadKey(KeyCode.JoystickButton3, false)) buttons |= 0x8000;
        }
        return ResolveWorkshopPad(horizontal, vertical, buttons, Time.unscaledTime);
    }

    private WorkshopPadInput ResolveWorkshopPad(float horizontal, float vertical, ushort buttons, float now)
    {
        int Repeat(float axis, ref int held, ref float next)
        {
            int direction = Mathf.Abs(axis) < .55f ? 0 : axis > 0f ? 1 : -1;
            if (direction == 0) { held = 0; return 0; }
            if (direction != held) { held = direction; next = now + .32f; return direction; }
            if (now < next) return 0;
            next = now + .12f; return direction;
        }
        ushort pressed = (ushort)(buttons & ~workshopPadButtons);
        workshopPadButtons = buttons;
        return new WorkshopPadInput(Repeat(horizontal, ref workshopPadX, ref workshopPadRepeatX),
            Repeat(vertical, ref workshopPadY, ref workshopPadRepeatY), pressed);
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    [StructLayout(LayoutKind.Sequential)]
    private struct WorkshopXGamepad
    {
        internal ushort Buttons;
        internal byte LeftTrigger, RightTrigger;
        internal short LeftX, LeftY, RightX, RightY;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct WorkshopXState { internal uint Packet; internal WorkshopXGamepad Gamepad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint WorkshopXInputGetState(uint index, out WorkshopXState state);
#endif
}
