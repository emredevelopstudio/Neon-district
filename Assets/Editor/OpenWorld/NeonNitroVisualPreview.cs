#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonNitroVisualPreview
{
    private const string Flag = "NeonNitroVisualPreview.Running";
    static NeonNitroVisualPreview() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("Nitro preview runner").AddComponent<NeonNitroVisualPreviewRunner>();
    }
}

public sealed class NeonNitroVisualPreviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.65f, .65f, .65f);
        var light = new GameObject("Preview light").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.3f;
        light.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.position = new Vector3(0f, -.71f, 0f);
        var floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        floorMaterial.color = new Color(.17f, .18f, .2f); floor.GetComponent<Renderer>().material = floorMaterial;
        var camera = new GameObject("Preview camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f,.14f,.17f);
        camera.transform.position = new Vector3(0f, .25f, -7.3f);
        camera.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -.22f, -2f) - camera.transform.position);
        camera.fieldOfView = 35f;
        var root = new GameObject("Preview car");
        root.AddComponent<Rigidbody>().isKinematic = true;
        var car = root.AddComponent<PrototypeCarController>(); car.enabled = false;
        var nitro = root.GetComponent<VehicleNitro>(); nitro.enabled = false;
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var create = typeof(VehicleNitro).GetMethod("CreateExhaustSparks", flags);
        var destroy = typeof(VehicleNitro).GetMethod("DestroyExhaustSparks", flags);
        var sparksField = typeof(VehicleNitro).GetField("exhaustSparks", flags);
        var createModel = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.NonPublic | BindingFlags.Static);
        string[] ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/NitroVisualPreview"); Directory.CreateDirectory(folder);
        foreach (string id in ids)
        {
            var asset = Resources.Load<GameObject>("GarageVehicles/" + id);
            if (asset == null) { Debug.LogError("Missing preview model " + id); EditorApplication.Exit(1); yield break; }
            var model = (GameObject)createModel.Invoke(null, new object[] { asset, -.7f, "Preview " + id, id });
            model.transform.SetParent(root.transform, false);
            create.Invoke(nitro, new object[] { id });
            var systems = (ParticleSystem[])sparksField.GetValue(nitro);
            foreach (var system in systems) system.Play();
            yield return new WaitForSecondsRealtime(.6f);
            Save(camera, Path.Combine(folder, id + ".png"));
            camera.transform.position = new Vector3(5f, .25f, -3.5f);
            camera.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -.15f, -1.2f) - camera.transform.position);
            Save(camera, Path.Combine(folder, id + "-side.png"));
            camera.transform.position = new Vector3(0f, .25f, -7.3f);
            camera.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -.22f, -2f) - camera.transform.position);
            destroy.Invoke(nitro, null);
            Destroy(model);
            yield return null;
        }
        Debug.Log("NITRO VISUAL PREVIEW COMPLETE: " + folder);
        EditorApplication.Exit(0);
    }
    private static void Save(Camera camera, string path)
    {
        var target = new RenderTexture(1280, 720, 24);
        var previous = RenderTexture.active;
        camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        camera.targetTexture = null; RenderTexture.active = previous; Destroy(image); Destroy(target);
    }
}
#endif
