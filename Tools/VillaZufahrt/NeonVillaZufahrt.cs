using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Eigene Lade-DLL (NeonVillaZufahrt.dll), im Hauptbuild über ScriptingAssemblies.json
// und RuntimeInitializeOnLoads.json eingetragen. Hält Grundstück und Zufahrt der drei
// Villen frei von der R8-Straßenbebauung (NeonDreiSpielorte + NeonR8Streetscape).
// Straßen, Gehwegflächen (terrain-Stücke) und die Villen selbst bleiben unberührt.
public sealed class NeonVillaZufahrt : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Rect[] keep;
    static Scene scheduled;
    MonoBehaviour orte, strasse;
    float next;
    bool streetDone;
    int removedOrte, removedStrasse;
    readonly List<string> names = new List<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register() { scheduled = default; SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
    static void Loaded(Scene s, LoadSceneMode m) => Install();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" || scheduled == scene) return;
        scheduled = scene;
        var go = new GameObject("Villa-Zufahrten frei");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<NeonVillaZufahrt>();
    }

    static Rect[] Keep()
    {
        if (keep != null) return keep;
        // Grundstücke inkl. 3-m-Puffer und private Zufahrten (Weltkoordinaten, ExactPoiLayout).
        keep = new[]
        {
            NeonExactPoiLayout.HomeReservation, NeonExactPoiLayout.HomeAccessReservation,
            NeonExactPoiLayout.MeditationReservation, NeonExactPoiLayout.MeditationAccessReservation,
            NeonExactPoiLayout.FontanellesReservation, NeonExactPoiLayout.FontanellesAccessReservation
        };
        return keep;
    }

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + .4f;
        try
        {
            if (orte == null || strasse == null)
            {
                var owner = GameObject.Find("R8 · Straßenraum und Landschaft");
                if (owner == null) return;
                foreach (var b in owner.GetComponents<MonoBehaviour>())
                {
                    if (b == null) continue;
                    string n = b.GetType().Name;
                    if (n == "NeonDreiSpielorte") orte = b;
                    else if (n == "NeonR8Streetscape") strasse = b;
                }
            }
            if (orte != null) SweepOrte();
            if (strasse != null && !streetDone) SweepStreetscape();
        }
        catch (Exception e) { Debug.LogError("VILLA ZUFAHRT: " + e); enabled = false; }
    }

    // Handplatzierte Adressen: geprüft wird die echte Kollision bzw. Darstellung, sobald
    // eine Adresse in Reichweite geladen ist. Danach wird sie dauerhaft aus dem Index genommen.
    void SweepOrte()
    {
        var type = orte.GetType();
        var cells = type.GetField("cells", All)?.GetValue(orte) as IDictionary;
        if (cells == null) throw new InvalidOperationException("Adressindex nicht gefunden");
        MethodInfo release = null;
        foreach (DictionaryEntry cell in cells)
        {
            var list = cell.Value as IList;
            if (list == null) continue;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                object site = list[i];
                var st = site.GetType();
                var inst = st.GetField("instance", All).GetValue(site) as GameObject;
                if (inst == null) continue;
                if ((bool)(st.GetField("terrain", All)?.GetValue(site) ?? false)) continue;
                if (!Blocks(inst)) continue;
                if (release == null) release = type.GetMethod("Release", All);
                inst.SetActive(false);
                release.Invoke(orte, new[] { site });
                foreach (string q in new[] { "pending", "live", "frontages" })
                    (type.GetField(q, All)?.GetValue(orte) as IList)?.Remove(site);
                list.RemoveAt(i);
                removedOrte++;
                names.Add((string)st.GetField("k", All).GetValue(site));
                Report();
            }
        }
    }

    static bool Blocks(GameObject inst)
    {
        bool any = false;
        foreach (var box in inst.GetComponentsInChildren<BoxCollider>(true))
        {
            if (box.isTrigger) continue;
            any = true;
            if (HitsKeep(Corners(box.transform, box.center, box.size))) return true;
        }
        if (any) return false;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var b = r.bounds;
            if (HitsKeep(new[] { new Vector2(b.min.x, b.min.z), new Vector2(b.max.x, b.min.z), new Vector2(b.max.x, b.max.z), new Vector2(b.min.x, b.max.z) })) return true;
        }
        return false;
    }

    // Gestreamte Fassaden ohne eigene Objekte: Grundfläche aus den Prefab-Kollisionsboxen.
    void SweepStreetscape()
    {
        var type = strasse.GetType();
        var tiles = type.GetField("tiles", All)?.GetValue(strasse) as IDictionary;
        var models = type.GetField("models", All)?.GetValue(strasse) as Array;
        if (tiles == null || models == null || tiles.Count == 0) return;
        var skyline = type.GetField("skyline", All)?.GetValue(strasse) as IDictionary;
        var physical = type.GetField("physical", All)?.GetValue(strasse);
        var visible = type.GetField("visible", All)?.GetValue(strasse);
        foreach (DictionaryEntry tile in tiles)
        {
            var list = tile.Value as IList;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                object site = list[i];
                var st = site.GetType();
                float x = (float)st.GetField("x", All).GetValue(site), z = (float)st.GetField("z", All).GetValue(site);
                float yaw = (float)st.GetField("yaw", All).GetValue(site);
                var scale = new Vector3((float)st.GetField("sx", All).GetValue(site), 1f, (float)st.GetField("sz", All).GetValue(site));
                int index = (int)st.GetField("model", All).GetValue(site);
                var model = models.GetValue(index);
                var solids = model.GetType().GetField("solids", All).GetValue(model) as BoxCollider[];
                if (solids == null || solids.Length == 0) continue;
                var rot = Quaternion.Euler(0, yaw, 0);
                bool hit = false;
                foreach (var s in solids)
                {
                    var c = new Vector2[4]; var h = s.size * .5f;
                    var o = new[] { new Vector3(-h.x, 0, -h.z), new Vector3(h.x, 0, -h.z), new Vector3(h.x, 0, h.z), new Vector3(-h.x, 0, h.z) };
                    for (int k = 0; k < 4; k++) { var p = new Vector3(x, 0, z) + rot * Vector3.Scale(s.center + o[k], scale); c[k] = new Vector2(p.x, p.z); }
                    if (HitsKeep(c)) { hit = true; break; }
                }
                if (!hit) continue;
                list.RemoveAt(i);
                if (skyline != null && skyline.Contains(tile.Key)) (skyline[tile.Key] as IList)?.Remove(site);
                var col = st.GetField("collision", All).GetValue(site) as GameObject;
                if (col != null) Destroy(col);
                physical?.GetType().GetMethod("Remove")?.Invoke(physical, new[] { site });
                visible?.GetType().GetMethod("Remove")?.Invoke(visible, new[] { site });
                removedStrasse++;
            }
        }
        streetDone = true;
        Report();
    }

    void Report() =>
        Debug.Log("VILLA ZUFAHRT: frei gemacht · Adressen=" + removedOrte + " [" + string.Join(", ", names) + "] · Fassaden=" + removedStrasse + "; Straßen und Villen unverändert");

    static Vector2[] Corners(Transform t, Vector3 center, Vector3 size)
    {
        var h = size * .5f; var r = new Vector2[4];
        var o = new[] { new Vector3(-h.x, 0, -h.z), new Vector3(h.x, 0, -h.z), new Vector3(h.x, 0, h.z), new Vector3(-h.x, 0, h.z) };
        for (int i = 0; i < 4; i++) { var p = t.TransformPoint(center + o[i]); r[i] = new Vector2(p.x, p.z); }
        return r;
    }

    static bool HitsKeep(Vector2[] poly)
    {
        foreach (var rect in Keep())
        {
            // Mindestens 0,5 m echte Überlappung, damit bloßes Anliegen am Puffer nicht zählt.
            var r = Rect.MinMaxRect(rect.xMin + .5f, rect.yMin + .5f, rect.xMax - .5f, rect.yMax - .5f);
            if (Overlap(poly, r)) return true;
        }
        return false;
    }

    // SAT: konvexes Viereck gegen achsparalleles Rechteck.
    static bool Overlap(Vector2[] p, Rect r)
    {
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        foreach (var v in p) { minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y); }
        if (maxX <= r.xMin || minX >= r.xMax || maxY <= r.yMin || minY >= r.yMax) return false;
        var rc = new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) };
        for (int i = 0; i < p.Length; i++)
        {
            var e = p[(i + 1) % p.Length] - p[i]; var n = new Vector2(-e.y, e.x);
            float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
            foreach (var v in p) { float d = Vector2.Dot(v, n); a0 = Mathf.Min(a0, d); a1 = Mathf.Max(a1, d); }
            foreach (var v in rc) { float d = Vector2.Dot(v, n); b0 = Mathf.Min(b0, d); b1 = Mathf.Max(b1, d); }
            if (a1 <= b0 || b1 <= a0) return false;
        }
        return true;
    }
}
