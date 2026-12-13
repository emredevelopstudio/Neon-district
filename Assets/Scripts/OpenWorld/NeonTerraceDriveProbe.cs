#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using A = NeonInputBindings.Action;

internal static class NeonTerraceDriveProbe
{
    static void Require(bool ok,string reason)
    {
        if(!ok) throw new InvalidOperationException(reason);
        Debug.Log("TERRACE PASS · "+reason);
    }
    internal static IEnumerator Drive(PrototypeCarController car, NeonWorldMap map)
    {
        var intro=NeonFirstDrive.Active;
        double start=intro.StartedAt;
        var walker=car.GetComponent<GarageFirstPerson>();
        var villa=car.GetComponent<VillaGarageTransition>();
        var body=car.GetComponent<Rigidbody>();
        var movement=car.gameObject.AddComponent<NeonTerraceMotionProbe>();
        Camera camera=Camera.main;
        var initialCamera=camera.transform.position;
        Require(intro.OpeningShot && walker.IsOnFoot && Vector3.Distance(walker.PlayerTransform.position,body.position)<3 &&
            Vector3.Angle(car.transform.forward,Vector3.right)<3, "Parkplatz, Fahrertür und Ausrichtung nach Osten");
        Require(Physics.RaycastAll(NeonFirstDrive.Departure+Vector3.up,Vector3.down,3)
            .Any(h=>h.collider.name=="Haltebucht am Boulevard" && Mathf.Abs(h.point.y-NeonFontanellesLookout.ReturnBay.y)<.03f),
            "Parkbucht am Boulevard trägt den Startplatz");
        var skyline=camera.WorldToViewportPoint(NeonFontanellesLookout.Skyline);
        Require(skyline.z>0 && skyline.x>.05f && skyline.x<.95f && skyline.y>.05f && skyline.y<.95f,
            "Skyline im ersten Kamerabild");
        NeonCareerTestFiles.Capture("Stadtterrasse-Auftakt.png");
        var route=map.ActiveGuidance;
        var terrace=UnityEngine.Object.FindAnyObjectByType<NeonFontanellesLookout>();
        Require(terrace!=null && terrace.GetComponent<MeshRenderer>().sharedMaterials[0]==NeonRoadSurface.Shared,
            "Belvedere mit eigenem Fußzugang");
        Require(route!=null && route.Distance>130 && route.Distance<320,"GPS bis zum Garagentor · "+route?.Distance.ToString("F1")+" m");
        var points=route.WorldPoints.Select(v=>new Vector2(v.x,v.z)).ToArray();
        Debug.Log("TERRACE ROUTE "+string.Join(" ",points.Select(p=>p.ToString("F1"))));
        var lengths=new float[points.Length];
        for(int i=1;i<points.Length;i++) lengths[i]=lengths[i-1]+Vector2.Distance(points[i-1],points[i]);
        float distance=0,progress=0,steerPulse=0, maxSpeed=0;
        Vector3 previous=body.position;
        double reportAt=0;
        var keys=new List<KeyCode>(2);
        NeonInputBindings.BeginValidationInput();
        try
        {
            bool framed=false;
            while(intro.OpeningShot)
            {
                if(Time.realtimeSinceStartupAsDouble-start>12) throw new TimeoutException("Kameraübergabe");
                if(!framed && Time.realtimeSinceStartupAsDouble-start>=2.05)
                {
                    // The walker handles mouse input during Update. Sample the
                    // rendered pose after the film camera's LateUpdate.
                    yield return new WaitForEndOfFrame();
                    NeonCareerTestFiles.Capture("Stadtterrasse-Fahrzeug.png");
                    bool inFrame=true;
                    foreach(float x in new[]{-1f,1f}) foreach(float z in new[]{-2.25f,2.25f})
                    {
                        Vector3 corner=camera.WorldToViewportPoint(car.transform.TransformPoint(new Vector3(x,.45f,z)));
                        inFrame &= corner.z>0 && corner.x>.015f && corner.x<.985f && corner.y>.04f && corner.y<.90f;
                    }
                    Require(inFrame,"BMW im Fahrzeugschwenk"); framed=true;
                    Require(walker.PlayerTransform.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r=>r.enabled &&
                        r.sharedMaterials.Any(m=>m!=null && m.name.EndsWith(".body",StringComparison.Ordinal))),
                        "Vollständige Spielerfigur in der Außenaufnahme");
                }
                yield return null;
            }
            Require(framed && Vector3.Distance(initialCamera,camera.transform.position)>3 && (camera.transform.position-walker.PlayerTransform.position).magnitude<2,
                "Kamerafahrt endet beim Spieler am BMW");
            NeonCareerTestFiles.Capture("Stadtterrasse-BMW.png");
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(A.Interact));
            yield return null; yield return null;
            NeonInputBindings.SetValidationKeys();
            Require(!walker.IsOnFoot && car.enabled && car.EngineRunning,"Über belegte Interaktionstaste eingestiegen");
            while(!villa.InFontanelles)
            {
                float elapsed=(float)(Time.realtimeSinceStartupAsDouble-start);
                Vector3 now=body.position;
                if(!Mathf.Approximately(Time.timeScale,1) || NeonSaveSystem.PositionRestoreActive || NeonWorldMap.TransitionActive ||
                    elapsed>120 || !float.IsFinite(now.x))
                    throw new InvalidOperationException($"Fahrprüfung bei {elapsed:F1} s · Position {now} · Maßstab {Time.timeScale}");
                float step=Vector3.Distance(now,previous);
                if(step>Mathf.Max(2f,(car.SpeedKmh/3.6f+3)*Time.unscaledDeltaTime+1))
                    throw new InvalidOperationException("Positionssprung "+step+" m");
                distance+=step;previous=now;maxSpeed=Mathf.Max(maxSpeed,car.SpeedKmh);
                if(!villa.IsEntrySequencePlaying)
                {
                    var here=new Vector2(now.x,now.z);
                    float best=float.PositiveInfinity;
                    for(int i=1;i<points.Length;i++)
                    {
                        if(lengths[i]<progress-2 || lengths[i-1]>progress+15) continue;
                        var delta=points[i]-points[i-1];
                        if(delta.sqrMagnitude<.0001f) continue;
                        float t=Mathf.Clamp01(Vector2.Dot(here-points[i-1],delta)/delta.sqrMagnitude);
                        float deviation=(here-points[i-1]-t*delta).sqrMagnitude;
                        if(deviation<best){best=deviation;progress=Mathf.Max(progress,Mathf.Lerp(lengths[i-1],lengths[i],t));}
                    }
                    Vector2 Ahead(float metres)
                    {
                        float at=progress+metres;
                        for(int i=1;i<points.Length;i++) if(lengths[i]>=at)
                            return Vector2.Lerp(points[i-1],points[i],Mathf.InverseLerp(lengths[i-1],lengths[i],at));
                        return points[points.Length-1];
                    }
                    float remaining=lengths[lengths.Length-1]-progress;
                    var target=Ahead(remaining<20 ? 3.2f : Mathf.Clamp(car.SpeedKmh*.20f,4.4f,7));
                    var direction=car.transform.InverseTransformDirection(new Vector3(target.x-now.x,0,target.y-now.z));
                    float steer=Mathf.Clamp(Mathf.Atan2(2*2.7f*direction.x,Mathf.Max(1,direction.sqrMagnitude))*Mathf.Rad2Deg/26,-1,1);
                    var v1=Ahead(6)-here;var v2=Ahead(18)-Ahead(6);
                    float speed=remaining<19 ? 8 : Mathf.Lerp(29,12,Mathf.InverseLerp(8,55,Vector2.Angle(v1,v2)));
                    if(Mathf.Abs(steer)>.72f) speed=Mathf.Min(13,speed);
                    keys.Clear();
                    float gap=5+car.SpeedKmh*.35f;
                    var nose=now+Vector3.up*.35f+car.transform.forward*2.4f;
                    bool traffic=Physics.SphereCast(nose,.8f,car.transform.forward,out var obstacle,gap,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                        obstacle.collider.GetComponentInParent<NeonDistrict.LivingCity.CityWorldTrafficDriver>()!=null;
                    if(traffic) keys.Add(NeonInputBindings.Key(car.SpeedKmh>1.5f ? A.DriveReverse : A.Handbrake));
                    else if(car.SpeedKmh<speed-.6f) keys.Add(NeonInputBindings.Key(A.DriveForward));
                    else if(car.SpeedKmh>speed+2) keys.Add(NeonInputBindings.Key(A.DriveReverse));
                    steerPulse+=Mathf.Abs(steer);
                    if(steerPulse>=1){keys.Add(NeonInputBindings.Key(steer>0?A.SteerRight:A.SteerLeft));steerPulse-=1;}
                    NeonInputBindings.SetValidationKeys(keys.ToArray());
                    if(elapsed>=reportAt)
                    {
                        Debug.Log($"TERRACE DRIVE {elapsed:F1}s · {now:F2} · yaw {car.transform.eulerAngles.y:F0} · {car.SpeedKmh:F1} km/h · rest {remaining:F1} · steer {steer:F2} · gps {map.ActiveGuidance!=null}");
                        reportAt=elapsed+3;
                    }
                }
                else NeonInputBindings.SetValidationKeys();
                yield return null;
            }
            double arrived=Time.realtimeSinceStartupAsDouble-start;
            while(villa.IsEntrySequencePlaying || NeonFirstDrive.Active!=null)
            {
                if(Time.realtimeSinceStartupAsDouble-start>120) throw new TimeoutException("Abschluss in der Garage");
                yield return null;
            }
            Require(walker.IsOnFoot && !map.HasWaypoint && distance>130 && arrived<120,"Fontanelles erreicht und ausgestiegen");
            var selection=car.GetComponent<VillaVehicleSelection>();
            Require(selection.TryGetActiveParkingPose(out var bay,out var rotation) && Vector3.Distance(body.position,bay)<.1f &&
                Quaternion.Angle(body.rotation,rotation)<1 && movement.LargestStep<.8f,
                $"Kontinuierlich bis zum gespeicherten Stellplatz · größter Physikschritt {movement.LargestStep:F3} m");
            NeonCareerTestFiles.Capture("Stadtterrasse-Ankunft.png");
            string homeName = NeonVillaGarageStorage.UsesStarterCaravan ? "Wohnhof Fontanelles" : "Fontanelles House";
            Require(NeonSaveSystem.Instance.TrySave(out var message) && NeonSaveSystem.Instance.TryGetMenuSummary(out var summary) &&
                summary.Location==homeName && NeonSaveSystem.Instance.TryLoad(out _),"Gespeicherten Standort "+homeName+" erneut geladen · "+message);
            Debug.Log($"TERRACE RESULT · Garage {arrived:F2} s · Ende {Time.realtimeSinceStartupAsDouble-start:F2} s · {distance:F1} m · Spitze {maxSpeed:F1} km/h · timeScale 1 · gebundene Tasten + Serienphysik");
            yield return null;
        }
        finally { NeonInputBindings.EndValidationInput(); }
    }
}

[DefaultExecutionOrder(10000)]
internal sealed class NeonTerraceMotionProbe : MonoBehaviour
{
    Rigidbody body;
    Vector3 previous;
    internal float LargestStep {get; private set;}
    void Awake() { body=GetComponent<Rigidbody>(); previous=body.position; }
    void FixedUpdate()
    {
        LargestStep=Mathf.Max(LargestStep,Vector3.Distance(previous,body.position));
        previous=body.position;
    }
}

#endif
