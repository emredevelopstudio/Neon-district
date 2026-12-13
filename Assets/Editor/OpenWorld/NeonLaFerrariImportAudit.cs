#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonLaFerrariImportAudit
{
    const string Output="Projektmaterial/LaFerrari-Staging/Audit";
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Output);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/GarageVehicles/ferrari_laferrari.glb");
            if(asset==null)throw new InvalidOperationException("LaFerrari GLB was not imported");
            var model=VillaVehicleSelection.CreateModel(asset,0f,"LaFerrari audit","ferrari_laferrari");
            model.AddComponent<FerrariLaFerrariVisuals>().ConfigureAppearance();
            var rs=model.GetComponentsInChildren<Renderer>(true);var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
            File.WriteAllLines(Path.Combine(Output,"parts.txt"),rs.Select(r=>$"{r.name} | {r.transform.parent.name} | {r.bounds.center} | {r.bounds.size} | {string.Join(", ",r.sharedMaterials.Select(m=>m!=null?m.name+"/"+m.shader.name:"NULL"))}"));
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.55f,.55f);
            var l=new GameObject("Audit light").AddComponent<Light>();l.type=LightType.Directional;l.intensity=1.5f;l.transform.rotation=Quaternion.Euler(42,-35,0);
            var c=new GameObject("Audit camera").AddComponent<Camera>();c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.24f,.25f,.27f);c.nearClipPlane=.015f;c.farClipPlane=100;c.fieldOfView=32;
            Capture(c,"front.png",new Vector3(5,3,7),new Vector3(0,.65f,0));
            Capture(c,"rear.png",new Vector3(-5,3,-7),new Vector3(0,.65f,0));
            Capture(c,"side.png",new Vector3(7,1.6f,0),new Vector3(0,.55f,0));
            c.fieldOfView=65;Capture(c,"cockpit.png",new Vector3(-.34f,.92f,-.22f),new Vector3(-.34f,.8f,1.5f));
            File.WriteAllText(Path.Combine(Output,"PASS.txt"),"Asset imported; normalized bounds "+b.size+" renderers "+rs.Length);
            Debug.Log("LAFERRARI AUDIT PASS "+b.size+" renderers="+rs.Length);EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogError("LAFERRARI AUDIT FAIL "+e);EditorApplication.Exit(1);}
    }
    static void Capture(Camera c,string name,Vector3 eye,Vector3 target)
    {
        c.transform.position=eye;c.transform.LookAt(target);var rt=new RenderTexture(1280,720,24);c.targetTexture=rt;c.Render();RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(Output,name),image.EncodeToPNG());RenderTexture.active=null;c.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);
    }
}
#endif
