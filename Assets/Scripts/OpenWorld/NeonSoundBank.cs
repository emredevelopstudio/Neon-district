using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Loose effect recordings (StreamingAssets/VehicleAudio/Effekte/*.wav, 16-bit PCM).
// They are read once on first use, so new sounds reach the player build without
// a Unity rebuild. A missing or broken file returns null and callers keep their
// generated fallback. Sources and licences: Effekte/Effekte-Credits.txt (CC0).
public static class NeonSoundBank
{
    private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() { clips.Clear(); }

    public static AudioClip Get(string name)
    {
        if (clips.TryGetValue(name, out var cached) && cached != null) return cached;
        AudioClip clip = null;
        try
        {
            string path = Path.Combine(Application.streamingAssetsPath, "VehicleAudio", "Effekte", name + ".wav");
            if (File.Exists(path)) clip = Decode(name, File.ReadAllBytes(path));
            if (clip == null) Debug.LogWarning("[NeonSoundBank] fehlt oder unlesbar: " + path);
        }
        catch (Exception e) { Debug.LogWarning("[NeonSoundBank] " + name + ": " + e.Message); }
        clips[name] = clip;
        return clip;
    }

    private static AudioClip Decode(string name, byte[] d)
    {
        if (d.Length < 44 || d[0] != 'R' || d[1] != 'I' || d[2] != 'F' || d[3] != 'F') return null;
        int channels = 0, rate = 0, bits = 0, pos = 12;
        while (pos + 8 <= d.Length)
        {
            int size = BitConverter.ToInt32(d, pos + 4);
            if (d[pos] == 'f' && d[pos + 1] == 'm' && d[pos + 2] == 't')
            {
                channels = BitConverter.ToInt16(d, pos + 10);
                rate = BitConverter.ToInt32(d, pos + 12);
                bits = BitConverter.ToInt16(d, pos + 22);
            }
            else if (d[pos] == 'd' && d[pos + 1] == 'a' && d[pos + 2] == 't' && d[pos + 3] == 'a')
            {
                if (bits != 16 || channels < 1 || rate <= 0) return null;
                int count = Mathf.Min(size, d.Length - pos - 8) / 2;
                var samples = new float[count];
                for (int i = 0; i < count; i++) samples[i] = BitConverter.ToInt16(d, pos + 8 + i * 2) / 32768f;
                var clip = AudioClip.Create(name, count / channels, channels, rate, false);
                clip.SetData(samples, 0);
                return clip;
            }
            pos += 8 + size + (size & 1);
        }
        return null;
    }
}
