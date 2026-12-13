using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using A = NeonInputBindings.Action;

internal static class NeonTerraceDriveChecks
{
    // Observation only. The player uses the Game view and the regular controls.
    internal static IEnumerator ObservePlayer(PrototypeCarController car)
    {
        var walker=car.GetComponent<GarageFirstPerson>();
        var villa=car.GetComponent<VillaGarageTransition>();
        var probe=car.gameObject.AddComponent<NeonTerraceMotionProbe>();
        var pedals=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-remote-pedals")>=0 ?
            car.gameObject.AddComponent<NeonManualTerracePedals>() : null;
        double started=Time.realtimeSinceStartupAsDouble, next=started;
        bool drove=false, ramp=false;
        Debug.Log("TERRACE INTERACTIVE · bereit");
        while(!villa.InFontanelles || villa.IsEntrySequencePlaying || !walker.IsOnFoot)
        {
            if(NeonInputBindings.ValidationInputActive && pedals==null)
                throw new InvalidOperationException("Fremde Testeingabe aktiv");
            drove |= !walker.IsOnFoot && car.SpeedKmh>4;
            ramp |= drove && car.transform.position.x>-980 && car.transform.position.x<-955;
            if(Time.realtimeSinceStartupAsDouble>=next)
            {
                Debug.Log($"TERRACE INTERACTIVE · {car.transform.position:F1} · Kurs {car.transform.eulerAngles.y:F0}° · {car.SpeedKmh:F1} km/h · Fuß {walker.IsOnFoot}");
                next=Time.realtimeSinceStartupAsDouble+8;
            }
            yield return null;
        }
        Require(drove && ramp && probe.LargestStep<1f,"Interaktive Fahrt von der Terrasse bis auf den Stellplatz");
        Debug.Log($"TERRACE INTERACTIVE RESULT · {Time.realtimeSinceStartupAsDouble-started:F1} s inklusive Aufenthalt");
        ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/Stadtterrasse-Interaktiv-Ankunft.png"));
        yield return new WaitForEndOfFrame(); yield return null;
    }
    static void Require(bool ok,string reason)
    {
        if(!ok) throw new InvalidOperationException(reason);
        Debug.Log("TERRACE PASS · "+reason);
    }
    internal static IEnumerator Drive(PrototypeCarController car, NeonWorldMap map) =>
        NeonTerraceDriveProbe.Drive(car, map);

}

// The isolated remote player can inspect the Game camera and send one pedal
// gesture at a time without taking desktop focus from another editor or app.
internal sealed class NeonManualTerracePedals : MonoBehaviour
{
    const string Controls = "Temp/Terrassen-Fahrpult";
    PrototypeCarController car;
    GarageFirstPerson walker;
    float release, nextRead;
    bool releaseIntoStop, reportStop;
    string input, view;
    void Awake()
    {
        car=GetComponent<PrototypeCarController>();
        walker=GetComponent<GarageFirstPerson>();
        Directory.CreateDirectory(Controls);
        input=Path.Combine(Controls,"Pedal.txt");
        view=Path.GetFullPath(Path.Combine(Controls,"Blick.png"));
        if(File.Exists(input)) File.Delete(input);
        NeonInputBindings.BeginValidationInput();
        ScreenCapture.CaptureScreenshot(view);
    }
    void Press(float seconds,bool stop,params A[] actions)
    {
        release=Time.time+seconds; releaseIntoStop=stop; reportStop=true;
        NeonInputBindings.SetValidationKeys(actions.Select(NeonInputBindings.Key).ToArray());
        Debug.Log("TERRACE HAND · "+string.Join("+",actions.Select(k=>k.ToString()))+" · "+seconds.ToString("F2"));
    }
    void Update()
    {
        if(Time.unscaledTime>=nextRead)
        {
            nextRead=Time.unscaledTime+.12f;
            if(File.Exists(input))
            {
                string[] command=File.ReadAllText(input).Trim().Split(' ');
                File.Delete(input);
                float seconds=.7f;
                if(command.Length==2 && (!float.TryParse(command[1],System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out seconds) || !float.IsFinite(seconds) ||
                    seconds<=0 || seconds>5)) return;
                switch(command[0])
                {
                    case "blick": ScreenCapture.CaptureScreenshot(view); return;
                    case "einsteigen": Press(.18f,false,A.Interact); break;
                    case "gas": Press(seconds,true,A.DriveForward); break;
                    case "links": Press(seconds,true,A.DriveForward,A.SteerLeft); break;
                    case "rechts": Press(seconds,true,A.DriveForward,A.SteerRight); break;
                    case "zurueck": Press(seconds,true,A.DriveReverse); break;
                    case "bremse": Press(0,true); break;
                }
            }
        }
        if(Time.time<release)return;
        if(!releaseIntoStop || walker.IsOnFoot)
            NeonInputBindings.SetValidationKeys();
        else
        {
            var brake=car.GearLabel=="R" ? A.DriveForward : A.DriveReverse;
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(car.SpeedKmh>2.5f ? brake : A.Handbrake));
        }
        if(reportStop && car.SpeedKmh<1)
        {
            reportStop=false;
            Debug.Log($"TERRACE HAND STOP · {car.transform.position:F2} · Kurs {car.transform.eulerAngles.y:F1}° · Fuß {walker.IsOnFoot}");
            ScreenCapture.CaptureScreenshot(view);
        }
    }
    void OnDestroy(){NeonInputBindings.EndValidationInput();}
}

