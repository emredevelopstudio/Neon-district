#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NeonDistrict.LivingCity;
using UnityEngine;
using A = NeonInputBindings.Action;

// Follows the route by the same bound throttle, steering and brake keys as a player.
// All positions, velocities, mission steps and NPC transforms are observations.
internal sealed class NeonChapterThreeRoadDriver : IDisposable
{
    readonly PrototypeCarController car;
    readonly Rigidbody body;
    readonly Camera view;
    readonly NeonChapterThreeContactWitness contact;
    readonly StreamWriter trace;
    readonly float[] playerTravel = new float[4];
    readonly float[] leaderTravel = new float[4];
    readonly float[] inViewSeconds = new float[4];
    readonly List<KeyCode> keys = new List<KeyCode>(3);
    readonly RaycastHit[] hits = new RaycastHit[20];
    readonly KeyCode gas = NeonInputBindings.Key(A.DriveForward);
    readonly KeyCode brake = NeonInputBindings.Key(A.DriveReverse);
    readonly KeyCode hold = NeonInputBindings.Key(A.Handbrake);
    readonly KeyCode left = NeonInputBindings.Key(A.SteerLeft);
    readonly KeyCode right = NeonInputBindings.Key(A.SteerRight);
    float steeringPulse;
    double nextReport;

    internal NeonChapterThreeRoadDriver(PrototypeCarController car)
    {
        this.car = car;
        body = car.GetComponent<Rigidbody>();
        view = Camera.main;
        contact = car.gameObject.AddComponent<NeonChapterThreeContactWitness>();
        trace = new StreamWriter(Path.Combine(NeonCareerTestFiles.DirectoryPath, "Konvoifahrt.csv"), false);
        trace.WriteLine("realtime;mission;step;playerX;playerY;playerZ;yaw;speedKmh;playerMetres;routeMetres;routeLength;leaderMetres;leaderX;leaderY;leaderZ;leaderVisible;leaderInCamera;playerRouteMetres;steer;targetSpeedKmh;routeGap;timeScale");
    }
    public void Dispose()
    {
        trace.Dispose();
        if (contact != null) UnityEngine.Object.Destroy(contact);
    }
    internal float PlayerMetres(int mission) => playerTravel[mission];
    internal float LeaderMetres(int mission) => leaderTravel[mission];
    internal float InViewSeconds(int mission) => inViewSeconds[mission];
    internal void BeginHandover(int mission) => contact.ObservePredecessor(mission);
    internal bool TouchedParkedCar => contact.TouchedPredecessor;
    static double Now => Time.realtimeSinceStartupAsDouble;

