using System;
using System.Runtime.InteropServices;
using UnityEngine;

internal static class NeonGamepad
{
    internal readonly struct DriveInput
    {
        internal readonly float steering, accelerator, brake;
        internal readonly bool handbrake;

        internal DriveInput(short stick, byte rightTrigger, byte leftTrigger, bool handbrake)
        {
            float magnitude = Mathf.InverseLerp(7849f, 32767f, Mathf.Abs((int)stick));
            steering = Mathf.Sign(stick) * magnitude;
            accelerator = Mathf.InverseLerp(30f, 255f, rightTrigger);
            brake = Mathf.InverseLerp(30f, 255f, leftTrigger);
            this.handbrake = handbrake;
        }
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        internal uint packet;
        internal ushort buttons;
        internal byte leftTrigger, rightTrigger;
        internal short leftX, leftY, rightX, rightY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out XInputState state);

    private static int connectedIndex = -1;
    private static double nextScan;
    private static bool unavailable;
#endif

    internal static DriveInput Read()
    {
#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
        if (NeonHandlingRoadReviewRunner.TryReadWindowsGamepad(out DriveInput sample)) return sample;
#elif UNITY_EDITOR
        if (NeonInputBindings.ValidationInputActive) return default;
#endif
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        if (unavailable || !Application.isFocused) return default;
        try
        {
            if (connectedIndex >= 0 && XInputGetState((uint)connectedIndex, out XInputState connected) == 0)
                return ReadState(connected);
            connectedIndex = -1;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextScan) return default;
            nextScan = now + .75;
            for (uint index = 0; index < 4; index++)
            {
                if (XInputGetState(index, out XInputState detected) != 0) continue;
                connectedIndex = (int)index;
                return ReadState(detected);
            }
        }
        catch (DllNotFoundException) { unavailable = true; }
        catch (EntryPointNotFoundException) { unavailable = true; }
#endif
        return default;
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    private static DriveInput ReadState(XInputState state) =>
        new DriveInput(state.leftX, state.rightTrigger, state.leftTrigger, (state.buttons & 0x1000) != 0);
#endif
}
