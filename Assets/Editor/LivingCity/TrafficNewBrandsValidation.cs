#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;
public static class TrafficNewBrandsValidation
{
 public static void Run(){
  foreach(var id in CityTrafficVehicleCatalog.Ids){
   var spec=CityTrafficVehicleCatalog.Get(id);Check(spec!=null&&spec.Prefab!=null,id+" missing resource");
   Check(spec.Size.z>3.5f&&spec.Size.z<5.5f&&spec.Size.x>1.5f&&spec.Size.x<2.5f,id+" dimensions");
   Check(spec.WheelPositions.Length==4&&spec.Wheelbase>2&&spec.Wheelbase<3.4f,id+" wheel data");
   var root=UnityEngine.Object.Instantiate(spec.Prefab);try{
    var found=new HashSet<CityTrafficLampKind>();
    for(int i=0;i<4;i++){var wheel=root.transform.Find(spec.WheelPaths[i]);Check(wheel!=null,id+" missing wheel "+i);Check(Vector3.Distance(wheel.localPosition,spec.WheelPositions[i])<.01f,id+" wheel position "+i);}
    foreach(var lamp in spec.Lamps){Check(lamp!=null&&lamp.OnMaterial!=null&&lamp.OffMaterial!=null&&root.transform.Find(lamp.RendererPath)!=null,id+" broken lamp");found.Add(lamp.Kind);}
    foreach(var kind in new[]{CityTrafficLampKind.Headlight,CityTrafficLampKind.Brake,CityTrafficLampKind.IndicatorLeft,CityTrafficLampKind.IndicatorRight})Check(found.Contains(kind),id+" missing "+kind);
    Check(root.GetComponentsInChildren<Animator>(true).Length==0,id+" imported animations are active");
    int tris=0;foreach(var r in root.GetComponentsInChildren<MeshRenderer>()){if(!r.enabled)continue;var filter=r.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;for(int s=0;s<filter.sharedMesh.subMeshCount;s++)tris+=(int)filter.sharedMesh.GetIndexCount(s)/3;}
    Check(tris>1000&&tris<200000,id+" unanticipated triangle count: "+tris);Debug.Log("BRAND TRAFFIC VALIDATION "+id+" triangles="+tris+" lamps="+spec.Lamps.Length);
   }finally{UnityEngine.Object.DestroyImmediate(root);}
  }
  Debug.Log("BRAND TRAFFIC VALIDATION PASS: catalogue, proportions, wheel pivots, light bindings and triangle limits");
 }
 public static void VisualAndStructural(){CityTrafficVehicleVisualValidation.Run();}
 static void Check(bool value,string problem){if(!value)throw new InvalidOperationException(problem);}
}
#endif
