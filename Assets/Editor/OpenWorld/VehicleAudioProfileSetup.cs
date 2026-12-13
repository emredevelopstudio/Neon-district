#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

public static class VehicleAudioProfileSetup
{
    [MenuItem("Neon District/Audio/Create missing vehicle profiles")]
    public static void CreateMissing()
    {
        const string folder = "Assets/Resources/VehicleAudio/Profiles";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Resources/VehicleAudio", "Profiles");
        Create(folder, "C63W205", "c63_coupe", true, 1.0f, 2);
        Create(folder, "M3E92", "bmw", false, 1.15f, 0);
        Create(folder, "M4G82", "bmw_m4_g82", true, .9f, 1);
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        Debug.Log("Vehicle audio profiles available; unassigned recordings require licensed clips.");
    }
    private static void Create(string folder, string name, string id, bool turbo, float intake, int pops)
    {
        string path = folder + "/" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<VehicleAudioProfile>(path) != null) return;
        var p = ScriptableObject.CreateInstance<VehicleAudioProfile>();
        p.vehicleId = id; p.turbocharged = turbo; p.extraPops = pops;
        Configure(p.idle, 900, .42f, .15f, .75f, new Keyframe(0, 1), new Keyframe(.12f, 1), new Keyframe(.35f, 0));
        Configure(p.low, 2200, .38f, .5f, .85f, new Keyframe(0, 0), new Keyframe(.18f, 1), new Keyframe(.48f, 0));
        Configure(p.mid, 4500, .42f, .65f, .85f, new Keyframe(.18f, 0), new Keyframe(.5f, 1), new Keyframe(.8f, 0));
        Configure(p.high, 7000, .4f, .7f, .85f, new Keyframe(.52f, 0), new Keyframe(.83f, 1), new Keyframe(1, 1));
        Configure(p.intake, 4500, .3f, .85f, intake, new Keyframe(0, .15f), new Keyframe(1, 1));
        Configure(p.exhaust, 4500, .4f, .55f, .45f, new Keyframe(0, .35f), new Keyframe(1, 1));
        Configure(p.turbo, 4500, .18f, 1f, .7f, new Keyframe(0, 0), new Keyframe(.35f, .4f), new Keyframe(1, 1));
        AssetDatabase.CreateAsset(p, path);
    }
    private static void Configure(VehicleAudioProfile.Layer layer, float rpm, float gain, float load, float inside, params Keyframe[] keys)
    { layer.referenceRpm = rpm; layer.volume = gain; layer.throttleInfluence = load; layer.interiorGain = inside; layer.rpmVolume = new AnimationCurve(keys); }
}
#endif
