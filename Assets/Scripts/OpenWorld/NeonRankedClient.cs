using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

// A transport only. The backend independently computes all ranked results.
public sealed class NeonRankedClient : MonoBehaviour
{
    private static NeonRankedClient instance;
    [Serializable] private sealed class Pose { public float x,y,z,yaw; }
    [Serializable] private sealed class Message
    {
        public string action,course,vehicle,mode,id,classKey;
        public int sequence;
        public bool standing;
        public Pose pose;
    }
    [Serializable] private sealed class Reply
    {
        public string id,classKey;
        public int sequence;
        public double penalty;
        public bool finished,authorityAvailable;
        public NeonRaceLeaderboard.Result result;
        public NeonRaceLeaderboard.Result[] rows;
        public string[] classes;
    }
    private NeonFirebaseAuth.Session session;
    private UnityWebRequest raceRequest,boardRequest;
    private string course,vehicle,mode,attempt,requestAction;
    private int sequence;
    private Pose pose;
    private double lastObservation,nextSample,nextBoard;
    private bool cancelPending;
    private bool standing;
    private string boardCourse="suzuka.lap",boardClass="";
    private readonly List<NeonRaceLeaderboard.Result> rows=new List<NeonRaceLeaderboard.Result>();
    private readonly List<string> classes=new List<string>();
    public static string Status { get; private set; } = "Online-Training · Serverphysik-Nachweis erforderlich";
    public static IReadOnlyList<NeonRaceLeaderboard.Result> Rows => instance != null ? instance.rows : Array.Empty<NeonRaceLeaderboard.Result>();
    public static IReadOnlyList<string> Classes => instance != null ? instance.classes : Array.Empty<string>();
    public static string BoardStatus { get; private set; }
    public static bool TrainingOnly { get; private set; } = true;
    internal static bool CompetitiveSession => instance != null && (instance.attempt != null || instance.course != null || instance.raceRequest != null);
    public static bool Loading => instance != null && instance.boardRequest != null;
    internal static void Connect(NeonFirebaseAuth.Session session)
    {
        if(instance==null)instance=new GameObject("Trusted ranked transport").AddComponent<NeonRankedClient>();
        instance.session=session;instance.nextBoard=0;TrainingOnly=true;
    }
    public static void Disconnect()
    {
        if(instance!=null)Destroy(instance.gameObject);
        instance=null;TrainingOnly=true;
    }
    public static void CancelAttempt()
    {
        if(instance==null)return;
        instance.cancelPending=true;instance.attempt=null;instance.course=null;
    }
    public static void SelectBoard(string course,string classKey="")
    {
        if(instance==null)return;
        if(instance.boardCourse!=course || instance.boardClass!=classKey)
        {
            if(instance.boardCourse!=course)instance.classes.Clear();
            if(instance.boardRequest!=null){instance.boardRequest.Abort();instance.boardRequest.Dispose();instance.boardRequest=null;}
            instance.rows.Clear();instance.boardCourse=course;instance.boardClass=classKey;
        }
        instance.nextBoard=0;
    }
    public static void Observe(string course,string vehicle,PrototypeCarController car,Vector3 position,bool started,bool standing=false)
    {
        var self=instance;if(self==null || NeonVillaPresence.Active==null || car==null)return;
        string mode=car.CurrentHandlingMode.ToString();
        if(self.course!=course || self.vehicle!=vehicle || self.mode!=mode)
        {
            if(self.attempt!=null)CancelAttempt();
            self.course=course;self.vehicle=vehicle;self.mode=mode;
        }
        self.pose=new Pose {x=position.x,y=position.y,z=position.z,yaw=car.transform.eulerAngles.y};
        self.standing=standing;
        self.lastObservation=Time.realtimeSinceStartupAsDouble;
    }
    private UnityWebRequest Send(Message message)
    {
        string endpoint=NeonFirebaseAuth.LoadRankedUrl();if(string.IsNullOrEmpty(endpoint))return null;
        var request=UnityWebRequest.Post(endpoint,JsonUtility.ToJson(message),"application/json");
        request.SetRequestHeader("Authorization","Bearer "+session.idToken);request.timeout=12;request.redirectLimit=0;
        request.SendWebRequest();return request;
    }
    private void Update()
    {
        if(session==null)return;
        double now=Time.realtimeSinceStartupAsDouble;
        if(boardRequest!=null && boardRequest.isDone)
        {
            using(var done=boardRequest)
            {
                if(done.result==UnityWebRequest.Result.Success)
                {
                    var reply=JsonUtility.FromJson<Reply>(done.downloadHandler.text);rows.Clear();
                    TrainingOnly=reply==null || !reply.authorityAvailable;
                    classes.Clear();if(reply?.classes!=null)foreach(string value in reply.classes)
                        if(!string.IsNullOrEmpty(value)&&!classes.Contains(value))classes.Add(value);
                    if(!TrainingOnly && reply?.rows!=null) foreach(var row in reply.rows)
                        if(row!=null && row.ServerAuthoritative && row.rawMilliseconds>0 && row.penaltyMilliseconds>=0 &&
                            (long)row.rawMilliseconds+row.penaltyMilliseconds==row.milliseconds) rows.Add(row);
                    BoardStatus=TrainingOnly?"Training · Online-Bestzeiten benötigen einen Serverphysik-Nachweis.":
                        rows.Count==0?"Noch keine serverseitig bestätigte Zeit für diese Auswahl.":"Serverphysik bestätigt · automatische Aktualisierung";
                }
                else BoardStatus="Online-Liste gerade nicht erreichbar.";
            }
            boardRequest=null;nextBoard=now+4;
        }
        if(boardRequest==null && now>=nextBoard)
        { boardRequest=Send(new Message{action="board",course=boardCourse,classKey=boardClass});nextBoard=now+4; }
        if(raceRequest!=null && raceRequest.isDone)
        {
            using(var done=raceRequest)
            {
                if(done.result==UnityWebRequest.Result.Success)
                {
                    var reply=JsonUtility.FromJson<Reply>(done.downloadHandler.text);
                    if(requestAction=="cancel"){attempt=null;Status="Neuer Versuch bereit";}
                    else if(reply!=null && reply.finished && reply.result!=null)
                    { Status=reply.result.ServerAuthoritative?"Online bestätigt: "+NeonRaceLeaderboard.Time(reply.result.milliseconds):
                        "Training: "+NeonRaceLeaderboard.Time(reply.result.milliseconds)+" · kein Online-Bestenlisteneintrag";
                      Debug.Log("RANKED RESULT "+course+" "+reply.result.milliseconds+" authority="+reply.result.ServerAuthoritative);attempt=null;nextBoard=0;nextSample=now+1; }
                    else if(reply!=null){attempt=reply.id;sequence=reply.sequence;Status="Online-Training · Strafen +"+reply.penalty.ToString("F3")+" s";}
                }
                else {attempt=null;Status="Online-Versuch nicht gewertet: "+NeonFirebaseAuth.ReadError(done,NeonFirebaseAuth.Mode.Login);Debug.LogWarning("RANKED VALIDATION: "+Status);nextSample=now+2;}
            }
            raceRequest=null;
        }
        if(raceRequest!=null || now<nextSample)return;
        if(cancelPending || (attempt!=null && now-lastObservation>12))
        {cancelPending=false;requestAction="cancel";raceRequest=Send(new Message{action="cancel"});attempt=null;return;}
        if(pose==null || course==null || now-lastObservation>.4)return;
        if(attempt==null && !NearStart())return;
        requestAction=attempt==null?"begin":"sample";
        raceRequest=Send(new Message{action=requestAction,course=course,vehicle=vehicle,mode=mode,id=attempt,sequence=sequence+1,pose=pose,standing=standing});
        nextSample=now+.10;
    }
    private bool NearStart()
    {
        Vector3 p=new Vector3(pose.x,pose.y,pose.z),start,forward;
        if(course=="suzuka.lap"){start=NeonSuzukaCircuit.Point(0);forward=NeonSuzukaCircuit.Forward(0);}
        else if(course=="ring.lap"){start=NeonRingCircuit.Point(0);forward=NeonRingCircuit.Forward(0);}
        else if(course.StartsWith("ridge.",StringComparison.Ordinal))
        {var ridge=FindAnyObjectByType<NeonRidgeCircuit>();if(ridge==null)return false;start=ridge.Point(0);forward=ridge.Forward(0);}
        else if(course=="trial")
        {var trial=FindAnyObjectByType<PrototypeTimeTrial>();if(trial==null)return false;start=trial.TrialOrigin+trial.TrialForward;forward=trial.TrialForward;}
        else return false;
        float along=Vector3.Dot(p-start,forward);
        return along<-.5f && along>-50f && Vector3.Distance(p,start)<55f;
    }
    private void OnDestroy()
    {
        foreach(var request in new[]{raceRequest,boardRequest})if(request!=null){request.Abort();request.Dispose();}
        if(instance==this)instance=null;
    }
}
