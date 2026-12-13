using System;
using UnityEngine;

// The supplied interiors have merged, non-animated switches. These controls
// route clickable cockpit hotspots to the same systems as the normal keys.
public sealed class NeonTwoCarCockpitControls : MonoBehaviour
{
    public enum Control { Display, Engine, Headlights, HighBeam, Hazard, Left, Right, Map }
    private PrototypeCarController car;
    private NeonVehicleLightingSystem lights;
    private GarageFirstPerson walker;
    private VehicleTuning tuning;
    private PrototypeFollowCamera follow;
    private NeonWorldMap map;
    private NeonPauseMenu pause;
    private Action<int> setPage;
    private Vector3 displayPoint, physicalSwitch;
    private float displayHalfWidth, displayHalfHeight;
    private Control physicalAction;
    private int page;
    private bool panel;
    private bool showPhysicalHotspot = true;
    private string notice;
    private float noticeUntil;
    private GUIStyle marker, tooltip;

    public int Page => page;
    public void Configure(PrototypeCarController controller, bool m8, Action<int> changePage)
    {
        car=controller;setPage=changePage;
        if(car==null)return;
        lights=car.GetComponent<NeonVehicleLightingSystem>();walker=car.GetComponent<GarageFirstPerson>();
        tuning=car.GetComponent<VehicleTuning>();follow=FindFirstObjectByType<PrototypeFollowCamera>();
        map=FindFirstObjectByType<NeonWorldMap>();pause=FindFirstObjectByType<NeonPauseMenu>();
        displayPoint=m8?new Vector3(.015f,.242f,.420f):new Vector3(-.035f,.068f,.342f);
        displayHalfWidth=m8?.17f:.074f;displayHalfHeight=m8?.058f:.043f;
        physicalSwitch=m8?new Vector3(.04f,.15f,.50f):new Vector3(-.61f,-.005f,.48f);
        physicalAction=m8?Control.Hazard:Control.Headlights;
    }

    public void ConfigureGt3Rs(PrototypeCarController controller, Action<int> changePage)
    {
        Configure(controller, false, changePage);
        // Center and dimensions measured from the GT3's original PCM mesh.
        displayPoint = new Vector3(.044f, .154f, .433f);
        displayHalfWidth = .166f; displayHalfHeight = .056f;
        showPhysicalHotspot = false;
    }

    public bool Perform(Control control)
    {
        if(car==null)return false;
        switch(control)
        {
            case Control.Display:
                if(setPage==null)return false;page=(page+1)%2;setPage(page);return true;
            case Control.Engine:
                if(car.SpeedKmh>=3f){notice="Motor nur im Stand schalten";noticeUntil=Time.unscaledTime+3f;return false;}
                car.EngineRunning=!car.EngineRunning;return true;
            case Control.Headlights: if(lights==null)return false;lights.SetControls(false,false,false,true,false);return true;
            case Control.HighBeam: if(lights==null)return false;lights.SetControls(false,false,false,false,true);return true;
            case Control.Hazard: if(lights==null)return false;lights.SetControls(false,false,true,false,false);return true;
            case Control.Left: if(lights==null)return false;lights.SetControls(true,false,false,false,false);return true;
            case Control.Right: if(lights==null)return false;lights.SetControls(false,true,false,false,false);return true;
            case Control.Map:
                if(map==null)map=FindFirstObjectByType<NeonWorldMap>();
                if(map!=null&&map.TryOpenMap())return true;
                notice="Karte gerade nicht verfügbar";noticeUntil=Time.unscaledTime+3f;return false;
            default:return false;
        }
    }

