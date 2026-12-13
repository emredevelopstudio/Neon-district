#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
public static class TrafficBrandInspection {
 public static void Run() {
  AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
  foreach(var name in new[]{"golf_2025"}) {
   var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/TrafficVehicles/Sketchfab/"+name+".glb");if(model==null)throw new System.Exception("Missing "+name);
   var go=Object.Instantiate(model);Debug.Log("BRAND INSPECT MODEL "+name);
   foreach(var r in go.GetComponentsInChildren<MeshRenderer>(true)){var f=r.GetComponent<MeshFilter>();var b=r.bounds;Debug.Log("BRAND INSPECT "+name+" "+r.name+" pos="+b.center.ToString("F3")+" size="+b.size.ToString("F3")+" verts="+(f&&f.sharedMesh?f.sharedMesh.vertexCount:0)+" material="+string.Join(",",System.Array.ConvertAll(r.sharedMaterials,m=>m?m.name:"null")));}
   Object.DestroyImmediate(go);
  }
 }
}
#endif



