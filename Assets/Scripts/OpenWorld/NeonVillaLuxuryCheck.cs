using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit diagnostic only. Scene cameras are used for visual records; foot
// transfer and interaction APIs are simulated and are labelled as such.
public sealed class NeonVillaLuxuryCheck : MonoBehaviour
{
    public static Action<bool> EditorCompletion;
    private string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Application.isEditor || SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" || Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-villa-luxury-check")<0)return;
        new GameObject("Villa luxury Windows acceptance").AddComponent<NeonVillaLuxuryCheck>();
    }
    private IEnumerator Start()
    {
        var stack=new System.Collections.Generic.Stack<IEnumerator>();stack.Push(Run());while(stack.Count>0)
        {
            var run=stack.Peek();bool more=false;Exception error=null;try{more=run.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("VILLA LUXURY FAIL: "+error);Finish(false);yield break;}
            if(!more){stack.Pop();continue;}
            if(run.Current is IEnumerator nested)stack.Push(nested);else yield return run.Current;
        }
    }
    private static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    private void Finish(bool ok){if(Application.isEditor)EditorCompletion?.Invoke(ok);else Application.Quit(ok?0:1);}
    private IEnumerator Run()
    {
        for(int i=0;i<12;i++)yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"save isolation is required");
        output=Path.GetFullPath("Projektmaterial/VillaLuxury-Abnahme");
        var args=Environment.GetCommandLineArgs();int arg=Array.IndexOf(args,"-neon-villa-luxury-output");if(arg>=0 && arg+1<args.Length)output=Path.GetFullPath(args[arg+1]);Directory.CreateDirectory(output);
        Screen.SetResolution(1280,720,false);yield return null;
        var car=FindFirstObjectByType<PrototypeCarController>();var transition=car!=null?car.GetComponent<VillaGarageTransition>():null;
        var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;var body=car!=null?car.GetComponent<Rigidbody>():null;
        Check(car!=null && transition!=null && walker!=null && body!=null,"garage controllers missing");
        var overlays=FindObjectsByType<NeonVillaLuxuryFinish>(FindObjectsSortMode.None);Check(overlays.Length==2,"two authored overlays missing");
        var boards=FindObjectsByType<NeonLeaderboardTablet>(FindObjectsSortMode.None);Check(boards.Length==4,"expected a living and garage terminal in each villa");
        Check(Resources.Load<GameObject>("VillaLuxury/mid_century_lounge_chair/mid_century_lounge_chair_2k")!=null,"licensed model not in player");
        var original=NeonRaceLeaderboard.Capture();
        var test=new NeonRaceLeaderboard.State{driver="QA Fahrer A"};
        Check(NeonRaceLeaderboard.AddResult(test,"ring.lap","bmw",123.456),"first valid time refused");
        Check(!NeonRaceLeaderboard.AddResult(test,"ring.lap","bmw",150),"slower time replaced best");
        Check(NeonRaceLeaderboard.AddResult(test,"ring.lap","bugatti_chiron",119.999),"faster time refused");
        test.driver="QA Fahrer B";Check(NeonRaceLeaderboard.AddResult(test,"ring.lap","lamborghini_svj",121),"second driver refused");
        Check(NeonRaceLeaderboard.AddResult(test,"ridge.race.3","bmw",375.123),"different race mode refused");
        Check(!NeonRaceLeaderboard.AddResult(test,"ring.lap","gtr",110) && !NeonRaceLeaderboard.AddResult(test,"fake","bmw",90) && !NeonRaceLeaderboard.AddResult(test,"ring.lap","bmw",double.NaN),"invalid result accepted");
        Check(NeonRaceLeaderboard.Validate(test),"valid state rejected");
        NeonRaceLeaderboard.Restore(JsonUtility.FromJson<NeonRaceLeaderboard.State>(JsonUtility.ToJson(test)));
        var ranked=NeonRaceLeaderboard.Rows("ring.lap");Check(ranked.Exists(x=>x.driver=="QA Fahrer A" && x.milliseconds==119999) && ranked.Exists(x=>x.driver=="QA Fahrer B" && x.milliseconds==121000),"named times lost");
        for(int i=1;i<ranked.Count;i++)Check(ranked[i-1].milliseconds<=ranked[i].milliseconds,"ranking order incorrect");
        Check(NeonRaceLeaderboard.Time(375123)=="06:15.123","minutes formatting incorrect");
        Check(!NeonRaceLeaderboard.Record("ring.lap","bmw",30),"diagnostic wrote a race result");
        Check(transition.EnterVilla(),"first villa entry failed");yield return null;yield return new WaitForFixedUpdate();
        // Exercise the actual central snapshot serializer and validator in
        // memory. No user file or preferences are written.
        var save=NeonSaveSystem.Instance;var capture=typeof(NeonSaveSystem).GetMethod("Capture",BindingFlags.NonPublic|BindingFlags.Instance);var validate=typeof(NeonSaveSystem).GetMethod("Validate",BindingFlags.NonPublic|BindingFlags.Static);
        var snapshot=capture.Invoke(save,null);var copy=JsonUtility.FromJson(JsonUtility.ToJson(snapshot),snapshot.GetType());
        Check((bool)validate.Invoke(null,new[]{copy}),"central snapshot with named leaderboard failed roundtrip");
        var field=snapshot.GetType().GetField("leaderboard");var copiedState=(NeonRaceLeaderboard.State)field.GetValue(copy);Check(copiedState.results.Count==3,"central snapshot lost results");
        string diagnosticSave=Path.Combine(output,"diagnostic-leaderboard.json");
        var write=typeof(NeonSaveSystem).GetMethod("WriteVerified",BindingFlags.NonPublic|BindingFlags.Static);
        var read=typeof(NeonSaveSystem).GetMethod("TryRead",BindingFlags.NonPublic|BindingFlags.Static);
        write.Invoke(null,new object[]{diagnosticSave,diagnosticSave+".bak",JsonUtility.ToJson(copy)});
        object[] readArguments={diagnosticSave,null};Check((bool)read.Invoke(null,readArguments),"central file checksum/read failed");
        Check(((NeonRaceLeaderboard.State)field.GetValue(readArguments[1])).results.Count==3,"central file lost leaderboard");
        copiedState.results[0].milliseconds=-1;Check(!(bool)validate.Invoke(null,new[]{copy}),"central save accepted invalid leaderboard");
        field.SetValue(copy,null);snapshot.GetType().GetField("version").SetValue(copy,3);Check((bool)validate.Invoke(null,new[]{copy}),"old v3 save compatibility failed");
        NeonRaceLeaderboard.Restore(original); // never show QA times as real players
        Check(!save.TrySave(out _),"diagnostic storage was not suppressed");
        var camera=Camera.main;Check(camera!=null,"camera unavailable");
        // First-villa terminals, reached with the real CharacterController.
        foreach(var board in boards)if(!board.GetComponentInParent<NeonVillaLuxuryFinish>().meditation)
        {
            yield return TestBoard(board,walker,camera,board.transform.localPosition.y>5?"01-Wohnraum-Bestenliste":"02-Garage-Bestenliste");
        }
        yield return Views(camera,false);
        // Normal API leaves the villa and reuses the existing chassis.
        var enter=typeof(GarageFirstPerson).GetMethod("EnterCar",BindingFlags.NonPublic|BindingFlags.Instance);enter.Invoke(walker,null);
        Check(transition.LeaveVilla(),"first-villa departure failed");
        yield return new WaitForSeconds(.4f);
        Check(transition.EnterMeditation(),"second-villa entry failed");yield return null;yield return new WaitForFixedUpdate();
        foreach(var board in boards)if(board.GetComponentInParent<NeonVillaLuxuryFinish>().meditation)
            yield return TestBoard(board,walker,camera,board.transform.localPosition.y>5?"05-Meditation-Wohnraum-Bestenliste":"06-Meditation-Garage-Bestenliste");
        yield return Views(camera,true);
        // Full directed centerline lap, reverse crossing and a missing gate.
        var gates=NeonSuzukaLapTimer.Gates();var timer=new NeonRingTiming(gates);Vector3 prev=NeonSuzukaCircuit.Point(-2);double time=0;
        for(float s=2;s<=NeonSuzukaCircuit.Length+3;s+=2){var p=NeonSuzukaCircuit.Point(s);timer.Advance(prev,p,time,time+.1);prev=p;time+=.1;}
        Check(timer.LapsCompleted==1,"Suzuka centerline simulation did not complete exactly one valid lap");
        timer.Reset();timer.Advance(gates[0].Position+gates[0].Forward,gates[0].Position-gates[0].Forward,0,1);Check(!timer.Started && timer.LapsCompleted==0,"reverse crossing awarded a lap");
        timer.Advance(gates[0].Position-gates[0].Forward,gates[0].Position+gates[0].Forward,1,2);timer.Advance(gates[2].Position-gates[2].Forward,gates[2].Position+gates[2].Forward,2,3);Check(!timer.LapValid && timer.LapsCompleted==0,"shortcut was accepted");
        Debug.Log("VILLA LUXURY PASS: two editable villas; four reachable look-gated boards; named per-course ranking, faster/slower times, modes, central v4 snapshot roundtrip, old v3 compatibility, invalid-state rejection, diagnostic no-write, full Suzuka checkpoint lap/reverse/shortcut. API and CharacterController setup simulated; real production-scene captures, no physical mouse, manual driving or hearing test. Captures: "+output);Finish(true);
    }
    private IEnumerator TestBoard(NeonLeaderboardTablet board,GarageFirstPerson walker,Camera camera,string filename)
    {
        Vector3 spot=board.transform.position-board.transform.forward*1.6f;spot.y=board.transform.position.y-1.45f;
        // CheckCapsule includes the current CharacterController. Avoid asking
        // the transfer helper for a pose overlapping its own starting capsule.
        if(walker.PlayerTransform!=null && Vector3.Distance(walker.PlayerTransform.position,spot)<.7f)
        {spot=board.transform.position-board.transform.forward;spot.y=board.transform.position.y-1.45f;}
        Check(walker.TryTransferFoot(spot,Quaternion.LookRotation(board.transform.forward,Vector3.up)),"board approach blocked: "+filename);
        camera.transform.LookAt(board.transform.position);Check(board.CanUse() && board.TryOpen() && walker.VehicleMenuOpen,"terminal interaction failed: "+filename);
        yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,filename+".png"));yield return new WaitForSecondsRealtime(.3f);board.Close();Check(!walker.VehicleMenuOpen,"terminal did not release input");
    }
    private IEnumerator Views(Camera main,bool second)
    {
        var photo=new GameObject("TEMP production scene capture").AddComponent<Camera>();photo.CopyFrom(main);photo.tag="Untagged";main.enabled=false;photo.enabled=true;
        float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
        Vector3[] from={new Vector3(8,2.4f,-10),new Vector3(6,h+1.7f,18),new Vector3(28,10,-30)};
        Vector3[] to={new Vector3(-2,1.3f,4),new Vector3(-5,h+1.2f,28),new Vector3(0,5,3)};
        string[] names={"Garage","Wohnraum","Aussen"};
        for(int i=0;i<from.Length;i++)
        {
            Vector3 p=second?NeonMeditationVilla.Point(from[i]):VillaInteriorEnvironment.LocalToWorld(from[i]);Vector3 target=second?NeonMeditationVilla.Point(to[i]):VillaInteriorEnvironment.LocalToWorld(to[i]);photo.transform.SetPositionAndRotation(p,Quaternion.LookRotation(target-p));
            yield return new WaitForSecondsRealtime(2);double milliseconds=0;
            for(int frame=0;frame<60;frame++){yield return null;milliseconds+=Time.unscaledDeltaTime*1000;}
            Debug.Log("VILLA VIEW METRIC "+(second?"Meditation-":"SaCala-")+names[i]+" meanFrameMs="+(milliseconds/60).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" GPU="+SystemInfo.graphicsDeviceName+" quality="+QualitySettings.GetQualityLevel()+" resolution="+Screen.width+"x"+Screen.height);
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,(second?"Meditation-":"SaCala-")+names[i]+".png"));yield return new WaitForSecondsRealtime(.3f);
        }
        photo.enabled=false;main.enabled=true;Destroy(photo.gameObject);
    }
}
