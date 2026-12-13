using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// The R34 hopped while driving "wie ein Gummiball" (owner 01.12.2026). Start probe trace: the physics body stays level
// (y 0.4968 at 0-87 km/h), but the visible car (NeonTyreSeating moves the model root) rose and fell by ~19 cm exactly
// once per wheel revolution. NeonTyreSeating seats the body on the lowest point of a "tread" point set it reads from
// the wheel meshes, rotated with the spinning wheel; for the R34's split wheel meshes this set is not a circle round
// the real spin axis, so its lowest point changes with the wheel angle.
// Fix: replace each tread set by a clean cylinder round the wheel's measured spin axis (NeonWheelVisualPose.SpinAxis,
// pivot = measured hub centre) with the tyre radius taken from the set's own tread band. The lowest point of a cylinder
// is the same at every wheel angle, so the body only follows the ground. By reflection (NeonTyreSeating is game code).
// Off switch -neon-treadfix-off; -neon-treadfix-all applies it to every car with tyre seating.
[DefaultExecutionOrder(32090)]
public sealed class NeonTreadFix : MonoBehaviour
{
    static readonly string[] Args = Environment.GetCommandLineArgs();
    static readonly bool Off = Array.IndexOf(Args, "-neon-treadfix-off") >= 0, All = Array.IndexOf(Args, "-neon-treadfix-all") >= 0;
    static readonly HashSet<string> Ids = new HashSet<string> { "nissan_skyline_rb26" };
    public static string Status = "";
    const BindingFlags I = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    PrototypeCarController car; VillaVehicleSelection selection; Type seatType; FieldInfo fTread, fHubs; float next;
    readonly HashSet<Component> done = new HashSet<Component>();

    void Update()
    {
        if (Off || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 1f;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); }
        if (selection == null || (!All && !Ids.Contains(selection.ActiveVehicleId))) return;
        if (selection.ActiveVehicleId == NeonR34Body.Id && NeonR34Body.Wanted) return;   // new R34 body seats its own tyres
        if (seatType == null)
        {
            seatType = typeof(PrototypeCarController).Assembly.GetType("NeonTyreSeating"); if (seatType == null) { Off2("kein NeonTyreSeating"); return; }
            fTread = seatType.GetField("tread", I); fHubs = seatType.GetField("hubs", I);
            if (fTread == null || fHubs == null) { Off2("Felder fehlen"); return; }
        }
        var seat = car.GetComponentInChildren(seatType, true) as Component;
        if (seat == null || done.Contains(seat)) return;
        if (Fix(seat)) done.Add(seat);
    }
    void Off2(string why) { Status = why; seatType = null; next = float.MaxValue; Debug.LogWarning("Tread fix: " + why); }

    bool Fix(Component seat)
    {
        var tread = fTread.GetValue(seat) as Vector3[][]; var hubs = fHubs.GetValue(seat) as Transform[];
        if (tread == null || hubs == null) return false;
        // spin axes from the wheel poses of the car's visuals (any component with a List<NeonWheelVisualPose> "poses")
        var axes = new Dictionary<Transform, Vector3>();
        foreach (var mb in car.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null) continue; var f = mb.GetType().GetField("poses", I);
            if (f != null && f.GetValue(mb) is IEnumerable list)
                foreach (var p in list) if (p is NeonWheelVisualPose pose && pose.Rolling != null) axes[pose.Rolling] = pose.SpinAxis;
        }
        var sb = new System.Text.StringBuilder("Tread fix " + selection.ActiveVehicleId + ":"); var ci = System.Globalization.CultureInfo.InvariantCulture; int fixedN = 0;
        for (int i = 0; i < 4 && i < tread.Length && i < hubs.Length; i++)
        {
            var pts = tread[i]; if (pts == null || pts.Length < 8 || hubs[i] == null) { sb.Append(" [" + i + " leer]"); continue; }
            Vector3 A = axes.TryGetValue(hubs[i], out var ax) && ax.sqrMagnitude > .5f ? ax.normalized : Vector3.right;
            Vector3 U = Vector3.Cross(A, Mathf.Abs(A.y) < .9f ? Vector3.up : Vector3.forward).normalized, V = Vector3.Cross(A, U);
            float amin = float.MaxValue, amax = float.MinValue;
            foreach (var p in pts) { float a = Vector3.Dot(p, A); amin = Mathf.Min(amin, a); amax = Mathf.Max(amax, a); }
            float mid = (amin + amax) * .5f, width = amax - amin;
            var band = new List<float>(); var allR = new List<float>();
            foreach (var p in pts)
            {
                float a = Vector3.Dot(p, A), r = (p - A * a).magnitude; allR.Add(r);
                if (Mathf.Abs(a - mid) < .35f * width) band.Add(r);
            }
            // the set mixes rim (inner) and tyre (outer) points: the tyre's outer edge is the contact radius (R34: rim median
            // .27 m, tyre .35 m; the stock 245/40 R18 tyre has .327 m) - take the 95th percentile, not the median
            allR.Sort(); float rLo = allR[0], rHi = allR[allR.Count - 1]; float radius = allR[Mathf.Clamp(Mathf.RoundToInt(.95f * (allR.Count - 1)), 0, allR.Count - 1)];
            if (radius < .15f || radius > .6f) { sb.AppendFormat(ci, " [{0} Radius {1:F3} unplausibel, unveraendert]", i, radius); continue; }
            var cyl = new Vector3[192]; float half = Mathf.Max(.02f, .35f * width);
            for (int k = 0; k < 96; k++)
            {
                float t = k * Mathf.PI * 2f / 96f; var d = (U * Mathf.Cos(t) + V * Mathf.Sin(t)) * radius;
                cyl[2 * k] = A * (mid - half) + d; cyl[2 * k + 1] = A * (mid + half) + d;
            }
            tread[i] = cyl; fixedN++;
            sb.AppendFormat(ci, " [{0} {1}: Achse ({2:F2},{3:F2},{4:F2}) Radius {5:F3} (Punkte {6}, r {7:F3}..{8:F3}) Breite {9:F3}]", i, hubs[i].name, A.x, A.y, A.z, radius, pts.Length, rLo, rHi, width);
        }
        Status = sb.ToString(); Debug.Log(Status);
        return fixedN > 0;
    }
}
