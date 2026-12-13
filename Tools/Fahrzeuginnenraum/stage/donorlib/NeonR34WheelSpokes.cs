using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// R34 wheels did not roll (owner 01.12.2026: "die Raeder rollen nicht"). Start probe, side camera at the rear wheel:
//  - the rolling pivots turn, but the visible 5-spoke rims stand still: hiding the body part "Object_8" (material
//    FrontBumper1Mtl, shared by bumper and rim spokes) removes the spokes - SkylineNeuVisuals only splits Object_25
//    (brake rotor) and Object_26 (rim lip) per wheel;
//  - hung under the rolling pivot the spokes orbited a point ~9 cm beside the wheel centre: the pivot (hub measured by the
//    game from the split pieces, which keep all source vertices) is off the true wheel centre. The same offset made the
//    body hop 2 x 9 cm per revolution through NeonTyreSeating.
// Here, at rest (rig restored, steering and roll at zero), per wheel: the true centre = trimmed centroid of the spoke
// vertices (5-fold symmetric rim) in the plane across the spin axis; the rolling pivot moves there (its children keep
// their world pose); the spoke triangles of Object_8 round that centre are cut out and hung under the rolling pivot; the
// tyre seating gets a clean cylinder round the new pivot with the tyre radius measured on the tyre part (Object_6).
// Off switch -neon-r34spokes-off.
[DefaultExecutionOrder(32095)]
public sealed class NeonR34WheelSpokes : MonoBehaviour
{
    static readonly bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-r34spokes-off") >= 0;
    const string SpokePart = "Object_8", TyrePart = "Object_6";
    public static float SpokeRadius = .30f, SpokeHalfWidth = .18f;
    public static string Status = "";
    const BindingFlags I = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    PrototypeCarController car; VillaVehicleSelection selection; Component done; float next;
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

