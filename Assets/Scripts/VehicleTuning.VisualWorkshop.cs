using UnityEngine;

public sealed partial class VehicleTuning
{
    private NeonVisualTuning visualTuning;
    private int visualPoint;
    private Vector3 visualFocus;
    private NeonVisualParts.Point visualSelectedPoint;
    private float visualYaw=35f, visualPitch=15f, visualRadius=4.8f;
    private float visualTargetYaw=35f, visualTargetPitch=15f, visualTargetRadius=4.8f;
    private bool visualDrag;
    private Vector2 visualPointer;
    internal bool VisualWorkshopOpen => ShopOpen && (workshopPage==WorkshopPage.Optics || workshopPage==WorkshopPage.VisualPart);
    private void EnterVisualWorkshop()
    {
        PrepareVehicleInspection();
        presentationFocus=false;
        presentationControl=-1;
        if(visualTuning==null)visualTuning=GetComponent<NeonVisualTuning>()??gameObject.AddComponent<NeonVisualTuning>();
        visualTuning.EnsureReady(); visualPoint=0;
        if(shopCamera!=null)
        {
            Vector3 local=transform.InverseTransformPoint(shopCamera.transform.position);
            Vector3 centre=visualTuning.BodyBounds.center;Vector3 d=local-centre;
            visualYaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;visualPitch=Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg;
            visualRadius=Mathf.Max(3f,d.magnitude);visualFocus=centre;
        }
        SetVisualCamera();
    }
    private void OpenVisualPoint(int point)
    {
        presentationControl=-1;
        presentationFocus=false;
        if(visualTuning?.Points==null)return;
        visualPoint=(point+visualTuning.Points.Length)%visualTuning.Points.Length;
        if(!visualTuning.Available(visualTuning.Points[visualPoint].Slot))
        {notice="Für diesen Bereich ist noch kein passendes 3D-Teil freigegeben";noticeUntil=Time.time+3f;SetVisualCamera();return;}
        FinishWorkshopPreview(false,true);
        presentationFocus=false;
        workshopPage=WorkshopPage.VisualPart;SetVisualCamera();
    }
    private void ConfirmVisualPart()
    {
        if (!FinishWorkshopPreview(true, true)) return;
        visualTuning.Refresh(); notice="Optik eingebaut und gespeichert"; noticeUntil=Time.time+2.5f;
    }
    private void BackFromVisual()
    {
        presentationFocus=false;
        FinishWorkshopPreview(false,true);
        if(workshopPage==WorkshopPage.VisualPart)workshopPage=WorkshopPage.Optics;
        else{workshopPage=WorkshopPage.Root;SelectMainCategory(0);}
        SetStationCamera();
    }
    private void ChangeVisualVariant(int direction)
    {
        if(visualTuning?.Points==null)return;
        int category=61+visualTuning.Points[visualPoint].Slot;
        int[] levels=visualTuning.VariantLevels(category-61);
        int current=System.Array.IndexOf(levels,profile.GetLevel(category));
        int next=(Mathf.Max(0,current)+direction+levels.Length)%levels.Length;
        profile.SetPreviewLevel(category,levels[next]);visualTuning.Refresh();
    }
    private void HandleVisualNavigation(WorkshopPadInput pad)
    {
        if(Input.GetMouseButtonDown(0))presentationControl=-1;
        HandleVehiclePresentationKeys();
        int vertical=(NeonInputBindings.ReadKey(KeyCode.DownArrow,true)?1:0)-(NeonInputBindings.ReadKey(KeyCode.UpArrow,true)?1:0);
        if(vertical==0)vertical=pad.Vertical;
        if(vertical<0)presentationControl=Mathf.Max(0,presentationControl);else if(vertical>0)presentationControl=-1;
        if(NeonInputBindings.ReadKey(KeyCode.Escape,true)||pad.Back){if(presentationControl>=0)presentationControl=-1;else BackFromVisual();return;}
        if(NeonInputBindings.ReadKey(KeyCode.Return,true)||pad.Accept){if(presentationControl>=0)ActivatePresentationControl(presentationControl);else if(workshopPage==WorkshopPage.Optics)OpenVisualPoint(visualPoint);else ConfirmVisualPart();return;}
        int delta=(NeonInputBindings.ReadKey(KeyCode.RightArrow,true)?1:0)-(NeonInputBindings.ReadKey(KeyCode.LeftArrow,true)?1:0);
        if(delta==0)delta=pad.Horizontal;
        if(delta!=0)
        {
            if(presentationControl>=0){presentationControl=(presentationControl+delta+4)%4;return;}
            if(workshopPage==WorkshopPage.VisualPart)ChangeVisualVariant(delta);
            else if(visualTuning?.Points!=null){presentationFocus=false;visualPoint=(visualPoint+delta+visualTuning.Points.Length)%visualTuning.Points.Length;SetVisualCamera();}
        }
    }
    private bool VisualPointerOverMenu(Vector2 screen)
    {
        Vector2 p=(screen-WorkshopUiOffset(WorkshopUiScale))/WorkshopUiScale;
        return PresentationControlRect.Contains(p)||p.y>880f || workshopPage==WorkshopPage.VisualPart && p.x<540f;
    }
    private void HandleVisualCameraGesture()
    {
        Event e=Event.current;if(e==null||WorkshopTransitioning)return;
        if(e.type==EventType.MouseDown && e.button==1 && !VisualPointerOverMenu(e.mousePosition))
        {visualDrag=true;visualPointer=e.mousePosition;e.Use();}
        else if(visualDrag && (e.type==EventType.MouseDrag||e.type==EventType.MouseUp))
        {
            Vector2 d=e.mousePosition-visualPointer;visualPointer=e.mousePosition;
            visualTargetYaw+=d.x*.23f;visualTargetPitch=Mathf.Clamp(visualTargetPitch+d.y*.17f,2f,48f);
            if(e.type==EventType.MouseUp)visualDrag=false;e.Use();
        }
        else if(e.type==EventType.ScrollWheel && !VisualPointerOverMenu(e.mousePosition))
        {visualTargetRadius=Mathf.Clamp(visualTargetRadius+e.delta.y*.15f,1.15f,visualTuning.BodyBounds.size.magnitude*1.8f);e.Use();}
    }
    private void SetVisualCamera()
    {
        if(visualTuning==null||!visualTuning.Ready)return;
        if(workshopPage==WorkshopPage.Optics)
        {
            visualTargetYaw=-38f;visualTargetPitch=12f;
            visualTargetRadius=visualTuning.BodyBounds.size.magnitude*1.12f;return;
        }
        var point=visualTuning.PointForView(visualPoint,shopCamera);visualSelectedPoint=point;
        Vector3 d=point.Normal;
        visualTargetYaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
        if(Mathf.Abs(d.z)>.5f)visualTargetYaw+=point.Slot==10?-28f:24f;
        if(point.Slot==2)visualTargetYaw=-28f;
        visualTargetPitch=point.Slot==2?34f:point.Slot==11?6f:point.Slot==12?8f:point.Slot==3||point.Slot==4?8f:15f;
        visualTargetRadius=(point.Slot==3||point.Slot==4?1.7f:point.Slot==11?1.9f:point.Slot==12?2.0f:2.7f)*Mathf.Clamp(visualTuning.BodyBounds.size.z/4.58f,.8f,1.3f);
    }
    private void UpdateVisualCamera()
    {
        if(visualTuning==null||!visualTuning.Ready)return;
        float blend=1f-Mathf.Exp(-4.5f*Time.unscaledDeltaTime);
        var b=vehicleOpenings!=null?vehicleOpenings.InspectionBounds(visualTuning.BodyBounds):visualTuning.BodyBounds;
        Vector3 target=workshopPage==WorkshopPage.Optics?(presentationFocus?vehicleOpenings.InspectionFocus(presentationKind):b.center):visualSelectedPoint.PositionNow(transform);
        visualFocus=Vector3.Lerp(visualFocus,target,blend);
        visualYaw=Mathf.LerpAngle(visualYaw,visualTargetYaw,blend);visualPitch=Mathf.Lerp(visualPitch,visualTargetPitch,blend);visualRadius=Mathf.Lerp(visualRadius,visualTargetRadius,blend);
        Vector3 direction=Quaternion.Euler(-visualPitch,visualYaw,0)*Vector3.forward;
        // Orbit around the whole body, including the transition between opposite
        // ends. Linear interpolation of camera positions would cut through it.
        Vector3 centre=b.center;
        // Ray exit from expanded bounds, not a bounding sphere: wheel closeups
        // remain close even on long cars.
        Bounds envelope=b;envelope.Expand(.55f);
        float near=ExitDistance(envelope,visualFocus,direction);
        Vector3 pos=visualFocus+direction*Mathf.Max(visualRadius,near+.22f);
        if(envelope.Contains(pos))pos=centre+direction*(b.extents.magnitude+.6f);
        Vector3 world=transform.TransformPoint(pos), focus=transform.TransformPoint(visualFocus);
        foreach(var hit in Physics.SphereCastAll(focus,.12f,(world-focus).normalized,Vector3.Distance(world,focus),~0,QueryTriggerInteraction.Ignore))
            if(hit.collider!=null&&!hit.collider.transform.IsChildOf(transform)&&hit.distance>.7f)
            {float dist=hit.distance-.18f;if(dist>near+.2f)world=focus+(world-focus).normalized*Mathf.Min(dist,Vector3.Distance(world,focus));}
        Quaternion look=Quaternion.LookRotation(focus-world,Vector3.up);
        // Keep the detail at the unobstructed right of the parts card.
        if(workshopPage==WorkshopPage.VisualPart)look*=Quaternion.Euler(0f,-11f,0f);
        shopCamera.fieldOfView=40f;shopCamera.nearClipPlane=.06f;
        shopCamera.transform.SetPositionAndRotation(world,look);
    }
    internal static float ExitDistance(Bounds b,Vector3 origin,Vector3 direction)
    {
        float entry=float.NegativeInfinity,exit=float.PositiveInfinity;
        for(int axis=0;axis<3;axis++)
        {
            float d=direction[axis];if(Mathf.Abs(d)<.00001f){if(origin[axis]<b.min[axis]||origin[axis]>b.max[axis])return 0f;continue;}
            float a=(b.min[axis]-origin[axis])/d,c=(b.max[axis]-origin[axis])/d;
            entry=Mathf.Max(entry,Mathf.Min(a,c));exit=Mathf.Min(exit,Mathf.Max(a,c));
        }
        return exit>=Mathf.Max(0f,entry)&&!float.IsInfinity(exit)?exit:0f;
    }
    private void DrawVisualOverview()
    {
        WorkshopLabel(new Rect(128,70,900,52),"OPTIK · FAHRZEUGBEREICH AUSWÄHLEN",32,Ink,bold:true);
        if(visualTuning?.Points==null){WorkshopLabel(new Rect(128,140,900,50),"Fahrzeuggeometrie wird vorbereitet",27,SoftInk);return;}
        for(int i=0;i<visualTuning.Points.Length;i++)
        {
            var pt=visualTuning.PointForView(i,shopCamera);Vector3 world=transform.TransformPoint(pt.PositionNow(transform));
            if(Vector3.Dot(transform.TransformDirection(pt.Normal),(shopCamera.transform.position-world).normalized)<-.15f)continue;
            Vector3 screen=shopCamera.WorldToScreenPoint(world);if(screen.z<=0)continue;
            Vector2 p=(new Vector2(screen.x,Screen.height-screen.y)-WorkshopUiOffset(WorkshopUiScale))/WorkshopUiScale;
            if(p.y<140||p.y>855||p.x<55||p.x>1865)continue;
            bool available=visualTuning.Available(pt.Slot);Rect hit=new Rect(p.x-24,p.y-24,48,48);
            Panel(hit,available?new Color(.02f,.06f,.09f,.85f):new Color(.12f,.12f,.12f,.8f),24);
            Panel(new Rect(p.x-12,p.y-12,24,24),i==visualPoint?Blue:Ink,12);
            if(i==visualPoint||hit.Contains(Event.current.mousePosition))
            {Panel(new Rect(p.x+30,p.y-24,330,48),new Color(.02f,.05f,.08f,.9f));WorkshopLabel(new Rect(p.x+44,p.y-24,305,48),pt.Label,25,available?Ink:SoftInk);}
            if(GUI.Button(hit,GUIContent.none,workshopHit))OpenVisualPoint(i);
        }
        Panel(new Rect(128,884,1664,60),new Color(.03f,.06f,.08f,.85f));
        WorkshopLabel(new Rect(150,890,850,48),visualTuning.Points[visualPoint].Label+" · Klick auf Markierung",28,Ink);
        if(WorkshopButton(new Rect(1440,891,326,46),"Lack & Details",Blue)){workshopPage=WorkshopPage.Parts;SelectMainCategory(3);}
        DrawVisualHints();
    }
    private void DrawVisualPart()
    {
        int slot=visualTuning.Points[visualPoint].Slot, category=61+slot;
        int level=profile.GetLevel(category),saved=profile.GetSavedLevel(category);
        Panel(new Rect(80,120,450,706),new Color(.06f,.085f,.12f,.90f));
        WorkshopLabel(new Rect(104,138,402,75),NeonVisualParts.Names[slot].ToUpperInvariant(),33,Ink,bold:true,wrap:true);
        Line(104,219,402);
        WorkshopLabel(new Rect(104,235,402,80),visualTuning.VariantName(slot,level),29,Ink,wrap:true);
        WorkshopLabel(new Rect(104,325,402,90),level==saved?"Eingebaut":"Vorschau · noch nicht gespeichert",25,level==saved?Gold:Blue,wrap:true);
        string description=visualTuning.Description(slot,level);
        if(slot==3||slot==4)description="Beide Felgen der "+(slot==3?"Vorderachse":"Hinterachse")+" gemeinsam.\nAndere Achse bleibt unverändert.\nReifen und Bremsen bleiben erhalten.";
        WorkshopLabel(new Rect(104,430,402,140),description,25,SoftInk,wrap:true);
        if(WorkshopButton(new Rect(104,590,72,50),"‹",Blue))ChangeVisualVariant(-1);
        int[] variants=visualTuning.VariantLevels(slot);
        WorkshopLabel(new Rect(184,590,242,50),(Mathf.Max(0,System.Array.IndexOf(variants,level))+1)+" / "+variants.Length,28,Ink,TextAnchor.MiddleCenter);
        if(WorkshopButton(new Rect(434,590,72,50),"›",Blue))ChangeVisualVariant(1);
        if(WorkshopButton(new Rect(104,668,402,50),level==saved?"Original / Teil eingebaut":"Einbauen & speichern",Blue))ConfirmVisualPart();
        if(WorkshopButton(new Rect(104,738,402,50),"Abbrechen",new Color(.2f,.28f,.36f)))BackFromVisual();
        if(slot==12)
        {
            var lamps=GetComponent<NeonVehicleLightingSystem>();
            if(lamps!=null)
            {
                Panel(new Rect(80,826,450,70),new Color(.06f,.085f,.12f,.90f));
                if(WorkshopButton(new Rect(104,838,402,42),"Fahrzeuglicht: "+(lamps.PositionLightsOn?"Ein":"Aus"),Blue))
                {lamps.SetControls(false,false,false,true,false);lamps.RefreshLights();}
            }
        }
        DrawVisualHints();
    }
    private void DrawVisualHints()
    {
        DrawVehiclePresentationControls();
        Panel(new Rect(112,956,1696,54),new Color(.02f,.05f,.08f,.88f));
        WorkshopLabel(new Rect(128,960,1000,50),workshopUsingPad?"↑ Fahrzeugaktionen    ↓ Teile    ←→ Wechseln":"Rechte Maustaste · Kamera drehen     Mausrad · Zoom",25,SoftInk);
        if(WorkshopHint(new Rect(1487,956,170,48),workshopUsingPad?"A":"ENTER","Auswählen"))ConfirmWorkshopMenu();
        if(WorkshopHint(new Rect(1680,956,114,48),workshopUsingPad?"B":"ESC","Zurück"))BackFromVisual();
    }
}
