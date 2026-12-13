using System;using System.Collections;using UnityEngine;using UnityEngine.SceneManagement;
// Opt-in Windows-only integration check. Normal play never instantiates it and
// diagnostic mode is guarded by the central save system.
public sealed class NeonFirstVillaStairWindowsCheck:MonoBehaviour
{
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
 static void Install(){if(Application.isEditor||SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-first-stair-check")<0)return;new GameObject("First villa stair Windows diagnostic").AddComponent<NeonFirstVillaStairWindowsCheck>();}
 IEnumerator Start(){var test=Run();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}if(error!=null){Debug.LogError("FIRST VILLA WINDOWS FAIL: "+error);Application.Quit(1);yield break;}if(!more)yield break;yield return test.Current;}}
 static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
 IEnumerator Run()
 {
  for(int i=0;i<8;i++)yield return null;Check(NeonSaveSystem.IsDiagnosticRun,"save isolation unavailable");
  var car=FindFirstObjectByType<PrototypeCarController>();var t=car!=null?car.GetComponent<VillaGarageTransition>():null;var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
  Check(t!=null&&walker!=null&&t.EnterVillaForHouseStart(),"villa entry failed");yield return null;yield return new WaitForFixedUpdate();
  var env=FindFirstObjectByType<VillaInteriorEnvironment>();var stairs=env!=null?env.transform.Find("First villa staircase (authored)"):null;var details=env!=null?env.transform.Find("First villa authored living details"):null;
  Check(stairs!=null&&details!=null&&stairs.Find("Lower step 1")!=null&&stairs.Find("Lower step 1").localPosition.z>17.72f,"authored models or offset missing");
  var cc=walker.PlayerTransform.GetComponent<CharacterController>();Check(cc!=null,"walking controller missing");
  for(int i=0;i<39;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,-.08f)+Vector3.down*.04f);if(i%13==0)yield return null;}
  for(int i=0;i<99;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(.08f,0,0)+Vector3.down*.04f);if(i%11==0)yield return null;}
  Vector3 p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.x>7.65f&&p.z<17.3f&&p.y>7f,"house to stair blocked at "+p);
  for(int i=0;i<94;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,.08f)+Vector3.down*.09f);if(i%15==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z>23.8f&&p.y>3.3f&&p.y<4.2f,"upper descent blocked at "+p);
  for(int i=0;i<39;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(-.08f,0,0)+Vector3.down*.04f);if(i%13==0)yield return null;}
  for(int i=0;i<90;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,-.08f)+Vector3.down*.09f);if(i%15==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z<17.8f&&p.y<.6f,"lower descent blocked at "+p);
  for(int i=0;i<90;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,.08f)+Vector3.down*.04f);if(i%15==0)yield return null;}
  for(int i=0;i<39;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(.08f,0,0)+Vector3.down*.04f);if(i%13==0)yield return null;}
  for(int i=0;i<95;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,-.08f)+Vector3.down*.04f);if(i%15==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z<17.8f&&p.y>7f,"ascent blocked at "+p);
  Check(t.TryCaptureInteriorState(out var state)&&state.onFoot,"villa state unavailable");state.playerPosition=VillaInteriorEnvironment.LocalToWorld(new Vector3(4.8f,1.7f,18.5f));state.playerYaw=VillaInteriorEnvironment.WorldRotation.eulerAngles.y;Check(t.TryRestoreInteriorState(state),"old stair save failed");
  Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(-8f,.10f,12.5f)),VillaInteriorEnvironment.WorldRotation),"garage doorway approach blocked");
  var door=env.GetComponent<NeonVillaDoor>();Check(door!=null,"door missing");float limit=Time.realtimeSinceStartup+5f;while(!door.FullyOpen&&Time.realtimeSinceStartup<limit)yield return null;Check(door.FullyOpen,"automatic door blocked");
  for(int i=0;i<42;i++){cc.Move(VillaInteriorEnvironment.WorldRotation*new Vector3(0,0,.08f)+Vector3.down*.04f);if(i%7==0)yield return null;}
  p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);Check(p.z>15.4f,"garage doorway crossing blocked at "+p);
  Debug.Log("FIRST VILLA WINDOWS PASS: authored models, simulated walk up/down, automatic garage passage and old stair save. No real saves or manual input.");Application.Quit(0);
 }
}
