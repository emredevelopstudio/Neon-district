#if UNITY_EDITOR || NEON_WHEEL_VALIDATION || NEON_ROAD_REVIEW_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using NeonDistrict.LivingCity;

// Opt-in presentation regression. Editor: real key binding backend.
// Isolated Windows QA player: controller input fields, explicitly not OS keys.
[DefaultExecutionOrder(20000)]
public sealed class NeonWheelMotionProbe : MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    public const string Product="NeonDistrictWheelValidationMain20261104";
    public const string Folder="Projektmaterial/Radruhe-20261104";
    [Serializable] public class Row
    {
        public string vehicle, handlingMode, issue;
        public int wheels, frames;
        public float maxSpeed, maxRpm, maxSteer, maxPrecessionDeg, maxHubRunoutM, maxPivotLateralM, legacyOffsetM, maxAuthoredCamberDeg;
        public bool passed;
        public int stationaryCalipers;
        public float caliperOrbitM,caliperSpinDeg;
        public float maxSuspensionTravelM, maxVisualTravelErrorM;
    }
    [Serializable] class Report { public string mode; public List<Row> results=new List<Row>(); }
    readonly Report report=new Report();
    PrototypeCarController car;
    Rigidbody body;
    CityNpcMotor npc;
    CityVehiclePresentation trafficView;
    List<NeonWheelVisualPose> poses;
    Vector3[] localAxes,localCentres;
    readonly float[] initialPhysicsHeight = new float[4], initialVisualHeight = new float[4];
    Row row;
    readonly List<Transform> calipers=new List<Transform>();
    readonly List<Vector3> caliperPositions=new List<Vector3>();
    readonly List<Quaternion> caliperRotations=new List<Quaternion>();
    bool C63Only=>Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-wheel-c63-only")>=0;
    bool PlayerFleet=>Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-wheel-fleet")>=0;
    float gas,steer;
    bool brake,done;
    int captureIndex;
    string captureFolder;
    float nextCapture;
    string Output => ReadArgument("-neon-wheel-output", Folder);

    static string ReadArgument(string key, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, key);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
    }

#if !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-wheel-validation")<0)return;
        if(!IsolatedWindowsPlayer()){Debug.LogError("Wheel QA requires isolated product identity");Application.Quit(2);return;}
        new GameObject("Isolated wheel motion QA").AddComponent<NeonWheelMotionProbe>();
    }

    static bool IsolatedWindowsPlayer()
    {
#if NEON_ROAD_REVIEW_QA
        if (Application.productName == NeonHandlingRoadReviewRunner.WindowsProduct &&
            Application.companyName == NeonHandlingRoadReviewRunner.WindowsCompany) return NeonSaveSystem.IsDiagnosticRun;
#endif
        return Application.productName == Product;
    }
#endif
    IEnumerator Start()
    {
        var stack=new Stack<IEnumerator>();stack.Push(Suite());
        while(stack.Count>0)
        {
            object value=null;bool moved=false;Exception error=null;
            try{if(stack.Peek().MoveNext()){value=stack.Peek().Current;moved=true;}else stack.Pop();}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}
            if(!moved)continue;if(value is IEnumerator nested){stack.Push(nested);continue;}yield return value;
        }
        Finish(report.results.Count > 0 && report.results.TrueForAll(result => result.passed), "selected wheel rigs");
    }
    IEnumerator Suite()
    {
        yield return new WaitForSeconds(3);
        car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"Production car missing");
        body=car.GetComponent<Rigidbody>();
        Application.runInBackground = true;
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Could not leave villa");
        var baked = FindAnyObjectByType<NeonBakedWorldStreamer>();
        if (baked != null) baked.enabled = false;
        var pad=GameObject.CreatePrimitive(PrimitiveType.Cube);pad.name="Temporary wheel inspection ground";
        pad.transform.position=new Vector3(0,499.5f,0);pad.transform.localScale=new Vector3(1000,1,1500);
        if (NeonRoadSurface.Shared != null) pad.GetComponent<MeshRenderer>().sharedMaterial = NeonRoadSurface.Shared;
        Time.captureDeltaTime=1f/144;Application.targetFrameRate=144;QualitySettings.vSyncCount=0;
