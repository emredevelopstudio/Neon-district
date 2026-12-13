#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class CityWorldTrafficPlayValidation
{
 const string Key="WorldTraffic.PhysicsTest";
 static CityWorldTrafficPlayValidation(){EditorApplication.playModeStateChanged+=State;}
 public static void Run()
 {
  NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
  EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
  var root=new GameObject("Test actual public roads");
  foreach(var c in new[]{new Vector2Int(5,5),new Vector2Int(7,7),new Vector2Int(8,7),new Vector2Int(8,8)})NeonOpenWorldRoads.BuildChunk(root.transform,c.x,c.y,NeonRoadSurface.Shared,null);
  var world=new GameObject("World traffic test").AddComponent<CityWorldTraffic>();world.AutomaticPopulation=false;
  SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;
 }
 static void State(PlayModeStateChange state)
 {if(SessionState.GetBool(Key,false)&&state==PlayModeStateChange.EnteredPlayMode)new GameObject("World traffic physics probe").AddComponent<CityWorldTrafficPhysicsProbe>();}
 public static void Finish(bool passed,string detail)
 {
  Debug.Log("WORLD TRAFFIC PHYSICS "+(passed?"PASS: ":"FAIL: ")+detail);
  SessionState.SetBool(Key,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();Time.timeScale=1;
  EditorApplication.Exit(passed?0:1);
 }
}
public sealed class CityWorldTrafficPhysicsProbe:MonoBehaviour
{
 IEnumerator Start()
 {
  var world=FindAnyObjectByType<CityWorldTraffic>();world.AutomaticPopulation=false;Time.timeScale=2;
  Physics.SyncTransforms();
  var cases=new[]{("city","city1:v:500:250:500:f:0",45f),("country","p5a2:axis:v:2000:2000:3000:f:0",400f),("motorway","p5a3:motorway:east:lane:1",6200f),("mountain",NeonPhase5A3MountainRoad.Id+":f",NeonPhase5A3MountainRoad.Length*.5f)};
  var cars=new CityWorldTrafficDriver[cases.Length];
  for(int i=0;i<cases.Length;i++)
  {
   var item=cases[i];var lane=world.Lanes.FirstOrDefault(l=>l.Id==item.Item2);
   if(lane==null||!world.TrySpawnOnLane(lane,item.Item3,i==0?6:i==1?7:i)){CityWorldTrafficPlayValidation.Finish(false,"could not spawn "+item.Item1+" at "+(lane==null?"missing lane":lane.Sample(item.Item3).ToString()));yield break;}
   cars[i]=world.Vehicles[world.Vehicles.Count-1];
  }
  int[] grounded=new int[cars.Length];int[] samples=new int[cars.Length];
  float deadline=Time.time+12f;
  while(Time.time<deadline){yield return new WaitForFixedUpdate();for(int i=0;i<cars.Length;i++){samples[i]++;if(cars[i].Motor.GroundedWheels>=3)grounded[i]++;}}
  for(int i=0;i<cars.Length;i++)
  {
   var v=cars[i];Debug.Log("WORLD TRAFFIC PHYSICS SAMPLE "+cases[i].Item1+" travelled="+v.Travelled.ToString("F1")+" grounded="+grounded[i]+"/"+samples[i]+" lateral="+v.MaxLateralError.ToString("F2")+" collisions="+v.CollisionCount);
   if(v.Travelled<12f||grounded[i]<samples[i]*.80f||v.MaxLateralError>4f||v.CollisionCount>0){CityWorldTrafficPlayValidation.Finish(false,"driving "+cases[i].Item1);yield break;}
  }
  var chunk=GameObject.Find("Roads 8,8");if(chunk==null){CityWorldTrafficPlayValidation.Finish(false,"mountain chunk absent");yield break;}
  chunk.SetActive(false);Physics.SyncTransforms();yield return new WaitForSeconds(.4f);
  bool held=cars[3].Motor.Body.isKinematic;chunk.SetActive(true);Physics.SyncTransforms();yield return new WaitForSeconds(.5f);
  bool resumed=!cars[3].Motor.Body.isKinematic;
  if(!held||!resumed){CityWorldTrafficPlayValidation.Finish(false,"streaming hold="+held+", resume="+resumed);yield break;}
  var approach=world.Lanes.First(l=>l.Id=="city1:v:500:250:500:f:0");
  if(!world.TrySpawnOnLane(approach,approach.Length-24f,2)){CityWorldTrafficPlayValidation.Finish(false,"junction approach spawn failed");yield break;}
  var crossing=world.Vehicles[world.Vehicles.Count-1];
  var perpendicular=world.Lanes.First(l=>l.Id=="city1:h:500:375:500:f:0");
  if(!world.TrySpawnOnLane(perpendicular,perpendicular.Length-24f,1)){CityWorldTrafficPlayValidation.Finish(false,"perpendicular approach spawn failed");yield break;}
  var other=world.Vehicles[world.Vehicles.Count-1];float crossingDeadline=Time.time+30f;
  while(Time.time<crossingDeadline&&(crossing.Route==approach||other.Route==perpendicular))yield return new WaitForFixedUpdate();
  bool changed=crossing.Route!=approach&&other.Route!=perpendicular;Debug.Log("WORLD TRAFFIC JUNCTION continuation="+changed+" first="+crossing.Route.Id+" second="+other.Route.Id+" collisions="+(crossing.CollisionCount+other.CollisionCount));
  if(!changed||crossing.CollisionCount!=0||other.CollisionCount!=0){CityWorldTrafficPlayValidation.Finish(false,"junction continuation="+changed);yield break;}
  bool nearbySpawn=world.TrySpawnNear(new Vector3(2000,.8f,2500),false);
  bool workshopOutskirts=world.TrySpawnNear(new Vector3(0,.8f,100),false);
  if(!nearbySpawn||!workshopOutskirts){CityWorldTrafficPlayValidation.Finish(false,"near-player spawn="+nearbySpawn+", workshop outskirts="+workshopOutskirts);yield break;}
  Destroy(cars[2].gameObject);yield return null;
  NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Settings.v1.TrafficStyle",2);
  var settings=new GameObject("Aggressive traffic settings").AddComponent<NeonGameSettings>();
  var motorway=world.Lanes.First(l=>l.Id=="p5a3:motorway:east:lane:1");
  if(!world.TrySpawnOnLane(motorway,6200f,2)){CityWorldTrafficPlayValidation.Finish(false,"high speed motorway spawn");yield break;}
  var fast=world.Vehicles[world.Vehicles.Count-1];float maxSpeed=0;int fastGrounded=0,fastSamples=0;float fastDeadline=Time.time+32f;
  while(Time.time<fastDeadline&&!fast.Finished){yield return new WaitForFixedUpdate();maxSpeed=Mathf.Max(maxSpeed,fast.Motor.Speed*3.6f);fastSamples++;if(fast.Motor.GroundedWheels>=3)fastGrounded++;}
  Debug.Log("WORLD TRAFFIC HIGH SPEED maxKmh="+maxSpeed.ToString("F1")+" lateral="+fast.MaxLateralError.ToString("F2")+" grounded="+fastGrounded+"/"+fastSamples+" collisions="+fast.CollisionCount);
  bool highSpeed=maxSpeed>=185f&&maxSpeed<=205f&&fast.MaxLateralError<4f&&fast.CollisionCount==0&&fastGrounded>=fastSamples*.8f;
  if(!highSpeed){CityWorldTrafficPlayValidation.Finish(false,"high-speed motorway");yield break;}
  Destroy(fast.gameObject);yield return null;
  var barrier=GameObject.CreatePrimitive(PrimitiveType.Cube);barrier.name="Stopped motorway obstacle";barrier.transform.SetPositionAndRotation(motorway.Sample(6800f)+Vector3.up,Quaternion.LookRotation(motorway.Tangent(6800f)));barrier.transform.localScale=new Vector3(3f,2f,3f);Physics.SyncTransforms();
  if(!world.TrySpawnOnLane(motorway,6200f,2)){CityWorldTrafficPlayValidation.Finish(false,"obstacle approach spawn");yield break;}
  var braking=world.Vehicles[world.Vehicles.Count-1];float peak=0;float brakeDeadline=Time.time+50f;
  while(Time.time<brakeDeadline){yield return new WaitForFixedUpdate();peak=Mathf.Max(peak,braking.Motor.Speed*3.6f);if(peak>80f&&braking.Motor.Speed<1f)break;}
  bool stopped=peak>80f&&braking.Motor.Speed<1f&&braking.Progress<6795f&&braking.CollisionCount==0;
  Debug.Log("WORLD TRAFFIC OBSTACLE peakKmh="+peak.ToString("F1")+" finalKmh="+(braking.Motor.Speed*3.6f).ToString("F1")+" progress="+braking.Progress.ToString("F1")+" collisions="+braking.CollisionCount);
  if(!stopped){CityWorldTrafficPlayValidation.Finish(false,"motorway obstacle braking");yield break;}
  var observer=new GameObject("Density test observer");observer.transform.position=new Vector3(2000,.8f,2500);world.SetObserver(observer.transform,null);
  var change=typeof(NeonGameSettings).GetMethod("Change",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
  change.Invoke(settings,new object[]{18,-1});change.Invoke(settings,new object[]{18,-1});
  world.AutomaticPopulation=true;yield return new WaitForSeconds(2.8f);
  bool off=NeonGameSettings.TrafficDensity==3&&world.Vehicles.Count==0;
  change.Invoke(settings,new object[]{18,1});float spawnDeadline=Time.time+12f;
  while(Time.time<spawnDeadline&&world.Vehicles.Count==0)yield return new WaitForSeconds(.5f);
  bool restored=NeonGameSettings.TrafficDensity==0&&world.Vehicles.Count>0;
  Debug.Log("WORLD TRAFFIC DENSITY off="+off+" lowRestored="+restored+" active="+world.Vehicles.Count);
  CityWorldTrafficPlayValidation.Finish(off&&restored,"four road types; streaming; junction; high-speed motorway, obstacle braking and density off/on; spawn");
 }
}
#endif

