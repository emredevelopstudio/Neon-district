#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class TempTwoCarsAudit
{
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            string dir=Path.GetFullPath("Projektmaterial/NeueFahrzeuge/Originalmodelle");Directory.CreateDirectory(dir);
            var sun=new GameObject("Preview sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.1f;sun.transform.rotation=Quaternion.Euler(45,-35,0);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.35f,.35f,.35f);
            Audit("bmw_m8_f92",4.87f,dir);Audit("porsche_911_gt2_rs",4.55f,dir);
            Debug.Log("TWO CARS ASSET AUDIT PASS " + dir);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static Bounds Bounds(Renderer[] rs){Bounds b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;}
    private static void Audit(string id,float length,string dir)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/GarageVehicles/"+id+".glb");if(prefab==null)throw new Exception("GLB import missing: "+id);
        var model=UnityEngine.Object.Instantiate(prefab);var rr=model.GetComponentsInChildren<Renderer>();if(rr.Length==0)throw new Exception("No renderers "+id);
        var bounds=Bounds(rr);if(bounds.size.x>bounds.size.z)model.transform.rotation=Quaternion.Euler(0,90,0);
        bounds=Bounds(rr);model.transform.localScale*=length/bounds.size.z;bounds=Bounds(rr);model.transform.position+=new Vector3(-bounds.center.x,-bounds.min.y,-bounds.center.z);bounds=Bounds(rr);
        var report=new StringBuilder();report.AppendLine("bounds "+bounds+" renderers="+rr.Length);
        foreach(var t in model.GetComponentsInChildren<Transform>())
        {
            string n=t.name.ToLowerInvariant();
            if(!(n.Contains("wheel")||n.Contains("caliper")||n.Contains("calliper")||n.Contains("interior")||n.Contains("glass")||n.Contains("light")||n.StartsWith("group")))continue;
            var renderers=t.GetComponentsInChildren<Renderer>();if(renderers.Length==0)continue;
            if(n.Contains("polysurface"))continue;
            report.AppendLine(t.name+" | parts="+renderers.Length+" | bounds="+Bounds(renderers));
        }
        foreach(var r in rr)if(id.Contains("gt2"))report.AppendLine("RENDER "+r.name+" "+r.bounds+" mat="+(r.sharedMaterial!=null?r.sharedMaterial.name:"none"));
        var lightBins=new SortedDictionary<string,int>();
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var renderer=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(renderer==null||renderer.sharedMaterial==null||mesh==null||!mesh.isReadable)continue;
            string mat=renderer.sharedMaterial.name.ToLowerInvariant();
            if(!(mat=="lights"||mat.Contains("2020lighta_material")))continue;
            var vertices=mesh.vertices;var tris=mesh.triangles;var matrix=f.transform.localToWorldMatrix;
            for(int i=0;i+2<tris.Length;i+=3)
            {
                var a=matrix.MultiplyPoint3x4(vertices[tris[i]]);var b=matrix.MultiplyPoint3x4(vertices[tris[i+1]]);var c=matrix.MultiplyPoint3x4(vertices[tris[i+2]]);var p=(a+b+c)/3f;var n=Vector3.Cross(b-a,c-a).normalized;
                if(Mathf.Abs(p.x)<.34f||Mathf.Abs(p.x)>1.02f||Mathf.Abs(n.z)<.2f||Mathf.Abs(p.z)<1.55f)continue;
                string key=(p.z>0?"FRONT":"REAR")+" x="+(Mathf.FloorToInt(Mathf.Abs(p.x)*10)/10f).ToString("F2")+" y="+(Mathf.FloorToInt((p.y-.7f)*20)/20f).ToString("F2");
                lightBins.TryGetValue(key,out int ncount);lightBins[key]=ncount+1;
            }
        }
        foreach(var bin in lightBins)report.AppendLine("LIGHT BIN "+bin.Key+" triangles="+bin.Value);
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            string label=(f.name+" "+(f.transform.parent!=null?f.transform.parent.name:"")+" "+(f.sharedMesh!=null?f.sharedMesh.name:"")).ToLowerInvariant();
            if(!label.Contains("interior")||f.sharedMesh==null||!f.sharedMesh.isReadable)continue;
            var verts=f.sharedMesh.vertices;var tris=f.sharedMesh.triangles;var parent=new int[verts.Length];var points=new Vector3[verts.Length];var weld=new Dictionary<Vector3Int,int>();
            for(int i=0;i<verts.Length;i++){parent[i]=i;points[i]=f.transform.TransformPoint(verts[i]);var p=points[i];var key=new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));if(weld.TryGetValue(key,out int j))Union(parent,i,j);else weld.Add(key,i);}
            for(int i=0;i+2<tris.Length;i+=3){Union(parent,tris[i],tris[i+1]);Union(parent,tris[i],tris[i+2]);}
            var parts=new Dictionary<int,Bounds>();foreach(int i in tris){int r=Root(parent,i);if(parts.TryGetValue(r,out var b)){b.Encapsulate(points[i]);parts[r]=b;}else parts.Add(r,new Bounds(points[i],Vector3.zero));}
            foreach(var b in parts.Values)if(b.center.x<-.08f&&b.center.x>-.85f&&b.center.y>.45f&&b.center.y<1.4f&&b.center.z>-1.3f&&b.center.z<1.4f&&b.size.x>.09f&&b.size.y>.09f)report.AppendLine("COCKPIT COMPONENT "+f.name+" "+b);
        }
        File.WriteAllText(Path.Combine(dir,id+".txt"),report.ToString());
        var cam=new GameObject("Preview camera").AddComponent<Camera>();cam.enabled=false;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.12f,.14f,.17f);cam.fieldOfView=32;cam.allowHDR=false;
        Capture(cam,dir,id+"-front",new Vector3(3,2,8),new Vector3(0,.65f,0));
        Capture(cam,dir,id+"-back",new Vector3(-3,1.8f,-8),new Vector3(0,.65f,0));
        Capture(cam,dir,id+"-cockpit",new Vector3(-.36f,1.1f,-.1f),new Vector3(-.36f,.95f,1.2f),65);
        UnityEngine.Object.DestroyImmediate(cam.gameObject);UnityEngine.Object.DestroyImmediate(model);
    }
    private static int Root(int[] p,int i){while(p[i]!=i){p[i]=p[p[i]];i=p[i];}return i;}
    private static void Union(int[] p,int a,int b){a=Root(p,a);b=Root(p,b);if(a!=b)p[b]=a;}
    private static void Capture(Camera c,string dir,string name,Vector3 pos,Vector3 target,float fov=32)
    {
        c.transform.position=pos;c.transform.LookAt(target);c.fieldOfView=fov;var rt=new RenderTexture(1280,720,24);c.targetTexture=rt;c.Render();RenderTexture.active=rt;
        var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(dir,name+".png"),tex.EncodeToPNG());
        RenderTexture.active=null;c.targetTexture=null;UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(rt);
    }
}
#endif
