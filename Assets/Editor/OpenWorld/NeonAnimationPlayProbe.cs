using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using Phase = NeonPrologueData.Phase;

[InitializeOnLoad]
public static class NeonAnimationPlayProbe
{
    const string Key = "Neon.AnimationPlayProbe";
    static NeonAnimationPlayProbe()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
                new GameObject("Animation play probe").AddComponent<NeonAnimationPlayProbeRunner>();
        };
    }
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest) throw new InvalidOperationException("Isolated graphics batch required");
        NeonCharacterPipelineChecks.Run();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        SessionState.SetBool(Key, true);
        EditorApplication.isPlaying = true;
    }
    internal static void Finish(int exit)
    {
        SessionState.SetBool(Key, false);
        EditorApplication.Exit(exit);
    }
}

[DefaultExecutionOrder(900)]
internal sealed class NeonAnimationPlayProbeRunner : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    Camera camera;
    RenderTexture output;
    Texture2D pixels;
    string root, folder;
    StreamWriter measurements;
    int index;
    bool recording;
    Action sample;
    IEnumerator Start()
    {
        Application.targetFrameRate = 120;
        Time.captureFramerate = 60;
        string[] args = Environment.GetCommandLineArgs();
        int arg = Array.IndexOf(args, "-neon-animation-output");
        root = arg >= 0 && arg + 1 < args.Length ? Path.GetFullPath(args[arg + 1]) :
            Path.Combine(Path.GetTempPath(), "NeonAnimationPlay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Debug.Log("Character Play Mode recordings: " + root);
        output = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
        pixels = new Texture2D(960, 540, TextureFormat.RGB24, false);
        camera = new GameObject("Play mode camera").AddComponent<Camera>();
        camera.tag = "MainCamera"; camera.targetTexture = output; camera.fieldOfView = 51;
        camera.gameObject.AddComponent<PrototypeFollowCamera>().enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.20f, .26f, .31f);
        var light = new GameObject("Play mode daylight").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 2f; light.transform.rotation = Quaternion.Euler(45, 155, 0);
        UnityEngine.RenderSettings.ambientMode = AmbientMode.Flat;
        UnityEngine.RenderSettings.ambientLight = new Color(.49f, .49f, .49f);
        var suite = Instantiate(Resources.Load<GameObject>("VillaPrivateSuite/FirstPrivateSuite"), new GameObject("Villa parent").transform);
        var mirror = suite.GetComponentInChildren<NeonSuiteMirror>(true);
        var feet = mirror.transform.position - mirror.transform.forward * 2.2f - Vector3.up * 1.42f;
        var floor = Floor("Garage floor", feet, 12);
        var car = new GameObject("QA seated player car").AddComponent<PrototypeCarController>();
        car.transform.position = feet + Vector3.up * .8f;
        car.GetComponent<Rigidbody>().useGravity = false;
        var walker = car.gameObject.AddComponent<GarageFirstPerson>();
        yield return null;
        Need(walker.StartInsideVilla(feet, Quaternion.LookRotation(mirror.transform.forward)), "production walker could stand in the mirror room");
        Set(walker, "view", null);
        camera.fieldOfView = 54;
        camera.transform.localRotation = Quaternion.Euler(6, 0, 0);
        var avatar = walker.PlayerTransform.GetComponentInChildren<NeonCharacterPresence>();
        Need(avatar != null, "production player avatar is loaded");
        var pelvis = avatar.Bone("pelvis"); var shoulder = avatar.Bone("upperarm_r"); var hand = avatar.Bone("hand_r");
        Need(pelvis != null && shoulder != null && hand != null, "production player rig is bound");
        Open("mirror", "time,x,y,z,hip_y,shoulder_x,shoulder_y,shoulder_z,hand_x,hand_y,hand_z");
        sample = () => Measure(walker.PlayerTransform.position, pelvis.position.y, shoulder.localEulerAngles, hand.position);
        float began = Time.time;
        while (Time.time - began < 4.5f)
        {
            float t = Time.time - began;
            float sideways = t >= .55f && t < .91f ? -.75f : t >= 1.18f && t < 1.76f ? .75f : t >= 1.76f && t < 2f ? -.75f : 0;
            float forward = t >= 2.24f && t < 2.45f ? 1 : t >= 2.62f && t < 2.82f ? -1 : t >= 3.03f && t < 3.38f ? 1 : 0;
            walker.MoveOnFoot(sideways, forward, t >= 3.03f && t < 3.38f);
            yield return null;
        }
        Need(mirror.GetComponent<Renderer>().sharedMaterial.GetTexture("_Reflection") is RenderTexture reflected && reflected.IsCreated(), "live mirror rendered a reflection texture in Play Mode");
        Close();
        Set(walker, "view", camera);
        walker.SeatForPrologue();
        camera.GetComponent<PrototypeFollowCamera>().enabled = false;
        Destroy(suite.transform.parent.gameObject); Destroy(floor); yield return null;

        var book = NeonPrologueData.Current;
        var bake = Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        var route = NeonPrologueRace.Plan(book.race, new NeonGpsRoute(NeonEuropeanRoadNetwork.RestoreExactBake(bake)));
        Need(route != null, "production prologue race plan restored");
        var rendezvous = book.race.Meeting.position;
        Floor("Meeting road footing", new Vector3(rendezvous.x, book.race.meeting.y, rendezvous.z), 28);
        var heading = route.RivalHeading;
        Vector3 origin = route.RivalPosition;
        camera.transform.position = origin + heading * new Vector3(6.4f, 2.05f, 4.1f);
        camera.transform.rotation = Quaternion.LookRotation(origin + heading * new Vector3(1.7f, .96f, .2f) - camera.transform.position);
        camera.fieldOfView = 44;
        var save = new GameObject("Isolated QA session").AddComponent<NeonSaveSystem>(); save.BeginSession();
        var flow = car.gameObject.AddComponent<NeonPrologue>();
        var body = car.GetComponent<Rigidbody>();
        body.position = rendezvous + heading * Vector3.right * 2.2f;
        Set(flow, "car", car); Set(flow, "walker", walker); Set(flow, "body", body); Set(flow, "race", route);
        NeonMissionJournal.Current.prologue = Phase.Meeting;
        Set(flow, "captionUntil", float.PositiveInfinity);
        float deadline = Time.realtimeSinceStartup + 30;
        while (!(bool)Call(flow, "StageMartin", true, true))
        { Need(Time.realtimeSinceStartup < deadline, "Martin loaded"); yield return null; }
        var martin = (NeonStoryMotorist)Get(flow, "martin");
        var martinAvatar = martin.Person.GetComponent<NeonCharacterPresence>();
        var hip = martinAvatar.Bone("pelvis"); var head = martinAvatar.Head; var r = martinAvatar.Bone("hand_r");
        var initial = martin.Person.position;
        Debug.Log("NEON ANIMATION PLAY Martin pose and Skyline rig ready at " + initial);
        Open("martin", "time,x,y,z,hip_y,head_x,head_y,head_z,hand_x,hand_y,hand_z,racing,countdown,door_angle,seated");
        float largestMovement = 0f, largestDoor = 0f, walkingDistance = 0f;
        bool earlyCountdown = false;
        var previous = martin.Person.position;
        sample = () =>
        {
            var hinge = martin.Car.Find("Boarding driver door");
            float angle = hinge != null ? Quaternion.Angle(hinge.localRotation, Quaternion.identity) : 0f;
            largestDoor = Mathf.Max(largestDoor, angle);
            var current = martin.Person.position;
            if (!(bool)Get(flow,"racing")) largestMovement = Mathf.Max(largestMovement, Vector3.Distance(previous, current));
            previous = current;
            if (martin.Standing) walkingDistance = Mathf.Max(walkingDistance, Vector3.Distance(initial, current));
            var countdown = (float)Get(flow,"countdownUntil");
            earlyCountdown |= countdown > 0 && !martin.Seated;
            Measure(current, hip.position.y, head.position, r.position, (bool)Get(flow,"racing") ? 1 : 0,
                countdown - Time.time, angle, martin.Seated ? 1 : 0);
        };
        yield return new WaitForSeconds(.7f);
        NeonMissionJournal.Current.prologue = Phase.Race;
        Call(flow, "EnterPhase", Phase.Race, false);
        began = Time.time;
        while (Time.time - began < 10.5f && !(bool)Get(flow,"racing")) yield return null;
        Need((bool)Get(flow, "racing"), "production prologue released the race after Martin's entry");
        yield return new WaitForSeconds(.28f);
        Close();
        Need(largestDoor > 55f && walkingDistance > 1.8f && largestMovement < .10f && !earlyCountdown && martin.Seated,
            $"continuous boarding from outside, door={largestDoor:F1}, walk={walkingDistance:F2}, max frame move={largestMovement:F3}, early countdown={earlyCountdown}");
        Debug.Log($"NEON CHARACTER PLAY PASS Application.isPlaying={Application.isPlaying}, door={largestDoor:F1}, walk={walkingDistance:F2}, max frame move={largestMovement:F3}, early countdown={earlyCountdown}");
        NeonAnimationPlayProbe.Finish(0);
    }
    void Open(string name, string heading)
    {
        folder = Path.Combine(root, name); Directory.CreateDirectory(folder);
        measurements = new StreamWriter(Path.Combine(folder, "motion.csv")); measurements.WriteLine(heading);
        index=0; recording=true;
    }
    void Close() { recording=false; sample=null; measurements.Dispose(); measurements=null; }
    void Measure(Vector3 rootPosition, float hip, Vector3 a, Vector3 b, params float[] extra)
    {
        measurements.Write(FormattableString.Invariant($"{Time.time:F4},{rootPosition.x:F5},{rootPosition.y:F5},{rootPosition.z:F5},{hip:F5},{a.x:F5},{a.y:F5},{a.z:F5},{b.x:F5},{b.y:F5},{b.z:F5}"));
        foreach(var n in extra) measurements.Write("," + n.ToString("F5", CultureInfo.InvariantCulture)); measurements.WriteLine();
    }
    void LateUpdate()
    {
        if(!recording) return;
        sample?.Invoke();
        if(Time.frameCount % 3 != 0) return;
        RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = output });
        RenderTexture.active=output;
        pixels.ReadPixels(new Rect(0,0,960,540),0,0); pixels.Apply();
        File.WriteAllBytes(Path.Combine(folder, $"frame-{index++:0000}.jpg"), pixels.EncodeToJPG(87)); RenderTexture.active=null;
    }
    void OnDestroy()
    {
        measurements?.Dispose();
        if (output != null) { output.Release(); Destroy(output); }
        if (pixels != null) Destroy(pixels);
        Time.captureFramerate = 0;
    }
    static GameObject Floor(string name, Vector3 top, float size)
    { var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.position=top-Vector3.up*.15f;g.transform.localScale=new Vector3(size,.3f,size);return g; }
    static void Set(object target,string field,object value)=>target.GetType().GetField(field,Private).SetValue(target,value);
    static object Get(object target,string field)=>target.GetType().GetField(field,Private).GetValue(target);
    static object Call(object target,string method,params object[] args)=>target.GetType().GetMethod(method,Private).Invoke(target,args);
    static void Need(bool value,string line)
    { if(!value){Debug.LogError("Animation Play Mode: " + line);NeonAnimationPlayProbe.Finish(1);throw new InvalidOperationException(line);} }
}
