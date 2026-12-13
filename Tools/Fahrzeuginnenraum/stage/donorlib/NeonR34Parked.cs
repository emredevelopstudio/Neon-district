using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Owner 04.12.2026: "Entfern den anderen r34 der in der garage ist, den roten muss in der garage sein, aktualisiere auch das tablett".
// The parked R34 (villa garage, dealer and used-car exhibits) and its picture on the villa tablet show the red V-spec body
// that NeonR34Body puts on the driven car, instead of the old black model. The old model's renderers are switched off,
// a copy of the loaded GLB template stands in their place (hubs centred like the old wheels, tyres on the ground),
// all its lamps dark. Off with -neon-r34parked-off (or -neon-r34body-off).
public sealed class NeonR34Parked : MonoBehaviour
{
    const string BodyName = "R34 V-spec Karosserie (geparkt)";
    static readonly bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-r34parked-off") >= 0;
    static readonly string[] Prefixes = { "Villa parked - ", "Exhibition only / ", "Used car / " };
    static readonly string[] Wheels = { "WHEEL_LF", "WHEEL_RF", "WHEEL_LR", "WHEEL_RR" };
    const float TyreRadius = .316f;

    sealed class Shown { public GameObject body; public readonly HashSet<Renderer> mine = new HashSet<Renderer>(); public readonly List<Renderer> old = new List<Renderer>(); }
    readonly Dictionary<Transform, Shown> shown = new Dictionary<Transform, Shown>();
    readonly List<Transform> gone = new List<Transform>();
    readonly List<Renderer> scratch = new List<Renderer>();
    Type exhibitType; float nextScan, nextTablet; Texture2D preview;
    static MaterialPropertyBlock dark;
    static FieldInfo cacheField;

    void Start() { if (Off) { enabled = false; return; } exhibitType = Type.GetType("NeonDealerExhibit, Assembly-CSharp"); }

