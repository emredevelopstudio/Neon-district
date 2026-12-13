#if NEON_OPTICS_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Kind=NeonVehicleOpeningCatalog.Kind;

public sealed class NeonVehicleOpeningsQa : MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;StreamWriter log,motion;bool failed;
    PrototypeCarController car;VehicleTuning shop;VillaVehicleSelection selection;NeonTuningProfile profile;NeonVehicleOpenings openings;
    static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,Private).Invoke(o,args);
    static object Field(object o,string name)=>o.GetType().GetField(name,Private).GetValue(o);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Install()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-vehicle-openings-qa");
        if(i<0)return;
        if(Application.productName!="NeonOpticsQa20261109"||i+1>=args.Length){Application.Quit(1);return;}
        new GameObject("Vehicle openings QA").AddComponent<NeonVehicleOpeningsQa>().output=Path.GetFullPath(args[i+1]);
    }
    void Write(string text){log.WriteLine(text);Debug.Log("OPENINGS QA "+text);}
    void Require(bool ok,string text){Write((ok?"PASS ":"FAIL ")+text);if(!ok)throw new Exception(text);}
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);log=new StreamWriter(Path.Combine(output,"Checks.txt")){AutoFlush=true};
        motion=new StreamWriter(Path.Combine(output,"Animation.csv")){AutoFlush=true};motion.WriteLine("panel;time;fraction;actual_angle_deg");
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);Application.runInBackground=true;
        yield return new WaitForSecondsRealtime(5);
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            bool more=false;object current=null;
            try{more=stack.Peek().MoveNext();if(more)current=stack.Peek().Current;}
            catch(Exception error){failed=true;Write("FAIL "+error);break;}
            if(!more){stack.Pop();continue;}
            if(current is IEnumerator nested){stack.Push(nested);continue;}
            yield return current;
        }
        Write(failed?"RESULT FAIL":"RESULT PASS");motion.Dispose();log.Dispose();Application.Quit(failed?1:0);
    }
    IEnumerator Swap(string id)
    {
        if(shop.ShopOpen)Call(shop,"FinishCloseShop",false);
        Require((bool)Call(selection,"ApplyModelInternal",id,false),"select "+id);
        for(int i=0;i<8;i++)yield return null;
        openings=car.GetComponent<NeonVehicleOpenings>();openings.EnsureReady();
        Require(profile.VehicleId==id,"profile follows "+id);
    }
    IEnumerator Open()
    {
        var body=car.GetComponent<Rigidbody>();body.isKinematic=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
        body.position=NeonTuningWorkshop.BayCenter+new Vector3(3,.75f,0);body.rotation=Quaternion.Euler(0,-90,0);Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(1.5f);
        if(!shop.ShopOpen)Require(shop.TryOpenShop(),"workshop opens");
        float until=Time.realtimeSinceStartup+25;while(shop.WorkshopTransitioning&&Time.realtimeSinceStartup<until)yield return null;
        Require(!shop.WorkshopTransitioning,"workshop transition completes");Call(shop,"OpenWorkshopSection",4);
        yield return new WaitForSecondsRealtime(1.5f);
    }
    IEnumerator Capture(string name)
    {yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return null;}
    Transform Part(string name)=>car.transform.Find("Selected car - bmw_m4_f82").GetComponentsInChildren<MeshRenderer>(true).Single(r=>r.name==name).transform;
    Vector3 Point(Transform t)=>car.transform.InverseTransformPoint(t.position);
    int[] Saved()=>Enumerable.Range(0,NeonTuningProfile.CategoryCount).Select(profile.GetSavedLevel).ToArray();
    static float Difference(Matrix4x4 a,Matrix4x4 b){float delta=0;for(int i=0;i<16;i++)delta=Mathf.Max(delta,Mathf.Abs(a[i]-b[i]));return delta;}
    IEnumerator Animate(Kind kind,bool open,string capture)
    {
        var hinge=openings.Hinge(kind);Quaternion rest=hinge.localRotation;
        Require(openings.TryToggle(kind),"toggle "+kind+" to "+open);
        float previous=open?0:1,until=Time.realtimeSinceStartup+5;
        while(Time.realtimeSinceStartup<until)
        {
            yield return null;float f=openings.Fraction(kind);
            RequireSilent(open?f>=previous:f<=previous,"animation reversed unexpectedly");previous=f;
            motion.WriteLine(kind+";"+Time.realtimeSinceStartup.ToString("F4",System.Globalization.CultureInfo.InvariantCulture)+";"+f.ToString("F5",System.Globalization.CultureInfo.InvariantCulture)+";"+Quaternion.Angle(rest,hinge.localRotation).ToString("F4",System.Globalization.CultureInfo.InvariantCulture));
            if(open?f>=1:f<=0)break;
        }
        Require(open?openings.Fraction(kind)==1:openings.Fraction(kind)==0,"animation reaches "+(open?"open":"closed")+" / "+kind);
        if(capture!=null)yield return Capture(capture);
    }
    void RequireSilent(bool ok,string text){if(!ok)throw new Exception(text);}
    IEnumerator Run()
    {
        car=FindAnyObjectByType<PrototypeCarController>();shop=car.GetComponent<VehicleTuning>();selection=car.GetComponent<VillaVehicleSelection>();profile=car.GetComponent<NeonTuningProfile>();
        Require(Screen.width==1920&&Screen.height==1080,"1920x1080 / "+SystemInfo.graphicsDeviceType);
        yield return Swap("bmw_m4_f82");Require(openings.Ready,"four explicit F82 assemblies bound");
        foreach(Kind kind in Enum.GetValues(typeof(Kind)))Require(openings.Has(kind),"available "+kind);
        Require(!openings.AnyOpen,"initial state closed");
        int[] saved=Saved();
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-openings-reload")>=0)
        {
            Require(saved[64]==3&&saved[65]==3&&saved[71]==3&&saved[72]==3,"saved axle, wing and exhaust upgrades remain intact after restart");
            yield return Open();yield return Capture("90-Neustart-geschlossen");
            File.WriteAllText(Path.Combine(output,"READY.txt"),"Native reload controls ready");
            float reloadEnd=Time.realtimeSinceStartup+150;while(Time.realtimeSinceStartup<reloadEnd)yield return null;
            yield break;
        }
        yield return Open();yield return Capture("00-Geschlossen");
        Call(shop,"HandleVisualNavigation",new VehicleTuning.WorkshopPadInput(0,-1,0));
        Call(shop,"HandleVisualNavigation",new VehicleTuning.WorkshopPadInput(0,0,0x1000));
        yield return new WaitForSecondsRealtime(.9f);Require(openings.DoorsOpen&&openings.Fraction(Kind.LeftDoor)==1&&openings.Fraction(Kind.RightDoor)==1,"controller navigation path opens both doors");
        Call(shop,"HandleVisualNavigation",new VehicleTuning.WorkshopPadInput(0,0,0x1000));
        yield return new WaitForSecondsRealtime(.9f);Require(!openings.AnyOpen,"controller action closes both doors");
        Call(shop,"HandleVisualNavigation",new VehicleTuning.WorkshopPadInput(0,1,0));
        var headlamps=car.GetComponent<NeonVehicleLightingSystem>();bool lightBefore=headlamps.HeadlightsOn;
        Call(shop,"ToggleInspectionVehicleLights");yield return null;
        Require(headlamps.HeadlightsOn!=lightBefore&&((Renderer[])Field(headlamps,"dippedProjectors")).All(r=>r.enabled==headlamps.HeadlightsOn),"light action switches actual dipped-beam renderers");
        Call(shop,"ToggleInspectionVehicleLights");yield return null;Require(headlamps.HeadlightsOn==lightBefore,"second light action restores original lighting state");
        float kw=car.AppliedPowertrain.PeakPowerKw,nm=car.AppliedPowertrain.PeakTorqueNm;
        var body=car.GetComponent<Rigidbody>();float mass=body.mass;Vector3 inertia=body.inertiaTensor;int colliders=car.GetComponentsInChildren<Collider>(true).Length;
        string[] names={"Mesh.056","Mesh.075","Mesh.076","Mesh.077"};var closed=names.Select(n=>Point(Part(n))).ToArray();
        int renderers=car.transform.Find("Selected car - bmw_m4_f82").GetComponentsInChildren<MeshRenderer>(true).Length;
        var mirror=Part("Mesh.195");var glass=Part("Mesh.336");Vector3 mirrorClosed=Point(mirror),glassClosed=Point(glass);
        for(int i=0;i<4;i++)
        {
            var kind=(Kind)i;
            yield return Animate(kind,true,"10-"+kind+"-offen");
            Require(Vector3.Distance(Point(Part(names[i])),closed[i])>.10f,"actual source mesh moves / "+kind);
            for(int other=0;other<4;other++)if(other!=i)Require(Vector3.Distance(Point(Part(names[other])),closed[other])<.0001f,"other assembly stays fixed / "+kind+" / "+(Kind)other);
            if(i==0)Require(Vector3.Distance(Point(mirror),mirrorClosed)>.1f&&Vector3.Distance(Point(glass),glassClosed)>.1f,"door mirror and glass follow actual door");
            yield return Animate(kind,false,null);
            Require(Vector3.Distance(Point(Part(names[i])),closed[i])<.00001f,"closed source pose restored / "+kind);
        }
        Require(car.transform.Find("Selected car - bmw_m4_f82").GetComponentsInChildren<MeshRenderer>(true).Length==renderers,"no duplicated visible assemblies");
        // Real UI actions also move the inspection camera to the compartment.
        Call(shop,"ToggleInspectionPanel",Kind.Hood);yield return new WaitForSecondsRealtime(1.6f);yield return Capture("20-Motorraum-Tag");
        Require(openings.Fraction(Kind.Hood)==1,"hood action opens the real assembly");
        var fill=car.GetComponent<NeonWorkshopInspectionLighting>();Require(fill!=null&&fill.Active,"bounded workshop inspection fill active");
        fill.enabled=false;yield return null;yield return Capture("21-Motorraum-ohne-Fuelllicht");fill.enabled=true;yield return null;
        Call(shop,"ToggleInspectionPanel",Kind.Hood);yield return new WaitForSecondsRealtime(.9f);
        var bootSource=Part("Mesh.077");var wing=bootSource.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r=>r.name.StartsWith("ND fitted part"));
        Require(wing!=null,"installed wing attached to actual boot source");Matrix4x4 wingRelative=bootSource.worldToLocalMatrix*wing.transform.localToWorldMatrix;
        var lamps=car.GetComponent<NeonVehicleLightingSystem>();var reverses=(Renderer[])Field(lamps,"reverses");
        Vector3 reverseClosed=reverses[0].transform.TransformPoint(reverses[0].GetComponent<MeshFilter>().sharedMesh.bounds.center);
        var originalReverseLens=Part("Mesh.229");Vector3 reverseInSource=originalReverseLens.InverseTransformPoint(reverseClosed);
        Call(shop,"ToggleInspectionPanel",Kind.Boot);yield return new WaitForSecondsRealtime(1.6f);
        Require(Difference(wingRelative,bootSource.worldToLocalMatrix*wing.transform.localToWorldMatrix)<.0001f,"wing stays rigidly attached throughout boot motion");
        car.GetType().GetField("displayReverse",Private).SetValue(car,true);lamps.RefreshLights();yield return null;
        Vector3 reverseNow=reverses[0].transform.TransformPoint(reverses[0].GetComponent<MeshFilter>().sharedMesh.bounds.center);
        Vector3 expected=originalReverseLens.TransformPoint(reverseInSource);
        Require(Vector3.Distance(reverseNow,expected)<.002f&&Vector3.Distance(reverseNow,reverseClosed)>.1f,"reverse optic follows open boot instead of floating at closed position");
        Require(lamps.ReverseLightsOn&&reverses.All(r=>r.enabled),"actual reverse state illuminates moving lamps");yield return Capture("22-Kofferraum-Rueckfahrlicht");
        car.GetType().GetField("displayReverse",Private).SetValue(car,false);lamps.RefreshLights();
        Call(shop,"ToggleInspectionPanel",Kind.Boot);yield return new WaitForSecondsRealtime(.9f);
        Call(shop,"ToggleInspectionDoors");yield return new WaitForSecondsRealtime(1.6f);Require(openings.CourtesyLightOn,"courtesy light follows open doors");
        yield return Capture("30-Tueren-Tag");
        var city=FindAnyObjectByType<NeonCityLighting>();bool wasNight=city.IsNight;city.SetNight(true);yield return new WaitForSecondsRealtime(2);
        yield return Capture("31-Tueren-Nacht");
        Call(shop,"ToggleInspectionPanel",Kind.Hood);yield return new WaitForSecondsRealtime(1.6f);yield return Capture("32-Motorraum-Nacht");
        Call(shop,"ToggleInspectionPanel",Kind.Hood);yield return new WaitForSecondsRealtime(.9f);
        Call(shop,"ToggleInspectionPanel",Kind.Boot);yield return new WaitForSecondsRealtime(1.6f);yield return Capture("33-Kofferraum-Nacht");
        city.SetNight(wasNight);
        Require(Mathf.Abs(car.AppliedPowertrain.PeakPowerKw-kw)<.001f&&Mathf.Abs(car.AppliedPowertrain.PeakTorqueNm-nm)<.001f,"opening parts preserves actual PS/Nm");
        Require(body.mass==mass&&(body.inertiaTensor-inertia).sqrMagnitude<.00001f&&car.GetComponentsInChildren<Collider>(true).Length==colliders,"vehicle mass, inertia and colliders unchanged");
        Require(Saved().SequenceEqual(saved),"no upgrade or saved tuning values changed by presentation controls");
        Call(shop,"FinishCloseShop",false);yield return null;
        Require(!openings.AnyOpen&&!openings.CourtesyLightOn&&!fill.Active,"leaving workshop closes panels and disables inspection lights");
        Require(!openings.TryToggle(Kind.Hood),"opening blocked during normal driving context");
        var pedestrian=car.GetComponent<GarageFirstPerson>();Call(pedestrian,"ExitCar");yield return null;
        Require(pedestrian.IsOnFoot,"normal exit places player beside stationary car");
        var interactions=car.GetComponent<GarageWorkshopInteractions>();
        Require(interactions.TryToggleHood()&&interactions.TryToggleBoot(),"on-foot vehicle action APIs open hood and boot");
        yield return new WaitForSecondsRealtime(.9f);Require(openings.Fraction(Kind.Hood)==1&&openings.Fraction(Kind.Boot)==1,"on-foot assemblies reach open pose");
        Call(pedestrian,"EnterCar");yield return null;Require(!pedestrian.IsOnFoot&&!openings.AnyOpen&&!openings.CourtesyLightOn,"normal entry closes all panels before driving");
        yield return Swap("nissan_gtr_r35_nismo");Require(!openings.Ready&&!openings.TryToggle(Kind.Hood),"unsupported R35 remains intact without guessed moving parts");
        yield return Swap("bmw");Require(car.GetComponent<GarageWorkshopInteractions>().DoorsAvailable,"existing E92 door function retained");
        yield return Swap("porsche_911_gt3_rs_992");Require(car.GetComponent<GarageWorkshopInteractions>().DoorsAvailable,"existing GT3 door function retained");
        yield return Swap("bmw_m4_f82");Require(openings.Ready&&!openings.AnyOpen&&Saved().SequenceEqual(saved),"vehicle change returns closed M4 with all upgrades intact");
        yield return Open();yield return Capture("80-Erneut-geoeffnete-Werkstatt");
        File.WriteAllText(Path.Combine(output,"READY.txt"),"Native presentation controls ready: F1 doors, F2 hood, F3 boot, F4 lights");
        float end=Time.realtimeSinceStartup+80;while(Time.realtimeSinceStartup<end)yield return null;
    }
}
#endif
