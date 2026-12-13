using UnityEngine;

// Shopping is already committed. The ride owns presentation only, so a reload
// at any shot uses exactly the same funded checkpoint as a skipped ride.
[DefaultExecutionOrder(9100)]
internal sealed class NeonProloguePickup : MonoBehaviour
{
    private static NeonProloguePickup active;
    private static int closedFrame = -1;
    internal static bool Showing => active != null;
    internal static bool ConsumesInput => Showing || closedFrame == Time.frameCount;
    private NeonPrologue flow;
    private GarageFirstPerson walker;
    private NeonStoryMotorist niko;
    private NeonStoryConvoy route;
    private Camera view;
    private Transform parent;
    private Vector3 localPosition, boardingEye;
    private Quaternion localRotation;
    private float elapsed, fade, arrivalHold;
    private double startedAt;
    private bool invited, cassettePlayed, arrived, finishing, placed;
    private NeonPrologueData.Line subtitle;
    private NeonPrologueData.Pickup Ride => NeonPrologueData.Current.pickup;
    private NeonUsedCarMarket.Location Lot => NeonUsedCarMarket.Lot;

    internal static NeonStoryConvoy Plan(NeonGpsRoute gps)
    {
        var ride = NeonPrologueData.Current.pickup;
        var lot = NeonUsedCarMarket.Lot;
        return NeonStoryConvoy.Plan(gps, new[] { ride.stop, ride.roadDeparture },
            new[] { ride.roadDeparture, lot.road }, new[] { lot.origin, lot.origin + lot.Rotation * ride.marketStop }, 0);
    }

    internal void Begin(NeonPrologue owner, GarageFirstPerson pedestrian)
    {
        active = this;
        startedAt = Time.realtimeSinceStartupAsDouble;
        flow = owner;
        walker = pedestrian;
        view = Camera.main;
        if (view != null)
        {
            parent = view.transform.parent;
            localPosition = view.transform.localPosition;
            localRotation = view.transform.localRotation;
            view.transform.SetParent(null, true);
        }
        walker.ShowBodyForOutsideCamera(true);
        niko = new NeonStoryMotorist(transform.parent, Ride.invitation.speaker, Ride.model);
        niko.Show(Ride.approach, Quaternion.LookRotation(Ride.stop - Ride.approach), false, 0, true);
        if (NeonEuropeanRoadNetwork.Shared != null)
            route = Plan(new NeonGpsRoute(NeonEuropeanRoadNetwork.Shared));
        subtitle = NeonPrologueData.Current.handoff;
    }

    internal static bool ShouldFinish(NeonPrologueData.Pickup ride, float time, bool skip) =>
        time >= ride.Duration || skip && time >= ride.skipAfter;

    internal void RequestSkip()
    {
        if (ShouldFinish(Ride, (float)(Time.realtimeSinceStartupAsDouble - startedAt), true)) finishing = true;
    }

