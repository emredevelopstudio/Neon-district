using System.Collections.Generic;
using UnityEngine;
using Kind=NeonVehicleOpeningCatalog.Kind;

[DefaultExecutionOrder(32160)]
[DisallowMultipleComponent]
public sealed class NeonVehicleOpenings : MonoBehaviour
{
    sealed class RestPart { public Transform part,parent;public Vector3 position,scale;public Quaternion rotation; }
    sealed class MovingPanel
    {
        public NeonVehicleOpeningCatalog.Panel definition;
        public Transform pivot;
        public Transform focus;
        public Quaternion rotation;
        public float fraction;
        public bool open;
        public readonly List<RestPart> parts=new List<RestPart>();
    }
    PrototypeCarController car;
    VehicleTuning tuning;
    GarageFirstPerson pedestrian;
    NeonVehicleLightingSystem lamps;
    Transform model;
    string vehicleId;
    bool attempted;
    bool bootPoseApplied;
    Light courtesy;
    readonly List<MovingPanel> panels=new List<MovingPanel>();
    public bool Ready=>model!=null&&panels.Count>0;
    public bool DoorsAvailable=>Has(Kind.LeftDoor)||Has(Kind.RightDoor);
    public bool DoorsOpen=>IsOpen(Kind.LeftDoor)||IsOpen(Kind.RightDoor);
    public bool AnyOpen { get {foreach(var p in panels)if(p.open||p.fraction>.001f)return true;return false;} }
    public bool CourtesyLightOn=>courtesy!=null&&courtesy.enabled;
    public bool Has(Kind kind)=>Panel(kind)!=null;
    public bool IsOpen(Kind kind)=>Panel(kind)?.open??false;
    internal float Fraction(Kind kind)=>Panel(kind)?.fraction??0;
    internal Transform Hinge(Kind kind)=>Panel(kind)?.pivot;
    MovingPanel Panel(Kind kind){foreach(var panel in panels)if(panel.definition.kind==kind)return panel;return null;}
    void Awake()
    {car=GetComponent<PrototypeCarController>();tuning=GetComponent<VehicleTuning>();pedestrian=GetComponent<GarageFirstPerson>();lamps=GetComponent<NeonVehicleLightingSystem>();}
    void Update()
    {
        var selected=GetComponent<VillaVehicleSelection>();string id=selected!=null?selected.ActiveVehicleId:null;
        if(id!=vehicleId||(attempted&&model==null&&panels.Count>0)){Clear();vehicleId=id;}
        if(!attempted)EnsureReady();
        if(!Ready||NeonPauseMenu.IsPaused)return;
        // The normal entry/exit APIs close immediately as well. This guards
        // other driving handoffs without changing the vehicle controller.
        if(car!=null&&(car.SpeedKmh>1f||((tuning==null||!tuning.ShopOpen)&&(pedestrian==null||!pedestrian.IsOnFoot))))CloseImmediate();
        foreach(var p in panels)
        {
            if(p.fraction==(p.open?1f:0f))continue;
            p.fraction=Mathf.MoveTowards(p.fraction,p.open?1f:0f,Time.deltaTime*1.35f);
            float eased=p.fraction*p.fraction*(3f-2f*p.fraction);
            p.pivot.localRotation=p.rotation*Quaternion.AngleAxis(p.definition.angle*eased,p.definition.axis);
        }
        if(courtesy!=null)courtesy.enabled=Fraction(Kind.LeftDoor)>.05f||Fraction(Kind.RightDoor)>.05f;
    }
    void LateUpdate()=>UpdateMovingLights();
    internal void EnsureReady()
    {
        if(Ready||attempted)return;
        var selection=GetComponent<VillaVehicleSelection>();vehicleId=selection!=null?selection.ActiveVehicleId:vehicleId;
        if(string.IsNullOrEmpty(vehicleId))return;
        var catalog=Resources.Load<NeonVehicleOpeningCatalog>("VehicleOpenings/"+vehicleId);
        attempted=true;
        if(catalog==null||catalog.resourcePath!=VillaVehicleSelection.ResourcePath(vehicleId))return;
#if !NEON_OPTICS_QA
        if(!catalog.approved)return;
#endif
        model=transform.Find("Selected car - "+vehicleId);
        if(model==null){attempted=false;return;}
        var named=new Dictionary<string,MeshRenderer>();var ambiguous=new HashSet<string>();
        foreach(var r in model.GetComponentsInChildren<MeshRenderer>(true))
        {if(named.ContainsKey(r.name))ambiguous.Add(r.name);else named.Add(r.name,r);}
        MeshRenderer Find(string name)=>!string.IsNullOrEmpty(name)&&!ambiguous.Contains(name)&&named.TryGetValue(name,out var r)?r:null;
        var claimed=new HashSet<Transform>();
        // Validate every part before changing any hierarchy.
        foreach(var p in catalog.panels)
        {
            if(Find(p.hingeAnchor)==null||p.parts==null||p.parts.Length==0||p.axis.sqrMagnitude<.99f)return;
            foreach(var part in p.parts)
            {
                var r=Find(part.renderer);var mesh=r!=null?r.GetComponent<MeshFilter>()?.sharedMesh:null;
                if(mesh==null||mesh.vertexCount!=part.vertices||!claimed.Add(r.transform))
                {Debug.LogWarning("Opening assembly no longer matches "+vehicleId+" / "+part.renderer);return;}
            }
        }
        foreach(var definition in catalog.panels)
        {
            var anchor=Find(definition.hingeAnchor).transform;
            var hinge=new GameObject("Vehicle hinge / "+definition.label).transform;
            hinge.SetParent(anchor.parent,false);
            hinge.SetPositionAndRotation(anchor.TransformPoint(definition.hingeLocalPosition),transform.rotation);
            var panel=new MovingPanel{definition=definition,pivot=hinge,rotation=hinge.localRotation,focus=Find(definition.focusAnchor)?.transform};
            foreach(var part in definition.parts)
            {
                var t=Find(part.renderer).transform;
                panel.parts.Add(new RestPart{part=t,parent=t.parent,position=t.localPosition,rotation=t.localRotation,scale=t.localScale});
                t.SetParent(hinge,true);
            }
            panels.Add(panel);
        }
        var ceiling=Find(catalog.courtesyAnchor);
        if(ceiling!=null)
        {
            var go=new GameObject("Vehicle door courtesy light");go.transform.SetParent(ceiling.transform,false);go.transform.localPosition=catalog.courtesyLocalPosition;
            go.transform.rotation=Quaternion.LookRotation(-transform.up,transform.forward);
            courtesy=go.AddComponent<Light>();courtesy.type=LightType.Spot;courtesy.color=new Color(1f,.91f,.78f);
            courtesy.range=1.65f;courtesy.spotAngle=110;courtesy.innerSpotAngle=65;courtesy.intensity=1.2f;courtesy.shadows=LightShadows.None;courtesy.enabled=false;
        }
    }
    bool CanOperate()
    {
        EnsureReady();if(!Ready||car==null||car.SpeedKmh>=1f||NeonPauseMenu.IsPaused)return false;
        if(tuning!=null&&tuning.ShopOpen)return !tuning.WorkshopTransitioning;
        return pedestrian!=null&&pedestrian.IsOnFoot&&pedestrian.PlayerTransform!=null&&Vector3.Distance(pedestrian.PlayerTransform.position,transform.position)<4f;
    }
    public bool TryToggle(Kind kind)
    {if(!CanOperate())return false;var panel=Panel(kind);if(panel==null)return false;panel.open=!panel.open;return true;}
    public bool TryToggleDoors()
    {if(!CanOperate()||!DoorsAvailable)return false;bool open=!DoorsOpen;foreach(var p in panels)if(p.definition.kind==Kind.LeftDoor||p.definition.kind==Kind.RightDoor)p.open=open;return true;}
    internal Vector3 InspectionFocus(Kind kind)
    {var p=Panel(kind);return p!=null&&p.focus!=null?transform.InverseTransformPoint(p.focus.TransformPoint(p.definition.focusLocalPosition)):Vector3.zero;}
    public void CloseImmediate()
    {
        foreach(var panel in panels)if(panel.open||panel.fraction>0){panel.open=false;panel.fraction=0;if(panel.pivot!=null)panel.pivot.localRotation=panel.rotation;}
        if(courtesy!=null)courtesy.enabled=false;UpdateMovingLights();
    }
    void UpdateMovingLights()
    {
        var boot=Panel(Kind.Boot);if(boot==null||boot.pivot==null||lamps==null)return;
        if(boot.fraction==0&&!bootPoseApplied)return;
        var t=boot.pivot;Matrix4x4 closed=t.parent.localToWorldMatrix*Matrix4x4.TRS(t.localPosition,boot.rotation,t.localScale);
        lamps.ApplyF82BootPose(t.localToWorldMatrix*closed.inverse);
        bootPoseApplied=boot.fraction>0;
    }
    internal Bounds InspectionBounds(Bounds original)
    {
        if(!AnyOpen)return original;
        foreach(var p in panels)if(p.fraction>.001f)
            foreach(var r in p.pivot.GetComponentsInChildren<MeshRenderer>())if(r.enabled)
            {
                var b=r.bounds;
                for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
                    original.Encapsulate(transform.InverseTransformPoint(b.center+Vector3.Scale(b.extents,new Vector3(x,y,z))));
            }
        return original;
    }
    void Clear()
    {
        CloseImmediate();
        foreach(var panel in panels)
        {
            foreach(var rest in panel.parts)if(rest.part!=null&&rest.parent!=null)
            {rest.part.SetParent(rest.parent,false);rest.part.localPosition=rest.position;rest.part.localRotation=rest.rotation;rest.part.localScale=rest.scale;}
            if(panel.pivot!=null)Destroy(panel.pivot.gameObject);
        }
        panels.Clear();if(courtesy!=null)Destroy(courtesy.gameObject);courtesy=null;model=null;attempted=false;bootPoseApplied=false;
    }
    void OnDisable()=>CloseImmediate();
    void OnDestroy()=>Clear();
}
