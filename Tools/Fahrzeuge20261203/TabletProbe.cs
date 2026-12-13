using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Read-only observer (run_probe --observer): fills the villa tablet's presentation with a few cars like TryOpen does and
// saves each entry's preview picture after loading, then again 2 s later (after NeonR34Parked swapped the R34 picture).
public sealed class TabletProbe : MonoBehaviour
{
    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Tablet probe"); DontDestroyOnLoad(owner); owner.AddComponent<TabletProbe>();
    }

    IEnumerator Start()
    {
        string output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        Application.runInBackground = true;
        for (int i = 0; i < 55; i++) yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        yield return new WaitForSecondsRealtime(20f);   // R34 GLB load at game start
        var tablet = car.GetComponent<NeonVillaTablet>() ?? car.gameObject.AddComponent<NeonVillaTablet>();
        var p = car.GetComponent<NeonVillaTabletPresentation>() ?? car.gameObject.AddComponent<NeonVillaTabletPresentation>();
        p.Initialize(tablet);
        // outside the villa Begin() lists nothing (CanSelectFromTablet): fill the list and run Prepare like Begin does
        yield return Fill(p, new[] { "nissan_skyline_rb26", "porsche_911_turbo_s", "bmw" });
        Debug.Log("TABLET eintraege " + p.Entries.Count);
        Save(p, output, "a");
        yield return new WaitForSecondsRealtime(2f);
        Save(p, output, "b");
        // second opening: the tablet's cache must hand out the red picture right away
        yield return Fill(p, new[] { "nissan_skyline_rb26" });
        Save(p, output, "c");
        Debug.Log("TabletProbe COMPLETE");
        Application.Quit(0);
    }

    static IEnumerator Fill(NeonVillaTabletPresentation p, string[] ids)
    {
        const System.Reflection.BindingFlags I = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var list = (System.Collections.Generic.List<NeonVillaTabletPresentation.Entry>)typeof(NeonVillaTabletPresentation).GetField("entries", I).GetValue(p);
        list.Clear();
        foreach (var id in ids) list.Add(new NeonVillaTabletPresentation.Entry { Id = id, Model = id });
        yield return p.StartCoroutine((IEnumerator)typeof(NeonVillaTabletPresentation).GetMethod("Prepare", I).Invoke(p, null));
    }

    static void Save(NeonVillaTabletPresentation p, string output, string tag)
    {
        foreach (var e in p.Entries)
        {
            if (e.Preview == null) { Debug.Log("TABLET " + tag + " " + e.Id + " ohne Bild"); continue; }
            File.WriteAllBytes(Path.Combine(output, "tablett-" + tag + "-" + e.Id + ".png"), e.Preview.EncodeToPNG());
            Debug.Log("TABLET " + tag + " " + e.Id + " bild=" + e.Preview.name);
        }
    }
}
