#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Measures the supplied mesh in the actual normalized chassis frame.
// It never changes the model, scene, user preferences or the player build.
public static class NeonGt2LightGeometryAudit
{
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var asset=Resources.Load<GameObject>("GarageVehicles/porsche_911_gt2_rs");
            var create=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.NonPublic|BindingFlags.Static);
            if(asset==null||create==null)throw new Exception("Model or production normalization missing");
            var holder=(GameObject)create.Invoke(null,new object[]{asset,-.7f,"GT2 measurement","porsche_911_gt2_rs"});
            var text=new StringBuilder();
            foreach(var filter in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer=filter.GetComponent<MeshRenderer>();var mesh=filter.sharedMesh;
                if(renderer==null||mesh==null||!mesh.isReadable)continue;
                for(int sub=0;sub<mesh.subMeshCount&&sub<renderer.sharedMaterials.Length;sub++)
                {
                    var mat=renderer.sharedMaterials[sub];if(mat==null||(mat.name!="lights"&&mat.name!="red_glass"))continue;
                    var input=mesh.vertices;var tex=mesh.uv;var output=new Vector3[input.Length];var matrix=holder.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                    for(int i=0;i<input.Length;i++)output[i]=matrix.MultiplyPoint3x4(input[i]);
                    var tris=mesh.GetTriangles(sub);int[] bins=new int[50*65];
                    for(int i=0;i+2<tris.Length;i+=3)
                    {
                        Vector3 a=output[tris[i]],b=output[tris[i+1]],c=output[tris[i+2]],p=(a+b+c)/3f;
                        if(p.x<.4f||p.x>.9f||p.z>-1.55f||p.z<-2.5f)continue;
                        int yi=Mathf.FloorToInt((p.y+.25f)*100f),xi=Mathf.FloorToInt((p.x-.4f)*100f);
                        if(yi>=0&&yi<65&&xi>=0&&xi<50)bins[yi*50+xi]++;
                    }
                    text.AppendLine("MATERIAL "+mat.name+" FILTER "+filter.name);
                    for(int yi=44;yi>=18;yi--)
                    {
                        text.Append("y=").Append((yi/100f-.25f).ToString("F3")).Append(" : ");
                        for(int group=0;group<10;group++){int count=0;for(int xi=group*5;xi<group*5+5;xi++)count+=bins[yi*50+xi];text.Append(count.ToString().PadLeft(4));}
                        text.AppendLine();
                    }
                    var rounded=new Dictionary<Vector3Int,int>();int[] parent=new int[input.Length];
                    for(int i=0;i<input.Length;i++)
                    {
                        parent[i]=i;var p=output[i];var key=new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
                        if(rounded.TryGetValue(key,out int previous))Join(parent,i,previous);else rounded.Add(key,i);
                    }
                    for(int i=0;i+2<tris.Length;i+=3){Join(parent,tris[i],tris[i+1]);Join(parent,tris[i],tris[i+2]);}
                    var groups=new Dictionary<int,Group>();
                    for(int i=0;i+2<tris.Length;i+=3)
                    {
                        int root=Root(parent,tris[i]);if(!groups.TryGetValue(root,out Group group))groups[root]=group=new Group();
                        foreach(int vi in new[]{tris[i],tris[i+1],tris[i+2]})group.Add(output[vi],tex.Length==input.Length?tex[vi]:Vector2.zero);group.count++;
                    }
                    foreach(var group in groups.Values)
                        if(group.count>=10&&group.bounds.center.x>.35f&&Mathf.Abs(group.bounds.center.z)>1.5f)
                            text.AppendLine("component triangles="+group.count+" center="+group.bounds.center.ToString("F4")+" min="+group.bounds.min.ToString("F4")+" max="+group.bounds.max.ToString("F4")+" uv="+group.uvMin.ToString("F4")+".."+group.uvMax.ToString("F4"));
                }
            }
            string path=Path.GetFullPath("Projektmaterial/M8-GT2-Lichtpruefung/GT2-Geometrie.txt");Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,text.ToString());
            Debug.Log("GT2 GEOMETRY AUDIT PASS "+path);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogError("GT2 GEOMETRY AUDIT FAIL "+e);EditorApplication.Exit(1);}
    }
    class Group{public int count;public Bounds bounds;public Vector2 uvMin,uvMax;bool set;public void Add(Vector3 p,Vector2 uv){if(!set){bounds=new Bounds(p,Vector3.zero);uvMin=uvMax=uv;set=true;}else{bounds.Encapsulate(p);uvMin=Vector2.Min(uvMin,uv);uvMax=Vector2.Max(uvMax,uv);}}}
    static int Root(int[] p,int i){while(p[i]!=i){p[i]=p[p[i]];i=p[i];}return i;}
    static void Join(int[] p,int a,int b){a=Root(p,a);b=Root(p,b);if(a!=b)p[b]=a;}
}
#endif
