using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Owner 27.11.2026: "beim BMW M3 E46 die Raeder sind nicht mittig - bei allen anderen Autos auch pruefen, ob die Raeder
// mittig sind; das Auto, wo es am besten ist, als Referenz nehmen und nachbauen".
// Measures every wheel in the side view (car space): the distance from the tyre to the arch lip in 5 degree steps
// round the upper arch. A centred wheel has the same distance in front and behind at equal angles; the least-squares
// fore-aft shift that evens them out is the "Versatz" (+ = the wheel belongs further forward).
// The fix moves only the visible wheel along the car (NeonWheelVisualPose rest position, both sides of an axle by the
// same amount, so the car stays symmetric). Physics, colliders and tyre forces stay as they are.
// Flags: -neon-arch-off (nothing), -neon-arch-measure (log only), -neon-arch-auto (apply the measured shift; test).
public sealed class NeonWheelArch : MonoBehaviour
{
    public static string Status = "";
    static readonly string[] Args = Environment.GetCommandLineArgs();
    static readonly bool Off = Array.IndexOf(Args, "-neon-arch-off") >= 0, MeasureOnly = Array.IndexOf(Args, "-neon-arch-measure") >= 0, Auto = Array.IndexOf(Args, "-neon-arch-auto") >= 0;
    static readonly FieldInfo RestField = typeof(NeonWheelVisualPose).GetField("restPosition", BindingFlags.NonPublic | BindingFlags.Instance);
    // Fore-aft shift per car (m, + = forward): x front axle, y rear axle. From the measurement (log lines "Radlauf").
    // Reference: BMW M4 G82 (all four wheels within 0.2 cm, gaps 3.5/3.6 cm front and behind). Test run 27.11.: shifted by
    // these values the measurement reads 0 to 1 cm. Under 0.8 cm the cars stay as they are.
    static readonly Dictionary<string, Vector2> Shift = new Dictionary<string, Vector2>
    {
        { "bmw_m3_e46", new Vector2(-.040f, .040f) },          // owner's complaint: -3.0 / +3.0 cm, after 3 cm still -1.2 / +0.9
        { "bmw_m8_f92", new Vector2(-.014f, -.014f) },         // standing runs read -0.8..-2.5 front; photos: -0.8 and -2.0 both centred
        { "audi_r8_v10_gt", new Vector2(0f, .012f) },          // standing: rear +1.2 (circle) / +1.4
        { "porsche_911_gt2_rs", new Vector2(.004f, -.009f) },
        { "bmw_m5_f90", new Vector2(-.005f, -.013f) },
    };
    PrototypeCarController car; VillaVehicleSelection sel; Transform holder; float since, stillSince = -1f, firstAt; int stage;

