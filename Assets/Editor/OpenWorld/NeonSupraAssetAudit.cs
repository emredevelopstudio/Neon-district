#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Inspection is performed in an empty temporary scene and never saves it.
// Renders the source materials ("before") and the Supra material setup
// ("after") under the same sky, sun and ground for a direct comparison.
public static class NeonSupraAssetAudit
{
    const string Dir = "Projektmaterial/ToyotaSupraA80";
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/GarageVehicles/toyota_supra_a80.glb");
            if(asset==null) throw new Exception("Supra GLB did not import");
            Directory.CreateDirectory(Dir);
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", .03f); sky.SetFloat("_AtmosphereThickness", 1.1f); sky.SetFloat("_Exposure", 1.15f);
            RenderSettings.skybox = sky; RenderSettings.ambientMode = AmbientMode.Skybox; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            var sun=new GameObject("inspection sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.6f;sun.shadows=LightShadows.Soft;
            sun.color=new Color(1f,.96f,.9f);sun.transform.rotation=Quaternion.Euler(38,-35,0);RenderSettings.sun=sun;
            DynamicGI.UpdateEnvironment();
            var ground=GameObject.CreatePrimitive(PrimitiveType.Plane);ground.name="inspection asphalt";ground.transform.localScale=new Vector3(4,1,4);ground.transform.position=new Vector3(0,-.001f,0);
            var asphalt=new Material(Shader.Find("Universal Render Pipeline/Lit"));asphalt.SetColor("_BaseColor",new Color(.11f,.11f,.115f));asphalt.SetFloat("_Smoothness",.18f);ground.GetComponent<Renderer>().sharedMaterial=asphalt;
            var cam=new GameObject("inspection camera").AddComponent<Camera>();cam.enabled=false;cam.clearFlags=CameraClearFlags.Skybox;cam.nearClipPlane=.02f;
            var data=cam.GetUniversalAdditionalCameraData();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var create=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.Static|BindingFlags.NonPublic);
            using var report=new StreamWriter(Path.Combine(Dir,"Model-Audit.txt"));
            foreach (bool source in new[] { true, false })
            {
                ToyotaSupraA80Visuals.QaSourceMaterials = source;
                var model=(GameObject)create.Invoke(null,new object[]{asset,0f,"Supra asset inspection","toyota_supra_a80"});
                if(model==null)throw new Exception("Model normalization failed");
                var visuals=model.AddComponent<ToyotaSupraA80Visuals>();visuals.ConfigureAppearance();
                string tag = source ? "before" : "after";
                report.WriteLine("== "+tag+" tyreMeshesUnwrapped="+visuals.UnwrappedTyreMeshes);
                foreach(var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    var mesh=r.GetComponent<MeshFilter>()?.sharedMesh; var b=r.bounds;
                    report.WriteLine($"{r.name}\tenabled={r.enabled}\tmat={r.sharedMaterial?.name}\tshader={r.sharedMaterial?.shader?.name}\tuv={(mesh!=null && mesh.uv.Length>0)}\tcenter={b.center}\tsize={b.size}");
                }
                Bounds all=new Bounds(model.transform.position,Vector3.zero);foreach(var r in model.GetComponentsInChildren<Renderer>())all.Encapsulate(r.bounds);
                report.WriteLine($"bounds size={all.size} min={all.min} max={all.max}");
                if (!source)
                {
                    // Material names must map onto the shared workshop colour slots.
                    int paint=0,rim=0,caliper=0,glass=0;
                    foreach(var r in model.GetComponentsInChildren<Renderer>(true)) foreach(var m in r.sharedMaterials)
                    { if(m==null)continue; int k=NeonTuningProfile.MaterialKind("toyota_supra_a80",m.name); if(k==1)paint++; if(k==2)rim++; if(k==3)caliper++; if(k==4)glass++; }
                    report.WriteLine($"workshop slots paint={paint} rim={rim} caliper={caliper} glass={glass}");
                    if(visuals.UnwrappedTyreMeshes!=2 || paint==0 || rim==0 || caliper==0 || glass==0) throw new Exception("Supra material setup incomplete");
                }
                cam.fieldOfView=34;
                Capture(cam,new Vector3(4.6f,1.35f,5.4f),new Vector3(0,.55f,.2f),tag+"-front34.png");
                Capture(cam,new Vector3(-4.8f,1.5f,-5.2f),new Vector3(0,.6f,-.2f),tag+"-rear34.png");
                Capture(cam,new Vector3(-7.2f,.75f,.15f),new Vector3(0,.55f,.15f),tag+"-side.png");
                cam.fieldOfView=30;
                Capture(cam,new Vector3(-1.85f,.42f,2.55f),new Vector3(-.78f,.32f,1.36f),tag+"-wheel-front.png");
                Capture(cam,new Vector3(-1.9f,.40f,-2.4f),new Vector3(-.78f,.32f,-1.22f),tag+"-wheel-rear.png");
                cam.fieldOfView=65;Capture(cam,new Vector3(-.36f,1.04f,-.38f),new Vector3(-.36f,.95f,2),tag+"-cockpit.png");
                UnityEngine.Object.DestroyImmediate(model);
            }
            ToyotaSupraA80Visuals.QaSourceMaterials=false;
            report.Flush();
            Debug.Log("SUPRA MODEL AUDIT PASS");EditorApplication.Exit(0);
        }
        catch(Exception e){ToyotaSupraA80Visuals.QaSourceMaterials=false;Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Capture(Camera camera,Vector3 from,Vector3 target,string file)
    {
        camera.transform.position=from;camera.transform.LookAt(target);
        var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var pixels=new Texture2D(1600,900,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,1600,900),0,0);pixels.Apply();File.WriteAllBytes(Path.Combine(Dir,file),pixels.EncodeToPNG());
        RenderTexture.active=null;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(pixels);UnityEngine.Object.DestroyImmediate(rt);
    }
}
#endif
