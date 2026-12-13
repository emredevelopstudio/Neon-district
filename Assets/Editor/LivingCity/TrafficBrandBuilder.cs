#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;

public static class TrafficBrandBuilder
{
 const string Root="Assets/Art/TrafficVehicles/Sketchfab";
 static readonly string[] WheelNames={"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"};
 static string folder;
 static GameObject car,source;
 static readonly List<CityTrafficLampBinding> lamps=new List<CityTrafficLampBinding>();
 public static void Run(){
  Prepare("golf_ii","Volkswagen Golf II",0,.65f,1050,1);
  Prepare("golf_2025","Volkswagen Golf GTI 2025",180,1f,1450,3);
  AssetDatabase.SaveAssets();AssetDatabase.Refresh();Debug.Log("BRAND TRAFFIC BUILD PASS");
 }
 static Transform Find(string name){var x=source.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);if(x==null)throw new Exception("Missing "+name);return x;}
 static void Prepare(string id,string name,float yaw,float scale,float mass,int type){
  folder=Root+"/Prepared/"+id;Directory.CreateDirectory(folder);AssetDatabase.Refresh();lamps.Clear();
  var model=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/"+id+".glb");if(model==null)throw new Exception("Missing model "+id);
  car=new GameObject("traffic_"+id);var pivot=new GameObject("Orientation");pivot.transform.SetParent(car.transform,false);pivot.transform.localRotation=Quaternion.Euler(0,yaw,0);pivot.transform.localScale=Vector3.one*scale;source=UnityEngine.Object.Instantiate(model,pivot.transform,false);source.name="Source";
  try {
   if(type==3){
    UnityEngine.Object.DestroyImmediate(Find("INTERIOR.001_207").gameObject);
    foreach(var animator in source.GetComponentsInChildren<Animator>(true))UnityEngine.Object.DestroyImmediate(animator);
    foreach(var animation in source.GetComponentsInChildren<Animation>(true))UnityEngine.Object.DestroyImmediate(animation);
    var glass=Mat("Golf2025_glass",new Color(.035f,.055f,.07f));
    foreach(var renderer in source.GetComponentsInChildren<MeshRenderer>(true)){
     var materials=renderer.sharedMaterials;bool changed=false;
     for(int k=0;k<materials.Length;k++)if(materials[k]!=null&&materials[k].name.IndexOf("Windows_",StringComparison.OrdinalIgnoreCase)>=0){materials[k]=glass;changed=true;}
     if(changed)renderer.sharedMaterials=materials;
    }
   }
   var wheels=new List<Transform>();
   if(type==0)foreach(string n in new[]{"wheel FL","wheel FR","wheel RL","wheel RR"})wheels.Add(Find(n));
   else if(type==3)foreach(string n in new[]{"JEREZ_19_FL_2","JEREZ_19_FR_5","JEREZ_19_RL_8","JEREZ_19_RR_11"})wheels.Add(Find(n));
   else if(type==1){
    var tyres=SplitQuadrants(Find("Object_11").GetComponent<MeshRenderer>(),"Tyres");
    var rims=SplitQuadrants(Find("Object_10").GetComponent<MeshRenderer>(),"Rims");
    for(int i=0;i<4;i++){var group=new GameObject("Original wheel "+i).transform;group.SetParent(car.transform,false);tyres[i].SetParent(group,true);rims[i].SetParent(group,true);wheels.Add(group);}
   } else foreach(string n in new[]{"Cylinder.001","Cylinder.002","Cylinder.003","Cylinder.004"})wheels.Add(Find(n));
   var ordered=new Transform[4];var centers=new Vector3[4];
   foreach(var wheel in wheels){var renderers=wheel.GetComponentsInChildren<Renderer>();if(renderers.Length==0)throw new Exception("Wheel has no geometry");Bounds b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);int i=(b.center.z>=0?0:2)+(b.center.x>=0?1:0);if(ordered[i]!=null)throw new Exception("Ambiguous wheel "+i+" at "+b.center);ordered[i]=wheel;centers[i]=b.center;}
   if(ordered.Any(w=>w==null))throw new Exception("Four wheels unavailable");
   Vector3 shift=new Vector3(-centers.Average(v=>v.x),-.31f-centers.Average(v=>v.y),-centers.Average(v=>v.z));
   // All model geometry still belongs to this wrapper except the temporarily split golf wheels.
   pivot.transform.position+=shift;
   if(type==1)foreach(var w in ordered)w.position+=shift;
   for(int i=0;i<4;i++){centers[i]+=shift;var w=new GameObject(WheelNames[i]).transform;w.SetParent(car.transform,false);w.position=centers[i];ordered[i].SetParent(w,true);}
   if(type==0){
    Bind(Find("front lights_Material.001_0").GetComponent<MeshRenderer>(),CityTrafficLampKind.Headlight,"head",new Color(1,.9f,.75f));
    PartitionLenses(Find("headlight_headlight signal lights_0").GetComponent<MeshRenderer>(),1.45f,.57f,false);
   }else if(type==3){
    Bind(Find("Object_84").GetComponent<MeshRenderer>(),CityTrafficLampKind.Headlight,"head",new Color(1,.92f,.78f));
    Bind(Find("Object_99").GetComponent<MeshRenderer>(),CityTrafficLampKind.Brake,"brake_outer",new Color(1,.04f,.02f));
    Bind(Find("Object_158").GetComponent<MeshRenderer>(),CityTrafficLampKind.Brake,"brake_inner",new Color(1,.04f,.02f));
    SplitFrontIndicators(Find("Object_80").GetComponent<MeshRenderer>());
   }else if(type==1){PartitionLenses(Find("Object_3").GetComponent<MeshRenderer>(),1.30f,.61f,true);}
   else {PrepareUntexturedGolf();AddGolfLamps();}
   if(lamps.Count<4)throw new Exception(id+" insufficient lamp groups: "+lamps.Count);
   var renderersAll=car.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();Bounds bounds=renderersAll[0].bounds;foreach(var r in renderersAll)bounds.Encapsulate(r.bounds);
   float radius=type==0?.329f:type==1?.318f:type==3?.328f:.306f;float wheelbase=(centers[0].z+centers[1].z-centers[2].z-centers[3].z)*.5f;
   if(bounds.size.z<3||bounds.size.z>5.8f||bounds.size.x<1.3f||bounds.size.x>2.6f||wheelbase<1.8f||wheelbase>3.5f)throw new Exception("Invalid vehicle dimensions: "+bounds.size+" wheelbase="+wheelbase);
   string prefabPath=folder+"/traffic_"+id+".prefab";var prefab=PrefabUtility.SaveAsPrefabAsset(car,prefabPath);
   var spec=ScriptableObject.CreateInstance<CityTrafficVehicleSpec>();spec.Id="traffic_"+id;spec.DisplayName=name;spec.Prefab=prefab;spec.Size=bounds.size;spec.Mass=mass;spec.WheelRadius=radius;spec.Wheelbase=wheelbase;spec.WheelPositions=centers;spec.WheelPaths=WheelNames;spec.PaintVariants=Array.Empty<Material>();spec.Lamps=lamps.ToArray();
   string path="Assets/Resources/TrafficVehicles/traffic_"+id+".asset";if(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path))AssetDatabase.DeleteAsset(path);AssetDatabase.CreateAsset(spec,path);
   Debug.Log("BRAND TRAFFIC BUILT "+id+" size="+bounds.size+" wheelbase="+wheelbase+" wheels="+centers.Length+" lamps="+lamps.Count);
  }finally{UnityEngine.Object.DestroyImmediate(car);}
 }
 static T Save<T>(T asset,string name) where T:UnityEngine.Object {string path=folder+"/"+name+".asset";if(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path))AssetDatabase.DeleteAsset(path);AssetDatabase.CreateAsset(asset,path);return asset;}
 static Mesh Subset(Mesh mesh,List<int> triangles,string name){var output=UnityEngine.Object.Instantiate(mesh);output.name=name;output.triangles=triangles.ToArray();var vertices=mesh.vertices;var bounds=new Bounds(vertices[triangles[0]],Vector3.zero);foreach(int index in triangles)bounds.Encapsulate(vertices[index]);output.bounds=bounds;return Save(output,name);}
 static MeshRenderer Part(MeshRenderer from,Mesh mesh,string name){var go=new GameObject(name);go.transform.SetParent(from.transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=from.sharedMaterials;return r;}
 static Transform[] SplitQuadrants(MeshRenderer from,string name){
  var mesh=from.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var triangles=mesh.triangles;var groups=new[]{new List<int>(),new List<int>(),new List<int>(),new List<int>()};
  for(int i=0;i<triangles.Length;i+=3){Vector3 p=from.transform.TransformPoint((vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3f);int k=(p.z>=0?0:2)+(p.x>=0?1:0);groups[k].Add(triangles[i]);groups[k].Add(triangles[i+1]);groups[k].Add(triangles[i+2]);}
  var result=new Transform[4];for(int i=0;i<4;i++){if(groups[i].Count==0)throw new Exception("No "+name+" quadrant "+i);result[i]=Part(from,Subset(mesh,groups[i],name+i),name+i).transform;}from.enabled=false;return result;
 }
 static Material Mat(string name,Color color,float emission=0f){var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));m.name=name;m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",.65f);if(emission>0){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*emission);}return Save(m,name);}
 static void Bind(MeshRenderer renderer,CityTrafficLampKind kind,string name,Color color){
  if(renderer==null)throw new Exception("Missing lens "+name);var on=Mat("lamp_"+name,color,2.5f);
  lamps.Add(new CityTrafficLampBinding{RendererPath=AnimationUtility.CalculateTransformPath(renderer.transform,car.transform),Kind=kind,OffMaterial=renderer.sharedMaterial,OnMaterial=on});
 }
 static void PartitionLenses(MeshRenderer from,float frontCut,float outer,bool includeHead){
  var mesh=from.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var triangles=mesh.triangles;var groups=new[]{new List<int>(),new List<int>(),new List<int>(),new List<int>(),new List<int>()};
  for(int i=0;i<triangles.Length;i+=3){var p=from.transform.TransformPoint((vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3f);int k=p.z< -frontCut?1:p.z>frontCut&&Mathf.Abs(p.x)>outer?(p.x<0?2:3):includeHead&&p.z>frontCut?0:4;groups[k].Add(triangles[i]);groups[k].Add(triangles[i+1]);groups[k].Add(triangles[i+2]);}
  Debug.Log("BRAND LENS COUNTS " + string.Join(",",System.Array.ConvertAll(groups,g=>g.Count.ToString())));
  string[] names={"head_mesh","brake_mesh","indicator_left_mesh","indicator_right_mesh","lens_static"};
  for(int i=0;i<groups.Length;i++){
   if(groups[i].Count==0){if(i<4&&(includeHead||i!=0))throw new Exception("Missing lens subset "+names[i]);continue;}
   var r=Part(from,Subset(mesh,groups[i],names[i]),names[i]);
   if(i==0)Bind(r,CityTrafficLampKind.Headlight,"head",new Color(1,.9f,.75f));
   else if(i==1)Bind(r,CityTrafficLampKind.Brake,"brake",new Color(1,.04f,.02f));
   else if(i==2||i==3)Bind(r,i==2?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,names[i],new Color(1,.4f,.02f));
  }
  from.enabled=false;
 }
 static void SplitFrontIndicators(MeshRenderer from){
  var mesh=from.GetComponent<MeshFilter>().sharedMesh;var v=mesh.vertices;var t=mesh.triangles;var groups=new[]{new List<int>(),new List<int>(),new List<int>()};
  for(int i=0;i<t.Length;i+=3){Vector3 p=from.transform.TransformPoint((v[t[i]]+v[t[i+1]]+v[t[i+2]])/3f);int k=p.z>1.2f&&Mathf.Abs(p.x)>.65f?(p.x<0?0:1):2;groups[k].Add(t[i]);groups[k].Add(t[i+1]);groups[k].Add(t[i+2]);}
  for(int i=0;i<3;i++){if(groups[i].Count==0)throw new Exception("Golf indicator subset "+i+" missing");var r=Part(from,Subset(mesh,groups[i],"Golf2025_lens_"+i),"Golf2025_lens_"+i);if(i<2)Bind(r,i==0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,"Golf2025_indicator_"+i,new Color(1,.4f,.02f));}from.enabled=false;
 }
 static void PrepareUntexturedGolf(){
  var paint=Mat("Golf_paint",new Color(.20f,.23f,.27f));var glass=Mat("Golf_glass",new Color(.035f,.055f,.07f));var rubber=Mat("Golf_rubber",new Color(.025f,.027f,.03f));var rim=Mat("Golf_rim",new Color(.38f,.4f,.42f));
  foreach(string name in new[]{"Body.001__0","Body.001__0_0"}){
   var r=Find(name).GetComponent<MeshRenderer>();var mesh=r.GetComponent<MeshFilter>().sharedMesh;var v=mesh.vertices;var tris=mesh.triangles;var groups=new[]{new List<int>(),new List<int>()};
   for(int i=0;i<tris.Length;i+=3){var p=r.transform.TransformPoint((v[tris[i]]+v[tris[i+1]]+v[tris[i+2]])/3f);Vector3 a=r.transform.TransformPoint(v[tris[i]]),b=r.transform.TransformPoint(v[tris[i+1]]),c=r.transform.TransformPoint(v[tris[i+2]]);Vector3 n=Vector3.Cross(b-a,c-a).normalized;bool window=p.y>.16f&&p.y<.76f&&p.z> -1.05f&&p.z<.95f&&(Mathf.Abs(p.x)>.46f||Mathf.Abs(n.z)>.55f);int k=window?1:0;groups[k].Add(tris[i]);groups[k].Add(tris[i+1]);groups[k].Add(tris[i+2]);}
   for(int i=0;i<2;i++)if(groups[i].Count>0){var part=Part(r,Subset(mesh,groups[i],name+"_"+i),name+"_"+i);part.sharedMaterial=i==0?paint:glass;}r.enabled=false;
  }
  foreach(string wheelName in WheelNames){var wr=car.transform.Find(wheelName).GetComponentsInChildren<MeshRenderer>()[0];var mesh=wr.GetComponent<MeshFilter>().sharedMesh;var v=mesh.vertices;var tris=mesh.triangles;var g=new[]{new List<int>(),new List<int>()};Vector3 center=wr.bounds.center;float radius=wr.bounds.extents.y;
   for(int i=0;i<tris.Length;i+=3){var p=wr.transform.TransformPoint((v[tris[i]]+v[tris[i+1]]+v[tris[i+2]])/3f);float radial=new Vector2(p.y-center.y,p.z-center.z).magnitude;int k=radial>radius*.75f?0:1;g[k].Add(tris[i]);g[k].Add(tris[i+1]);g[k].Add(tris[i+2]);}
   for(int i=0;i<2;i++)if(g[i].Count>0){var part=Part(wr,Subset(mesh,g[i],wheelName+"_material"+i),wheelName+"_material"+i);part.sharedMaterial=i==0?rubber:rim;}wr.enabled=false;
  }
 }
 static void AddGolfLamps(){
  var baseFront=Mat("Golf_front_off",new Color(.45f,.43f,.38f));var baseRear=Mat("Golf_rear_off",new Color(.32f,.015f,.01f));var baseIndicator=Mat("Golf_indicator_off",new Color(.35f,.13f,.01f));
  foreach(int side in new[]{-1,1}){
   AddLens("Head"+side,new Vector3(side*.60f,-.07f,2.02f),new Vector3(.31f,.12f,.025f),baseFront,CityTrafficLampKind.Headlight,new Color(1,.92f,.75f));
   AddLens("Brake"+side,new Vector3(side*.63f,.10f,-1.98f),new Vector3(.29f,.13f,.025f),baseRear,CityTrafficLampKind.Brake,new Color(1,.04f,.02f));
   AddLens("Indicator"+side,new Vector3(side*.82f,-.07f,2.01f),new Vector3(.10f,.09f,.025f),baseIndicator,side<0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Color(1,.4f,.02f));
  }
 }
 static void AddLens(string name,Vector3 p,Vector3 scale,Material off,CityTrafficLampKind kind,Color on){var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(car.transform,false);g.transform.localPosition=p;g.transform.localScale=scale;UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());var r=g.GetComponent<MeshRenderer>();r.sharedMaterial=off;Bind(r,kind,name,on);}
}
#endif
