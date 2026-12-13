#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class M4SonnissProvisionalSetup
{
    public static void Install()
    {
        const string root = "Assets/Resources/VehicleAudio/Provisional/M4F82/";
        AssetDatabase.Refresh();
        var p = AssetDatabase.LoadAssetAtPath<VehicleAudioProfile>("Assets/Resources/VehicleAudio/Profiles/M4G82.asset");
        var idle = AssetDatabase.LoadAssetAtPath<AudioClip>(root + "idle.wav");
        var low = AssetDatabase.LoadAssetAtPath<AudioClip>(root + "low.wav");
        var high = AssetDatabase.LoadAssetAtPath<AudioClip>(root + "high.wav");
        if (p == null || idle == null || low == null || high == null) throw new Exception("Profile or licensed F82 clips missing");
        if (p.idle.clip != null || p.low.clip != null || p.mid.clip != null || p.high.clip != null)
            throw new Exception("Profile already contains clips; refusing to overwrite them");
        p.idle.clip = idle; p.low.clip = low; p.mid.clip = low; p.high.clip = high;
        // These are provisional playback anchors, not measured recording RPMs.
        p.idle.referenceRpm = 850f; p.low.referenceRpm = 1800f; p.mid.referenceRpm = 3600f; p.high.referenceRpm = 6000f;
        EditorUtility.SetDirty(p); AssetDatabase.SaveAssets();
        Debug.Log("M4 SONNISS INSTALL PASS: F82/S55 recordings assigned as provisional G82 audio");
    }
}
#endif
