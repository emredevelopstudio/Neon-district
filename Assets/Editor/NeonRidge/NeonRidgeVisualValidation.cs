#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonRidgeVisualValidation
{
    public static void Run()
    {
        GameObject root = null, cameraObject = null, lightObject = null; RenderTexture target = null; Texture2D image = null;
        try
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial", "Vorschauen"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "NeonRidge-Streckenansicht-v2.png");
            if (File.Exists(path)) throw new IOException("Preview already exists; refusing to overwrite: " + path);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            root = new GameObject("Ridge visual check"); var circuit = root.AddComponent<NeonRidgeCircuit>();
            var asphalt = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
            var grass = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
            var bark = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
            var foliage = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
            circuit.Build(asphalt, Vector3.zero); root.AddComponent<NeonRidgeEnvironment>().Build(circuit, grass, bark, foliage);
            foreach(var renderer in root.GetComponentsInChildren<Renderer>())
                if (renderer.sharedMaterial != null) Debug.Log("RIDGE MATERIAL " + renderer.name + " " + renderer.sharedMaterial.name + " " + renderer.sharedMaterial.color);
            lightObject = new GameObject("Daylight"); var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(45, -35, 0); RenderSettings.ambientLight = new Color(.58f,.62f,.66f);
            cameraObject = new GameObject("Preview camera"); var camera = cameraObject.AddComponent<Camera>();
            Vector3 p = circuit.Point(0); Vector3 f = Vector3.ProjectOnPlane(circuit.Forward(0),Vector3.up).normalized;
            Vector3 side = new Vector3(-f.z,0,f.x);
            camera.transform.position = p - f*75f - side*55f + Vector3.up*35f; camera.transform.LookAt(p + f*20f);
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.48f,.63f,.75f); camera.farClipPlane=1800f;camera.fieldOfView=55f;
            target = new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32); camera.targetTexture=target; camera.Render();
            RenderTexture.active=target; image = new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();
            File.WriteAllBytes(path,image.EncodeToPNG()); Debug.Log("NEON RIDGE PREVIEW CREATED " + path);
        }
        catch(Exception e) { Debug.LogError("NEON RIDGE PREVIEW FAIL " + e); EditorApplication.Exit(1); return; }
        finally
        {
            if(cameraObject!=null) cameraObject.GetComponent<Camera>().targetTexture=null;
            RenderTexture.active=null; if(image!=null)UnityEngine.Object.DestroyImmediate(image); if(target!=null)UnityEngine.Object.DestroyImmediate(target);
            if(cameraObject!=null)UnityEngine.Object.DestroyImmediate(cameraObject);if(lightObject!=null)UnityEngine.Object.DestroyImmediate(lightObject);if(root!=null)UnityEngine.Object.DestroyImmediate(root);
        }
        EditorApplication.Exit(0);
    }
}
#endif