    void LateUpdate()
    {
        if (Off) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; sel = car.GetComponent<VillaVehicleSelection>(); }
        string id = sel != null ? sel.ActiveVehicleId : null; if (id == null) return;
        var h = car.transform.Find("Selected car - " + id);
        if (h != holder) { holder = h; since = Time.unscaledTime; stage = 0; stillSince = -1f; }
        if (h == null || stage >= 2) return;
        float age = Time.unscaledTime - since;
        // second test run: measured while the car still dropped onto its springs, the values jumped (M5) - wait until it
        // stands still (or 12 s, e.g. the frozen photo pose)
        var rb = car.GetComponent<Rigidbody>();
        bool still = rb != null && !rb.isKinematic && rb.linearVelocity.magnitude < .05f;
        if (still) { if (stillSince < 0f) stillSince = Time.unscaledTime; } else stillSince = -1f;
        bool settled = age > 4f && ((stillSince >= 0f && Time.unscaledTime - stillSince > 1.5f) || age > 12f);
        if (stage == 0 && settled) { stage = 1; firstAt = Time.unscaledTime; try { Run(id, h, true); } catch (Exception e) { stage = 2; Debug.LogException(e); } }
        else if (stage == 1 && Time.unscaledTime - firstAt > 1.5f) { stage = 2; try { Run(id, h, false); } catch (Exception e) { Debug.LogException(e); } }
    }

    // Every NeonWheelVisualPose that drives a wheel of this car (fields of the visuals components, lists, wheel records).
    List<NeonWheelVisualPose> FindPoses()
    {
        var found = new List<NeonWheelVisualPose>(); var seen = new HashSet<object>();
        var rb = car.GetComponent<Rigidbody>();
        var mbs = new List<MonoBehaviour>(car.GetComponentsInChildren<MonoBehaviour>(true));
        foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (mb != null && mb.GetType().Assembly == typeof(NeonWheelArch).Assembly) mbs.Add(mb);
        void Take(object v, int depth)
        {
            if (v == null || depth > 2) return;
            if (v is NeonWheelVisualPose p)
            {
                if (seen.Add(p) && p.Collider != null && (p.Collider.attachedRigidbody == rb || p.Collider.transform.IsChildOf(car.transform))) found.Add(p);
                return;
            }
            if (v is UnityEngine.Object || v is string || v.GetType().IsPrimitive || v.GetType().IsEnum) return;
            if (v is IEnumerable e) { foreach (var item in e) { if (item == null) continue; if (item is NeonWheelVisualPose) Take(item, depth); else if (!(item is UnityEngine.Object) && item.GetType().IsClass && !(item is string)) Fields(item, depth + 1); } return; }
        }
        void Fields(object o, int depth)
        {
            if (o == null || depth > 2) return;
            for (var t = o.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var ft = f.FieldType;
                    if (ft == typeof(NeonWheelVisualPose) || typeof(IEnumerable).IsAssignableFrom(ft) && ft != typeof(string))
                    {
                        object v; try { v = f.GetValue(o); } catch { continue; }
                        Take(v, depth);
                    }
                }
        }
        foreach (var mb in mbs) if (mb != null) Fields(mb, 0);
        return found;
    }

    static bool Box(Transform steer, Transform roll, Transform root, out Vector3 centre, out float radius)
    {
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity; bool any = false;
        var rs = new HashSet<Renderer>(steer.GetComponentsInChildren<Renderer>(false));
        if (roll != null && !roll.IsChildOf(steer)) foreach (var r in roll.GetComponentsInChildren<Renderer>(false)) rs.Add(r);
        foreach (var r in rs)
        {
            if (!r.enabled) continue;
            Bounds lb = r.localBounds; var t = r.transform;
            Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity;
            for (int k = 0; k < 8; k++)
            {
                Vector3 p = lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                p = root.InverseTransformPoint(t.TransformPoint(p)); mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
            }
            // second test run: E92, Skyline, GT-R hang large non-wheel parts under the pivots (radius read 1.6 m)
            if (mx.y - mn.y > 1.0f || mx.z - mn.z > 1.0f) continue;
            min = Vector3.Min(min, mn); max = Vector3.Max(max, mx); any = true;
        }
        centre = (min + max) * .5f; radius = Mathf.Max(max.y - min.y, max.z - min.z) * .5f;
        return any && radius > .15f && radius < .6f;
    }

    static bool Under(Transform t, HashSet<Transform> set) { for (; t != null; t = t.parent) if (set.Contains(t)) return true; return false; }

    void Run(string id, Transform h, bool first)
    {
        var poses = FindPoses();
        var wheels = new Dictionary<Transform, List<NeonWheelVisualPose>>();
        foreach (var p in poses) { if (p.Steering == null) continue; if (!wheels.TryGetValue(p.Steering, out var l)) wheels[p.Steering] = l = new List<NeonWheelVisualPose>(); l.Add(p); }
        var root = car.transform; var w2c = root.worldToLocalMatrix;
        var wheelParts = new HashSet<Transform>(wheels.Keys); foreach (var p in poses) if (p.Rolling != null) wheelParts.Add(p.Rolling);
        var pts = new List<Vector3>(); int unreadable = 0;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!r.enabled || Under(r.transform, wheelParts)) continue;
            bool opaque = true; foreach (var m in r.sharedMaterials) if (m == null || m.renderQueue >= 2500) opaque = false;
            if (!opaque) continue;
            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
            if (!mf.sharedMesh.isReadable) { unreadable++; continue; }
            var M = w2c * r.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) { var q = M.MultiplyPoint3x4(v); if (Mathf.Abs(q.x) > .45f && q.y > -1.2f && q.y < 1.2f) pts.Add(q); }
        }
        var sb = new System.Text.StringBuilder(); var ci = System.Globalization.CultureInfo.InvariantCulture;
        float sf = 0f, sr = 0f, cf = 0f, cr2 = 0f; int nf = 0, nr = 0, ncf = 0, ncr = 0;
        var hubs = new Dictionary<Transform, bool>();
        foreach (var kv in wheels)
        {
            Transform roll = null; foreach (var p in kv.Value) if (p.Rolling != null) roll = p.Rolling;
            bool boxed = Box(kv.Key, roll, root, out var hub, out float R);
            // E92, Skyline: the wheel meshes are not under the pivots - the pivot itself sits on the measured spin centre
            if (!boxed && kv.Value[0].GeometryMeasured && kv.Value[0].Collider != null)
            {
                var c0 = kv.Value[0].Collider; hub = root.InverseTransformPoint(kv.Key.position);
                R = c0.radius * Mathf.Abs(c0.transform.lossyScale.y) / Mathf.Abs(root.lossyScale.y); boxed = R > .15f && R < .6f;
                if (boxed) sb.Append(" [Drehpunkt statt Radform " + kv.Key.name + "]");
            }
            if (!boxed) { sb.Append(" [Rad ohne Mass " + kv.Key.name + " / " + (roll != null ? roll.name : "-") + " R " + R.ToString("F2", ci) + "]"); continue; }
            // Supra: one renderer per axle -> the box centre read x 0; the collider knows the side
            var col = kv.Value[0].Collider;
            if (col != null) { var cx = root.InverseTransformPoint(col.transform.TransformPoint(col.center)).x; if (Mathf.Abs(hub.x) < .3f || Mathf.Abs(hub.x - cx) > .25f) hub.x = cx; }
            var minD = new float[37]; var minP = new Vector2[37]; for (int i = 0; i < 37; i++) minD[i] = float.MaxValue;
            float hx = Mathf.Abs(hub.x);
            foreach (var p in pts)
            {
                if (Mathf.Sign(p.x) != Mathf.Sign(hub.x)) continue;
                float ax = Mathf.Abs(p.x); if (ax < hx - .02f || ax > hx + .25f) continue;
                float dz = p.z - hub.z, dy = p.y - hub.y; if (dy < -.01f) continue;
                float d = Mathf.Sqrt(dz * dz + dy * dy); if (d < R * .98f || d > R + .30f) continue;
                int b = Mathf.RoundToInt(Mathf.Atan2(dy, dz) * Mathf.Rad2Deg / 5f); if (b < 0 || b > 36) continue;
                if (d < minD[b]) { minD[b] = d; minP[b] = new Vector2(dz, dy); }
            }
            double num = 0, den = 0; int n = 0;
            for (int b = 2; b <= 15; b++)
            {
                float f = minD[b], r = minD[36 - b]; if (f == float.MaxValue || r == float.MaxValue) continue;
                float c = Mathf.Cos(b * 5f * Mathf.Deg2Rad); num += c * (f - r); den += 2.0 * c * c; n++;
            }
            float s = den > 0 && n >= 4 ? (float)(num / den) : float.NaN;
            // circle through the arch lip (20..160 degrees): its centre does not depend on how high the wheel stands
            double sz = 0, sy = 0, szz = 0, syy = 0, szy = 0, sw = 0, szw = 0, syw = 0; int m = 0;
            for (int b = 4; b <= 32; b++)
            {
                if (minD[b] == float.MaxValue) continue;
                double z = minP[b].x, y = minP[b].y, w = z * z + y * y;
                sz += z; sy += y; szz += z * z; syy += y * y; szy += z * y; sw += w; szw += z * w; syw += y * w; m++;
            }
            float cz = float.NaN, cy = float.NaN, cr = float.NaN;
            if (m >= 8)
            {
                double a11 = szz, a12 = szy, a13 = sz, a22 = syy, a23 = sy, a33 = m, b1 = -szw, b2 = -syw, b3 = -sw;
                double det = a11 * (a22 * a33 - a23 * a23) - a12 * (a12 * a33 - a23 * a13) + a13 * (a12 * a23 - a22 * a13);
                if (Math.Abs(det) > 1e-12)
                {
                    double D = (b1 * (a22 * a33 - a23 * a23) - a12 * (b2 * a33 - a23 * b3) + a13 * (b2 * a23 - a22 * b3)) / det;
                    double E = (a11 * (b2 * a33 - a23 * b3) - b1 * (a12 * a33 - a23 * a13) + a13 * (a12 * b3 - b2 * a13)) / det;
                    double F = (a11 * (a22 * b3 - b2 * a23) - a12 * (a12 * b3 - b2 * a13) + b1 * (a12 * a23 - a22 * a13)) / det;
                    cz = (float)(-D / 2); cy = (float)(-E / 2); cr = (float)Math.Sqrt(Math.Max(0, cz * cz + cy * cy - F));
                }
            }
            bool front = hub.z > 0f; hubs[kv.Key] = front;
            string side = (front ? "v" : "h") + (hub.x < 0f ? "l" : "r");
            float G(int b) => minD[b] == float.MaxValue ? float.NaN : (minD[b] - R) * 100f;
            sb.AppendFormat(ci, " [{0}: Rad x {8:F3} z {1:F3} R {2:F3}, Luft vorn {3:F1} oben {4:F1} hinten {5:F1} cm, Versatz {6:+0.0;-0.0} cm, {7} Paare, Bogen {9:+0.0;-0.0} cm (Hoehe {10:F1}, Radius {11:F1} cm, {12} Punkte)]", side, hub.z, R, G(3), G(18), G(33), s * 100f, n, hub.x, cz * 100f, cy * 100f, cr * 100f, m);
            if (!float.IsNaN(s)) { if (front) { sf += s; nf++; } else { sr += s; nr++; } }
            if (!float.IsNaN(cz)) { if (front) { cf += cz; ncf++; } else { cr2 += cz; ncr++; } }
        }
        Vector2 meas = new Vector2(nf > 0 ? sf / nf : 0f, nr > 0 ? sr / nr : 0f);
        string head = string.Format(ci, "Radlauf {0} {1}: {2} Raeder, {3} Karosseriepunkte{4}, Achsversatz vorn {5:+0.0;-0.0} cm hinten {6:+0.0;-0.0} cm, Bogenmitte vorn {7:+0.0;-0.0} cm hinten {8:+0.0;-0.0} cm",
            id, first ? "vorher" : "nachher", wheels.Count, pts.Count, unreadable > 0 ? " (" + unreadable + " Teile nicht lesbar)" : "", meas.x * 100f, meas.y * 100f,
            ncf > 0 ? cf / ncf * 100f : float.NaN, ncr > 0 ? cr2 / ncr * 100f : float.NaN);
        Debug.Log(head + sb);
        Status = head;
        if (!first || MeasureOnly || RestField == null) return;
        Vector2 shift;
        if (!Shift.TryGetValue(id, out shift)) { if (!Auto) return; shift = new Vector2(Mathf.Clamp(meas.x, -.08f, .08f), Mathf.Clamp(meas.y, -.08f, .08f)); }
        foreach (var kv in wheels)
        {
            if (!hubs.TryGetValue(kv.Key, out bool front)) continue;
            float dzc = front ? shift.x : shift.y; if (Mathf.Abs(dzc) < .002f) continue;
            foreach (var p in kv.Value)
            {
                var frame = p.Steering.parent; if (frame == null) continue;
                var rest = (Vector3)RestField.GetValue(p);
                RestField.SetValue(p, rest + frame.InverseTransformVector(root.forward * dzc));
            }
        }
        Debug.Log(string.Format(ci, "Radlauf {0}: Raeder verschoben vorn {1:+0.0;-0.0} cm, hinten {2:+0.0;-0.0} cm ({3})", id, shift.x * 100f, shift.y * 100f, Shift.ContainsKey(id) ? "Tabelle" : "automatisch"));
    }
}
