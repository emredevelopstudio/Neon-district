using UnityEngine;

// Installed exclusively by the new-game handoff. Continue always restores its own checkpoint.
[DisallowMultipleComponent]
public sealed class NeonFirstDrive : MonoBehaviour
{
    internal static NeonDestinations.Site Dealer
    {
        get
        {
            foreach (var site in NeonDestinations.All) if (site.Id == "westbogen") return site;
            throw new System.InvalidOperationException("Westbogen fehlt im Ortskatalog.");
        }
    }
    internal static Vector3 Departure => NeonFontanellesLookout.Parking;
    // The first home is owned from arrival. Only the separate housing regression
    // starts directly inside it. Loading an existing save uses its own checkpoint.
    internal static bool StartAtCaravan
    {
        get
        {
#if NEON_CAREER_QA || UNITY_EDITOR
            return System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-starter-home-check") >= 0;
#else
            return false;
#endif
        }
    }
    internal static Vector3 FreshArrival => StartAtCaravan ? NeonFontanellesHouse.Point(new Vector3(-20,.8f,-25)) : Departure;
    internal static float FreshYaw => StartAtCaravan ? 180 : NeonFontanellesLookout.Yaw;
    internal static Vector3 Meeting => NeonDestinations.Meeting.At(-2.5f, NeonDestinations.Meeting.EntryEnd - 21f, NeonDestinations.RoadY);
    internal static Vector3 Home => NeonFontanellesHouse.GpsEntrance;
    internal static readonly Vector3[] Driveway = {
        new Vector3(-20,0,-39), new Vector3(-22.4f,0,-17), new Vector3(-22.4f,0,-8.5f),
        new Vector3(-21.9f,0,-6), new Vector3(-20.5f,0,-3.9f), new Vector3(-18.4f,0,-2.5f),
        new Vector3(-16,0,-2), new Vector3(-13.8f,0,-2) };
    internal static Vector3 GarageDoor => NeonFontanellesHouse.Point(Driveway[Driveway.Length-1]);
    enum Leg { Garage, Parked }
    Leg leg;
    NeonWorldMap map;
    PrototypeFollowCamera follow;
    VillaGarageTransition villa;
    GarageFirstPerson walker;
    VillaVehicleSelection selection;
    VehicleTuning tuning;
    PrototypeTimeTrial trial;
    float elapsed, messageUntil, nextCheck;
    string message, destination;
    bool nearGarage, shot;
    Vector3 eye;
    Quaternion eyeRotation;
    Transform shotCamera;
    const float ShotSeconds=4.2f;
    internal bool OpeningShot => shot;
    internal static bool ShowingOpening => Active!=null && Active.shot;
    bool Speaking => message != null && elapsed < messageUntil;
    internal static bool BlocksInvitation => Active != null && (Active.Speaking ||
        Active.leg == Leg.Garage && Active.villa != null && Active.villa.InFontanelles);
    internal static bool HidesObjective => ShowingOpening || (Active != null && Active.Speaking);
    internal static NeonMissionJournal.Objective Objective
    {
        get
        {
            bool walking = Active != null && Active.walker != null && Active.walker.IsOnFoot;
            var book = NeonPrologueData.ChosenStarter ? NeonPrologueData.Current : null;
            return book == null ? new NeonMissionJournal.Objective("Kapitel 1 · Erste Ausfahrt",
                walking ? "In den BMW einsteigen und zur Garage fahren" : "Zur eigenen Garage in Fontanelles fahren", GarageDoor) :
                new NeonMissionJournal.Objective(book.garageTitle, walking ? book.garageFootObjective : book.garageObjective, GarageDoor);
        }
    }
    internal double StartedAt { get; private set; }
    internal static NeonFirstDrive Active { get; private set; }

    internal void Begin(NeonWorldMap worldMap, PrototypeFollowCamera cameraRig, bool announce = true)
    {
        Active = this;
        map = worldMap;
        follow = cameraRig;
        villa = GetComponent<VillaGarageTransition>();
        walker = GetComponent<GarageFirstPerson>();
        selection = GetComponent<VillaVehicleSelection>();
        tuning = GetComponent<VehicleTuning>();
        trial = GetComponent<PrototypeTimeTrial>();
        leg = Leg.Garage;
        destination = "GPS-Empfehlung  ·  Deine Garage in Fontanelles";
        StartedAt=Time.realtimeSinceStartupAsDouble;
        map?.GuideFirstDrive(GarageDoor);
        if (NeonPrologueData.ChosenStarter)
        {
            var book = NeonPrologueData.Current;
            destination = book.garageObjective;
            if (announce) Phone(book.garage.text, 8f, false);
            return;
        }
        if(walker != null && walker.IsOnFoot && follow != null)
        {
            shotCamera=follow.transform; eye=shotCamera.localPosition; eyeRotation=shotCamera.localRotation; shot=true;
            FrameTerrace(0);
        }
        Phone("Willkommen in Fontanelles. Hier oben hat Niko früher mit seinem Vater gesessen. Der BMW gehört dir. Dein Garagenschlüssel liegt im Handschuhfach.", 8f);
    }

