using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

// Explicit acceptance runner. Real engine-driven lap; API-based menu/foot
// navigation is labelled in the report. Production saves are protected.
public sealed class NeonRankedWindowsQa : MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    string output,user,password;
    bool single,training,lapDone,lapPassed;
    string lapError;
    [Serializable] private sealed class Report
    {
        public bool passed,login,lap,boards,singleplayer,saveGuard,localStorage;
        public string username,error,method="Windows production build; automatic engine-driven F82 lap; menu and tablet approach via production APIs. Emulator results are test data, never global records.";
        public int boardsChecked,rows,remotePeers,trainingBoards;
        public bool securedTraining;
    }
    Report report=new Report();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-ranked-qa")<0)return;
        new GameObject("Ranked Windows acceptance").AddComponent<NeonRankedWindowsQa>();
    }
    IEnumerator Start()
    {
        user=Environment.GetEnvironmentVariable("NEON_RANKED_QA_USER")??"";
        password=Environment.GetEnvironmentVariable("NEON_RANKED_QA_PASSWORD")??"";
        output=Environment.GetEnvironmentVariable("NEON_RANKED_QA_OUTPUT")??Path.Combine(Application.persistentDataPath,"Ranked-QA");
        single=Environment.GetEnvironmentVariable("NEON_RANKED_QA_SINGLE")=="1";
        training=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-ranked-training-qa")>=0;
        Directory.CreateDirectory(output);Application.runInBackground=true;
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            var next=stack.Peek();bool more=false;Exception error=null;
            try{more=next.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}
            if(!more){stack.Pop();continue;}
            if(next.Current is IEnumerator nested)stack.Push(nested);else yield return next.Current;
        }
    }
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    IEnumerator Run()
    {
        NeonRaceLeaderboard.State localFixture=null;
        Screen.SetResolution(1280,720,false);yield return null;yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"Production save guard inactive");report.saveGuard=true;
        Check(!training || !single,"Secured-training acceptance requires two separate online test users");
        report.method="Windows production build; engine-driven F82 lap; production start-grid API; menu and tablet approach via APIs; "+(single?"isolated local profile":NeonFirebaseAuth.UsingEmulator?"local emulator":"public Render/Firebase backend");
        var pause=FindAnyObjectByType<NeonPauseMenu>();
        while(pause==null||!pause.MainMenuOpen){pause=FindAnyObjectByType<NeonPauseMenu>();yield return null;}
        if(NeonWorldLoading.ReleaseCount==0)yield return NeonWorldLoading.PrepareForMenu();
        while(NeonWorldLoading.IsLoading)yield return null;
        Check(NeonWorldLoading.Succeeded,"Menu preload failed");
        if(!single)
        {
            typeof(NeonPauseMenu).GetMethod("OpenMultiplayer",Private).Invoke(pause,null);
            Set(pause,"multiplayerName",user);Set(pause,"multiplayerPassword",password);
            yield return Capture("01-Anmeldung");
            typeof(NeonPauseMenu).GetMethod("SubmitMultiplayer",Private).Invoke(pause,null);
            double deadline=Time.realtimeSinceStartupAsDouble+180;
            while((NeonVillaPresence.Active==null||NeonWorldLoading.IsLoading)&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Check(NeonVillaPresence.Active!=null,"Login failed: "+typeof(NeonPauseMenu).GetField("multiplayerMessage",Private).GetValue(pause));
            report.login=true;report.username=user;
        }
        else typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        if(training)yield return TrainingChecks();
        Time.timeScale=1;
        if(!single && float.TryParse(Environment.GetEnvironmentVariable("NEON_RANKED_QA_START_DELAY"),out float delay) && delay>0)
            yield return new WaitForSecondsRealtime(delay);
        if(!single)
        {
            var initialCar=FindAnyObjectByType<PrototypeCarController>();
            var initialWalker=initialCar.GetComponent<GarageFirstPerson>();
            if(initialWalker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(initialWalker,null);
            var initialTransition=initialCar.GetComponent<VillaGarageTransition>();
            if(initialTransition.InVilla){Check(initialTransition.LeaveVilla(),"Online villa departure failed");yield return null;}
        }
        if(!training && Environment.GetEnvironmentVariable("NEON_RANKED_QA_BOARD_ONLY")!="1")
        {
        var driver=new GameObject("F82 real physics acceptance driver").AddComponent<NeonSuzukaLapDrive>();
        driver.ConfigureFleet("bmw_m4_f82",Path.Combine(output,"Physikrunde"),true,false,"Rundenwertung · ",(ok,error)=>{lapDone=true;lapPassed=ok;lapError=error;},ActivateTimeTrial);
        Set(driver,"startStation",NeonSuzukaCircuit.StartGridStation);Set(driver,"targetDistance",NeonSuzukaCircuit.Length+55f);Set(driver,"cornerAcceleration",4.5f);
        while(!lapDone)yield return null;
        Check(lapPassed,"F82 lap failed: "+lapError);report.lap=true;
        }
        var car=FindAnyObjectByType<PrototypeCarController>();
        var body=car.GetComponent<Rigidbody>();body.constraints=RigidbodyConstraints.FreezeAll;
        if(!single && !training)
        {
            NeonRankedClient.SelectBoard("suzuka.lap");
            double deadline=Time.realtimeSinceStartupAsDouble+300;
            while(NeonRankedClient.Rows.Count<2&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            report.rows=NeonRankedClient.Rows.Count;
            Check(report.rows>=2,"Two confirmed client results missing: "+NeonRankedClient.Status+" / "+NeonRankedClient.BoardStatus);
        }
        else if(single)
        {
            if(Environment.GetEnvironmentVariable("NEON_RANKED_QA_BOARD_ONLY")=="1")
            {
                localFixture=ReadSavedLocalProfile();
                NeonRaceLeaderboard.Restore(localFixture);report.singleplayer=true;
                report.method+="; reopened the verified local snapshot of a preceding engine-driven lap";
            }
            else
            {
            var timer=FindAnyObjectByType<NeonSuzukaLapTimer>();
            var timing=(NeonRingTiming)typeof(NeonSuzukaLapTimer).GetField("timing",Private).GetValue(timer);
            Check(timing!=null && timing.LapsCompleted>0,"Physical lap was not accepted by local timing");
            localFixture=new NeonRaceLeaderboard.State{driver="Lokales_Testprofil"};
            Check(NeonRaceLeaderboard.AddScored(localFixture,"suzuka.lap","bmw_m4_f82",timing.LastRawLap,timing.LastPenalty,NeonRaceLeaderboard.CurrentClass(car)),"Local real-lap result was refused");
            NeonRaceLeaderboard.Restore(localFixture);report.singleplayer=true;
            }
        }
        // Release the temporary race-car selection before using an owned garage
        // bay or capturing the ordinary profile's active vehicle and ownership.
        var sessionTimer=FindAnyObjectByType<NeonSuzukaLapTimer>();
        if(!training && sessionTimer!=null && Environment.GetEnvironmentVariable("NEON_RANKED_QA_BOARD_ONLY")!="1")
            Check(sessionTimer.EndDirectSession(),"Race-car selection was not released");
        var walker=car.GetComponent<GarageFirstPerson>();var transition=car.GetComponent<VillaGarageTransition>();
        if(walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        if(transition.InVilla){Check(transition.LeaveVilla(),"Initial villa departure failed");yield return null;}
        Check(transition.EnterVillaForHouseStart(),"First villa entry failed");
        yield return null;yield return new WaitForFixedUpdate();
        if(single)ValidateLocalStorage(localFixture);
        yield return Boards(false,walker);
        typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        Check(transition.LeaveVilla(),"Villa departure failed");
        bool enteredSecond=false;double villaDeadline=Time.realtimeSinceStartupAsDouble+30;
        while(!enteredSecond && Time.realtimeSinceStartupAsDouble<villaDeadline)
        {enteredSecond=transition.EnterMeditation();if(!enteredSecond)yield return null;}
        Check(enteredSecond,"Second villa entry failed");yield return null;yield return new WaitForFixedUpdate();
        yield return Boards(true,walker);
        report.boards=report.boardsChecked==4;Check(report.boards,"Four terminals were not checked");
        Finish(true,null);
    }
    IEnumerator TrainingChecks()
    {
        report.securedTraining=true;
        report.method="Two native Windows clients; production login, multiplayer presence, course filters and four villa leaderboard terminals; "+
            (NeonFirebaseAuth.UsingEmulator?"isolated Firebase emulator":"public Render/Firebase training backend")+"; no competitive simulation producer";
        double deadline=Time.realtimeSinceStartupAsDouble+120;
        string expected=Environment.GetEnvironmentVariable("NEON_RANKED_QA_PEER")??"";
        bool ExpectedPeer()
        {
            if(string.IsNullOrEmpty(expected))return NeonVillaPresence.Active.RemoteCount>=1;
            var room=(Dictionary<string,NeonVillaPresence.Peer>)typeof(NeonVillaPresence).GetField("room",Private).GetValue(NeonVillaPresence.Active);
            foreach(var peer in room.Values)if(peer.name==expected&&peer.uid!=NeonVillaPresence.Active.AccountId)return true;
            return false;
        }
        while(!ExpectedPeer() && Time.realtimeSinceStartupAsDouble<deadline)yield return null;
        report.remotePeers=NeonVillaPresence.Active.RemoteCount;
        Check(ExpectedPeer(),"Second real Windows multiplayer client was not visible in the room");
        foreach(string course in new[]{"ridge.lap","ring.lap","suzuka.lap"})
        {
            NeonRankedClient.SelectBoard(course);
            yield return new WaitForSecondsRealtime(.5f);
            deadline=Time.realtimeSinceStartupAsDouble+30;
            while(NeonRankedClient.Loading && Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Check(!NeonRankedClient.Loading && NeonRankedClient.TrainingOnly && NeonRankedClient.Rows.Count==0 &&
                (NeonRankedClient.BoardStatus??"").StartsWith("Training"),"Training board did not fail closed: "+course+" / "+NeonRankedClient.BoardStatus);
            report.trainingBoards++;
        }
        // Both users remain present long enough to test the bidirectional room.
        yield return new WaitForSecondsRealtime(5);
    }
    IEnumerator ActivateTimeTrial()
    {
        var timer=FindAnyObjectByType<NeonSuzukaLapTimer>();Check(timer!=null,"Suzuka timing missing");
        double deadline=Time.realtimeSinceStartupAsDouble+60;
        bool started=false;
        while(!started && Time.realtimeSinceStartupAsDouble<deadline)
        {started=timer.StartDirect("bmw_m4_f82",true);if(!started)yield return null;}
        Check(started,"Production time-trial start failed");
        while((bool)typeof(NeonSuzukaLapTimer).GetField("directLoading",Private).GetValue(timer))yield return null;
        Check((bool)typeof(NeonSuzukaLapTimer).GetField("timedSelected",Private).GetValue(timer),"Time-trial mode was not selected");
    }
    NeonRaceLeaderboard.State ReadSavedLocalProfile()
    {
        string file=Environment.GetEnvironmentVariable("NEON_RANKED_QA_LOCAL_PROFILE");
        Check(!string.IsNullOrEmpty(file)&&File.Exists(file),"Measured local profile file missing");
        var read=typeof(NeonSaveSystem).GetMethod("TryRead",BindingFlags.Static|BindingFlags.NonPublic);
        object[] args={file,null};Check((bool)read.Invoke(null,args),"Measured profile failed production save validation");
        var state=(NeonRaceLeaderboard.State)args[1].GetType().GetField("leaderboard").GetValue(args[1]);
        Check(state!=null&&state.results.Exists(x=>x.userId==state.profileId&&x.course=="suzuka.lap"&&x.vehicle=="bmw_m4_f82"&&x.rawMilliseconds>0),"No measured F82 result in local profile");
        return state;
    }
    void ValidateLocalStorage(NeonRaceLeaderboard.State own)
    {
        var mixed=JsonUtility.FromJson<NeonRaceLeaderboard.State>(JsonUtility.ToJson(own));
        mixed.results.Add(new NeonRaceLeaderboard.Result{driver="Fremdes_Testprofil",userId="other-profile",course="suzuka.lap",vehicle="bmw_m4_f82",classKey="test",rawMilliseconds=100000,milliseconds=100000});
        NeonRaceLeaderboard.Restore(mixed);
        Check(NeonRaceLeaderboard.Rows("suzuka.lap").TrueForAll(x=>x.driver==own.driver),"Other local profile was displayed");
        NeonRaceLeaderboard.Restore(own);
        var capture=typeof(NeonSaveSystem).GetMethod("Capture",Private);
        var snapshot=capture.Invoke(NeonSaveSystem.Instance,null);
        string file=Path.Combine(output,"Lokales-Profil.json");
        var write=typeof(NeonSaveSystem).GetMethod("WriteVerified",BindingFlags.Static|BindingFlags.NonPublic);
        write.Invoke(null,new object[]{file,file+".bak",JsonUtility.ToJson(snapshot)});
        var read=typeof(NeonSaveSystem).GetMethod("TryRead",BindingFlags.Static|BindingFlags.NonPublic);
        object[] args={file,null};Check((bool)read.Invoke(null,args),"Local profile roundtrip failed");
        var restored=(NeonRaceLeaderboard.State)args[1].GetType().GetField("leaderboard").GetValue(args[1]);
        Check(restored.profileId==own.profileId&&restored.results.Count==own.results.Count&&restored.results[0].milliseconds==own.results[0].milliseconds,"Local best time or identity lost after loading");
        report.localStorage=true;
    }
    IEnumerator Boards(bool second,GarageFirstPerson walker)
    {
        foreach(var tablet in FindObjectsByType<NeonLeaderboardTablet>(FindObjectsSortMode.None))
        {
            if(tablet.GetComponentInParent<NeonVillaLuxuryFinish>().meditation!=second)continue;
            Vector3 spot=tablet.transform.position-tablet.transform.forward*1.6f;spot.y=tablet.transform.position.y-1.45f;
            if(walker.PlayerTransform!=null && Vector3.Distance(walker.PlayerTransform.position,spot)<.7f)
            {spot=tablet.transform.position-tablet.transform.forward;spot.y=tablet.transform.position.y-1.45f;}
            bool approached=false;double approachDeadline=Time.realtimeSinceStartupAsDouble+15;
            while(!approached && Time.realtimeSinceStartupAsDouble<approachDeadline)
            {approached=walker.TryTransferFoot(spot,Quaternion.LookRotation(tablet.transform.forward,Vector3.up));if(!approached)yield return null;}
            Check(approached,"Tablet approach blocked");
            Camera.main.transform.LookAt(tablet.transform.position);
            bool design=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-ranked-ui-qa")>=0;
            if(design){yield return null;yield return Capture((second?"Meditation":"SaCala")+"-Geraet-"+(tablet.transform.localPosition.y>5?"Villa":"Garage"));}
            Check(tablet.TryOpen(),"Tablet did not open");yield return null;yield return null;
            yield return Capture((second?"Meditation":"SaCala")+"-"+(tablet.transform.localPosition.y>5?"Villa":"Garage"));
            if(design && report.boardsChecked==0)
            {
                var presentation=typeof(NeonLeaderboardTablet).GetField("view",Private).GetValue(tablet);
                Set(presentation,"classPopup",true);yield return Capture("Filterauswahl");Set(presentation,"classPopup",false);
                tablet.PickCourse(0);yield return null;
                double filterDeadline=Time.realtimeSinceStartupAsDouble+10;
                while(!single&&NeonRankedClient.Loading&&Time.realtimeSinceStartupAsDouble<filterDeadline)yield return null;
                yield return Capture("Rennmodi");tablet.PickCourse(7);yield return null;
                filterDeadline=Time.realtimeSinceStartupAsDouble+10;
                while(!single&&NeonRankedClient.Rows.Count<2&&Time.realtimeSinceStartupAsDouble<filterDeadline)yield return null;
                Screen.SetResolution(1920,1080,false);yield return null;yield return null;yield return Capture("Bestenliste-1080p");
                Screen.SetResolution(1280,720,false);yield return null;yield return null;
            }
            report.boardsChecked++;tablet.Close();
        }
    }
    static void Set(object target,string field,object value)=>target.GetType().GetField(field,Private).SetValue(target,value);
    IEnumerator Capture(string name)
    {
        yield return new WaitForEndOfFrame();
        var pixels=ScreenCapture.CaptureScreenshotAsTexture();File.WriteAllBytes(Path.Combine(output,name+".png"),pixels.EncodeToPNG());Destroy(pixels);
    }
    void Finish(bool ok,string error)
    {
        report.passed=ok;report.error=error;File.WriteAllText(Path.Combine(output,"Windows-Ergebnis.json"),JsonUtility.ToJson(report,true));
        Debug.Log("RANKED WINDOWS QA "+JsonUtility.ToJson(report));Application.Quit(ok?0:1);
    }
}