    private bool Available()
    {
        if(car!=null)
        {
            if(lights==null)lights=car.GetComponent<NeonVehicleLightingSystem>();
            if(walker==null)walker=car.GetComponent<GarageFirstPerson>();
            if(tuning==null)tuning=car.GetComponent<VehicleTuning>();
        }
        if(follow==null)follow=FindFirstObjectByType<PrototypeFollowCamera>();
        if(map==null)map=FindFirstObjectByType<NeonWorldMap>();
        if(pause==null)pause=FindFirstObjectByType<NeonPauseMenu>();
        if(car==null||!car.isActiveAndEnabled||follow==null||!follow.IsFirstPerson||follow.ShowroomActive||
           NeonPauseMenu.IsPaused||(pause!=null&&pause.MainMenuOpen)||(map!=null&&map.IsOpen)||
           (walker!=null&&(walker.IsOnFoot||walker.VehicleMenuOpen))||(tuning!=null&&tuning.ShopOpen))return false;
        return Cursor.lockState!=CursorLockMode.Locked;
    }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if(!Available())return;
        if(marker==null)
        {
            marker=new GUIStyle(GUI.skin.button){fontSize=13,alignment=TextAnchor.MiddleCenter};
            tooltip=new GUIStyle(GUI.skin.box){fontSize=13,alignment=TextAnchor.MiddleCenter};
        }
        var openRect=new Rect(14,Screen.height-49,172,30);
        if(GUI.Button(openRect,panel?"Cockpit schließen":"Cockpit bedienen"))panel=!panel;
        if(!panel)return;
        float x=14,y=Screen.height-320;GUI.Box(new Rect(x,y,222,260),"Cockpit");
        if(GUI.Button(new Rect(x+10,y+28,202,25),"Bildschirm umschalten"))Perform(Control.Display);
        if(GUI.Button(new Rect(x+10,y+56,202,25),car.EngineRunning?"Motor ausschalten":"Motor starten"))Perform(Control.Engine);
        if(GUI.Button(new Rect(x+10,y+84,98,25),lights!=null&&lights.HeadlightsOn?"Licht: an":"Licht: aus"))Perform(Control.Headlights);
        if(GUI.Button(new Rect(x+112,y+84,98,25),lights!=null&&lights.HighBeamOn?"Fern: an":"Fern: aus"))Perform(Control.HighBeam);
        if(GUI.Button(new Rect(x+10,y+112,202,25),lights!=null&&lights.HazardOn?"Warnblinker: an":"Warnblinker: aus"))Perform(Control.Hazard);
        if(GUI.Button(new Rect(x+10,y+140,98,25),"Blinker links"))Perform(Control.Left);
        if(GUI.Button(new Rect(x+112,y+140,98,25),"Blinker rechts"))Perform(Control.Right);
        if(GUI.Button(new Rect(x+10,y+168,202,25),"Weltkarte öffnen"))Perform(Control.Map);
        GUI.Label(new Rect(x+10,y+199,202,49),Time.unscaledTime<noticeUntil?notice:
            showPhysicalHotspot?"Markierungen am Bildschirm und Schalter sind ebenfalls anklickbar.":"Der Bildschirm ist ebenfalls anklickbar.");
        if(!Input.GetMouseButton(1))
        {
            Hotspot(displayPoint,Control.Display,"Display");
            if(showPhysicalHotspot)Hotspot(physicalSwitch,physicalAction,physicalAction==Control.Hazard?"Warnblinker":"Licht");
        }
    }
    private void Hotspot(Vector3 local,Control action,string name)
    {
        Camera camera=follow!=null?follow.GetComponent<Camera>():null;
        if(camera==null)camera=Camera.main;
        if(camera==null||car==null)return;
        Vector3 p=camera.WorldToScreenPoint(car.transform.TransformPoint(local));
        if(p.z<=camera.nearClipPlane||p.x<0||p.x>Screen.width||p.y<0||p.y>Screen.height)return;
        Rect hit=new Rect(p.x-11,Screen.height-p.y-11,22,22);
        if(action==Control.Display)
        {
            Vector3 h=camera.WorldToScreenPoint(car.transform.TransformPoint(local+new Vector3(displayHalfWidth,0,0)));
            Vector3 v=camera.WorldToScreenPoint(car.transform.TransformPoint(local+new Vector3(0,displayHalfHeight,0)));
            float w=Mathf.Abs(h.x-p.x),height=Mathf.Abs(v.y-p.y);
            hit=new Rect(p.x-w,Screen.height-p.y-height,w*2,height*2);
            if(GUI.Button(hit,GUIContent.none,GUIStyle.none))Perform(action);
            GUI.Label(new Rect(p.x-11,Screen.height-p.y-11,22,22),"•",marker);
        }
        else if(GUI.Button(hit,new GUIContent("•",name),marker))Perform(action);
        if(hit.Contains(Event.current.mousePosition))GUI.Box(new Rect(hit.x+25,hit.y-2,110,25),name,tooltip);
    }
}