    void Update()
    {
        if (!NeonR34Body.Wanted) return;
        var template = NeonR34Body.Template; if (template == null) return;
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + 1f;
            try { Scan(template); } catch (Exception e) { Debug.LogException(e); nextScan = Time.unscaledTime + 10f; }
        }
        if (Time.unscaledTime >= nextTablet)
        {
            nextTablet = Time.unscaledTime + .2f;
            try { Tablet(template); } catch (Exception e) { Debug.LogException(e); nextTablet = Time.unscaledTime + 10f; }
        }
    }

    // ---------------------------------------------------------------- parked and exhibited copies

    void Scan(GameObject template)
    {
        foreach (var d in FindObjectsByType<NeonParkedVehicleDetail>(FindObjectsSortMode.None)) Consider(d.transform, template);
        if (exhibitType != null)
            foreach (var o in FindObjectsByType(exhibitType, FindObjectsSortMode.None))
                if (o is Component c) Consider(c.transform, template);
        gone.Clear();
        foreach (var pair in shown) if (pair.Key == null || pair.Value.body == null) gone.Add(pair.Key);
        foreach (var t in gone) shown.Remove(t);
        // other helpers may switch renderers back on or add parts later: the old model stays off
        foreach (var pair in shown) HideOld(pair.Key, pair.Value);
    }

    void Consider(Transform t, GameObject template)
    {
        if (shown.ContainsKey(t)) return;
        bool r34 = false;
        foreach (var p in Prefixes) if (t.name == p + NeonR34Body.Id) { r34 = true; break; }
        if (!r34) return;
        var s = new Shown();
        s.body = Build(template, t, s.mine);
        shown[t] = s;
        HideOld(t, s);
        Debug.Log("R34 geparkt: rote Karosserie statt altem Modell (" + t.name + "), alte Teile aus " + s.old.Count);
    }

    void HideOld(Transform holder, Shown s)
    {
        holder.GetComponentsInChildren(true, scratch);
        foreach (var r in scratch)
        {
            if (r == null || s.mine.Contains(r) || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            if (r.name.StartsWith(NeonPlates.Marker, StringComparison.Ordinal) || r.name.StartsWith("Contact shadow", StringComparison.Ordinal)) continue;
            if (!s.old.Contains(r)) s.old.Add(r);
            if (r.enabled) r.enabled = false;
        }
    }

    void OnDestroy()
    {
        foreach (var pair in shown)
        {
            foreach (var r in pair.Value.old) if (r != null) r.enabled = true;
            if (pair.Value.body != null) Destroy(pair.Value.body);
        }
        shown.Clear();
    }

    // Copy of the V-spec body in the holder's space: hubs centred on x/z = 0 like the old model's wheels (the driven car
    // puts the mean hub onto the mean wheel pivot, which is the holder origin), lowest tyre point on the holder's ground (y 0).
    static GameObject Build(GameObject template, Transform holder, HashSet<Renderer> mine)
    {
        var body = Instantiate(template, holder, false); body.name = BodyName; body.SetActive(true);
        body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity;
        var ls = holder.lossyScale; body.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
        dark ??= new MaterialPropertyBlock();
        foreach (var r in body.GetComponentsInChildren<Renderer>(true))
        {
            mine.Add(r);
            r.gameObject.layer = holder.gameObject.layer;
            if (r.name.StartsWith("GFORCE", StringComparison.Ordinal)) { r.enabled = false; continue; }
            // same shadow rule as the driven body: shell and tyres cast, cockpit and small parts not
            bool keep = r.bounds.size.magnitude > .5f && !Under(r.transform, "COCKPIT_HR") || r.name.StartsWith("GEO_TYRE", StringComparison.Ordinal);
            if (Under(r.transform, "WHEEL_") && !r.name.StartsWith("GEO_TYRE", StringComparison.Ordinal) || Under(r.transform, "DISC_") || Under(r.transform, "SUSP_")) keep = false;
            if (!keep) r.shadowCastingMode = ShadowCastingMode.Off;
            // the file's lamp materials glow all the time: a parked car has its lights off
            var m = r.sharedMaterial;
            if (m != null && m.HasProperty("emissiveFactor") && m.GetColor("emissiveFactor").maxColorComponent > .01f)
            {
                r.GetPropertyBlock(dark); dark.SetColor("emissiveFactor", Color.black); r.SetPropertyBlock(dark);
            }
        }
        Vector3 mean = Vector3.zero; int n = 0;
        foreach (var w in Wheels) { var t = Find(body.transform, w); if (t != null) { mean += holder.InverseTransformPoint(t.position); n++; } }
        if (n > 0) mean /= n;
        float low = float.MaxValue;
        foreach (var mf in body.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.name.StartsWith("GEO_TYRE", StringComparison.Ordinal) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            foreach (var v in mf.sharedMesh.vertices) low = Mathf.Min(low, holder.InverseTransformPoint(mf.transform.TransformPoint(v)).y);
        }
        if (low == float.MaxValue) low = mean.y - TyreRadius;
        body.transform.position += holder.TransformVector(new Vector3(-mean.x, -low, -mean.z));
        return body;
    }

    static bool Under(Transform t, string prefix) { for (; t != null; t = t.parent) if (t.name.StartsWith(prefix, StringComparison.Ordinal)) return true; return false; }
    static Transform Find(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform c in root) { var f = Find(c, name); if (f != null) return f; }
        return null;
    }

    // ---------------------------------------------------------------- villa tablet picture

    // The tablet renders each owned car once from its Resources model; the R34 entry (and the tablet's cache) gets a picture
    // of the red body instead, made with the same studio: camera angle, softboxes, background and framing.
    void Tablet(GameObject template)
    {
        var tablet = FindAnyObjectByType<NeonVillaTabletPresentation>(); if (tablet == null) return;
        foreach (var e in tablet.Entries)
        {
            if (e.Id != NeonR34Body.Id || e.Preview == null || e.Preview == preview) continue;
            if (preview == null) preview = RenderPreview(template);
            if (preview == null) return;
            e.Preview = preview;
            cacheField ??= typeof(NeonVillaTabletPresentation).GetField("cache", BindingFlags.NonPublic | BindingFlags.Instance);
            if (cacheField?.GetValue(tablet) is Dictionary<string, Texture2D> cache) cache[e.Id] = preview;
            Debug.Log("R34 geparkt: Tablett-Bild durch rote Karosserie ersetzt");
        }
    }

    static Texture2D RenderPreview(GameObject template)
    {
        const int Layer = 31;
        var studio = new GameObject("R34 Tablett-Studio") { hideFlags = HideFlags.HideAndDontSave };
        studio.transform.position = new Vector3(0f, -520f, 0f);   // away from the tablet's own studio at -450
        RenderTexture target = null; var active = RenderTexture.active;
        try
        {
            var c = new GameObject("R34 Tablett-Kamera") { hideFlags = HideFlags.HideAndDontSave }; c.transform.SetParent(studio.transform, false);
            var camera = c.AddComponent<Camera>(); camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.035f, .06f, .085f); camera.cullingMask = 1 << Layer;
            camera.fieldOfView = 35; camera.nearClipPlane = .05f; camera.farClipPlane = 35; camera.useOcclusionCulling = false;
            var data = camera.GetUniversalAdditionalCameraData(); data.renderShadows = false; data.renderPostProcessing = false;
            foreach (var spec in new[] { new Vector4(4, 5, 4, 6), new Vector4(-4, 3, 2, 4), new Vector4(0, 4, -5, 5) })
            {
                var lamp = new GameObject("R34 Tablett-Licht") { hideFlags = HideFlags.HideAndDontSave }; lamp.transform.SetParent(studio.transform, false);
                lamp.transform.localPosition = new Vector3(spec.x, spec.y, spec.z); lamp.transform.LookAt(studio.transform.position);
                var light = lamp.AddComponent<Light>(); light.type = LightType.Spot; light.spotAngle = 95; light.range = 18; light.intensity = spec.w;
                light.cullingMask = 1 << Layer; light.color = new Color(.91f, .95f, 1f); light.shadows = LightShadows.None;
            }
            target = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32) { name = "R34 Tablett", antiAliasing = 2 }; target.Create();
            var holder = new GameObject("R34 Tablett-Modell") { hideFlags = HideFlags.HideAndDontSave };
            holder.transform.SetParent(studio.transform, false);
            Build(template, holder.transform, new HashSet<Renderer>());
            foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            bool found = false; Bounds bounds = default;
            foreach (var r in holder.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!found) return null;
            holder.transform.position += studio.transform.position - bounds.center;
            float radius = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) * .5f;
            camera.transform.position = studio.transform.position + new Vector3(1.16f, .52f, 1.45f) * Mathf.Max(1.2f, radius) * 1.5f;
            camera.transform.LookAt(studio.transform.position + Vector3.up * .10f);
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target;
            var image = new Texture2D(640, 360, TextureFormat.RGB24, false) { name = "Tablet " + NeonR34Body.Id + " V-spec" };
            image.ReadPixels(new Rect(0, 0, 640, 360), 0, 0); image.Apply();
            return image;
        }
        finally
        {
            RenderTexture.active = active;
            if (target != null) { target.Release(); Destroy(target); }
            Destroy(studio);
        }
    }
}
