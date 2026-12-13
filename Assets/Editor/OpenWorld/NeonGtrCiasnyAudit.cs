#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonGtrCiasnyAudit
{
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/GarageVehicles/nissan_gtr_r35_ciasny.glb");
            if (asset == null) throw new Exception("Ciasny model is not imported");
            var create = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.Static | BindingFlags.NonPublic);
            var body = (GameObject)create.Invoke(null, new object[] {asset, 0f, "R35 body inspection", "nissan_gtr_r35_nismo"});
            NissanGtrCiasnyCabin.AlignBody(body, 0f);
            var cabin = NissanGtrCiasnyCabin.Attach(body.transform, 0);
            if (cabin == null) throw new Exception("Black Snow cabin is not imported");
            string folder = "Projektmaterial/NissanGTRNismo/CiasnyAudit"; Directory.CreateDirectory(folder);
            using (var report = new StreamWriter(Path.Combine(folder, "renderers.txt")))
                foreach (var r in body.GetComponentsInChildren<Renderer>(true))
                    report.WriteLine($"{r.enabled}\t{r.name}\t{r.sharedMaterial?.name}\t{r.bounds.center}\t{r.bounds.size}");
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.45f,.45f,.45f);
            var sun = new GameObject("inspection sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity=1.1f; sun.transform.rotation=Quaternion.Euler(45,-40,0);
            var cam = new GameObject("inspection camera").AddComponent<Camera>(); cam.enabled=false; cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=new Color(.15f,.18f,.2f); cam.fieldOfView=40;
            Capture(cam,new Vector3(5,2,6),new Vector3(0,.65f,0),Path.Combine(folder,"front.png"));
            Capture(cam,new Vector3(-5,2,-6),new Vector3(0,.65f,0),Path.Combine(folder,"rear.png"));
            cam.fieldOfView=65; Capture(cam,new Vector3(-.36f,1.04f,-.38f),new Vector3(-.36f,.95f,2),Path.Combine(folder,"cockpit.png"));
            Debug.Log("R35 CIASNY COMBINED AUDIT PASS"); EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    private static void Capture(Camera camera, Vector3 from, Vector3 target, string path)
    {
        camera.transform.position=from; camera.transform.LookAt(target);
        var rt=new RenderTexture(1280,720,24); camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt;
        var pixels=new Texture2D(1280,720,TextureFormat.RGB24,false); pixels.ReadPixels(new Rect(0,0,1280,720),0,0); pixels.Apply(); File.WriteAllBytes(path,pixels.EncodeToPNG());
        RenderTexture.active=null; camera.targetTexture=null; UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(rt);
    }
}
#endif