#if UNITY_EDITOR
        NeonInputBindings.BeginValidationInput();report.mode="Editor automated binding -> Update -> native physics; not human/OS input";
#else
        Require(IsolatedWindowsPlayer(),"Unisolated player");report.mode="Windows isolated QA product, controller input fields -> native physics; not gameplay key/OS input";
#endif
        string[] vehicles = ReadArgument("-neon-wheel-vehicles", C63Only ? "c63_coupe" :
            "bmw_m4_f82," + string.Join(",", System.Linq.Enumerable.Where(GarageVehicleCollection.StandardFleetIds, id => id != "bmw_m4_f82"))).Split(',');
        string[] modes = ReadArgument("-neon-wheel-modes", PlayerFleet ? "Arcade,Simulation" : "Sport").Split(',');
        foreach(string id in vehicles)
        foreach(string mode in modes)
        {
            poses=null;row=null;Keys();car.ClearDriverInput();
            body.isKinematic=false;body.constraints=RigidbodyConstraints.None;
            body.position=new Vector3(0,500.83f,0);body.rotation=Quaternion.identity;body.linearVelocity=body.angularVelocity=Vector3.zero;
            body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
            var selection=car.GetComponent<VillaVehicleSelection>();
            Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden).Invoke(selection,new object[]{id,false}),"Model selection "+id);
            car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;
            car.SetHandlingMode(Enum.Parse<PrototypeCarController.HandlingMode>(mode));
            car.GetComponent<VehicleAssistSystem>().SetAssists(false,false);
            yield return new WaitForSeconds(1.5f);
            try { BeginRow(id, car.gameObject); }
            catch (InvalidOperationException error)
            {
                row.issue = error.Message; poses = null; Save(); Debug.LogWarning(row.issue); continue;
            }
            Keys(KeyCode.W);yield return new WaitForSeconds(4);
            Time.captureDeltaTime=1f/60;captureFolder=Path.Combine(Output,PlayerMode(),id,mode);captureIndex=0;nextCapture=Time.time;
            Keys(KeyCode.W,KeyCode.D);yield return new WaitForSeconds(.22f);
            Keys(KeyCode.W,KeyCode.A);yield return new WaitForSeconds(.22f);
            Keys(KeyCode.W);yield return new WaitForSeconds(.55f);captureFolder=null;Time.captureDeltaTime=1f/144;
            EndRow();
            Keys(KeyCode.S);yield return new WaitForSeconds(4);poses=null;
        }
        Keys();if(C63Only || PlayerFleet)yield break;body.isKinematic=true;
        for(int variant=0;variant<4;variant++)
        {
            var go=new GameObject("Temporary traffic QA");go.transform.position=new Vector3(0,501,0);
            npc=go.AddComponent<CityNpcMotor>();var config=CityVehicleConfiguration.For(variant);npc.Initialize(config);
            trafficView=CityVehiclePresentation.Create(go.transform,config.ResourceId,config.Length,config.Width,variant);
            yield return new WaitForSeconds(1.5f);
            BeginRow(config.ResourceId,go);
            gas=1;yield return new WaitForSeconds(5);steer=.25f;yield return new WaitForSeconds(.5f);steer=-.25f;yield return new WaitForSeconds(.5f);steer=0;
            EndRow();poses=null;row=null;gas=0;Destroy(go);npc=null;trafficView=null;
            yield return null;
        }
    }
    void BeginRow(string id,GameObject owner)
    {
        row=new Row{vehicle=id,handlingMode=npc==null ? car.CurrentHandlingMode.ToString() : "Traffic"};report.results.Add(row);poses=new List<NeonWheelVisualPose>();
        calipers.Clear();caliperPositions.Clear();caliperRotations.Clear();
        foreach(var component in owner.GetComponentsInChildren<MonoBehaviour>())
        {
            foreach(var field in component.GetType().GetFields(Hidden|BindingFlags.Public))
            {
                if(field.Name!="wheels"&&field.Name!="assemblies"&&field.Name!="wheelPoses")continue;
                if(!(field.GetValue(component) is IEnumerable values))continue;
                foreach(var value in values)
                {
                    if(value==null)continue;
                    var pose=value as NeonWheelVisualPose ?? value.GetType().GetField("pose")?.GetValue(value) as NeonWheelVisualPose;
                    if(pose!=null && pose.Steering.gameObject.activeInHierarchy && !poses.Contains(pose))poses.Add(pose);
                }
            }
        }
        Require(poses.Count==4,id+" active poses="+poses.Count);row.wheels=poses.Count;
        if(id=="c63_coupe")
        {
            foreach(var p in poses)foreach(Transform part in p.Steering)
                if(part.name.StartsWith("c63:SM_Brake_",StringComparison.Ordinal))
                {calipers.Add(part);caliperPositions.Add(part.localPosition);caliperRotations.Add(part.localRotation);}
            row.stationaryCalipers=calipers.Count;Require(calipers.Count==4,"C63 calipers still rotate with the wheels");
        }
        localAxes=new Vector3[4];localCentres=new Vector3[4];
        for(int i=0;i<4;i++)
        {
            var p=poses[i];Require(p.GeometryMeasured,id+" geometry fallback "+i);
            Require(NeonWheelSpinGeometry.TryMeasure(p.Rolling,p.Steering,out var axis,out var centre,out var source),id+" unreadable mesh "+i);
            localAxes[i]=p.Rolling.InverseTransformDirection(p.Steering.TransformDirection(axis));
            localCentres[i]=p.Rolling.InverseTransformPoint(p.Steering.TransformPoint(centre));
            initialPhysicsHeight[i] = WheelHeight(p);
            initialVisualHeight[i] = VisualHeight(p);
            row.maxAuthoredCamberDeg=Mathf.Max(row.maxAuthoredCamberDeg,Vector3.Angle(axis,Vector3.right));
            Debug.Log($"WHEEL SOURCE {id} {i} {source} axis={axis.ToString("F5")} hub={centre.ToString("F6")}");
        }
    }
    void EndRow()
    {
        row.passed=row.frames>50 && row.maxSpeed>(npc!=null?15:35) && row.maxRpm>100 && row.maxSteer>1 && row.maxPrecessionDeg<.1f && row.maxHubRunoutM<.002f && row.maxPivotLateralM<.002f && row.caliperOrbitM<.001f && row.caliperSpinDeg<.01f && row.maxVisualTravelErrorM<.003f;
        if (!row.passed) row.issue = "Visual or motion limit missed";
        Debug.Log("WHEEL MOTION "+JsonUtility.ToJson(row));Save();
    }
    void Keys(params KeyCode[] keys)
    {
        gas=Array.IndexOf(keys,KeyCode.W)>=0?1:0;steer=Array.IndexOf(keys,KeyCode.D)>=0?1:Array.IndexOf(keys,KeyCode.A)>=0?-1:0;brake=Array.IndexOf(keys,KeyCode.S)>=0;
#if UNITY_EDITOR
        NeonInputBindings.SetValidationKeys(keys);
#endif
    }
    void Update()
    {
#if !UNITY_EDITOR
        if(car!=null && npc==null)
        {
            typeof(PrototypeCarController).GetField("throttle",Hidden).SetValue(car,gas);
            typeof(PrototypeCarController).GetField("steering",Hidden).SetValue(car,steer);
            typeof(PrototypeCarController).GetField("braking",Hidden).SetValue(car,brake);
        }
#endif
    }
    void FixedUpdate()
    {
        if(npc==null)return;
        npc.Submit(new CityDriveCommand{Throttle=gas,Steering=steer});npc.Step(Time.fixedDeltaTime);trafficView.Apply(npc.Speed,npc.SteeringAngle,false,0,false);
    }
    void LateUpdate()
    {
        if(poses==null||row==null)return;
        row.frames++;row.maxSpeed=Mathf.Max(row.maxSpeed,npc!=null?npc.Speed*3.6f:car.SpeedKmh);
        for(int i=0;i<calipers.Count;i++)
        {row.caliperOrbitM=Mathf.Max(row.caliperOrbitM,Vector3.Distance(calipers[i].localPosition,caliperPositions[i]));row.caliperSpinDeg=Mathf.Max(row.caliperSpinDeg,Quaternion.Angle(calipers[i].localRotation,caliperRotations[i]));}
        for(int i=0;i<poses.Count;i++)
        {
            var p=poses[i];if(p.Steering==null)continue;
            var actualAxis=p.Rolling.TransformDirection(localAxes[i]);var expected=p.Steering.TransformDirection(p.SpinAxis);
            row.maxPrecessionDeg=Mathf.Max(row.maxPrecessionDeg,Vector3.Angle(actualAxis,expected));
            row.maxHubRunoutM=Mathf.Max(row.maxHubRunoutM,Vector3.Distance(p.Rolling.TransformPoint(localCentres[i]),p.Steering.position));
            var offset=p.Steering.localPosition-p.RestPosition;var axis=p.Steering.parent.InverseTransformDirection(p.Collider.transform.up);
            row.maxPivotLateralM=Mathf.Max(row.maxPivotLateralM,Vector3.ProjectOnPlane(offset,axis).magnitude);
            p.Collider.GetWorldPose(out var position,out _);var legacy=p.Steering.parent.InverseTransformVector(position-p.Collider.transform.TransformPoint(p.Collider.center));
            row.legacyOffsetM=Mathf.Max(row.legacyOffsetM,Vector3.ProjectOnPlane(legacy,axis).magnitude);
            row.maxRpm=Mathf.Max(row.maxRpm,Mathf.Abs(p.Collider.rpm));row.maxSteer=Mathf.Max(row.maxSteer,Mathf.Abs(p.Collider.steerAngle));
            float physicsTravel = WheelHeight(p) - initialPhysicsHeight[i];
            float visualTravel = VisualHeight(p) - initialVisualHeight[i];
            row.maxSuspensionTravelM = Mathf.Max(row.maxSuspensionTravelM, Mathf.Abs(physicsTravel));
            row.maxVisualTravelErrorM = Mathf.Max(row.maxVisualTravelErrorM, Mathf.Abs(visualTravel - physicsTravel));
        }
        if(captureFolder!=null && captureIndex<8 && Time.time>=nextCapture)
        {nextCapture=Time.time+1f/24;Capture();}
    }
    void Capture()
    {
        if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
        var node=new GameObject("Temporary wheel inspection camera");var camera=node.AddComponent<Camera>();camera.fieldOfView=43;
        int wheelIndex = captureIndex % poses.Count;
        var target=poses[wheelIndex].Steering.position;
        float side = Mathf.Sign(car.transform.InverseTransformPoint(target).x);
        camera.transform.position=target+car.transform.TransformDirection(new Vector3(side*1.35f,.28f,.32f));camera.transform.LookAt(target);
        var rt=new RenderTexture(640,480,24);var previous=RenderTexture.active;var pixels=new Texture2D(640,480,TextureFormat.RGB24,false);
        try
        {
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=rt});
            RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,640,480),0,0);pixels.Apply();Directory.CreateDirectory(captureFolder);
            File.WriteAllBytes(Path.Combine(captureFolder,$"{captureIndex++:D3}-Rad{wheelIndex+1}.png"),pixels.EncodeToPNG());
        }
        finally{RenderTexture.active=previous;rt.Release();Destroy(rt);Destroy(pixels);Destroy(node);}
    }
    static string PlayerMode()
    {
#if UNITY_EDITOR
        return "Editor";
#else
        return "Windows";
#endif
    }

    static float WheelHeight(NeonWheelVisualPose pose)
    {
        var collider = pose.Collider;
        collider.GetWorldPose(out Vector3 position, out _);
        return Vector3.Dot(position - collider.transform.TransformPoint(collider.center), collider.transform.up);
    }

    static float VisualHeight(NeonWheelVisualPose pose) => Vector3.Dot(
        pose.Steering.parent.TransformVector(pose.Steering.localPosition - pose.RestPosition), pose.Collider.transform.up);

    void Save()
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output,PlayerMode()+(C63Only?"-C63":"")+".json"),JsonUtility.ToJson(report,true));
    }
    void Finish(bool ok,string message)
    {
        if(done)return;done=true;Time.captureDeltaTime=0;
#if UNITY_EDITOR
        NeonInputBindings.EndValidationInput();
#endif
        Save();
        Debug.Log("WHEEL ACCEPTANCE "+(ok?"PASS ":"FAIL ")+message);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(ok?0:1);
#else
        Application.Quit(ok?0:1);
#endif
    }
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
}
#endif
