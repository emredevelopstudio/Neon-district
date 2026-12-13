using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonAudiAssetAudit
{
    public static void Run()
    {
        try
        {
            var dir=Path.GetFullPath("Projektmaterial/AudiAudit");Directory.CreateDirectory(dir);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.53f,.53f,.53f);
            var sun=new GameObject("Audit sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.3f;sun.transform.rotation=Quaternion.Euler(40,-35,0);
            foreach(string id in new[]{"audi_r8_v10_gt"})
            {
                var asset=Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id));if(asset==null)throw new Exception("Missing resource "+id);
                var method=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.Static|BindingFlags.NonPublic);
                var car=(GameObject)method.Invoke(null,new object[]{asset,0f,"Audit "+id,id});
                car.AddComponent<AudiOriginalAppearance>().Configure();
                var renderers=car.GetComponentsInChildren<Renderer>();var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                Debug.Log("AUDI "+id+" total bounds "+bounds+" renderers="+renderers.Length);
                foreach(var t in car.GetComponentsInChildren<Transform>())
                {
                    if(!t.name.StartsWith("3DWheel ",StringComparison.Ordinal))continue;
                    var group=t.GetComponentsInChildren<Renderer>();if(group.Length==0)continue;var b=group[0].bounds;foreach(var r in group)b.Encapsulate(r.bounds);
                    Debug.Log("AUDI wheel "+t.name+" center="+b.center+" size="+b.size);
                }
                foreach(var group in renderers.Where(x=>x.sharedMaterial!=null && x.sharedMaterial.name.ToLowerInvariant().Contains("lighta_material")).GroupBy(x=>x.sharedMaterial.name))
                {
                    var b=group.First().bounds;foreach(var r in group)b.Encapsulate(r.bounds);Debug.Log("AUDI LIGHT "+id+" "+group.Key+" "+b);
                }
                LampHistogram(car,id);
                Capture(car,id,"front",new Vector3(4,2.0f,5.7f),dir);
                Capture(car,id,"rear",new Vector3(-4,2.0f,-5.7f),dir);
                UnityEngine.Object.DestroyImmediate(car);
            }
            Debug.Log("AUDI ASSET AUDIT SUCCESS");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void LampHistogram(GameObject car,string id)
    {
        var bins=new System.Collections.Generic.Dictionary<string,int>();
        foreach(var f in car.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(r==null||mesh==null||!mesh.isReadable||r.sharedMaterial==null)continue;
            string mat=r.sharedMaterial.name.ToLowerInvariant();if(!mat.Contains("lighta_material")&&mat!="red_glass")continue;
            var vs=mesh.vertices;var ix=mesh.triangles;var matrix=car.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            for(int i=0;i+2<ix.Length;i+=3)
            {
                Vector3 a=matrix.MultiplyPoint3x4(vs[ix[i]]),b=matrix.MultiplyPoint3x4(vs[ix[i+1]]),c=matrix.MultiplyPoint3x4(vs[ix[i+2]]);
                var q=(a+b+c)/3;float x=Mathf.Abs(q.x),y=q.y-.7f;if(x<.25f||x>1.02f||Mathf.Abs(q.z)<1.55f||y<-.38f||y>.48f)continue;
                var n=Vector3.Cross(b-a,c-a);if(n.sqrMagnitude<1e-18f||Mathf.Abs(n.normalized.z)<.2f)continue;
                string key=(q.z>0?"F":"R")+" "+(mat=="red_glass"?"red":"light")+" x"+(Mathf.Floor(x*10)/10).ToString("F1")+" y"+(Mathf.Floor(y*20)/20).ToString("F2");
                bins.TryGetValue(key,out int count);bins[key]=count+1;
            }
        }
        foreach(var item in bins.OrderByDescending(x=>x.Value).Take(45))Debug.Log("AUDI BIN "+id+" "+item.Key+" count="+item.Value);
    }
    static void Capture(GameObject car,string id,string side,Vector3 pos,string dir)
    {
        var camera=new GameObject("Audit camera").AddComponent<Camera>();camera.backgroundColor=new Color(.35f,.38f,.42f);camera.clearFlags=CameraClearFlags.SolidColor;camera.fieldOfView=35;camera.transform.position=pos;camera.transform.LookAt(new Vector3(0,.65f,0));
        var rt=new RenderTexture(1200,700,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();File.WriteAllBytes(Path.Combine(dir,id+"-"+side+".png"),image.EncodeToPNG());
        RenderTexture.active=null;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(camera.gameObject);
    }
}
