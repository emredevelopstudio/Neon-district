#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class SkylineRB26TurboDynamicsValidation
{
    static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    static void Hold(SkylineRB26TurboDynamics d, float throttle, float rpm, int steps)
    { for (int i=0; i<steps; i++) d.Step(throttle,rpm,.02f); }
    public static void Run()
    {
        try
        {
            var d=new SkylineRB26TurboDynamics();
            Hold(d,.8f,1200f,100); d.Step(0f,1200f,.02f);
            Require(d.Release==0f,"low-rpm, uncharged lift played release");
            d.Reset(); Hold(d,.7f,4000f,40);
            Require(d.Boost>.1f,"boost did not build under load");
            d.Step(.2f,4000f,.02f);
            Require(d.Release>.99f && d.ReleaseStrength>.45f,"charged lift did not trigger");
            var strength=d.ReleaseStrength;
            Hold(d,.2f,4000f,10); Require(d.Release<1f,"release did not decay");
            Hold(d,.8f,5000f,10); d.Step(0f,5000f,.02f);
            Require(d.Release<.99f,"cooldown allowed retrigger");
            Hold(d,.8f,5000f,50); d.Step(0f,5000f,.02f);
            Require(d.Release>.99f && d.ReleaseStrength>strength,"higher boost did not increase release");
            d.Reset(); Require(d.Boost==0f && d.Release==0f,"pause or stop reset failed");
            // Preview RPM/throttle enter the same controller, without depending
            // on the driving-only backfire arming flag.
            Hold(d,.65f,3800f,40); d.Step(0f,3800f,.02f);
            Require(d.Release>0f,"workshop rev did not trigger release");
            d.Reset(); Hold(d,.8f,5000f,50); d.Step(.45f,5000f,.02f);
            Require(d.Release==0f,"partial lift triggered too early");
            Debug.Log("SKYLINE RB26 TURBO DYNAMICS PASS: load, lift, release strength, cooldown, reset, workshop");
            if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception e)
        {
            Debug.LogError("SKYLINE RB26 TURBO DYNAMICS FAIL: "+e);
            if(Application.isBatchMode)EditorApplication.Exit(1);
        }
    }
}
#endif
