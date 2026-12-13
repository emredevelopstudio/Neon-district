#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
[InitializeOnLoad]
public static class NeonFleetLedReview
{
 const string Key="NeonFleetLedReview.Running";
 static NeonFleetLedReview(){EditorApplication.playModeStateChanged+=Changed;}
 public static void Run(){try{NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}catch(Exception e){Debug.LogException(e);if(SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.End(Key);EditorApplication.Exit(1);}}
 static void Changed(PlayModeStateChange s){if(!SessionState.GetBool(Key,false))return;if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("Fleet flash check").AddComponent<NeonFleetLedReviewRunner>();else if(s==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);}
 public static void Finish(bool pass){NeonInputBindings.EndValidationInput();NeonPhase5AIsolatedPrefs.Complete(Key,pass);}
}
public sealed class NeonFleetLedReviewRunner:MonoBehaviour
{
 const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Check(bool b,string s){if(!b)throw new Exception(s);}
 IEnumerator Start(){var test=Run();while(true){bool more;object value=null;try{more=test.MoveNext();if(more)value=test.Current;}catch(Exception e){Debug.LogError("LED FLEET FAIL "+e);NeonFleetLedReview.Finish(false);yield break;}if(!more)yield break;yield return value;}}
 IEnumerator Run()
 {
  yield return new WaitForSecondsRealtime(5);
  Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)&&NeonSaveSystem.IsDiagnosticRun,"test isolation");
  var car=FindFirstObjectByType<PrototypeCarController>();var selection=car.GetComponent<VillaVehicleSelection>();var lights=car.GetComponent<NeonVehicleLightingSystem>();
  var world=FindFirstObjectByType<NeonCityLighting>();Check(world!=null,"world lighting unavailable");world.SetNight(true);
  var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);Check(apply!=null,"vehicle selector");
  var prefs=typeof(NeonInputBindings).GetMethod("ResetCache",BindingFlags.Static|BindingFlags.NonPublic);
  NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Input.v1.Wipers",(int)KeyCode.F6);prefs.Invoke(null,null);
  Check(NeonInputBindings.Key(NeonInputBindings.Action.Wipers)==KeyCode.F6&&NeonInputBindings.Key(NeonInputBindings.Action.FlashHighBeam)!=KeyCode.F6,"binding migration");
  NeonEditorTestPlayerPrefs.DeleteKey("NeonDistrict.Input.v1.Wipers");prefs.Invoke(null,null);
  KeyCode flash=NeonInputBindings.Key(NeonInputBindings.Action.FlashHighBeam);Check(flash==KeyCode.F6,"default flash key");
  car.GetComponent<Rigidbody>().isKinematic=true;car.enabled=true;car.EngineRunning=true;
  NeonInputBindings.BeginValidationInput();
  var args=Environment.GetCommandLineArgs();int arg=Array.IndexOf(args,"-neon-led-output");Check(arg>=0 && arg+1<args.Length,"output missing");var dir=args[arg+1];Directory.CreateDirectory(dir);
  foreach(string id in new[]{"bmw","bmw_m4_f82","bmw_m4_g82","c63_coupe","bmw_m8_f92","bmw_m5_f90","porsche_911_turbo_s","porsche_911_gt2_rs","lamborghini_svj","bugatti_chiron","nissan_skyline_rb26","audi_r8_v10_gt"})
  {
   Check((bool)apply.Invoke(selection,new object[]{id,false}),"select "+id);yield return null;yield return null;
   car.enabled=true;car.EngineRunning=true;lights.ResetForVehicleSelection();NeonInputBindings.SetValidationKeys();yield return null;yield return null;
   Check(!lights.HeadlightsOn&&!lights.HighBeamOn,id+" reset");
   if(id=="bmw_m4_f82"||id=="bmw"||id=="porsche_911_gt2_rs")Capture(Camera.main,Path.Combine(dir,id+"-fahrkamera-aus.png"));
   NeonInputBindings.SetValidationKeys(flash);yield return null;yield return null;
   Check(lights.HighBeamOn&&!lights.HeadlightsOn&&lights.FrontLightsOn,id+" flash state");
   var rig=car.transform.Find("Vehicle lights");Check(rig!=null&&rig.gameObject.activeInHierarchy,id+" rig");
   foreach(string side in new[]{"Left ","Right "}){var beam=rig.Find(side+"headlight beam");Check(beam!=null&&beam.GetComponent<Light>().enabled,id+" "+side+" beam");var l=beam.GetComponent<Light>();Check(l.color.b-l.color.r<=.03f&&l.range>=80,id+" LED beam");var tail=rig.Find(side+"tail");if(tail!=null&&id!="bmw_m8_f92")Check(!tail.GetComponent<Renderer>().enabled,id+" flash incorrectly lit tail");}
   Debug.Log("LED FLEET BEAM "+id+" flash="+rig.Find("Left headlight beam").GetComponent<Light>().intensity+" range="+rig.Find("Left headlight beam").GetComponent<Light>().range);
   CaptureFront(Camera.main,car.transform,Path.Combine(dir,id+"-vorn-lichthupe.png"));
   if(id=="bmw_m4_f82"||id=="bmw"||id=="porsche_911_gt2_rs")Capture(Camera.main,Path.Combine(dir,id+"-fahrkamera-lichthupe.png"));
   NeonInputBindings.SetValidationKeys();yield return null;yield return null;Check(!lights.HighBeamOn&&!lights.HeadlightsOn,id+" flash release");
   lights.SetControls(false,false,false,true,false);yield return null;Check(lights.HeadlightsOn&&!lights.HighBeamOn,id+" low beam");
   Debug.Log("LED FLEET BEAM "+id+" dipped="+rig.Find("Left headlight beam").GetComponent<Light>().intensity+" range="+rig.Find("Left headlight beam").GetComponent<Light>().range);
   Capture(Camera.main,Path.Combine(dir,id+"-fahrkamera-abblendlicht.png"));
   foreach(string side in new[]{"Left ","Right "}){var v=rig.Find(side+"headlight beam").GetComponent<Light>();Check(v.enabled && v.intensity>=750f && v.range>=70f && v.color.b-v.color.r<=.03f,id+" enhanced low "+side);}
   if(id=="bmw"||id=="bmw_m4_f82"||id=="porsche_911_gt2_rs"||id=="audi_r8_v10_gt")CaptureCockpit(Camera.main,car.transform,Path.Combine(dir,id+"-cockpit-abblendlicht.png"));
   NeonInputBindings.SetValidationKeys(flash);yield return null;yield return null;Check(lights.HighBeamOn&&lights.HeadlightsOn,id+" low plus flash");
   NeonInputBindings.SetValidationKeys();yield return null;yield return null;Check(!lights.HighBeamOn&&lights.HeadlightsOn,id+" restore low");
   lights.SetControls(false,false,false,false,true);yield return null;Check(lights.HighBeamOn,id+" latched high");
   NeonInputBindings.SetValidationKeys(flash);yield return null;NeonInputBindings.SetValidationKeys();yield return null;yield return null;Check(lights.HighBeamOn,id+" flash affected latched high");
   Debug.Log("LED FLEET PASS "+id+" key="+flash);
  }
  Debug.Log("LED FLEET COMPLETE: 14 cars, binding migration, flash, low/high, release, night");NeonFleetLedReview.Finish(true);
 }
 static void CaptureCockpit(Camera main,Transform car,string file){var follow=main.GetComponent<PrototypeFollowCamera>();Check(follow!=null,"cockpit camera controller missing");var go=new GameObject("Cockpit QA camera");var c=go.AddComponent<Camera>();c.CopyFrom(main);c.enabled=false;c.transform.SetPositionAndRotation(car.TransformPoint(follow.DriverEyeLocal),car.rotation*Quaternion.Euler(3,0,0));c.fieldOfView=PrototypeFollowCamera.CockpitFieldOfView;Capture(c,file);Destroy(go);}
 static void CaptureFront(Camera main,Transform car,string file){var go=new GameObject("Front QA camera");var c=go.AddComponent<Camera>();c.CopyFrom(main);c.enabled=false;c.transform.position=car.TransformPoint(new Vector3(0,.55f,5f));c.transform.LookAt(car.TransformPoint(Vector3.zero));c.fieldOfView=32;Capture(c,file);Destroy(go);}
 static void Capture(Camera c,string file){Check(c!=null,"driver camera missing");var prev=RenderTexture.active;var rt=new RenderTexture(1920,1080,24);var tex=new Texture2D(1920,1080,TextureFormat.RGB24,false);try{c.targetTexture=rt;c.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1920,1080),0,0);tex.Apply();File.WriteAllBytes(file,tex.EncodeToPNG());}finally{c.targetTexture=null;RenderTexture.active=prev;Destroy(rt);Destroy(tex);}}
}
#endif