    internal IEnumerator ApproachMeet(Vector3 destination, int mission = 1)
    {
        double limit = Now + 90;
        float radius = mission == 1 ? 17 : 20;
        while (NeonChapterThreeDriveProbe.FlatDistance(body.position, destination) > radius)
        {
            RequireDriving();
            if (Now > limit) throw new TimeoutException($"Treffvorplatz am Midnight Yard · Spieler {body.position:F1} · Ziel {destination:F1}");
            Vector3 target = destination;
            PassingParkedCar(mission, body.position, ref target);
            Controls(target, TrafficAhead() ? 0 : 8);
            yield return null;
        }
    }
    internal IEnumerator Stop()
    {
        double deadline = Now + 18;
        double settled = 0;
        bool parkingBrake = false;
        double nextSample = Now + 4;
        while (settled < .55)
        {
            RequireDriving();
            float speed = car.SpeedKmh;
            float longitudinal = Vector3.Dot(body.linearVelocity, car.transform.forward) * 3.6f;
            // S doubles as reverse in the automatic transmission. Finish a low-
            // speed stop on B and keep it held, including when the car rolls back.
            if (speed <= 8 || longitudinal < 0) parkingBrake = true;
            NeonInputBindings.SetValidationKeys(parkingBrake ? hold : brake);
            if (Now >= nextSample)
            {
                Debug.Log($"CHAPTER3 HALT · BMW {body.position:F2} · {speed:F2} km/h · längs {longitudinal:F2} · Handbremse {car.HandbrakeInput} · Fahrbremse {car.BrakeInput} · {contact.Description}");
                nextSample = Now + 4;
            }
            if (Now > deadline) throw new TimeoutException($"Bremsweg bis zum Stillstand · {body.position:F2} · {speed:F2} km/h · {contact.Description}");
            settled = speed < .9f ? settled + Time.unscaledDeltaTime : 0;
            yield return null;
        }
        NeonInputBindings.SetValidationKeys(hold);
    }
    internal IEnumerator Follow(NeonSceneAwakens chapter, int mission, float untilLeadMetres, NeonNightRun original = null)
    {
        NeonStoryConvoy Route() => original != null ? original.Convoy : chapter.ObservedDrivePath;
        bool Tracking() => original != null ? original.Tracking : chapter.Tracking;
        int Stage() => original != null ? NeonMissionJournal.Find(NeonNightRun.MissionId)?.step ?? 0 : chapter.Step;
        bool Moving() => original != null ? Stage() == 1 || Stage() == 3 : chapter.ObservedMoving;
        var path = Route();
        if (path == null || path.Length < 35) throw new InvalidOperationException("Konvoi ohne befahrbare Strecke");
        double started = Now, lastProgress = Now, nextBlockReport = Now + 12;
        double limit = Now + 110 + path.Length / 3.5;
        Vector3 previous = body.position;
        Vector3 previousLeader = Vector3.zero;
        Transform previousActor = null;
        float playerProgress = 0, bestLead = path.Distance;
        float first = Mathf.Max(0, path.Distance - 100), last = Mathf.Min(path.Length, path.Distance + 45);
        playerProgress = Project(path, previous, first, last, out _);
        float lastSpeedSample = path.Distance, leaderKmh = 0;
        double speedTime = Now;
        bool captured = false;
        double stoppedSince = -1, reverseUntil = 0, straightenUntil = 0;
        Vector3 reverseStart = Vector3.zero;
        float reverseSteer = 0;
        int reversals = 0;
        while (Tracking() && Moving() && path.Distance < untilLeadMetres)
        {
            RequireDriving();
            if (path != Route()) throw new InvalidOperationException("Konvoi wechselte während laufender Fahrt unerwartet seine Strecke");
            Vector3 here = body.position;
            float travelled = Vector3.Distance(here, previous);
            float dt = Time.unscaledDeltaTime;
            if (travelled > Mathf.Max(2, (car.SpeedKmh / 3.6f + 5) * dt + 1))
                throw new InvalidOperationException($"Positionssprung des Spielers {travelled:F2} m");
            playerTravel[mission] += travelled;
            previous = here;

            Transform actor = original != null ? original.NikoCar : chapter.LeaderVehicle;
            bool visible = (original != null ? original.NikoVisible : chapter.LeaderVisible) && actor != null && actor.gameObject.activeInHierarchy;
            Vector3 actorPosition = visible ? actor.position : Vector3.zero;
            Vector3 screen = visible && view != null ? view.WorldToViewportPoint(actorPosition + Vector3.up * .5f) : Vector3.zero;
            bool inCamera = screen.z > 1 && screen.x > .03f && screen.x < .97f && screen.y > .07f && screen.y < .94f;
            if (inCamera && car.SpeedKmh > 4) inViewSeconds[mission] += dt;
            if (visible && actor == previousActor)
            {
                float step = Vector3.Distance(actorPosition, previousLeader);
                if (step > Mathf.Max(2, 25 * dt + 1)) throw new InvalidOperationException($"Positionssprung des sichtbaren Begleiters {step:F2} m");
                leaderTravel[mission] += step;
            }
            previousActor = visible ? actor : null;
            previousLeader = actorPosition;

            float projected = Project(path, here, Mathf.Max(0, playerProgress - 4),
                Mathf.Min(path.Length, playerProgress + Mathf.Max(20, travelled + 8)), out float lateral);
            playerProgress = reverseUntil > 0 ? projected : Mathf.Max(playerProgress, projected);
            if (path.Distance > bestLead + 1)
            {
                bestLead = path.Distance;
                lastProgress = Now;
            }
            if (Now - lastProgress > 12 && Now >= nextBlockReport && !path.Arrived)
            {
                Vector3 heading = path.Heading * Vector3.forward;
                var nose = path.Position + Vector3.up * .8f + heading * 2.25f;
                int hitsFound = Physics.SphereCastNonAlloc(nose, .48f, heading, hits, 4,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var blockers = new List<string>();
                for (int i = 0; i < hitsFound; i++)
                    if (hits[i].normal.y < .65f && (actor == null || !hits[i].transform.IsChildOf(actor)))
                        blockers.Add($"{hits[i].collider.name} bei {hits[i].point:F2} · Abstand {hits[i].distance:F2}");
                Debug.Log($"CHAPTER3 WAIT · M{mission} bei {path.Distance:F1} m · NPC {path.Position:F2} · Spieler {here:F2} · Hindernisse {string.Join(" / ", blockers)}");
                nextBlockReport = Now + 18;
            }
            if (Now > limit || Now - lastProgress > 60 && !path.Arrived || lateral > 36)
                throw new InvalidOperationException($"Konvoifahrt M{mission}: Strecke {path.Distance:F1}/{path.Length:F1} · Spieler {here:F2} · Spur {playerProgress:F1} · Versatz {lateral:F1} · NPC {actorPosition:F2} · Dauer {Now - started:F1}s");
            if (Now - speedTime >= .3)
            {
                leaderKmh = (path.Distance - lastSpeedSample) * 3.6f / (float)(Now - speedTime);
                lastSpeedSample = path.Distance;
                speedTime = Now;
            }
            float gap = path.Distance - playerProgress;
            float lookahead = Mathf.Clamp(4.6f + car.SpeedKmh * .12f, 4.6f, 11);
            Vector3 target = path.Sample(Mathf.Min(path.Length, playerProgress + lookahead));
            Vector3 near = path.Sample(Mathf.Min(path.Length, playerProgress + 6));
            Vector3 far = path.Sample(Mathf.Min(path.Length, playerProgress + 23));
            float corner = Vector3.Angle(Vector3.ProjectOnPlane(near - here, Vector3.up),
                Vector3.ProjectOnPlane(far - near, Vector3.up));
            float desired = Mathf.Clamp(leaderKmh + (gap - 11) * 1.5f, 0, 61);
            desired = Mathf.Min(desired, Mathf.Lerp(61, 12, Mathf.InverseLerp(8, 58, corner)));
            desired = Mathf.Min(desired, BendSpeed(path, playerProgress));
            // The production keyboard rack and chassis take time to settle after a
            // sweeping bend. Reduce throttle before the car drifts out of its lane.
            desired = Mathf.Min(desired, Mathf.Lerp(46, 21, Mathf.InverseLerp(.65f, 1.9f, lateral)));
            // The interaction radius allows stopping behind the parked leader.
            if (path.Arrived && gap < 11.5f) desired = 0;
            if (visible && NeonChapterThreeDriveProbe.FlatDistance(here, actorPosition) < 6.5f && gap > 0) desired = 0;
            if (playerProgress < 24 && PassingParkedCar(mission, here, ref target)) desired = Mathf.Min(desired, 8);
            if (TrafficAhead()) desired = 0;
            if (Now < straightenUntil) desired = Mathf.Min(desired, 13);
            if (reverseUntil <= 0 && desired > 8 && car.SpeedKmh < 1.2f)
            {
                if (stoppedSince < 0) stoppedSince = Now;
                if (Now - stoppedSince > 2.5)
                {
                    if (++reversals > 7) throw new InvalidOperationException("Keine freie Ausfahrt nach mehreren fahrbaren Korrekturversuchen · " + contact.Description);
                    Vector3 tangent = path.Sample(Mathf.Min(path.Length, playerProgress + 6)) - path.Sample(Mathf.Max(0, playerProgress - 2));
                    float rejoin = Vector3.SignedAngle(car.transform.forward, tangent, Vector3.up);
                    if (Mathf.Abs(rejoin) < 4) rejoin = car.transform.InverseTransformPoint(target).x;
                    if (Mathf.Abs(rejoin) < .1f) rejoin = Vector3.Dot(contact.SurfaceNormal, car.transform.right);
                    reverseSteer = -Mathf.Sign(rejoin);
                    reverseStart = here;
                    reverseUntil = Now + 9;
                    Debug.Log($"CHAPTER3 RANGIEREN · M{mission} · BMW {here:F2} · Spur {playerProgress:F1} m · {contact.Description}");
                    NeonCareerTestFiles.Capture($"Rangieren-M{mission}-{reversals}.png");
                }
            }
            else stoppedSince = -1;
            float steer;
            if (reverseUntil > 0)
            {
                float backingDistance = NeonChapterThreeDriveProbe.FlatDistance(reverseStart, here);
                if (backingDistance >= 4.8f || Now >= reverseUntil)
                {
                    reverseUntil = 0;
                    straightenUntil = Now + 5;
                    stoppedSince = -1;
                    NeonInputBindings.SetValidationKeys(hold);
                    steer = 0;
                }
                else
                {
                    float along = Vector3.Dot(body.linearVelocity, car.transform.forward) * 3.6f;
                    keys.Clear();
                    if (along > -5) keys.Add(brake);
                    if (backingDistance < 3.8f) keys.Add(reverseSteer > 0 ? right : left);
                    NeonInputBindings.SetValidationKeys(keys.ToArray());
                    steer = reverseSteer;
                }
            }
            else steer = Controls(target, desired);
            if (Now >= nextReport)
            {
                trace.WriteLine(FormattableString.Invariant($"{Now:F2};{mission};{Stage()};{here.x:F2};{here.y:F2};{here.z:F2};{car.transform.eulerAngles.y:F1};{car.SpeedKmh:F1};{playerTravel[mission]:F2};{path.Distance:F2};{path.Length:F2};{leaderTravel[mission]:F2};{actorPosition.x:F2};{actorPosition.y:F2};{actorPosition.z:F2};{visible};{inCamera};{playerProgress:F2};{steer:F2};{desired:F1};{gap:F1};{Time.timeScale:F2}"));
                trace.Flush();
                nextReport = Now + .5;
            }
            if (!captured && playerTravel[mission] > 30 && inCamera && car.SpeedKmh > 6)
            {
                captured = true;
                if (mission != 2 || float.IsPositiveInfinity(untilLeadMetres))
                    NeonCareerTestFiles.Capture($"Konvoi-{mission}.png");
            }
            yield return null;
        }
        NeonInputBindings.SetValidationKeys(hold);
        if (!Tracking() && Stage() != 2 && Stage() != 4 && !NeonSceneAwakens.LegacyJourneyUnlocked) throw new InvalidOperationException("Konvoi während der Messfahrt unterbrochen");
    }
    static bool PassingParkedCar(int mission, Vector3 here, ref Vector3 target)
    {
        if (mission < 2) return false;
        // At the club and the works yard the previous driver parks facing north.
        // Pass its rear on the open eastern side before joining the next driver.
        Vector3 bay = mission == 2 ? NeonSceneAwakens.PaperBay : NeonSceneAwakens.RelayBay;
        Vector3 forward = mission == 2 ? Vector3.forward : NeonSceneMeeting.North;
        Vector3 roadward = mission == 2 ? Vector3.right : NeonSceneMeeting.East;
        float longitudinal = Vector3.Dot(here - bay, forward);
        if (longitudinal <= -32 || longitudinal >= 6 || Mathf.Abs(Vector3.Dot(here - bay, roadward)) >= 12) return false;
        target = bay + roadward * 4 + forward * Mathf.Clamp(longitudinal + 4, -4, 10);
        return true;
    }
    static readonly float[] BendPreview = { 0, 8, 18 };
    static float BendSpeed(NeonStoryConvoy path, float progress)
    {
        const float span = 7, lateralAcceleration = 2.8f, braking = 2.6f;
        float limit = 61;
        foreach (float ahead in BendPreview)
        {
            float at = progress + ahead;
            if (at + 2 * span > path.Length) continue;
            Vector3 a = path.Sample(at);
            Vector3 b = path.Sample(at + span);
            Vector3 c = path.Sample(at + 2 * span);
            float angle = Vector3.Angle(Vector3.ProjectOnPlane(b - a, Vector3.up), Vector3.ProjectOnPlane(c - b, Vector3.up));
            float curvature = 2 * Mathf.Sin(.5f * angle * Mathf.Deg2Rad) / span;
            if (curvature > .003f)
                limit = Mathf.Min(limit, 3.6f * Mathf.Sqrt(lateralAcceleration / curvature + 2 * braking * ahead));
        }
        return limit;
    }
    static float Project(NeonStoryConvoy path, Vector3 position, float first, float last, out float deviation)
    {
        float best = first;
        deviation = float.PositiveInfinity;
        var startPoint = path.Sample(first);
        for (float start = first; start < last;)
        {
            float end = Mathf.Min(last, start + 2);
            var endPoint = path.Sample(end);
            Vector3 delta = Vector3.ProjectOnPlane(endPoint - startPoint, Vector3.up);
            Vector3 relative = Vector3.ProjectOnPlane(position - startPoint, Vector3.up);
            float t = Mathf.Clamp01(Vector3.Dot(relative, delta) / Mathf.Max(.00001f, delta.sqrMagnitude));
            float distance = (relative - delta * t).magnitude;
            if (distance < deviation) { best = Mathf.Lerp(start, end, t); deviation = distance; }
            start = end;
            startPoint = endPoint;
        }
        return best;
    }
    bool TrafficAhead()
    {
        Vector3 nose = body.position + Vector3.up * .35f + car.transform.forward * 2.5f;
        float distance = Mathf.Clamp(2 + car.SpeedKmh * .21f, 2.5f, 12);
        int count = Physics.SphereCastNonAlloc(nose, .56f, car.transform.forward, hits,
            distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (hits[i].collider.GetComponentInParent<CityWorldTrafficDriver>() != null ||
                hits[i].collider.GetComponentInParent<CityPedestrian>() != null) return true;
        return false;
    }
    float Controls(Vector3 target, float desired)
    {
        Vector3 relative = car.transform.InverseTransformDirection(Vector3.ProjectOnPlane(target - body.position, Vector3.up));
        float steer = Mathf.Clamp(Mathf.Atan2(5.4f * relative.x, Mathf.Max(1, relative.sqrMagnitude)) * Mathf.Rad2Deg / 26, -1, 1);
        if (relative.z < 0 && relative.sqrMagnitude > 2)
            steer = Mathf.Abs(relative.x) < .15f ? 1 : Mathf.Sign(relative.x);
        if (Mathf.Abs(steer) > .7f) desired = Mathf.Min(desired, 13);
        keys.Clear();
        // S applies reverse torque once the automatic transmission is reversing.
        // Settle the physical car before asking for forward travel after backing.
        float longitudinal = Vector3.Dot(body.linearVelocity, car.transform.forward) * 3.6f;
        if (longitudinal < -.6f) keys.Add(hold);
        else if (desired <= .8f) keys.Add(longitudinal > 4 ? brake : hold);
        else if (car.SpeedKmh < desired - 2f) keys.Add(gas);
        else if (car.SpeedKmh > desired + 1.5f) keys.Add(brake);
        steeringPulse += Mathf.Abs(steer);
        if (steeringPulse >= 1) { keys.Add(steer > 0 ? right : left); steeringPulse -= 1; }
        NeonInputBindings.SetValidationKeys(keys.ToArray());
        return steer;
    }
    void RequireDriving()
    {
        if (!Mathf.Approximately(Time.timeScale, 1) || NeonSaveSystem.PositionRestoreActive ||
            NeonWorldMap.TransitionActive || !car.enabled || body.isKinematic || !float.IsFinite(body.position.x))
            throw new InvalidOperationException($"Unzulässiger Fahrzustand: Position {body.position} · Maßstab {Time.timeScale} · kinematisch {body.isKinematic}");
    }
}

internal sealed class NeonChapterThreeContactWitness : MonoBehaviour
{
    internal string Description { get; private set; } = "kein seitlicher Karosseriekontakt erfasst";
    internal Vector3 SurfaceNormal { get; private set; }
    internal bool TouchedPredecessor { get; private set; }
    string predecessor;
    internal void ObservePredecessor(int mission)
    {
        TouchedPredecessor = false;
        predecessor = mission == 2 ? "Jona · traffic_toyota_yaris" : mission == 3 ? "Niko · story_niko_r34" : null;
    }
    void OnCollisionEnter(Collision collision) => Observe(collision);
    void OnCollisionStay(Collision collision) => Observe(collision);
    void Observe(Collision collision)
    {
        for (int i = 0; i < collision.contactCount; i++)
        {
            var point = collision.GetContact(i);
            if (Mathf.Abs(point.normal.y) > .7f) continue;
            if (!TouchedPredecessor && predecessor != null)
                for (var t = collision.collider.transform; t != null; t = t.parent)
                    if (string.Equals(t.name, predecessor, StringComparison.Ordinal))
                    {
                        TouchedPredecessor = true;
                        Debug.Log($"CHAPTER3 KONTAKT · Abfahrt an {predecessor} bei {point.point:F2}");
                        break;
                    }
            SurfaceNormal = point.normal;
            if (lastCollider != collision.collider || Time.unscaledTime >= updateAt)
            {
                lastCollider = collision.collider;
                updateAt = Time.unscaledTime + 1;
                Description = $"{collision.collider.name} · Kontakt {point.point:F2} · Flächennormale {point.normal:F2}";
            }
            return;
        }
    }
    Collider lastCollider;
    float updateAt;
}
#endif
