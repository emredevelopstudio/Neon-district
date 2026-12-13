#if UNITY_EDITOR
using System;using System.Collections;using UnityEditor;using UnityEditor.SceneManagement;using UnityEngine;
[InitializeOnLoad] public static class NeonFirstVillaStairValidation
{
 private const string Flag="NeonFirstVillaStairValidation.Running";
 static NeonFirstVillaStairValidation(){EditorApplication.playModeStateChanged+=Changed;}
 public static void Run(){NeonPhase5AIsolatedPrefs.Begin(Flag);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
 static void Changed(PlayModeStateChange s){if(!SessionState.GetBool(Flag,false))return;if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP first villa stair validation").AddComponent<NeonFirstVillaStairValidationRunner>();else if(s==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);}
 public static void Finish(bool pass){NeonPhase5AIsolatedPrefs.Complete(Flag,pass);}
}
public class NeonFirstVillaStairValidationRunner:MonoBehaviour
{
 private IEnumerator Start(){var run=Run();while(true){bool more=false;Exception fail=null;try{more=run.MoveNext();}catch(Exception e){fail=e;}if(fail!=null){Debug.LogError("FIRST VILLA STAIR FAIL: "+fail);NeonFirstVillaStairValidation.Finish(false);yield break;}if(!more)yield break;yield return run.Current;}}
 static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
 private IEnumerator Run()
 {
  for(int i=0;i<6;i++)yield return null;var car=FindFirstObjectByType<PrototypeCarController>();var transition=car!=null?car.GetComponent<VillaGarageTransition>():null;var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
  Check(transition!=null&&walker!=null&&transition.EnterVilla(),"first villa entry failed");yield return null;yield return new WaitForFixedUpdate();
  var env=FindFirstObjectByType<VillaInteriorEnvironment>();var authored=env!=null?env.transform.Find("First villa staircase (authored)"):null;
  Check(authored!=null&&Resources.Load<GameObject>("VillaFirstStair/Staircase")!=null,"editable staircase prefab missing");
  var first=authored.Find("Lower step 1");Check(first!=null&&first.localPosition.z>17.72f,"stair too close to garage wall");
  Vector3 original=first.localPosition;first.localPosition+=Vector3.right*.15f;yield return null;Check(Mathf.Abs(first.localPosition.x-original.x-.15f)<.01f,"authored edit overwritten");first.localPosition=original;
  var cc=walker.PlayerTransform.GetComponent<CharacterController>();Check(cc!=null,"character controller missing");
  // Walk from the actual house spawn to the relocated upper landing.
  for(int i=0;i<39;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,-.08f)+Vector3.down*.04f);if(i%13==0)yield return null;}
  for(int i=0;i<99;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(.08f,0,0)+Vector3.down*.04f);if(i%11==0)yield return null;}
  Vector3 fromHouse=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(fromHouse.x>7.65f&&fromHouse.z<17.3f&&fromHouse.y>7f,"house-to-stair approach blocked at "+fromHouse);
  // Physically walk down the upper flight, across the half-turn landing,
  // down the lower flight and into the unobstructed lobby.
  for(int i=0;i<94;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,.08f)+Vector3.down*.09f);if(i%15==0)yield return null;}
  Vector3 p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z>23.8f&&p.y>3.3f&&p.y<4.2f,"upper descent blocked at "+p);
  for(int i=0;i<39;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(-.08f,0,0)+Vector3.down*.04f);if(i%13==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.x<5.1f&&p.y>3.3f&&p.y<4.2f,"half-turn blocked at "+p);
  for(int i=0;i<90;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,-.08f)+Vector3.down*.09f);if(i%15==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z<17.8f&&p.y<.6f,"lower descent blocked at "+p);
  // Walk the same stairs up, including the turn and the upper exit.
  for(int i=0;i<90;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,.08f)+Vector3.down*.04f);if(i%15==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z>23.75f&&p.y>3.2f,"lower ascent blocked at "+p);
  for(int i=0;i<39;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(.08f,0,0)+Vector3.down*.04f);if(i%13==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.x>7.65f&&p.y>3.2f,"return turn blocked at "+p);
  for(int i=0;i<95;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,-.08f)+Vector3.down*.04f);if(i%15==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z<17.8f&&p.y>7f,"upper ascent blocked at "+p);
  for(int i=0;i<60;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,-.08f)+Vector3.down*.04f);if(i%15==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z<13.2f&&p.y>7f,"upper connector to roof bridge blocked at "+p);
  for(int i=0;i<56;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(-.08f,0,0)+Vector3.down*.04f);if(i%14==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.x<3.7f&&p.y>7f,"cross-deck to roof bridge blocked at "+p);
  // Old stair saves fall back to a supported safe house position.
  Check(transition.TryCaptureInteriorState(out var saved)&&saved.onFoot,"interior save unavailable");
  saved.playerPosition=VillaInteriorEnvironment.LocalToWorld(new Vector3(4.8f,1.7f,18.5f));saved.playerYaw=VillaInteriorEnvironment.WorldRotation.eulerAngles.y;
  Check(transition.TryRestoreInteriorState(saved),"legacy stair save could not recover");
  Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(-8f,.10f,12.5f)),VillaInteriorEnvironment.WorldRotation),"garage passage approach blocked");
  var door=env.GetComponent<NeonVillaDoor>();Check(door!=null,"automatic garage passage missing");
  float until=Time.realtimeSinceStartup+5f;while(!door.FullyOpen&&Time.realtimeSinceStartup<until)yield return null;
  Check(door.FullyOpen,"garage passage failed to open automatically");
  for(int i=0;i<42;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,.08f)+Vector3.down*.04f);if(i%7==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z>15.4f,"garage doorway walk blocked at "+p);
  Debug.Log("FIRST VILLA STAIR PASS: editable offset stairs, full up/down walk, automatic door crossing, roof bridge and legacy stair save. Isolated simulated input; not manual gameplay.");NeonFirstVillaStairValidation.Finish(true);
 }
}
#endif
