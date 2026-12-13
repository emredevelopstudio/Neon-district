using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Read-only observer (Tools/Tagesbild20261130/run_probe.py --observer): lists every playing Unity AudioSource
// during the first 70 s of the open world without touching the car. AUDIOSTART lines in Player.log.
public sealed class AudioStartProbe : MonoBehaviour
{
    float begin = -1, next;
    readonly Dictionary<string, float> firstSeen = new Dictionary<string, float>();

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Audio start probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<AudioStartProbe>();
    }

    static string Path(Transform t) { var s = t.name; for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s; return s; }

    void Update()
    {
        if (begin < 0) begin = Time.realtimeSinceStartup;
        float now = Time.realtimeSinceStartup - begin;
        if (now < next) return;
        next = now + .25f;
        var sb = new StringBuilder();
        int n = 0;
        foreach (var s in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!s.isPlaying || s.volume <= .002f) continue;
            n++;
            string key = Path(s.transform) + "|" + (s.clip ? s.clip.name : "-");
            if (!firstSeen.ContainsKey(key)) { firstSeen[key] = now; Debug.Log("AUDIOSTART NEW t=" + now.ToString("F2") + " " + key + " vol=" + s.volume.ToString("F3") + " pitch=" + s.pitch.ToString("F2") + " blend=" + s.spatialBlend.ToString("F2") + " loop=" + s.loop); }
            sb.Append(" [").Append(s.name).Append(':').Append(s.clip ? s.clip.name : "-").Append(' ').Append(s.volume.ToString("F3")).Append(']');
        }
        var cam = Camera.main;
        Debug.Log("AUDIOSTART t=" + now.ToString("F2") + " ts=" + Time.timeScale + " playing=" + n + " whoosh=" + NeonTrafficPassBy.WhooshCount + " cam=" + (cam ? cam.transform.position.ToString("F0") : "-") + sb);
        if (now > 70f) { Debug.Log("AudioStartProbe COMPLETE"); enabled = false; }
    }
}
