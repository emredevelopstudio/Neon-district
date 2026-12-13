using UnityEngine;
using Kind=NeonVehicleOpeningCatalog.Kind;

public sealed partial class VehicleTuning
{
    NeonVehicleOpenings vehicleOpenings;
    bool presentationFocus;
    Kind presentationKind;
    int presentationControl=-1;
    internal Camera InspectionCamera=>shopCamera;
    internal Vector3 InspectionTarget=>transform.TransformPoint(visualFocus);
    static readonly Rect PresentationControlRect=new Rect(920,130,872,46);
    void PrepareVehicleInspection()
    {
        vehicleOpenings=GetComponent<NeonVehicleOpenings>()??gameObject.AddComponent<NeonVehicleOpenings>();
        vehicleOpenings.EnsureReady();
        if(GetComponent<NeonWorkshopInspectionLighting>()==null)gameObject.AddComponent<NeonWorkshopInspectionLighting>();
    }
    void HandleVehiclePresentationKeys()
    {
        if(vehicleOpenings!=null)
        {
            if(NeonInputBindings.ReadKey(KeyCode.F1,true))ToggleInspectionDoors();
            if(NeonInputBindings.ReadKey(KeyCode.F2,true))ToggleInspectionPanel(Kind.Hood);
            if(NeonInputBindings.ReadKey(KeyCode.F3,true))ToggleInspectionPanel(Kind.Boot);
        }
        if(NeonInputBindings.ReadKey(KeyCode.F4,true))ToggleInspectionVehicleLights();
    }
    void ToggleInspectionVehicleLights()
    {var lamps=GetComponent<NeonVehicleLightingSystem>();if(lamps!=null){lamps.SetControls(false,false,false,true,false);lamps.RefreshLights();}}
    void ToggleInspectionDoors()
    {if(vehicleOpenings.TryToggleDoors()&&workshopPage==WorkshopPage.Optics){presentationFocus=false;SetVisualCamera();}}
    void ToggleInspectionPanel(Kind kind)
    {
        if(!vehicleOpenings.TryToggle(kind)||workshopPage!=WorkshopPage.Optics)return;
        presentationKind=kind;presentationFocus=vehicleOpenings.IsOpen(kind);
        if(!presentationFocus){SetVisualCamera();return;}
        visualTargetYaw=kind==Kind.Hood?-27f:-153f;visualTargetPitch=kind==Kind.Hood?42f:54f;visualTargetRadius=2.9f;
    }
    void ActivatePresentationControl(int index)
    {if(index==0)ToggleInspectionDoors();else if(index==1)ToggleInspectionPanel(Kind.Hood);else if(index==2)ToggleInspectionPanel(Kind.Boot);else ToggleInspectionVehicleLights();}
    bool PresentationButton(int index,Rect area,string label,bool available,bool active)
    {
        Panel(area,index==presentationControl?Blue:active?new Color(.06f,.38f,.56f,.95f):new Color(.04f,.07f,.10f,.9f),2);
        WorkshopLabel(area,label,26,available?Ink:SoftInk,TextAnchor.MiddleCenter,true);
        return available&&GUI.Button(area,GUIContent.none,workshopHit);
    }
    void DrawVehiclePresentationControls()
    {
        var p=vehicleOpenings;
        if(PresentationButton(0,new Rect(920,130,208,46),(workshopUsingPad?"":"F1 · ")+"Türen "+(p!=null&&p.DoorsOpen?"zu":"auf"),p!=null&&p.DoorsAvailable,p!=null&&p.DoorsOpen))ToggleInspectionDoors();
        if(PresentationButton(1,new Rect(1141,130,208,46),(workshopUsingPad?"":"F2 · ")+"Haube "+(p!=null&&p.IsOpen(Kind.Hood)?"zu":"auf"),p!=null&&p.Has(Kind.Hood),p!=null&&p.IsOpen(Kind.Hood)))ToggleInspectionPanel(Kind.Hood);
        if(PresentationButton(2,new Rect(1362,130,208,46),(workshopUsingPad?"":"F3 · ")+"Kofferraum "+(p!=null&&p.IsOpen(Kind.Boot)?"zu":"auf"),p!=null&&p.Has(Kind.Boot),p!=null&&p.IsOpen(Kind.Boot)))ToggleInspectionPanel(Kind.Boot);
        var lamps=GetComponent<NeonVehicleLightingSystem>();
        if(PresentationButton(3,new Rect(1583,130,209,46),(workshopUsingPad?"":"F4 · ")+"Licht "+(lamps!=null&&lamps.HeadlightsOn?"aus":"an"),lamps!=null,lamps!=null&&lamps.HeadlightsOn))ToggleInspectionVehicleLights();
    }
}
