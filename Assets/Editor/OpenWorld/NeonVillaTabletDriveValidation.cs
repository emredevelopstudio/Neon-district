#if UNITY_EDITOR
using System;using System.Collections;using System.Collections.Generic;using UnityEditor;using UnityEditor.SceneManagement;using UnityEngine;
[InitializeOnLoad] public static class NeonVillaTabletDriveValidation
{
 private const string Flag="NeonVillaTabletDriveValidation.Running";
 static NeonVillaTabletDriveValidation(){EditorApplication.playModeStateChanged+=Changed;}
 public static void Run(){NeonPhase5AIsolatedPrefs.Begin(Flag);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
 static void Changed(PlayModeStateChange state){if(!SessionState.GetBool(Flag,false))return;if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP tablet drive validation").AddComponent<NeonVillaTabletDriveValidationRunner>();else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);}
 public static void Finish(bool passed){Time.timeScale=1f;NeonPhase5AIsolatedPrefs.Complete(Flag,passed);}
}
public sealed class NeonVillaTabletDriveValidationRunner:MonoBehaviour
{
 IEnumerator Start(){var run=CheckAll();while(true){bool more=false;Exception error=null;try{more=run.MoveNext();}catch(Exception e){error=e;}if(error!=null){Debug.LogError("VILLA TABLET DRIVE FAIL: "+error);NeonVillaTabletDriveValidation.Finish(false);yield break;}if(!more)yield break;yield return run.Current;}}
 static void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);}
 IEnumerator CheckAll()
 {
  for(int i=0;i<8;i++)yield return null;Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"preference isolation missing");
  var car=FindFirstObjectByType<PrototypeCarController>();var transition=car!=null?car.GetComponent<VillaGarageTransition>():null;var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
  var selection=car!=null?car.GetComponent<VillaVehicleSelection>():null;var tablet=car!=null?car.GetComponent<NeonVillaTablet>():null;var collection=FindFirstObjectByType<GarageVehicleCollection>();var body=car!=null?car.GetComponent<Rigidbody>():null;
  Check(car!=null&&transition!=null&&walker!=null&&selection!=null&&tablet!=null&&collection!=null&&body!=null,"missing components");
  var ids=new List<string>(collection.OwnedVehicleIds);Check(ids.Count>=7,"isolated owned collection missing vehicles");
  Check(transition.EnterVilla(),"initial house entry failed");yield return null;yield return new WaitForFixedUpdate();
  Vector3 tabletSpot=VillaInteriorEnvironment.LocalToWorld(new Vector3(2.5f,VillaInteriorEnvironment.HouseElevation+.1f,30.25f));
  Check(walker.TryTransferFoot(tabletSpot,VillaInteriorEnvironment.WorldRotation)&&tablet.TryOpen(),"could not open tablet");
  string initial=selection.ActiveVehicleId;string alternate=null;foreach(string id in ids)if(id!=initial&&selection.CanSelectFromTablet(id)){alternate=id;break;}
  Check(alternate!=null,"no alternative owned model");
  Check(!tablet.SelectVehicle("not_owned")&&selection.ActiveVehicleId==initial&&tablet.PendingVehicleId==null,"unowned model accepted");
  Check(tablet.SelectVehicle(alternate)&&tablet.IsConfirming(alternate)&&selection.ActiveVehicleId==initial,"row changed car before confirmation");
  tablet.CancelSelection();Check(tablet.IsOpen&&tablet.PendingVehicleId==null&&selection.ActiveVehicleId==initial,"cancel changed car");
  Check(tablet.SelectVehicle(alternate),"could not reselect");
  var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);obstacle.name="TEMP blocked street";obstacle.transform.position=new Vector3(-8.3f,1.55f,2f);obstacle.transform.localScale=new Vector3(1f,1f,1f);Physics.SyncTransforms();
  Check(!tablet.ConfirmSelection()&&selection.ActiveVehicleId==initial&&walker.IsOnFoot&&tablet.IsConfirming(alternate)&&!transition.IsDirectDrivePending,"blocked exit changed car or departed");
  Destroy(obstacle);yield return null;tablet.CancelSelection();tablet.Close();
  int driven=0;
  foreach(string id in ids)
  {
   if(!transition.InVilla){float wait=Time.realtimeSinceStartup+5f;while(!transition.EnterVilla()&&Time.realtimeSinceStartup<wait)yield return null;Check(transition.InVilla,"could not reenter before "+id);yield return null;yield return new WaitForFixedUpdate();}
   if(!selection.CanSelectFromTablet(id))continue;
   bool atTablet=Vector3.Distance(walker.PlayerTransform.position,tabletSpot)<.25f;
   Check((atTablet || walker.TryTransferFoot(tabletSpot,VillaInteriorEnvironment.WorldRotation))&&tablet.TryOpen(),"tablet unavailable for "+id);
   string before=selection.ActiveVehicleId;
   Check(tablet.SelectVehicle(id)&&tablet.IsConfirming(id)&&selection.ActiveVehicleId==before,"preview changed vehicle "+id);
   Check(tablet.ConfirmSelection()&&transition.IsDirectDrivePending&&!walker.IsOnFoot&&!tablet.IsOpen&&selection.ActiveVehicleId==id,"confirmed drive failed for "+id);
   float deadline=Time.realtimeSinceStartup+14f;while(transition.IsDirectDrivePending&&Time.realtimeSinceStartup<deadline)yield return null;
   Check(!transition.InVilla&&!walker.IsOnFoot&&selection.ActiveVehicleId==id&&Vector3.Distance(body.position,new Vector3(-8.3f,.8f,2f))<2f,"wrong street exit for "+id+" at "+body.position);
   driven++;yield return new WaitForSeconds(.35f);
  }
  Check(driven>=7,"too few owned models tested: "+driven);
  Debug.Log("VILLA TABLET DRIVE PASS: "+driven+" owned cars, selection preview, cancel, blocked exit, confirmation and exact-model road departure. Isolated simulated API/physics; no physical mouse or user save.");NeonVillaTabletDriveValidation.Finish(true);
 }
}
#endif