    void LateUpdate()
    {
        if (Off || NeonR34Body.Wanted || Time.unscaledTime < next) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); }
        if (selection == null || selection.ActiveVehicleId != NeonR34Lamps.Id) return;
        var visuals = car.GetComponentInChildren<SkylineNeuVisuals>();
        if (visuals == null || visuals == done) return;
        next = Time.unscaledTime + .5f;
        var poses = typeof(SkylineNeuVisuals).GetField("poses", I)?.GetValue(visuals) as List<NeonWheelVisualPose>;
        if (poses == null || poses.Count != 4) return;
        try { Fix(visuals, poses); } catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        done = visuals;
    }

    static MeshRenderer Part(SkylineNeuVisuals v, string name) { foreach (var r in v.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == name) return r; return null; }

    void Fix(SkylineNeuVisuals visuals, List<NeonWheelVisualPose> poses)
    {
        var seating = typeof(SkylineNeuVisuals).GetField("seating", I)?.GetValue(visuals) as NeonTyreSeating;
        if (seating != null) seating.RestoreRig();
        var keepSteer = new Quaternion[4]; var keepRoll = new Quaternion[4];
        for (int w = 0; w < 4; w++) { keepSteer[w] = poses[w].Steering.localRotation; keepRoll[w] = poses[w].Rolling.localRotation; poses[w].Steering.localRotation = Quaternion.identity; poses[w].Rolling.localRotation = Quaternion.identity; }
        var sb = new System.Text.StringBuilder("R34 Raeder:"); var ci = System.Globalization.CultureInfo.InvariantCulture;
        var spokes = Part(visuals, SpokePart); var tyres = Part(visuals, TyrePart);
        var sMesh = spokes != null ? spokes.GetComponent<MeshFilter>()?.sharedMesh : null;
        if (sMesh == null || !sMesh.isReadable) { Status = "R34 Raeder: Speichenteil fehlt"; Debug.Log(Status); Restore(poses, keepSteer, keepRoll); return; }
        var axes = new Vector3[4]; for (int w = 0; w < 4; w++) axes[w] = poses[w].SpinAxis.normalized;
        // spoke part triangles with their centroid, per wheel in steering space
        var sv = sMesh.vertices; var sWorld = spokes.transform.localToWorldMatrix;
        var centres = new Vector3[4];
        for (int w = 0; w < 4; w++)
        {
            var st = poses[w].Steering; var A = axes[w];
            // vertices of the spoke part near this wheel (generous radius round the game's pivot), trimmed centroid
            var pts = new List<Vector3>();
            foreach (var p in sv) { var q = st.InverseTransformPoint(sWorld.MultiplyPoint3x4(p)); float ax = Vector3.Dot(q, A); if ((q - A * ax).magnitude < .42f && Mathf.Abs(ax) < .22f) pts.Add(q); }
            Vector3 c = Vector3.zero;
            if (pts.Count > 0)
            {
                foreach (var q in pts) c += q; c /= pts.Count;
                for (int it = 0; it < 4; it++)
                {
                    Vector3 sum = Vector3.zero; int n = 0;
                    foreach (var q in pts) { var d = q - c; d -= A * Vector3.Dot(d, A); if (d.magnitude < SpokeRadius) { sum += q; n++; } }
                    if (n > 0) c = sum / n;
                }
            }
            centres[w] = c;
        }
        // split the spoke part by the true centres
        var groups = new List<int>[5, sMesh.subMeshCount]; int[] count = new int[5];
        for (int w = 0; w < 5; w++) for (int s = 0; s < sMesh.subMeshCount; s++) groups[w, s] = new List<int>();
        for (int s = 0; s < sMesh.subMeshCount; s++)
        {
            if (sMesh.GetTopology(s) != MeshTopology.Triangles) continue;
            var t = sMesh.GetTriangles(s);
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                Vector3 g = sWorld.MultiplyPoint3x4((sv[t[k]] + sv[t[k + 1]] + sv[t[k + 2]]) / 3f); int owner = 4;
                for (int w = 0; w < 4 && owner == 4; w++)
                {
                    var d = poses[w].Steering.InverseTransformPoint(g) - centres[w]; float ax = Vector3.Dot(d, axes[w]);
                    if ((d - axes[w] * ax).magnitude <= SpokeRadius && Mathf.Abs(ax) <= SpokeHalfWidth) owner = w;
                }
                groups[owner, s].Add(t[k]); groups[owner, s].Add(t[k + 1]); groups[owner, s].Add(t[k + 2]); count[owner]++;
            }
        }
        // tyre radius round the true centre (tyre part), for the seating cylinder
        var tyreR = new float[4]; var tv = tyres != null ? tyres.GetComponent<MeshFilter>()?.sharedMesh : null;
        for (int w = 0; w < 4; w++)
        {
            var rs = new List<float>();
            if (tv != null && tv.isReadable)
            {
                var tw = tyres.transform.localToWorldMatrix;
                foreach (var p in tv.vertices) { var d = poses[w].Steering.InverseTransformPoint(tw.MultiplyPoint3x4(p)) - centres[w]; float ax = Vector3.Dot(d, axes[w]); float r = (d - axes[w] * ax).magnitude; if (Mathf.Abs(ax) < .2f && r > .26f && r < .42f) rs.Add(r); }
            }
            rs.Sort(); tyreR[w] = rs.Count > 20 ? rs[Mathf.RoundToInt(.97f * (rs.Count - 1))] : .33f;
        }
        // same tyres all round; the front measurement also caught arch trim of the tyre part (.39/.40 vs .335 rear)
        float tyre = float.MaxValue; foreach (var r in tyreR) if (r > .29f) tyre = Mathf.Min(tyre, r); if (tyre == float.MaxValue) tyre = .33f;
        for (int w = 0; w < 4; w++) tyreR[w] = tyre;
        // move each rolling pivot to its true centre (children keep their world pose), then hang the spokes under it
        for (int w = 0; w < 4; w++)
        {
            var roll = poses[w].Rolling; var A = axes[w];
            Vector3 shift = centres[w] - A * Vector3.Dot(centres[w], A);          // across the axle only
            Vector3 localShift = roll.parent.InverseTransformVector(poses[w].Steering.TransformVector(shift));
            var kids = new List<Transform>(); var at = new List<Vector3>();
            foreach (Transform k in roll) { kids.Add(k); at.Add(k.position); }
            roll.localPosition += localShift;
            for (int k = 0; k < kids.Count; k++) kids[k].position = at[k];
            if (count[w] > 0)
            {
                var piece = Instantiate(sMesh); piece.name = sMesh.name + " R34 Speichen " + w; owned.Add(piece);
                for (int s = 0; s < sMesh.subMeshCount; s++) piece.SetTriangles(groups[w, s], s, true);
                var go = new GameObject(SpokePart + " R34 Speichen " + w); owned.Add(go);
                go.transform.SetPositionAndRotation(spokes.transform.position, spokes.transform.rotation); go.transform.localScale = spokes.transform.lossyScale;
                go.transform.SetParent(roll, true);
                go.AddComponent<MeshFilter>().sharedMesh = piece;
                var nr = go.AddComponent<MeshRenderer>(); nr.sharedMaterials = spokes.sharedMaterials; nr.shadowCastingMode = spokes.shadowCastingMode; nr.receiveShadows = spokes.receiveShadows;
                nr.lightProbeUsage = spokes.lightProbeUsage; nr.reflectionProbeUsage = spokes.reflectionProbeUsage;
            }
            // seating: cylinder round the (new) pivot, tyre radius, in rolling space
            if (seating != null && typeof(NeonTyreSeating).GetField("tread", I)?.GetValue(seating) is Vector3[][] tread && w < tread.Length)
            {
                Vector3 Ar = roll.InverseTransformDirection(poses[w].Steering.TransformDirection(A)).normalized;
                Vector3 U = Vector3.Cross(Ar, Mathf.Abs(Ar.y) < .9f ? Vector3.up : Vector3.forward).normalized, V = Vector3.Cross(Ar, U);
                var cyl = new Vector3[192]; const float half = .09f;
                for (int k = 0; k < 96; k++) { float a = k * Mathf.PI * 2f / 96f; var d = (U * Mathf.Cos(a) + V * Mathf.Sin(a)) * tyreR[w]; cyl[2 * k] = Ar * -half + d; cyl[2 * k + 1] = Ar * half + d; }
                tread[w] = cyl;
            }
            sb.AppendFormat(ci, " [{0}: Mitte verschoben {1:F1} cm, Speichen {2} Dr, Reifen r {3:F3}]", w, shift.magnitude * 100f, count[w], tyreR[w]);
        }
        var rest = Instantiate(sMesh); rest.name = sMesh.name + " ohne R34 Speichen"; owned.Add(rest);
        for (int s = 0; s < sMesh.subMeshCount; s++) rest.SetTriangles(groups[4, s], s, true);
        spokes.GetComponent<MeshFilter>().sharedMesh = rest;
        sb.Append(" [Rest " + count[4] + " Dr]");
        Restore(poses, keepSteer, keepRoll);
        Status = sb.ToString(); Debug.Log(Status);
    }
    static void Restore(List<NeonWheelVisualPose> poses, Quaternion[] steer, Quaternion[] roll)
    { for (int w = 0; w < 4; w++) { poses[w].Steering.localRotation = steer[w]; poses[w].Rolling.localRotation = roll[w]; } }

    void OnDestroy() { foreach (var o in owned) if (o != null) Destroy(o); }
}
