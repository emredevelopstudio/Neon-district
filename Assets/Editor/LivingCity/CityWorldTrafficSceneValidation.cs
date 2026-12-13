#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class CityWorldTrafficSceneValidation
{
 const string Key="WorldTraffic.SceneTest";
 static CityWorldTrafficSceneValidation(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Watchdog;}
 public static void Run()
 {
  NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
  EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath);SessionState.SetBool(Key,true);SessionState.SetFloat(Key+"Start",(float)EditorApplication.timeSinceStartup);EditorApplication.isPlaying=true;
 }
 static void Watchdog(){if(SessionState.GetBool(Key,false)&&EditorApplication.timeSinceStartup-SessionState.GetFloat(Key+"Start",0)>180)Finish(false,"wall timeout");}
 static void Changed(PlayModeStateChange state){if(SessionState.GetBool(Key,false)&&state==PlayModeStateChange.EnteredPlayMode)new GameObject("World traffic scene validation").AddComponent<CityWorldTrafficSceneProbe>();}
 public static void Finish(bool ok,string detail)
 {
  Debug.Log("WORLD TRAFFIC SCENE "+(ok?"PASS: ":"FAIL: ")+detail);
  SessionState.SetBool(Key,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();Time.timeScale=1;EditorApplication.Exit(ok?0:1);
 }
}
public sealed class CityWorldTrafficSceneProbe:MonoBehaviour
{
 IEnumerator Start()
 {
  var until=Time.realtimeSinceStartup+60f;PrototypeCarController car=null;CityWorldTraffic world=null;NeonWorldStreamer stream=null;
  while(Time.realtimeSinceStartup<until && (car==null||world==null||stream==null)) {car=FindAnyObjectByType<PrototypeCarController>();world=FindAnyObjectByType<CityWorldTraffic>();stream=FindAnyObjectByType<NeonWorldStreamer>();yield return null;}
  if(car==null||world==null||stream==null){CityWorldTrafficSceneValidation.Finish(false,"missing actual player, world traffic or streamer");yield break;}
  var body=car.GetComponent<Rigidbody>();car.enabled=false;body.isKinematic=true;var p=new Vector3(2000f,1f,2500f);body.position=p;car.transform.position=p;stream.player=car.transform;Time.timeScale=2;Physics.SyncTransforms();
  var camera=Camera.main;if(camera!=null)camera.transform.rotation=Quaternion.LookRotation(Vector3.back);world.SetObserver(car.transform,camera);
  float deadline=Time.realtimeSinceStartup+75f;
  while(Time.realtimeSinceStartup<deadline)
  {
   foreach(var npc in world.Vehicles)if(npc!=null&&npc.Travelled>10f&&npc.CollisionCount==0)
   {CityWorldTrafficSceneValidation.Finish(true,"real open-world scene and streamer; automatic population="+world.Vehicles.Count+"; moving="+npc.Route.Id+"; travel="+npc.Travelled.ToString("F1")+"m");yield break;}
   yield return null;
  }
  CityWorldTrafficSceneValidation.Finish(false,"no automatically spawned vehicle drove 10 m; count="+world.Vehicles.Count);
 }
}
#endif
