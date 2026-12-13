using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class NeonAudiSteeringAudit
{
    static int Root(int[] p,int i){while(p[i]!=i){p[i]=p[p[i]];i=p[i];}return i;}
    static void Union(int[] p,int a,int b){a=Root(p,a);b=Root(p,b);if(a!=b)p[b]=a;}
    public static void Run()
    {
        try
        {
            foreach(string id in new[]{"audi_r8_v10_gt"})
            {
                var asset=Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id));var method=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.Static|BindingFlags.NonPublic);
                var model=(GameObject)method.Invoke(null,new object[]{asset,-.7f,"Audit "+id,id});var found=new List<string>();
                Vector3 region=new Vector3(-.36f,-.03f,.20f);
                foreach(var f in model.GetComponentsInChildren<MeshFilter>())
                {
                    var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;if(r==null||r.sharedMaterial==null||mesh==null||!mesh.isReadable)continue;
                    var mat=r.sharedMaterial.name.ToLowerInvariant();if(!(mat.Contains("interior")||mat.Contains("carbon")||mat.Contains("badge")||mat.Contains("coloured")||mat.Contains("base_material")))continue;
                    var vertices=mesh.vertices;var indices=mesh.triangles;var roots=new int[vertices.Length];var points=new Vector3[vertices.Length];var weld=new Dictionary<Vector3Int,int>();var toCar=model.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                    for(int i=0;i<vertices.Length;i++){roots[i]=i;var q=toCar.MultiplyPoint3x4(vertices[i]);points[i]=q;var key=new Vector3Int(Mathf.RoundToInt(q.x*10000),Mathf.RoundToInt(q.y*10000),Mathf.RoundToInt(q.z*10000));if(weld.TryGetValue(key,out int other))Union(roots,i,other);else weld[key]=i;}
                    for(int i=0;i+2<indices.Length;i+=3){Union(roots,indices[i],indices[i+1]);Union(roots,indices[i],indices[i+2]);}
                    var boxes=new Dictionary<int,Bounds>();foreach(int i in indices){int k=Root(roots,i);if(boxes.TryGetValue(k,out var b)){b.Encapsulate(points[i]);boxes[k]=b;}else boxes[k]=new Bounds(points[i],Vector3.zero);}
                    foreach(var b in boxes.Values)
                    {
                        var d=b.center-region;if(Mathf.Abs(d.x)>.3f||Mathf.Abs(d.y)>.35f||Mathf.Abs(d.z)>.35f)continue;
                        if(b.size.x<.03f&&b.size.y<.03f)continue;
                        found.Add("AUDI STEER BOX "+id+" "+mat+" center="+b.center.ToString("F3")+" size="+b.size.ToString("F3")+" magnitude="+b.size.magnitude.ToString("F3"));
                    }
                }
                foreach(string line in found.OrderByDescending(x=>float.Parse(x.Substring(x.LastIndexOf('=')+1))).Take(40))Debug.Log(line);
                UnityEngine.Object.DestroyImmediate(model);
            }
            Debug.Log("AUDI STEERING AUDIT SUCCESS");EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
