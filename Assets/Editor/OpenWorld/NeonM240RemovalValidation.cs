#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class NeonM240RemovalValidation
{
 static void Check(bool ok,string detail){if(!ok)throw new InvalidOperationException(detail);}
 public static void Run(){
  bool previous=SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);bool pass=false;
  var storage=NeonVillaGarageStorage.Capture();var leaderboard=NeonRaceLeaderboard.Capture();
  try{
   Check(!previous&&!EditorApplication.isPlayingOrWillChangePlaymode,"isolation unavailable");
   SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);NeonEditorTestPlayerPrefs.ClearMemory();
   var type=typeof(NeonSaveSystem);var read=type.GetMethod("TryRead",BindingFlags.Static|BindingFlags.NonPublic);var apply=type.GetMethod("ApplySnapshot",BindingFlags.Static|BindingFlags.NonPublic);
   string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData/LocalLow/DefaultCompany/NeonDistrictUnity/neon-district-save-v1.json");
   object[] args={file,null};Check((bool)read.Invoke(null,args),"existing save did not validate");
   object snap=args[1];var sf=snap.GetType().GetField("ownedVehiclesJson");var af=snap.GetType().GetField("activeVehicle");
   string before=(string)sf.GetValue(snap);Check(!before.Contains("bmw_m240i_b58"),"sanitized save still contains M240");
   object[] applyArgs={snap,false,null};Check((bool)apply.Invoke(null,applyArgs),"snapshot migration failed");
   string result=NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.OwnedVehicles.v1","");
   Check(!result.Contains("bmw_m240i_b58"),"F22 still owned");
   foreach(string model in new[]{"bmw","c63_coupe","bugatti_chiron","ferrari_laferrari"})if(before.Contains(model))Check(result.Contains(model),"another vehicle lost: "+model);
   var fixture=typeof(NeonSaveStorageValidation).GetMethod("Payload",BindingFlags.Static|BindingFlags.NonPublic);
   string oldJson=((string)fixture.Invoke(null,new object[]{false,true})).Replace("bmw","bmw_m240i_b58");
   snap=JsonUtility.FromJson(oldJson,snap.GetType());applyArgs=new[]{snap,(object)false,null};Check((bool)apply.Invoke(null,applyArgs),"active F22 save migration failed");
   Check(NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1","")=="bmw","active selection not reset");
   Check(Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath("bmw_m240i_b58"))==null,"vehicle asset still present");
   Debug.Log("M240 REMOVAL VALIDATION PASS: sanitized save validated, other cars preserved, legacy active vehicle fallback");pass=true;
  }catch(Exception ex){Debug.LogError("M240 REMOVAL VALIDATION FAIL "+ex);}finally{NeonVillaGarageStorage.Restore(storage,null);NeonRaceLeaderboard.Restore(leaderboard);NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,previous);}
  EditorApplication.Exit(pass?0:1);
 }
}
#endif
