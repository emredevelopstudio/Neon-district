using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// One wall-mounted collection controller in the original villa. It reuses the
// player's existing owned IDs and selection/save systems.
[RequireComponent(typeof(GarageFirstPerson), typeof(VillaGarageTransition), typeof(VillaVehicleSelection))]
public sealed class NeonVillaTablet : MonoBehaviour
{
    private GarageFirstPerson walker;
    private VillaGarageTransition transition;
    private VillaVehicleSelection selection;
    private GarageVehicleCollection collection;
    private Transform tablet;
    private Transform meditationTablet;
    private bool openInMeditation;
    private bool open, exitPending;
    private string pendingVehicleId;
    private NeonVillaTabletPresentation presentation;
    private string notice;
    private float noticeUntil;
    public bool IsOpen => open;
    public string PendingVehicleId => open ? pendingVehicleId : null;
    public Transform Tablet => transition!=null && transition.InMeditation?meditationTablet:tablet;
    public string HomeId => transition!=null && transition.InMeditation?NeonMeditationVilla.PropertyId:NeonVillaGarageStorage.PrimaryHomeId;
    internal bool Online => transition != null && transition.InMeditation && NeonVillaPresence.Active != null;
    public string StorageLabel(string id) =>
        NeonVillaGarageStorage.Describe(HomeId,id,transition!=null?transition.ActiveParkingPlaces.Length:7);
    public string ActiveVehicleId => selection != null ? selection.ActiveVehicleId : null;
    public bool IsLoading => presentation!=null && presentation.IsLoading;
    public float LoadProgress => presentation!=null?presentation.LoadProgress:1f;
    public NeonVillaTabletPresentation Presentation => presentation;
    public bool CanUseVehicle(string id) => (!Online || NeonVillaPresence.CanSelectVehicle(id)) &&
        selection != null && selection.CanSelectFromTablet(id);
    public bool IsConfirming(string id) => open && !string.IsNullOrEmpty(id) && pendingVehicleId==id;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initial(){Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    private static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        var car=FindFirstObjectByType<PrototypeCarController>();
        if(car!=null && car.GetComponent<NeonVillaTablet>()==null)car.gameObject.AddComponent<NeonVillaTablet>();
    }
    private void Awake(){walker=GetComponent<GarageFirstPerson>();transition=GetComponent<VillaGarageTransition>();selection=GetComponent<VillaVehicleSelection>();}
    private void Start(){EnsureTablet();}
    private void EnsureTablet()
    {
        if(tablet==null){var villa=FindFirstObjectByType<VillaInteriorEnvironment>();if(villa!=null)tablet=CreateDevice(villa.transform,"VehicleTablet");}
        if(meditationTablet==null){var villa=FindFirstObjectByType<NeonMeditationVilla>();if(villa!=null)meditationTablet=CreateDevice(villa.transform,"VehicleTabletMeditation");}
    }
    private static Transform CreateDevice(Transform parent,string resource)
    {
        var old=parent.Find("Fahrzeugtablet");if(old!=null)return old;
        var prefab=Resources.Load<GameObject>("VillaVehicleTablet/"+resource);if(prefab==null)return null;
        var instance=Instantiate(prefab,parent,false);instance.name="Fahrzeugtablet";return instance.transform;
    }
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
    internal void StartBesideDeveloperTablet()
    {
        EnsureTablet();
        var device = Tablet;
        if (device == null || walker == null || !walker.IsOnFoot) return;
        Vector3 forward = Vector3.ProjectOnPlane(device.forward, Vector3.up).normalized;
        Vector3 eye = device.position - forward * 1.65f;
        if (Physics.Raycast(eye, Vector3.down, out var floor, 1.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            floor.transform.IsChildOf(device.parent) && floor.normal.y > .85f)
            walker.TryTransferFoot(floor.point + Vector3.up * .06f, Quaternion.LookRotation(forward));
    }
#endif
    public bool NearTablet()
    {
        var device=Tablet;
        if(device==null || transition==null || !transition.InVilla || walker==null ||
           !walker.IsOnFoot || walker.PlayerTransform==null)return false;
        // The authored device is upstairs in the living room. Its actual pose
        // governs interaction, so saved Editor placement remains authoritative.
        Vector3 eye=walker.PlayerTransform.position+Vector3.up*1.55f;
        Vector3 delta=device.position-eye;
        if(Mathf.Abs(delta.y)>.9f || Vector3.ProjectOnPlane(delta,Vector3.up).sqrMagnitude>2.2f*2.2f ||
           Vector3.Dot(device.forward,eye-device.position)>=-.12f)return false;
        var camera=Camera.main;
        if(camera==null || Vector3.Dot(camera.transform.forward,delta.normalized)<.65f)return false;
        return !Physics.Linecast(eye,device.position-device.forward*.15f,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
               hit.transform==device || hit.transform.IsChildOf(device);
    }
    public bool TryOpen()
    {
        if(open || !NearTablet() || walker.VehicleMenuOpen || NeonPauseMenu.IsPaused ||
           selection==null || !selection.isActiveAndEnabled || !selection.IsInside)return false;
        var tuning=GetComponent<VehicleTuning>();var map=FindFirstObjectByType<NeonWorldMap>();
        if((tuning!=null && tuning.ShopOpen) || (map!=null && map.IsOpen))return false;
        collection=FindFirstObjectByType<GarageVehicleCollection>();if(collection==null)return false;
        pendingVehicleId=null;open=true;openInMeditation=transition.InMeditation;walker.SetVehicleMenuOpen(true);
        if(presentation==null){presentation=GetComponent<NeonVillaTabletPresentation>();if(presentation==null)presentation=gameObject.AddComponent<NeonVillaTabletPresentation>();presentation.Initialize(this);}
        presentation.Begin(collection.OwnedVehicleIds);return true;
    }
    // Choosing a row is only a preview. The active car and save state change
    // only after the player confirms and the departure area is safe.
    public bool SelectVehicle(string id)
    {
        if(!open || collection==null || selection==null)return false;
        if(!CanUseVehicle(id)){notice="Fahrzeug nicht verfügbar";noticeUntil=Time.unscaledTime+3f;return false;}
        pendingVehicleId=id;if(presentation!=null)presentation.FocusVehicle(id);notice=null;return true;
    }
    public void CancelSelection(){pendingVehicleId=null;notice=null;}
    public bool ConfirmSelection()
    {
        if(!open || string.IsNullOrEmpty(pendingVehicleId) || transition==null)return false;
        if(transition.TryStartTabletDeparture(this,pendingVehicleId,out string reason))return true;
        notice=string.IsNullOrEmpty(reason)?"Ausfahrt nicht möglich":reason;noticeUntil=Time.unscaledTime+5f;return false;
    }
    public void Close(){if(!open)return;open=false;pendingVehicleId=null;if(presentation!=null)presentation.End();if(walker!=null)walker.SetVehicleMenuOpen(false);}
    private bool NearMeditationExit()
    {
        if(transition==null || !transition.InMeditation || walker==null || !walker.IsOnFoot || walker.PlayerTransform==null || walker.VehicleMenuOpen)return false;
        Vector3 p=NeonMeditationVilla.Local(walker.PlayerTransform.position);
        return Mathf.Abs(p.x)<3.4f && p.z < -10.7f && p.z > -14.4f && Mathf.Abs(p.y)<1.5f;
    }
    private IEnumerator ExitAfterGate()
    {
        exitPending=true;var villa=FindFirstObjectByType<NeonMeditationVilla>();
        if(villa!=null) villa.RequestGateOpen();
        float limit=Time.unscaledTime+8f;
        while(villa!=null && !villa.GateOpen && Time.unscaledTime<limit && NearMeditationExit())yield return null;
        if(villa!=null && villa.GateOpen && NearMeditationExit())transition.TryLeaveMeditationOnFoot();
        exitPending=false;
    }
    private void Update()
    {
        if(tablet==null || meditationTablet==null)EnsureTablet();
        if(open && (walker==null || !walker.IsOnFoot || !transition.InVilla || transition.InMeditation!=openInMeditation || NeonPauseMenu.IsPaused)){Close();return;}
        if(open)
        {
            if(Input.GetKeyDown(KeyCode.Escape)){if(pendingVehicleId!=null)CancelSelection();else StartCoroutine(CloseAfterInputFrame());}
            else if(pendingVehicleId!=null && (Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)))ConfirmSelection();
            return;
        }
        if(walker==null || walker.VehicleMenuOpen || NeonPauseMenu.IsPaused || Time.timeScale<=0f)return;
        if(NeonInputBindings.GetDown(NeonInputBindings.Action.Interact))
        {
            if(NearTablet())TryOpen();
            else if(!exitPending && NearMeditationExit())StartCoroutine(ExitAfterGate());
        }
    }
    private IEnumerator CloseAfterInputFrame(){yield return new WaitForEndOfFrame();Close();}
    private void OnDisable(){Close();}
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if(walker==null || !walker.IsOnFoot)return;
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        Matrix4x4 old=GUI.matrix;GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280f*scale)*.5f,(Screen.height-720f*scale)*.5f,0),Quaternion.identity,Vector3.one*scale);
        if(open)
        {
            if(presentation!=null)presentation.Draw(!string.IsNullOrEmpty(notice) && Time.unscaledTime<noticeUntil?notice:null);
        }
        else if(!walker.VehicleMenuOpen && !NeonPauseMenu.IsPaused)
        {
            string prompt=NearTablet()?NeonInputBindings.Key(NeonInputBindings.Action.Interact)+" – Fahrzeugsammlung öffnen":
                NearMeditationExit()?(exitPending?"Garagentor öffnet …":NeonInputBindings.Key(NeonInputBindings.Action.Interact)+" – Villa verlassen"):null;
            if(prompt!=null){GUI.Box(new Rect(450,625,380,38),prompt);}
            else if(Time.unscaledTime<noticeUntil)GUI.Box(new Rect(330,625,620,38),notice);
        }
        GUI.matrix=old;
    }
}
