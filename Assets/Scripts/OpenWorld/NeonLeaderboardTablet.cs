using System.Collections.Generic;
using UnityEngine;

// Saved in the decorative prefab: each terminal can be moved in the Editor.
public sealed class NeonLeaderboardTablet : MonoBehaviour
{
    public static NeonLeaderboardTablet OpenTablet { get; private set; }
    private GarageFirstPerson walker;
    private int course;
    private string message;
    private string classFilter="";
    private NeonLeaderboardPresentation view;
    internal int Course => course;
    internal string ClassFilter => classFilter;
    internal bool Online => NeonVillaPresence.Active!=null;
    internal string AccountName => Online?NeonVillaPresence.Active.DriverName:NeonRaceLeaderboard.Driver;
    internal string Message => message;
    internal string PropertyName => GetComponentInParent<NeonVillaLuxuryFinish>()?.meditation==true?"AQUARIUM-VILLA":"SA-CALA-VILLA";
    public bool IsOpen => OpenTablet==this;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { OpenTablet=null; }
    public bool CanUse()
    {
        if(walker==null){var car=FindFirstObjectByType<PrototypeCarController>();walker=car!=null?car.GetComponent<GarageFirstPerson>():null;}
        if(walker==null || !walker.IsOnFoot || walker.PlayerTransform==null || NeonPauseMenu.IsPaused)return false;
        if(Vector3.Distance(walker.PlayerTransform.position+Vector3.up*1.45f,transform.position)>2.6f)return false;
        var camera=Camera.main;if(camera==null)return false;
        Vector3 delta=transform.position-camera.transform.position;
        if(delta.sqrMagnitude>.01f && Vector3.Dot(camera.transform.forward,delta.normalized)<.55f)return false;
        // A nearby terminal on the other side of a wall must not be usable.
        if(Physics.Linecast(camera.transform.position,transform.position,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            hit.transform!=transform && !hit.transform.IsChildOf(transform))return false;
        return true;
    }
    public bool TryOpen()
    {
        if(OpenTablet!=null || !CanUse() || walker.VehicleMenuOpen)return false;
        var map=FindFirstObjectByType<NeonWorldMap>();var tuning=walker.GetComponent<VehicleTuning>();
        if((map!=null && map.IsOpen)||(tuning!=null && tuning.ShopOpen))return false;
        course=7;classFilter="";OpenTablet=this;message=null;walker.SetVehicleMenuOpen(true);
        view?.Reset();NeonVillaPresence.Active?.RefreshTrialBoard();
        return true;
    }
    public void Close(){if(!IsOpen)return;OpenTablet=null;view?.Reset();if(walker!=null)walker.SetVehicleMenuOpen(false);}
    private void Update()
    {
        if(IsOpen)
        {
            if(walker==null || !walker.IsOnFoot || NeonPauseMenu.IsPaused || !walker.VehicleMenuOpen){Close();return;}
            if(Input.GetKeyDown(KeyCode.Escape))Close();return;
        }
        if(OpenTablet==null && CanUse() && !walker.VehicleMenuOpen && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact))TryOpen();
    }
    private void OnDisable(){Close();}
    private void OnDestroy(){view?.Dispose();}
    internal IReadOnlyList<NeonRaceLeaderboard.Result> SourceRows() => Online?NeonRankedClient.Rows:NeonRaceLeaderboard.Rows(NeonRaceLeaderboard.Courses[course]);
    internal bool IsOwn(NeonRaceLeaderboard.Result row)=>!Online||row.userId==NeonVillaPresence.Active.AccountId;
    internal void PickCourse(int value)
    {
        if(value<0||value>=NeonRaceLeaderboard.Courses.Length||value==course)return;
        course=value;classFilter="";message=null;view?.ResetScroll();
        if(Online)NeonRankedClient.SelectBoard(NeonRaceLeaderboard.Courses[course]);
    }
    internal void PickClass(string value)
    {
        classFilter=value??"";view?.ResetScroll();
        if(Online)NeonRankedClient.SelectBoard(NeonRaceLeaderboard.Courses[course],classFilter);
    }
    internal bool Rename(string name)
    {
        if(Online)return false;
        bool ok=NeonRaceLeaderboard.SetDriver(name);message=ok?"Profilname übernommen.":"Bitte einen gültigen Namen mit höchstens 24 Zeichen eingeben.";return ok;
    }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if(!IsOpen&&(OpenTablet!=null||!CanUse()||walker.VehicleMenuOpen))return;
        if(view==null)view=new NeonLeaderboardPresentation(this);
        var matrix=GUI.matrix;var color=GUI.color;int depth=GUI.depth;
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)*.5f,(Screen.height-720*scale)*.5f,0),Quaternion.identity,Vector3.one*scale);
        if(IsOpen){GUI.depth=-200;view.Draw();}else view.DrawPrompt();
        GUI.matrix=matrix;GUI.color=color;GUI.depth=depth;
    }
}
