#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class TrafficSettingsValidation {
 public static void Run(){
  SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true); NeonEditorTestPlayerPrefs.ClearMemory(); var go=new GameObject("Traffic settings check");
  try {var settings=go.AddComponent<NeonGameSettings>(); typeof(NeonGameSettings).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(settings,null);var method=typeof(NeonGameSettings).GetMethod("Change",BindingFlags.Instance|BindingFlags.NonPublic);
   if(NeonGameSettings.TrafficDensity!=1||NeonGameSettings.TrafficStyle!=1)throw new Exception("Defaults");
   method.Invoke(settings,new object[]{18,-1});method.Invoke(settings,new object[]{19,-1});
   if(NeonGameSettings.TrafficDensity!=0||NeonGameSettings.TrafficStyle!=0||Mathf.Abs(NeonGameSettings.TrafficSpeedFactor-.75f)>.001f)throw new Exception("Low/quiet");
   method.Invoke(settings,new object[]{18,-1});method.Invoke(settings,new object[]{19,-1});
   if(NeonGameSettings.TrafficDensity!=3||NeonDistrict.LivingCity.CityWorldTraffic.TargetCount!=0||NeonGameSettings.TrafficStyle!=2||Mathf.Abs(NeonGameSettings.TrafficSpeedFactor-1.3f)>.001f)throw new Exception("Off/aggressive");
   UnityEngine.Object.DestroyImmediate(go);go=new GameObject("Traffic settings reload check");settings=go.AddComponent<NeonGameSettings>(); typeof(NeonGameSettings).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(settings,null);
   if(NeonGameSettings.TrafficDensity!=3||NeonGameSettings.TrafficStyle!=2)throw new Exception("Off persistence");
   method.Invoke(settings,new object[]{18,-1});
   if(NeonGameSettings.TrafficDensity!=2||NeonDistrict.LivingCity.CityWorldTraffic.TargetCount!=14)throw new Exception("High");
   int[] counts=new int[4];for(int i=0;i<120;i++){var point=new Vector3(i*17,0,i*31);for(int d=0;d<4;d++)if(NeonRegionalPedestrian.AllowsDensity(d,point))counts[d]++;}
   if(counts[3]!=0||counts[0]<=0||counts[1]<=counts[0]||counts[2]!=120)throw new Exception("Regional density "+string.Join(",",counts));
   Debug.Log("TRAFFIC SETTINGS PASS: default, low, off, high, existing preferences and persistence; regional pedestrian counts="+string.Join(",",counts));
  } finally {UnityEngine.Object.DestroyImmediate(go);NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);}
 }
 public static void RunAndExit(){try{Run();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 public static void VisualAndSettings(){Run();CityTrafficVehicleVisualValidation.Run();}
}
#endif