    private void LateUpdate()
    {
        if (active != this) return;
        var r = Ride;
        float dt = Time.unscaledDeltaTime;
        // A cold asset or streamed neighbourhood can stall a frame. Keep the spoken
        // shots visible and leave the skip key on its independent real-time clock.
        if (niko?.Seated == true || Time.realtimeSinceStartupAsDouble - startedAt >= r.castWaitSeconds)
            elapsed += Mathf.Min(dt, Time.maximumDeltaTime);
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Escape)) RequestSkip();
        if (ShouldFinish(r, elapsed, false) || view == null) finishing = true;
        if (finishing)
        {
            fade = Mathf.MoveTowards(fade, placed ? 0f : 1f, dt / r.fadeSeconds);
            if (!placed && fade >= 1f)
            {
                // The hidden chassis remains the streaming anchor, including on an early skip.
                transform.position = Lot.Exit.position;
                walker.PlayerTransform.gameObject.SetActive(true);
                if (!flow.PlaceShopper())
                {
                    // Scene occupants (e.g. traffic) may briefly obstruct a landing position.
                    arrivalHold += dt;
                    if (arrivalHold > 4f)
                    {
                        RestoreView();
                        if (NeonSaveSystem.Instance.TryLoad(out _))
                        {
                            NeonStartMenu.ContinueAfterReload = true;
                            NeonWorldLoading.ShowStartupCover();
                            UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(gameObject.scene.buildIndex);
                        }
                        else FindAnyObjectByType<NeonPauseMenu>()?.ShowMainMenu(NeonPrologueData.Current.arrivalFailed);
                        active = null;
                        Destroy(this);
                    }
                    return;
                }
                placed = true;
                RestoreView();
                NeonWorldAmbience.StopRadioVoice();
                if (cassettePlayed) NeonWorldAmbience.StopTapeVoice();
            }
            if (placed && fade <= 0f) { closedFrame = Time.frameCount; active = null; Destroy(this); }
            return;
        }
        var direction = Quaternion.LookRotation(r.stop - r.approach);
        float t = Mathf.Clamp01(elapsed / r.approachSeconds);
        Vector3 position = Vector3.Lerp(r.approach, r.stop, t * (2f - t));
        var rotation = direction;
        float glance = 0f;
        var foot = walker.PlayerTransform;
        if (elapsed >= r.approachSeconds && !invited)
        {
            invited = true;
            Speak(r.invitation);
        }
        if (elapsed < r.BoardAt)
        {
            var eye = r.stop + direction * r.pickupCamera;
            Look(eye, Vector3.Lerp(position, foot.position, .25f) + Vector3.up);
            boardingEye = foot.position + Vector3.up * 1.58f;
        }
        else if (elapsed < r.DriveAt)
        {
            t = Mathf.SmoothStep(0, 1, (elapsed - r.BoardAt) / r.boardingSeconds);
            var seat = r.stop + direction * r.passengerEye;
            foot.gameObject.SetActive(false);
            Look(Vector3.Lerp(boardingEye, seat, t), seat + direction * Vector3.forward * 6f);
        }
        else
        {
            foot.gameObject.SetActive(false);
            float drive = Mathf.Clamp01((elapsed - r.DriveAt) / r.driveSeconds);
            // Three camera cuts show short segments of the actual directed route,
            // at road speed, with a cut to the market approach for the last shot.
            float length = route?.Length ?? 0;
            float station = drive < r.driveCuts.x ? drive * 125f :
                drive < r.driveCuts.y ? length * .48f + (drive - r.driveCuts.x) * 140f :
                length - Mathf.Pow((1f - drive) / (1f - r.driveCuts.y), 1.6f) * 32f;
            position = route?.Sample(station) ?? Lot.origin + Lot.Rotation * r.marketStop;
            rotation = route?.HeadingAt(station) ?? Lot.Rotation;
            transform.position = position + Vector3.up * .8f;
            Vector3 offset = drive < r.driveCuts.x ? r.chaseCamera : r.passengerEye;
            Vector3 cameraPosition = drive < r.driveCuts.y ? position + rotation * offset : Lot.origin + Lot.Rotation * r.yardCamera;
            var target = position + rotation * Vector3.forward * (drive < r.driveCuts.y ? 7f : 0f) + Vector3.up;
            if (drive >= r.driveCuts.x && drive < r.driveCuts.y)
            {
                glance = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(r.driveCuts.x, r.driveCuts.y, drive));
                // The passenger follows Niko's glance across the centre console.
                target = Vector3.Lerp(target, position + rotation * new Vector3(-.20f, 1f, .64f), glance);
            }
            Look(cameraPosition, target);
            if (!cassettePlayed && drive >= r.driveCuts.x && drive < r.driveCuts.y)
            {
                cassettePlayed = true;
                NeonWorldAmbience.PlayNightTape();
                Speak(r.cassette, inCabin: true);
            }
            if (elapsed >= r.ArrivalAt && !arrived)
            {
                arrived = true;
                if (cassettePlayed) NeonWorldAmbience.StopTapeVoice();
                Speak(r.arrival);
            }
        }
        niko.Show(position, rotation, false, elapsed < r.approachSeconds ? (1f-t)*6f :
            elapsed >= r.DriveAt && !arrived ? 9f : 0f, elapsed < r.DriveAt || arrived);
        niko.GlanceAtDeck(glance);
        if (niko.Car != null && niko.Car.TryGetComponent(out Collider collider)) collider.enabled = false;
    }

    private void Look(Vector3 eye, Vector3 target)
    {
        if (view != null) view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, Vector3.up));
    }
    private void Speak(NeonPrologueData.Line line, bool inCabin = false)
    {
        subtitle = line;
        if (inCabin) NeonWorldAmbience.PlayCabinVoice(line.id);
        else NeonWorldAmbience.PlayRadioVoice(line.id);
        NeonPrologueData.Archive(NeonMissionJournal.Current, line);
        NeonSaveSystem.RequestAutosave();
    }
    private void RestoreView()
    {
        if (walker != null && walker.PlayerTransform != null)
        {
            walker.PlayerTransform.gameObject.SetActive(true);
            walker.ShowBodyForOutsideCamera(false);
        }
        if (view != null && parent != null)
        {
            view.transform.SetParent(parent, false);
            view.transform.SetLocalPositionAndRotation(localPosition, localRotation);
            parent = null;
        }
        niko?.Clear();
        niko = null;
    }
    private void OnGUI()
    {
        if (active != this || Event.current.type != EventType.Repaint) return;
        GUI.depth = -900;
        float w = Screen.width, h = Screen.height, bar = h * .12f;
        NeonGarageMenuTheme.Initialize();
        NeonGarageMenuTheme.Fill(new Rect(0, 0, w, bar), Color.black);
        NeonGarageMenuTheme.Fill(new Rect(0, h - bar, w, bar), Color.black);
        if (subtitle != null)
        {
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true,
                fontSize = Mathf.Clamp(Mathf.RoundToInt(h / 42), 14, 32) };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(w*.08f, h-bar, w*.84f, bar), subtitle.speaker + "  ·  " + subtitle.text, style);
        }
        if (Time.realtimeSinceStartupAsDouble - startedAt >= Ride.skipAfter)
            GUI.Label(new Rect(w*.65f, bar*.28f, w*.34f, bar*.55f), Ride.skipHint);
        if (fade > 0) NeonGarageMenuTheme.Fill(new Rect(0, 0, w, h), new Color(0,0,0,fade));
    }
    private void OnDestroy()
    {
        RestoreView();
        if (active == this) active = null;
    }
}