    bool Suspended => NeonPauseMenu.IsPaused || Time.timeScale <= 0 || NeonWorldLoading.IsLoading ||
        NeonDroneMode.IsActive || (map != null && map.IsOpen) || (tuning != null && tuning.ShopOpen) ||
        (villa != null && villa.IsEntrySequencePlaying) || (walker != null && walker.VehicleMenuOpen);

    void Update()
    {
        if (NeonCustomerDeliveryController.LoanRunning) return;
        if (!NeonSaveSystem.SessionRunning || NeonVillaPresence.Active != null || (selection != null && selection.RaceSelectionActive) ||
            (trial != null && trial.IsModeActive))
        { Finish(); return; }
        if (Suspended) return;
        if (Input.GetKeyDown(KeyCode.End)) { Finish(); return; }
        if (leg != Leg.Parked && map != null && !map.FirstDriveWaypoint) { Finish(); return; }
        elapsed += Time.unscaledDeltaTime;
        if (leg == Leg.Parked)
        {
            if (elapsed >= messageUntil) Finish();
            return;
        }
        if (elapsed < nextCheck) return;
        nextCheck = elapsed + .25f;
        if (villa != null && villa.InFontanelles)
        {
            leg = Leg.Parked;
            if (map != null && map.FirstDriveWaypoint) map.ClearWaypoint();
            destination = "Fontanelles  /  Dein Stellplatz";
            Phone(NeonPrologueData.ChosenStarter ? NeonPrologueData.Current.parked : "Das ist dein Platz. Willkommen zu Hause.", 2.5f);
            NeonWorldAmbience.PlayMoment();
            return;
        }
        if (villa != null && villa.InVilla) { Finish(); return; }
        Vector3 p = transform.position;
        if (!nearGarage && leg == Leg.Garage && elapsed > messageUntil && (p - Home).sqrMagnitude < 45f * 45f)
        {
            nearGarage = true;
            destination="Fontanelles  /  Am Ende der Einfahrt rechts ins Tor";
        }
    }

    void LateUpdate()
    {
        if(!shot || Suspended) return;
        if(walker==null || !walker.IsOnFoot || elapsed>=ShotSeconds ||
            NeonInputBindings.Get(NeonInputBindings.Action.DriveForward) ||
            NeonInputBindings.Get(NeonInputBindings.Action.DriveReverse) ||
            NeonInputBindings.Get(NeonInputBindings.Action.SteerLeft) || NeonInputBindings.Get(NeonInputBindings.Action.SteerRight) ||
            Input.GetMouseButton(0) || Mathf.Abs(Input.GetAxisRaw("Mouse X"))+Mathf.Abs(Input.GetAxisRaw("Mouse Y"))>.12f)
        { EndShot(); return; }
        FrameTerrace(elapsed/ShotSeconds);
    }

    void FrameTerrace(float t)
    {
        Vector3 p=transform.position;
        Vector3 eyeWorld=walker.PlayerTransform.TransformPoint(eye);
        Vector3 wide=Vector3.Lerp(p+new Vector3(-8,4.3f,4.7f),p+new Vector3(-6.1f,2.65f,4.4f),Mathf.SmoothStep(0,1,t/.55f));
        float handoff=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.59f,1,t));
        Vector3 position=Vector3.Lerp(wide,eyeWorld,handoff);
        walker.ShowBodyForOutsideCamera((position-eyeWorld).sqrMagnitude>.85f*.85f);
        Quaternion cityView=Quaternion.LookRotation(NeonFontanellesLookout.Skyline-wide);
        Quaternion carView=Quaternion.LookRotation(p+Vector3.up*.4f-position);
        Quaternion frame=Quaternion.Slerp(cityView,carView,Mathf.SmoothStep(0,1,t/.45f));
        shotCamera.SetPositionAndRotation(position,Quaternion.Slerp(frame,walker.PlayerTransform.rotation*eyeRotation,handoff));
    }
    void EndShot()
    {
        if(shot && walker!=null && walker.IsOnFoot && shotCamera!=null)
        {
            walker.ShowBodyForOutsideCamera(false);
            shotCamera.SetLocalPositionAndRotation(eye,eyeRotation);
        }
        shot=false;
    }

    void Phone(string text, float seconds, bool archive = true)
    {
        if (archive) NeonLateShift.LogStory("Mira", text);
        message = text;
        messageUntil = elapsed + seconds;
        if (leg != Leg.Parked) NeonWorldAmbience.PlayPhone();
    }

    void Finish()
    {
        if (map != null && map.FirstDriveWaypoint) map.ClearWaypoint();
        EndShot();
        enabled = false;
        Destroy(this);
    }
    internal static void FinishAfterDistance()
    {
        if (Active != null) Active.Finish();
    }
    void OnDestroy() { EndShot(); if (Active == this) Active = null; }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Suspended || destination == null ||
            (elapsed>=messageUntil && (!nearGarage || (transform.position-Home).sqrMagnitude>45*45))) return;
        bool call=Speaking;
        NeonCareerCaption.Draw(call?"MIRA":"FONTANELLES",call?message:destination,leg==Leg.Parked?null:"Ende · GPS aus");
    }
}
