#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Extracts only the genuine GT-R steering-wheel islands from the already
// licensed original R34 asset; no body, seats, tyres or extra vehicle is added.
public static class SkylineOriginalWheelExtract
{
    const string Folder = "Assets/Resources/SkylineZTuneCockpit";
    static int Root(int[] p,int i) { while(p[i]!=i){p[i]=p[p[i]];i=p[i];}return i; }
    static void Union(int[] p,int a,int b) { a=Root(p,a);b=Root(p,b);if(a!=b)p[b]=a; }
    public static void Run()
    {
        try
        {
            var source=Resources.Load<GameObject>("GarageVehicles/nissan_skyline_rb26");
            if(source==null)throw new Exception("R34 wheel source missing");
            var holder=VillaVehicleSelection.CreateModel(source,-.7f,"R34 wheel source","nissan_skyline_rb26");
            var root=new GameObject("Original GT-R steering wheel");
            Vector3 pivot=new Vector3(.323f,.096f,.307f); root.transform.position=pivot; int pieces=0;
            foreach(var f in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                bool leather=f.name=="Main_Leather_0", plastic=f.name=="Main_Plastic_0";
                if(!leather&&!plastic)continue;
                var mesh=f.sharedMesh; if(mesh==null||!mesh.isReadable||mesh.subMeshCount!=1)continue;
                var vertices=mesh.vertices;var normals=mesh.normals;var tangents=mesh.tangents;var uv=mesh.uv;var tri=mesh.GetTriangles(0);
                var parent=new int[vertices.Length];var points=new Vector3[vertices.Length];var weld=new Dictionary<Vector3Int,int>();
                var mat=holder.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                for(int i=0;i<vertices.Length;i++)
                {
                    parent[i]=i;points[i]=mat.MultiplyPoint3x4(vertices[i]);var p=points[i];
                    var key=new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
                    if(weld.TryGetValue(key,out int other))Union(parent,i,other);else weld.Add(key,i);
                }
                for(int i=0;i+2<tri.Length;i+=3){Union(parent,tri[i],tri[i+1]);Union(parent,tri[i],tri[i+2]);}
                var boxes=new Dictionary<int,Bounds>();
                foreach(int i in tri){int k=Root(parent,i);if(boxes.TryGetValue(k,out var b)){b.Encapsulate(points[i]);boxes[k]=b;}else boxes[k]=new Bounds(points[i],Vector3.zero);}
                var groups=new HashSet<int>();
                foreach(var pair in boxes)
                {
                    var b=pair.Value;
                    if(b.min.x>.10f&&b.max.x<.54f&&b.min.y>-.13f&&b.max.y<.31f&&b.min.z>.20f&&b.max.z<.40f)groups.Add(pair.Key);
                }
                var ii=new List<int>();
                foreach(int old in tri)
                {
                    if(!groups.Contains(Root(parent,old)))continue;
                    ii.Add(old);
                }
                if(ii.Count==0)continue;
                var result=UnityEngine.Object.Instantiate(mesh);
                result.name=leather?"Original R34 GT-R leather wheel":"Original R34 GT-R wheel buttons";
                result.SetTriangles(ii,0);result.RecalculateBounds();
                string path=Folder+(leather?"/wheel_leather.asset":"/wheel_buttons.asset");
                var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(existing!=null){EditorUtility.CopySerialized(result,existing);UnityEngine.Object.DestroyImmediate(result);result=existing;EditorUtility.SetDirty(result);}
                else AssetDatabase.CreateAsset(result,path);
                var go=new GameObject(leather?"Leather rim and hub":"Wheel buttons");
                go.transform.position=f.transform.position;go.transform.rotation=f.transform.rotation;go.transform.localScale=f.transform.lossyScale;go.transform.SetParent(root.transform,true);
                go.AddComponent<MeshFilter>().sharedMesh=result;
                go.AddComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvCharcoal.mat");
                pieces++;
            }
            if(pieces!=2)throw new Exception("Expected two original wheel material meshes, got "+pieces);
            string prefab=Folder+"/OriginalGT-RWheel.prefab";
            root.transform.position=Vector3.zero;PrefabUtility.SaveAsPrefabAsset(root,prefab);AssetDatabase.SaveAssets();
            UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(holder);
            Debug.Log("R34 ORIGINAL WHEEL EXTRACT PASS");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
