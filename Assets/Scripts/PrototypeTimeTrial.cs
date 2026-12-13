#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using UnityEngine;
using System;

// A short, repeatable time trial along the prototype's straight road.
// Markers are visual only; crossing the current gate advances the challenge.
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class PrototypeTimeTrial : MonoBehaviour
{
    // Assign a material asset in the scene so the build includes its shader.
    public Material gateMaterial;
    // Existing prototype scenes keep their automatic trial. The open world
    // explicitly enables this option so free driving is the default.
    public bool requireManualStart;
    private static readonly float[] GateDistances = { 15f, 35f, 55f };
    private const float GateHalfWidth = 6.5f;
    private Vector3 origin;
    private Vector3 forward;
    private Vector3 right;
    private Vector3 previousPosition;
    private Rigidbody body;
    private PrototypeCarController car;
    private NeonRidgeSession ridgeSession;
    private NeonRingSession ringSession;
    private NeonSuzukaLapTimer suzukaTimer;
    private GameObject marker;
    private Material markerMaterial;
    private bool ownsMarkerMaterial;
    private GUIStyle textStyle;
    private int nextGate;
    private float elapsed;
    private bool running;
    private bool finished;
    private bool modeActive;
    private NeonVillaPresence onlineTrial;
    private string onlineVehicle, onlineNotice;
    private double previousSampleTime, startTime, onlineNoticeUntil;
    private float previousSpeed;
    private bool invalid;
    private NeonLapRules rules = new NeonLapRules();
    public Vector3 TrialOrigin => origin;
    public Vector3 TrialForward => forward;
    public bool IsModeActive => modeActive;
    public bool IsFinished => finished;
    private bool AtSuzuka => body != null && NeonSuzukaLapTimer.OwnsTimeTrialAt(body.position);

    // The old world challenge must neither react to T nor render over the
    // track selection. Checking before AtSuzuka also preserves its state.
    private bool RaceSelectionOpen()
    {
        if (ridgeSession == null) ridgeSession = GetComponent<NeonRidgeSession>();
        if (ringSession == null) ringSession = GetComponent<NeonRingSession>();
        if (suzukaTimer == null && gameObject.scene.path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity")
            suzukaTimer = FindAnyObjectByType<NeonSuzukaLapTimer>();
        return (ridgeSession != null && ridgeSession.MenuOpen) ||
            (ringSession != null && ringSession.MenuOpen) ||
            (suzukaTimer != null && suzukaTimer.RaceMenuOpen);
    }

    private void Start()
    {
        body = GetComponent<Rigidbody>();
        car = GetComponent<PrototypeCarController>();
        origin = transform.position;
        forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        right = Vector3.Cross(Vector3.up, forward);
        CreateMarker();
        modeActive = !requireManualStart;
        ResetTrial();
    }

    private void Update()
    {
        if (NeonPrologueData.Pending || NeonCustomerDeliveryController.LoanRunning) return;
        if (RaceSelectionOpen()) return;
        var walker = GetComponent<GarageFirstPerson>();
        var tuning = GetComponent<VehicleTuning>();
        if (AtSuzuka)
        {
            if (modeActive) SetTimeTrialActive(false);
            return;
        }
        if (tuning != null && tuning.ShopOpen) return;
        if (requireManualStart && (walker == null || !walker.IsOnFoot) && NeonInputBindings.GetDown(NeonInputBindings.Action.TimeTrial)) SetTimeTrialActive(!modeActive);
        if (!modeActive) return;
        if (finished) return;
        NeonRankedClient.Observe("trial", GetComponent<VillaVehicleSelection>()?.ActiveVehicleId ?? "bmw", car, body.position, running);
        UpdateScoredTrial();
    }

    private void UpdateScoredTrial()
    {
        double now=NeonRaceClock.Now;
        Vector3 current=body.position;
        float before=Vector3.Dot(previousPosition-origin,forward),after=Vector3.Dot(current-origin,forward);
        double dt=now-previousSampleTime;
        if(Vector3.Distance(current,previousPosition)>155*Math.Max(.001,dt)+4 || !Mathf.Approximately(Time.timeScale,1f))invalid=true;
        if(onlineTrial!=null && (!onlineTrial.CanDriveOnlineTrial || onlineTrial.SelectedVehicle!=onlineVehicle))invalid=true;
        if(!running && before<1 && after>=1 && Mathf.Abs(Vector3.Dot(current-origin,right))<=GateHalfWidth)
        {running=true;startTime=CrossingTime(now,before,after,1);}
        if(running)
        {
            elapsed=(float)(now-startTime);
            rules.Sample(current,after,100000,NeonLapRules.OutsideWheels(car,p=>Mathf.Abs(Vector3.Dot(p-origin,right))<=GateHalfWidth+.18f),now,Mathf.Approximately(Time.timeScale,1f));
            invalid|=rules.Invalid;
            foreach(float distance in GateDistances)
                if(before>distance && after<=distance)invalid=true;
            while(nextGate<GateDistances.Length && before<GateDistances[nextGate] && after>=GateDistances[nextGate])
            {
                float distance=GateDistances[nextGate];
                float t=(distance-before)/(after-before);Vector3 crossing=Vector3.Lerp(previousPosition,current,t);
                if(Mathf.Abs(Vector3.Dot(crossing-origin,right))>GateHalfWidth || Mathf.Abs(crossing.y-origin.y)>3)invalid=true;
                nextGate++;
                if(nextGate<GateDistances.Length){PositionMarker();continue;}
                elapsed=(float)(CrossingTime(now,before,after,distance)-startTime);finished=true;marker.SetActive(false);
                if(!invalid && onlineTrial==null && NeonVillaPresence.Active==null && !NeonSaveSystem.IsDiagnosticRun && NeonSaveSystem.SessionRunning)
                {
                    string id=GetComponent<VillaVehicleSelection>()?.ActiveVehicleId??"bmw";
                    NeonRaceLeaderboard.Record("trial",id,elapsed,rules.Penalty,NeonRaceLeaderboard.CurrentClass(car));
                    int result=Mathf.RoundToInt((elapsed+(float)rules.Penalty)*1000),old=PlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey,0);
                    if(old==0 || result<old){PlayerPrefs.SetInt(NeonSaveSystem.TrialBestKey,result);PlayerPrefs.Save();}
                    NeonSaveSystem.RequestAutosave();
                }
            }
        }
        previousPosition=current;previousSampleTime=now;previousSpeed=body.linearVelocity.magnitude;
    }

    public void ResetTrial()
    {
        if (onlineTrial != null && !CanStartOnline(onlineTrial))
        {
            modeActive = false;
            onlineTrial = null;
        }
        nextGate = 0; invalid = false; rules.Reset(); NeonRankedClient.CancelAttempt();
        elapsed = 0f;
        running = false;
        finished = false;
        previousPosition = body.position;
        previousSampleTime = NeonRaceClock.Now;
        previousSpeed = body.linearVelocity.magnitude;
        if (marker != null)
        {
            marker.SetActive(modeActive);
            if (modeActive) PositionMarker();
        }
    }

    public void SetTimeTrialActive(bool active)
    {
        var online = NeonVillaPresence.Active;
        if (active && online != null && !CanStartOnline(online))
        {
            MarkStart();
            ShowOnlineNotice("Am GPS-Ziel anhalten und in Richtung der Strecke ausrichten.");
            return;
        }
        onlineTrial = active ? online : null;
        onlineVehicle = onlineTrial != null ? onlineTrial.SelectedVehicle : null;
        modeActive = active;
        ResetTrial();
    }

    internal bool MarkStart()
    {
        var map = FindAnyObjectByType<NeonWorldMap>();
        if (body == null || map == null) return false;
        map.SetWaypoint(new Vector2(origin.x, origin.z));
        return true;
    }

    private bool CanStartOnline(NeonVillaPresence online)
    {
        if (body == null || car == null || !car.isActiveAndEnabled || !online.CanDriveOnlineTrial ||
            NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading || car.SpeedKmh > 7f) return false;
        Vector3 offset = body.position - origin;
        float distance = Vector3.Dot(offset, forward);
        return distance >= -4f && distance <= .75f && Mathf.Abs(Vector3.Dot(offset, right)) < GateHalfWidth - 1f &&
            Mathf.Abs(offset.y) < 3f && Vector3.Dot(transform.forward, forward) > .7f;
    }

    private double CrossingTime(double now, float before, float after, float gate) =>
        previousSampleTime + (now - previousSampleTime) * ((gate - before) / (after - before));

    private void ShowOnlineNotice(string text)
    {
        onlineNotice = text;
        onlineNoticeUntil = NeonRaceClock.Now + 5;
    }

    private void CreateMarker()
    {
        marker = new GameObject("Zeitfahren - nächstes Tor");
        markerMaterial = gateMaterial;
        if (markerMaterial == null)
        {
            // Lit is already used by the environment and thus is retained in the build.
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader != null && shader.isSupported)
            {
                markerMaterial = new Material(shader);
                ownsMarkerMaterial = true;
                if (markerMaterial.HasProperty("_BaseColor")) markerMaterial.SetColor("_BaseColor", new Color(0.1f, 0.95f, 0.8f));
                if (markerMaterial.HasProperty("_Color")) markerMaterial.color = new Color(0.1f, 0.95f, 0.8f);
            }
            else Debug.LogWarning("Zeitfahr-Tor: kein geeigneter Shader gefunden.");
        }
        AddBeam(new Vector3(-GateHalfWidth, 1.5f, 0f), new Vector3(0.25f, 3f, 0.25f));
        AddBeam(new Vector3(GateHalfWidth, 1.5f, 0f), new Vector3(0.25f, 3f, 0.25f));
        AddBeam(new Vector3(0f, 3f, 0f), new Vector3(GateHalfWidth * 2f, 0.2f, 0.25f));
    }

    private void AddBeam(Vector3 position, Vector3 scale)
    {
        GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.transform.SetParent(marker.transform, false);
        beam.transform.localPosition = position;
        beam.transform.localScale = scale;
        Destroy(beam.GetComponent<Collider>());
        if (markerMaterial != null) beam.GetComponent<Renderer>().sharedMaterial = markerMaterial;
    }

    private void PositionMarker()
    {
        Vector3 gate = origin + forward * GateDistances[nextGate];
        marker.transform.SetPositionAndRotation(new Vector3(gate.x, 0.03f, gate.z), Quaternion.LookRotation(forward));
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (RaceSelectionOpen()) return;
        // The driving challenge is not actionable on foot in the villa and
        // would otherwise overlap the showroom's vehicle details.
        var walker = GetComponent<GarageFirstPerson>();
        var tuning = GetComponent<VehicleTuning>();
        if (AtSuzuka || NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading ||
            (tuning != null && tuning.ShopOpen) || (walker != null && walker.IsOnFoot)) return;
        var online = NeonVillaPresence.Active;
        string notice = NeonRaceClock.Now < onlineNoticeUntil ? onlineNotice : null;
        if (requireManualStart && !modeActive)
        {
            if (NeonFirstDrive.ShowingOpening || (!PrototypeDrivingHUD.ControlsOpen && notice==null)) return;
            float s = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
            string action = online == null ? "Zeitfahren starten" : CanStartOnline(online) ? "Online-Zeitfahren starten" : "GPS zum Zeitfahren";
            if (GUI.Button(new Rect(Screen.width - 245f * s, 49f * s, 231f * s, 30f * s), action + " [" + NeonInputBindings.Label(NeonInputBindings.Action.TimeTrial) + "]"))
                SetTimeTrialActive(true);
            if (notice != null) GUI.Box(new Rect(Screen.width - 415f * s, 81f * s, 401f * s, 28f * s), notice);
            return;
        }
        if (!modeActive) return;
        if (textStyle == null)
        {
            textStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            textStyle.normal.textColor = Color.white;
        }
        float scale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
        float width = 250f * scale, height = 98f * scale;
        Rect panel = new Rect(Screen.width - width - 14f * scale, 14f * scale, width, height);
        GUI.Box(panel, GUIContent.none);
        textStyle.fontSize = Mathf.RoundToInt(16f * scale);
        string heading = invalid ? "Versuch ungültig" : finished ? "Ziel erreicht!" : "Zeitfahren: Tor " + (nextGate + 1) + "/" + GateDistances.Length;
        GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 5f * scale, width - 24f * scale, 25f * scale), heading, textStyle);
        string displayTime = NeonRaceLeaderboard.Time(Mathf.RoundToInt(elapsed*1000f)) + " +" + rules.Penalty.ToString("F3") + " s";
        GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 30f * scale, width - 24f * scale, 25f * scale), "Zeit: " + displayTime, textStyle);
        textStyle.fontSize = Mathf.RoundToInt(12f * scale);
        string help = finished ? "Backspace oder Zurücksetzen für Neustart" : "Fahre durch das leuchtende Tor";
        if (onlineTrial != null) help = notice ?? (finished ? onlineTrial.TrialUploadMessage ?? help : help);
        GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 56f * scale, width - 24f * scale, 30f * scale), help, textStyle);
        if (requireManualStart && GUI.Button(new Rect(panel.x, panel.yMax + 5f * scale, width, 28f * scale), "Freies Fahren [" + NeonInputBindings.Label(NeonInputBindings.Action.TimeTrial) + "]"))
            SetTimeTrialActive(false);
    }

    private void OnDestroy()
    {
        if (marker != null) Destroy(marker);
        if (ownsMarkerMaterial && markerMaterial != null) Destroy(markerMaterial);
    }
}
