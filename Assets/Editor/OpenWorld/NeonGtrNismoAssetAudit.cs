#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Inspection only: no save, ownership, garage or build state is modified.
public static class NeonGtrNismoAssetAudit
{
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/GarageVehicles/nissan_gtr_r35_nismo.glb");
            if (asset == null) throw new InvalidOperationException("Imported Nismo asset unavailable");
            var method = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.Static | BindingFlags.NonPublic);
            var model = (GameObject)method.Invoke(null, new object[] {asset, 0f, "Nismo inspection", "nissan_gtr_r35_nismo"});
            if (model == null) throw new InvalidOperationException("Model alignment failed");
            var renderers = model.GetComponentsInChildren<MeshRenderer>();
            var directory = "Projektmaterial/NissanGTRNismo"; Directory.CreateDirectory(directory);
            using (var report = new StreamWriter(Path.Combine(directory, "Unity-Model-Audit.txt")))
            {
                foreach (var r in renderers)
                {
                    var m = r.sharedMaterial; var b = r.bounds;
                    report.WriteLine($"{r.name}\tmaterial={m?.name}\tshader={m?.shader?.name}\tcenter={b.center}\tsize={b.size}");
                }
            }
            var rig = new GameObject("Nismo inspection chassis"); rig.AddComponent<Rigidbody>();
            var controller = rig.AddComponent<PrototypeCarController>(); controller.wheels = new PrototypeCarController.Wheel[4];
            var mounts = new[] {new Vector3(-.78f,.36f,1.38f), new Vector3(.78f,.36f,1.38f), new Vector3(-.81f,.36f,-1.38f), new Vector3(.81f,.36f,-1.38f)};
            for (int i = 0; i < 4; i++)
            {
                var mount = new GameObject("wheel " + i); mount.transform.SetParent(rig.transform, false); mount.transform.localPosition = mounts[i];
                controller.wheels[i] = new PrototypeCarController.Wheel { collider = mount.AddComponent<WheelCollider>() };
            }
            model.transform.SetParent(rig.transform, true);
            var wheelVisuals = model.AddComponent<NissanGtrNismoVisuals>(); wheelVisuals.Configure(controller);
            for (int i = 0; i < 4; i++)
            {
                int count = wheelVisuals.TriangleIndicesForWheel(i); Debug.Log("GTR NISMO WHEEL " + i + " indices=" + count);
                if (count == 0) throw new InvalidOperationException("No wheel geometry bound at wheel " + i);
            }
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.35f,.35f,.35f);
            var sun = new GameObject("Inspection sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(45,-40,0);
            var cam = new GameObject("Inspection camera").AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.15f,.18f,.2f); cam.fieldOfView = 38;
            Capture(cam, new Vector3(5,2,6), new Vector3(0,.65f,0), Path.Combine(directory,"model-front.png"));
            Capture(cam, new Vector3(-5,2,-6), new Vector3(0,.65f,0), Path.Combine(directory,"model-rear.png"));
            Capture(cam, new Vector3(-.35f,1.03f,-.4f), new Vector3(-.35f,.93f,2), Path.Combine(directory,"model-interior.png"));
            Debug.Log("GTR NISMO MODEL AUDIT PASS"); EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    private static void Capture(Camera camera, Vector3 from, Vector3 target, string path)
    {
        camera.transform.position = from; camera.transform.LookAt(target);
        var rt = new RenderTexture(1280,720,24); camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
        var pixels = new Texture2D(1280,720,TextureFormat.RGB24,false); pixels.ReadPixels(new Rect(0,0,1280,720),0,0); pixels.Apply(); File.WriteAllBytes(path,pixels.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null; UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(rt);
    }
}
#endif
