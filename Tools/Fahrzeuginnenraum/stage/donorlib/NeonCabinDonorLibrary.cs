using System;
using System.IO;
using System.Reflection;
using UnityEngine;

// Donor cabins that are not part of the Unity build: GLB files in
// <Data>/StreamingAssets/Fahrzeuginnenraum/<vehicle id>.glb are loaded once in
// the background (glTFast) into an inactive library object. NeonCabinLighting
// (Assembly-CSharp) instantiates them from "Neon cabin donor library/<id>".
// Separate assembly: async glTF loading cannot be method-transplanted.
public sealed class NeonCabinDonorLibrary : MonoBehaviour
{
    public static string Status = "";
    GLTFast.GltfImport[] imports = new GLTFast.GltfImport[0];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        NeonHiddenVehicles.Install();   // normally done earlier (BeforeSceneLoad, RuntimeInitializeOnLoads.json)
        if (GameObject.Find("Neon cabin donor library") != null) return;
        var go = new GameObject("Neon cabin donor library"); DontDestroyOnLoad(go);
        go.AddComponent<NeonCabinDonorLibrary>(); go.AddComponent<NeonE46>(); go.AddComponent<NeonFleetLamps>(); go.AddComponent<NeonE46Engine>(); go.AddComponent<NeonCabinOverhaul>(); go.AddComponent<NeonCabinC63>(); go.AddComponent<NeonCabinSupra>(); go.AddComponent<NeonVehicleFixes>(); go.AddComponent<NeonCabinScreens>(); go.AddComponent<NeonCabinGt3>(); go.AddComponent<NeonGt3Stance>(); go.AddComponent<NeonCabinR8>(); go.AddComponent<NeonCabinM8>(); go.AddComponent<NeonCabinNamed>(); go.AddComponent<NeonCabinSvj>(); go.AddComponent<NeonWheelArch>(); go.AddComponent<NeonDoorShells>(); go.AddComponent<NeonE92Lamps>(); go.AddComponent<NeonR34Lamps>(); go.AddComponent<NeonR34Cabin>(); go.AddComponent<NeonR34Engine>(); go.AddComponent<NeonStartClearing>(); go.AddComponent<NeonTreadFix>(); go.AddComponent<NeonR34WheelSpokes>(); go.AddComponent<NeonBeadGhostFix>(); go.AddComponent<NeonR34Body>(); go.AddComponent<NeonPlates>(); go.AddComponent<NeonR34Parked>();
    }

    async void Start()
    {
        string dir = Path.Combine(Application.streamingAssetsPath, "Fahrzeuginnenraum");
        if (!Directory.Exists(dir)) { Status = "kein Ordner " + dir; return; }
        var files = Directory.GetFiles(dir, "*.glb");
        imports = new GLTFast.GltfImport[files.Length];
        for (int i = 0; i < files.Length; i++)
        {
            string id = Path.GetFileNameWithoutExtension(files[i]);
            try
            {
                var import = new GLTFast.GltfImport(); imports[i] = import;
                bool ok = await import.LoadFile(files[i]);
                if (!ok) { Status += id + ": Laden fehlgeschlagen; "; Debug.LogWarning("Cabin donor " + id + " could not be loaded"); continue; }
                // Named "<id>" only once ready: NeonCabinLighting looks the donor up by
                // name, and a car must not copy the meshes before the occlusion is in.
                var proto = new GameObject(id + " (wird vorbereitet)"); proto.transform.SetParent(transform, false); proto.SetActive(false);
                ok = await import.InstantiateMainSceneAsync(proto.transform);
                // Occlusion is baked into the shared meshes before any car
                // instantiates the donor (-neon-ao-off for comparison shots).
                if (ok && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ao-off") < 0)
                {
                    // Cache identity: the GLB file and the glTFast build that turns it into meshes.
                    var info = new FileInfo(files[i]);
                    string key = info.Name + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks + "|" + typeof(GLTFast.GltfImport).Assembly.ManifestModule.ModuleVersionId;
                    await NeonCabinAoBake.Bake(proto.transform, cacheKey: key);
                }
                proto.name = id;
                if (ok) NeonNoBadges.Strip(proto);
                Status += id + (ok ? ": bereit; " : ": Instanz fehlgeschlagen; ");
                Debug.Log("Cabin donor " + id + (ok ? " ready" : " instantiate failed") + " (" + proto.GetComponentsInChildren<Renderer>(true).Length + " renderers)");
                if (ok) RequestRescan();
            }
            catch (Exception e) { Status += id + ": " + e.Message + "; "; Debug.LogException(e); }
        }
    }

    // NeonCabinLighting rescans when its child signature changes; reset it.
    static void RequestRescan()
    {
        var type = Type.GetType("NeonCabinLighting, Assembly-CSharp");
        if (type == null) return;
        var field = type.GetField("signature", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var o in FindObjectsByType(type, FindObjectsSortMode.None)) if (field != null) field.SetValue(o, 0);
    }

    void OnDestroy() { foreach (var i in imports) i?.Dispose(); }
}
