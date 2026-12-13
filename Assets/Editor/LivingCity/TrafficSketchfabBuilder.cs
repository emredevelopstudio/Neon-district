#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;

public static class TrafficSketchfabBuilder
{
 const string Root="Assets/Art/TrafficVehicles/Sketchfab";
 static string[] wheelNames={"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"};
 public static void Run() {
  Directory.CreateDirectory(Root+"/Prepared"); AssetDatabase.Refresh();
  Prepare("fox", "Volkswagen Fox", 1f, 1200, true);
  Prepare("midsize", "Midsize luxury sedan", .45f, 1500, false);
  AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
  Debug.Log("SKETCHFAB TRAFFIC PREPARED");
 }
 static Transform Find(GameObject o,string name) { var t=o.GetComponentsInChildren<Transform>(true).FirstOrDefault(x=>x.name==name); if(t==null) throw new Exception("Missing part "+name); return t; }
 static void Prepare(string id,string label,float scale,float mass,bool fox) {
  string folder=Root+"/Prepared/"+id;Directory.CreateDirectory(folder);AssetDatabase.Refresh();
  var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/"+id+".glb");if(!asset)throw new Exception("Missing model "+id);
  var root=new GameObject("traffic_"+id);var source=UnityEngine.Object.Instantiate(asset,root.transform,false);source.name="Source";source.transform.localScale=Vector3.one*scale;
  if(!fox) UnityEngine.Object.DestroyImmediate(Find(source,"Shadow_Shadow_0").gameObject);
  string[] wheels=fox?new[]{"Object_31","Object_33","Object_32","Object_34"}:new[]{"Wheel","Wheel.002","Wheel.001","Wheel.003"};
  string[] rims={"Object_42","Object_44","Object_43","Object_45"};
  var parts=wheels.Select(n=>Find(source,n)).ToArray();
  Vector3[] centers=new Vector3[4];
  for(int i=0;i<4;i++) {var rr=parts[i].GetComponentsInChildren<Renderer>();Bounds b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds); centers[i]=b.center;}
  Vector3 shift=new Vector3(-(centers[0].x+centers[1].x+centers[2].x+centers[3].x)/4f,-.31f-(centers[0].y+centers[1].y+centers[2].y+centers[3].y)/4f,-(centers[0].z+centers[1].z+centers[2].z+centers[3].z)/4f);
  source.transform.position+=shift;
  for(int i=0;i<4;i++) { centers[i]+=shift; var pivot=new GameObject(wheelNames[i]).transform;pivot.SetParent(root.transform,false);pivot.position=centers[i];parts[i].SetParent(pivot,true);if(fox)Find(source,rims[i]).SetParent(pivot,true); }
  var lamps=new List<CityTrafficLampBinding>();
  var head=Find(source,fox?"Object_35":"CarBody_LightW_0").GetComponent<MeshRenderer>();
  if(!fox) head=FrontLenses(head,folder);
  Bind(root,head,CityTrafficLampKind.Headlight,folder,"head",lamps,new Color(1,.9f,.7f));
  var brake=Find(source,fox?"Object_49":"CarBody_LightR_0").GetComponent<MeshRenderer>();
  Bind(root,brake,CityTrafficLampKind.Brake,folder,"brake",lamps,new Color(1,.05f,.01f));
  var amber=Find(source,fox?"Object_46":"CarBody_LightO_0").GetComponent<MeshRenderer>();
  SplitIndicator(root,amber,folder,lamps);
  var rs=root.GetComponentsInChildren<Renderer>();Bounds bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);
  float radius=fox?.307f:.34f;
  var prefab=PrefabUtility.SaveAsPrefabAsset(root,folder+"/traffic_"+id+".prefab");
  var spec=ScriptableObject.CreateInstance<CityTrafficVehicleSpec>();spec.Id="traffic_"+id;spec.DisplayName=label;spec.Prefab=prefab;spec.Size=bounds.size;spec.Mass=mass;spec.WheelRadius=radius;spec.WheelPositions=centers;spec.Wheelbase=(centers[0].z+centers[1].z-centers[2].z-centers[3].z)/2;spec.WheelPaths=wheelNames;spec.Lamps=lamps.ToArray();spec.PaintVariants=Array.Empty<Material>();
  string specPath="Assets/Resources/TrafficVehicles/traffic_"+id+".asset";if(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(specPath))AssetDatabase.DeleteAsset(specPath);AssetDatabase.CreateAsset(spec,specPath);
  Debug.Log("SKETCHFAB TRAFFIC "+id+" size="+spec.Size+" wheelbase="+spec.Wheelbase+" lamps="+lamps.Count);
  UnityEngine.Object.DestroyImmediate(root);
 }
 static void Bind(GameObject root,Renderer r,CityTrafficLampKind kind,string folder,string id,List<CityTrafficLampBinding> lamps,Color color) {
  var off=r.sharedMaterial;var on=new Material(Shader.Find("Universal Render Pipeline/Lit"));on.name=id+" on";on.SetColor("_BaseColor",color);on.SetFloat("_Smoothness",.7f);on.EnableKeyword("_EMISSION");on.SetColor("_EmissionColor",color*2.5f);string p=folder+"/"+id+"_on.mat";if(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(p))AssetDatabase.DeleteAsset(p);AssetDatabase.CreateAsset(on,p);
  lamps.Add(new CityTrafficLampBinding{RendererPath=AnimationUtility.CalculateTransformPath(r.transform,root.transform),Kind=kind,OffMaterial=off,OnMaterial=on});
 }
 static MeshRenderer FrontLenses(MeshRenderer source,string folder) {
  var mesh=source.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var tris=mesh.triangles;var front=new List<int>();
  for(int i=0;i<tris.Length;i+=3) {var p=source.transform.TransformPoint((vertices[tris[i]]+vertices[tris[i+1]]+vertices[tris[i+2]])/3);if(p.z>1f){front.Add(tris[i]);front.Add(tris[i+1]);front.Add(tris[i+2]);}}
  if(front.Count==0)throw new Exception("No front lens geometry");
  var part=new GameObject("FrontLenses");part.transform.SetParent(source.transform,false);var copy=UnityEngine.Object.Instantiate(mesh);copy.triangles=front.ToArray();copy.RecalculateBounds();string path=folder+"/FrontLenses.asset";if(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path))AssetDatabase.DeleteAsset(path);AssetDatabase.CreateAsset(copy,path);part.AddComponent<MeshFilter>().sharedMesh=copy;var r=part.AddComponent<MeshRenderer>();r.sharedMaterial=source.sharedMaterial;return r;
 }
 static void SplitIndicator(GameObject root,MeshRenderer source,string folder,List<CityTrafficLampBinding> lamps) {
  var filter=source.GetComponent<MeshFilter>();var mesh=filter.sharedMesh;var vertices=mesh.vertices;var tris=mesh.triangles;
  var sides=new[]{new List<int>(),new List<int>()};
  for(int i=0;i<tris.Length;i+=3) {Vector3 p=source.transform.TransformPoint((vertices[tris[i]]+vertices[tris[i+1]]+vertices[tris[i+2]])/3);int side=p.x<0?0:1;sides[side].Add(tris[i]);sides[side].Add(tris[i+1]);sides[side].Add(tris[i+2]);}
  if(sides[0].Count==0||sides[1].Count==0)throw new Exception("Indicator mesh does not cover both sides");
  for(int i=0;i<2;i++) {var part=new GameObject(i==0?"IndicatorLeft":"IndicatorRight");part.transform.SetParent(source.transform,false);var copy=UnityEngine.Object.Instantiate(mesh);copy.name=part.name;copy.triangles=sides[i].ToArray();copy.RecalculateBounds();string path=folder+"/"+part.name+".asset";if(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path))AssetDatabase.DeleteAsset(path);AssetDatabase.CreateAsset(copy,path);part.AddComponent<MeshFilter>().sharedMesh=copy;var r=part.AddComponent<MeshRenderer>();r.sharedMaterial=source.sharedMaterial;Bind(root,r,i==0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,folder,part.name,lamps,new Color(1,.4f,.02f));}
  source.enabled=false;
 }
}
#endif
