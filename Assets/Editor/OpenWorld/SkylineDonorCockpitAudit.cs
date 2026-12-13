#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class SkylineDonorCockpitAudit
{
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var asset = Resources.Load<GameObject>("GarageVehicles/nissan_skyline_ztune_neu");
            if (asset == null) throw new Exception("Current model missing");
            var holder = VillaVehicleSelection.CreateModel(asset, -.7f, "Skyline with Z-Tune cabin", "nissan_skyline_rb26");
            var raw = Resources.Load<GameObject>("GarageVehicles/nissan_skyline_r34_ztune");
            var rawHolder = VillaVehicleSelection.CreateModel(raw, -.7f, "Donor reference", "nissan_skyline_rb26");
            foreach (var r in rawHolder.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("r3n:Interior_Geo_",StringComparison.OrdinalIgnoreCase))
            {
                var mf = r.GetComponent<MeshFilter>(); var verts = mf.sharedMesh.vertices; var uvs = mf.sharedMesh.uv; var indices = mf.sharedMesh.triangles;
                for (int region = 0; region < 3; region++)
                {
                    Vector2 uvCenter = region == 0 ? new Vector2(.203f,.246f) : region == 1 ? new Vector2(.203f,.654f) : new Vector2(.75f,.52f);
                    Bounds box = default; int count = 0;
                    for (int k=0;k+2<indices.Length;k+=3)
                    {
                        Vector2 uv=(uvs[indices[k]]+uvs[indices[k+1]]+uvs[indices[k+2]])/3f;
                        if ((uv-uvCenter).sqrMagnitude > .015f) continue;
                        Vector3 point=rawHolder.transform.InverseTransformPoint(mf.transform.TransformPoint((verts[indices[k]]+verts[indices[k+1]]+verts[indices[k+2]])/3f));
                        if (point.x<.08f || point.x>.65f || point.y<-.16f || point.y>.35f || point.z<.0f || point.z>.9f) continue;
                        if(count++==0)box=new Bounds(point,Vector3.zero);else box.Encapsulate(point);
                    }
                    Debug.Log("DONOR REGION "+region+" count="+count+" bounds="+box);
                }
                var m = r.sharedMaterial; Debug.Log("DONOR MATERIAL " + m.name + " shader=" + m.shader.name);
                for (int i=0;i<ShaderUtil.GetPropertyCount(m.shader);i++)
                { string prop=ShaderUtil.GetPropertyName(m.shader,i); if(ShaderUtil.GetPropertyType(m.shader,i)==ShaderUtil.ShaderPropertyType.TexEnv) { var texProp=m.GetTexture(prop); if(texProp!=null)Debug.Log("DONOR TEXTURE "+prop+"="+texProp.name+" "+texProp.width+"x"+texProp.height); } }
                var t=m.GetTexture("baseColorTexture"); var tmp=RenderTexture.GetTemporary(t.width,t.height,0); Graphics.Blit(t,tmp); var old=RenderTexture.active; RenderTexture.active=tmp; var copy=new Texture2D(t.width,t.height,TextureFormat.RGBA32,false);copy.ReadPixels(new Rect(0,0,t.width,t.height),0,0);copy.Apply();File.WriteAllBytes("Projektmaterial/Skyline-Cockpit-20261108/donor-runtime-map.png",copy.EncodeToPNG());RenderTexture.active=old;RenderTexture.ReleaseTemporary(tmp);UnityEngine.Object.DestroyImmediate(copy);break;
            }
            UnityEngine.Object.DestroyImmediate(rawHolder);
            var car = holder.AddComponent<PrototypeCarController>();
            var cabin = holder.AddComponent<SkylineZTuneCabin>(); cabin.Configure(car);
            if (!cabin.Ready) throw new Exception("Detailed Z-Tune cabin did not attach");
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(holder.transform.Find("R34 Z-Tune detailed cabin")) && !r.transform.IsChildOf(holder.transform.Find("Original GT-R steering pivot"))) r.enabled = false;
            var dash = holder.GetComponent<SkylineZTuneDashboard>();
            var atlas = (Texture2D)typeof(SkylineZTuneDashboard).GetField("atlas",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(dash);
            File.WriteAllBytes("Projektmaterial/Skyline-Cockpit-20261108/atlas-after-redraw.png",atlas.EncodeToPNG());
            var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.3f; sun.transform.rotation = Quaternion.Euler(45,-35,0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.3f,.3f,.3f);
            var cam = new GameObject("camera").AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.06f,.28f,.22f); cam.allowHDR = false;
            cam.transform.position = new Vector3(.35f,.35f,-.22f); cam.transform.rotation = Quaternion.Euler(3f,0,0); cam.fieldOfView = 65f;
            var rt = new RenderTexture(1920,1080,24); var tex = new Texture2D(1920,1080,TextureFormat.RGB24,false);
            cam.targetTexture=rt; cam.Render(); RenderTexture.active=rt; tex.ReadPixels(new Rect(0,0,1920,1080),0,0); tex.Apply();
            File.WriteAllBytes("Projektmaterial/Skyline-Cockpit-20261108/fitted-interior.png",tex.EncodeToPNG());
            var wheelFilters = holder.transform.Find("Original GT-R steering pivot").GetComponentsInChildren<MeshFilter>();
            var originalUvs = new Vector2[wheelFilters.Length][];
            for(int i=0;i<wheelFilters.Length;i++)
            {
                wheelFilters[i].sharedMesh=UnityEngine.Object.Instantiate(wheelFilters[i].sharedMesh);originalUvs[i]=wheelFilters[i].sharedMesh.uv;
                var mat=wheelFilters[i].GetComponent<Renderer>().sharedMaterial;
                Debug.Log("WHEEL MATERIAL "+wheelFilters[i].name+" "+mat.name+" texture="+mat.GetTexture("baseColorTexture")+" scale="+mat.GetTextureScale("baseColorTexture")+" offset="+mat.GetTextureOffset("baseColorTexture"));
                var v=wheelFilters[i].sharedMesh.vertices; var uv=originalUvs[i]; Vector2 min=Vector2.one*999,max=Vector2.one*-999;int n=0;
                for(int k=0;k<v.Length;k++) if(Mathf.Abs(v[k].x)<.05f && Mathf.Abs(v[k].y)<.05f && v[k].z<0f){min=Vector2.Min(min,uv[k]);max=Vector2.Max(max,uv[k]);n++;}
                Debug.Log("WHEEL HUB UV "+wheelFilters[i].name+" count="+n+" min="+min+" max="+max);
            }
            for(int mode=1;mode<=3;mode++)
            {
                for(int i=0;i<wheelFilters.Length;i++)
                {
                    var uv=(Vector2[])originalUvs[i].Clone();for(int k=0;k<uv.Length;k++){if((mode&1)!=0)uv[k].x=1f-uv[k].x;if((mode&2)!=0)uv[k].y=1f-uv[k].y;}
                    wheelFilters[i].sharedMesh.uv=uv;
                }
                cam.Render(); RenderTexture.active=rt; tex.ReadPixels(new Rect(0,0,1920,1080),0,0);tex.Apply();
                File.WriteAllBytes("Projektmaterial/Skyline-Cockpit-20261108/wheel-uv-"+mode+".png",tex.EncodeToPNG());
            }
            Debug.Log("SKYLINE DONOR AUDIT PASS"); EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
#endif
