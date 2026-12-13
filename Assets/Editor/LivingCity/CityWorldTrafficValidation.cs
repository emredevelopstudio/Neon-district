#if UNITY_EDITOR
using System;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CityWorldTrafficValidation
{
 public static void Run()
 {
  EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
  var go=new GameObject("World traffic inventory check");var world=go.AddComponent<CityWorldTraffic>();
  try {
   world.BuildInventory();
   Require(world.Lanes.Count>300,"public lane inventory unexpectedly small: "+world.Lanes.Count);
   Require(world.Lanes.Any(l=>l.Id.StartsWith("city1:")&&l.Id.Contains(":500:")),"central streets missing");
   Require(world.Lanes.Any(l=>l.Id.StartsWith("p5a2:axis:")),"regional grid missing");
   Require(world.Lanes.Any(l=>l.Id.Contains("mountain")),"mountain lanes missing");
   Require(world.Lanes.Any(l=>l.Motorway),"motorway lanes missing");
   Require(!world.Lanes.Any(l=>l.Id.IndexOf("suzuka",StringComparison.OrdinalIgnoreCase)>=0||l.Id.IndexOf("neonring",StringComparison.OrdinalIgnoreCase)>=0),"race lane in inventory");
   var lane=world.Lanes.First(l=>l.Id=="city1:v:500:-250:0:f:0");
   var next=world.NextStraight(lane);Require(next!=null&&Vector3.Dot(lane.Tangent(lane.Length),next.Tangent(0))>.96f,"straight city continuation missing");
   Require(!world.RoadAt(NeonRingCircuit.Point(0)),"race circuit accepted as public roadway");
   var road=GameObject.CreatePrimitive(PrimitiveType.Cube);road.name="Roads verification";road.transform.position=new Vector3(502.5f,-.5f,-125f);road.transform.localScale=new Vector3(14,1,250);Physics.SyncTransforms();
   Require(world.RoadAt(new Vector3(502.5f,0,-125f)),"public road collider not accepted");
   road.name="Suzuka racing surface";Require(!world.RoadAt(new Vector3(502.5f,0,-125f)),"race collider accepted");
   UnityEngine.Object.DestroyImmediate(road);
   Debug.Log("WORLD TRAFFIC INVENTORY PASS: lanes="+world.Lanes.Count+"; city, regional grid, mountain, motorway, straight continuation, public surface and circuit exclusion");
  } finally {UnityEngine.Object.DestroyImmediate(go);}
 }
 public static void RunAll(){Run();RoadGeometry();}
 public static void RoadGeometry()
 {
  EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
  var worldObject=new GameObject("World traffic road test");var world=worldObject.AddComponent<CityWorldTraffic>();world.BuildInventory();
  var root=new GameObject("Actual road chunks");
  try {
   foreach(var c in new[]{new Vector2Int(5,5),new Vector2Int(7,7),new Vector2Int(8,8)}) NeonOpenWorldRoads.BuildChunk(root.transform,c.x,c.y,NeonRoadSurface.Shared,null);
   Physics.SyncTransforms();
   TestSurface(world,"city",l=>l.Id=="city1:v:500:250:500:f:0",125);
   TestSurface(world,"rural",l=>l.Id.StartsWith("p5a2:axis:v:2000:2000:3000:f:"),500);
   TestSurface(world,"motorway",l=>l.Id=="p5a3:motorway:east:lane:1",6200);
   TestSurface(world,"mountain",l=>l.Id==NeonPhase5A3MountainRoad.Id+":f",NeonPhase5A3MountainRoad.Length*.5f);
   Debug.Log("WORLD TRAFFIC ROAD SURFACES PASS: city, regional axis, motorway and mountain; actual generated road meshes and colliders");
  } finally {UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(worldObject);}
 }
 static void TestSurface(CityWorldTraffic world,string name,Func<CityWorldTraffic.Lane,bool> predicate,float distance)
 {
  var lane=world.Lanes.First(predicate);float s=Mathf.Clamp(distance,10,lane.Length-10);
  for(int i=-2;i<=2;i++){var p=lane.Sample(s+i*2);Require(world.RoadAt(p),name+" unsupported at "+p+" lane="+lane.Id);}
  Debug.Log("WORLD TRAFFIC SURFACE "+name+" "+lane.Id+" sample="+lane.Sample(s));
 }
 static void Require(bool ok,string why){if(!ok)throw new InvalidOperationException("WORLD TRAFFIC VALIDATION: "+why);}
}
#endif
