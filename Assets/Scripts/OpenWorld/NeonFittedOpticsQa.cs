#if NEON_OPTICS_QA
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

public sealed class NeonFittedOpticsQa : MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;StreamWriter log;PrototypeCarController car;VehicleTuning shop;NeonTuningProfile profile;VillaVehicleSelection selection;NeonVisualTuning visual;bool failed;
    bool forceBrake;
    void LateUpdate()
    {
        if(forceBrake&&car!=null)
        {car.GetType().GetField("braking",Private).SetValue(car,true);car.GetComponent<NeonVehicleLightingSystem>().RefreshLights();}
    }
    static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,Private).Invoke(o,args);
    static object Field(object o,string name)=>o.GetType().GetField(name,Private).GetValue(o);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Install()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-fitted-optics-qa");if(i<0)return;
        if(Application.productName!="NeonOpticsQa20261109"||i+1>=args.Length){Application.Quit(1);return;}
        new GameObject("Fitted optics QA").AddComponent<NeonFittedOpticsQa>().output=Path.GetFullPath(args[i+1]);
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);log=new StreamWriter(Path.Combine(output,"Checks.txt")){AutoFlush=true};
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);Application.runInBackground=true;
        yield return new WaitForSecondsRealtime(5f);
        var stack=new System.Collections.Generic.Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            bool next=false;object current=null;
            try{next=stack.Peek().MoveNext();if(next)current=stack.Peek().Current;}
            catch(Exception error){failed=true;Write("FAIL "+error);break;}
            if(!next){stack.Pop();continue;}
            if(current is IEnumerator nested){stack.Push(nested);continue;}
            yield return current;
        }
        Write(failed?"RESULT FAIL":"RESULT PASS");log.Dispose();Application.Quit(failed?1:0);
    }
    void Require(bool pass,string text){Write((pass?"PASS ":"FAIL ")+text);if(!pass){failed=true;throw new Exception(text);}}
    void Write(string text){log.WriteLine(text);Debug.Log("FITTED OPTICS QA "+text);}
    IEnumerator Swap(string id)
    {
        if(shop.ShopOpen)Call(shop,"FinishCloseShop",false);
        Require((bool)Call(selection,"ApplyModelInternal",id,false),"vehicle selected "+id);
        for(int f=0;f<8;f++)yield return null;
        visual=car.GetComponent<NeonVisualTuning>();visual.EnsureReady();
        Require(profile.VehicleId==id,"profile follows vehicle "+id);
    }
    IEnumerator Open()
    {
        var body=car.GetComponent<Rigidbody>();body.isKinematic=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
        body.position=NeonTuningWorkshop.BayCenter+new Vector3(3f,.75f,0);body.rotation=Quaternion.Euler(0,-90f,0);Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(1.5f);
        if(!shop.ShopOpen)Require(shop.TryOpenShop(),"workshop opens");
        float end=Time.realtimeSinceStartup+20;while(shop.WorkshopTransitioning&&Time.realtimeSinceStartup<end)yield return null;
        Require(!shop.WorkshopTransitioning,"workshop transition complete");Call(shop,"OpenWorkshopSection",4);
        yield return new WaitForSecondsRealtime(1.5f);
    }
    IEnumerator Capture(string name)
    {yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return null;}
    int Signature()
    {
        var model=car.transform.Find("Selected car - "+profile.VehicleId)??car.transform;
        unchecked{int code=17;foreach(var f in model.GetComponentsInChildren<MeshFilter>())if(f.GetComponent<MeshRenderer>()?.enabled==true&&f.sharedMesh!=null)code=code*31+f.sharedMesh.GetEntityId().GetHashCode();return code;}
    }
    IEnumerator Run()
    {
        car=FindAnyObjectByType<PrototypeCarController>();shop=car.GetComponent<VehicleTuning>();profile=car.GetComponent<NeonTuningProfile>();selection=car.GetComponent<VillaVehicleSelection>();
        Require(Screen.width==1920&&Screen.height==1080,"1920x1080 Windows player "+SystemInfo.graphicsDeviceType);
        yield return Swap("bmw_m4_f82");Require(visual.Ready,"F82 fitted catalogue loaded");
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-optics-reload")>=0)
        {
            Require(profile.GetSavedLevel(64)==3&&profile.GetSavedLevel(65)==3&&profile.GetSavedLevel(71)==3&&profile.GetSavedLevel(72)==3,"new process retains all four rims, revised wing and exhaust variants");
            Require(!visual.Available(12),"new process has no rejected lamp upgrade");
            Require(visual.LiveMeshCount==6,"new process restores six fitted attachments");yield return Open();yield return Capture("90-Neuladen");yield break;
        }
        profile.BeginPreview();for(int i=0;i<NeonVisualParts.Count;i++)profile.SetPreviewLevel(61+i,0);profile.Commit();
        yield return Open();yield return Capture("00-F82-Original");
        float ps=car.AppliedPowertrain.PeakPowerKw,nm=car.AppliedPowertrain.PeakTorqueNm;int original=Signature();
        Require(!visual.Available(12),"rejected OLED absent from catalogue");
        int frontPoints=0,rearPoints=0;foreach(var point in visual.Points){if(point.Slot==3)frontPoints++;if(point.Slot==4)rearPoints++;}
        Require(frontPoints==1&&rearPoints==1,"exactly one front-axle and one rear-axle selection");
        profile.SetPreviewLevel(73,3);visual.Refresh();yield return null;
        Require(Signature()==original,"legacy rejected lamp ID keeps exact stock geometry");
        profile.SetPreviewLevel(73,0);visual.Refresh();
        for(int point=0;point<visual.Points.Length;point++)
        {
            int slot=visual.Points[point].Slot;if(!visual.Available(slot))continue;
            Call(shop,"OpenVisualPoint",point);
            for(int frame=0;frame<75;frame++)
            {
                yield return null;var camera=(Camera)Field(shop,"shopCamera");var box=visual.BodyBounds;box.Expand(.1f);
                if(box.Contains(car.transform.InverseTransformPoint(camera.transform.position)))Require(false,"camera crosses car at point "+point);
            }
            yield return Capture("10-"+point.ToString("00")+"-Original");
            int[] variants=visual.VariantLevels(slot);
            for(int v=1;v<variants.Length;v++)
            {
                profile.SetPreviewLevel(61+slot,variants[v]);visual.Refresh();yield return null;
                Require(profile.GetSavedLevel(61+slot)==0,"preview not saved slot "+slot);
                Require(Signature()!=original&&visual.LiveMeshCount>0,"actual replacement geometry slot "+slot+" variant "+variants[v]);
                Write("GEOMETRY slot="+slot+" variant="+variants[v]+" triangles="+visual.SourceTriangles(slot)+" meshes="+visual.LiveMeshCount);
                if(slot==3||slot==4)CheckAxlePair(slot);
                yield return Capture("11-"+point.ToString("00")+"-Variante-"+variants[v]);
            }
            Call(shop,"BackFromVisual");yield return null;
            Require(Signature()==original,"cancel exactly restores original meshes slot "+slot);
        }
        Require(Mathf.Abs(car.AppliedPowertrain.PeakPowerKw-ps)<.001f&&Mathf.Abs(car.AppliedPowertrain.PeakTorqueNm-nm)<.001f,"visual changes preserve actual engine power");
        profile.SetPreviewLevel(64,3);Call(shop,"ConfirmVisualPart");yield return null;
        Require(profile.GetSavedLevel(64)==3&&profile.GetSavedLevel(65)==0,"front-axle purchase leaves rear-axle save stock");CheckAxlePair(3);
        yield return Swap("nissan_gtr_r35_nismo");yield return Swap("bmw_m4_f82");
        Require(profile.GetSavedLevel(64)==3&&profile.GetSavedLevel(65)==0,"front-only axle selection survives vehicle change");CheckAxlePair(3);
        yield return Open();profile.SetPreviewLevel(64,0);profile.SetPreviewLevel(65,3);Call(shop,"ConfirmVisualPart");yield return null;
        Require(profile.GetSavedLevel(64)==0&&profile.GetSavedLevel(65)==3,"rear-axle purchase and front-axle downgrade stay independent");CheckAxlePair(4);
        profile.SetPreviewLevel(64,3);profile.SetPreviewLevel(65,3);profile.SetPreviewLevel(71,3);profile.SetPreviewLevel(72,3);Call(shop,"ConfirmVisualPart");
        Require(profile.GetSavedLevel(64)==3&&profile.GetSavedLevel(65)==3&&profile.GetSavedLevel(71)==3&&profile.GetSavedLevel(72)==3,"all four rims, wing and exhaust commit");
        yield return CheckStockLightsOnRoad();
        yield return Swap("nissan_gtr_r35_nismo");yield return Swap("bmw_m4_f82");
        Require(profile.GetSavedLevel(64)==3&&profile.GetSavedLevel(65)==3&&profile.GetSavedLevel(71)==3&&profile.GetSavedLevel(72)==3&&visual.LiveMeshCount==6,"vehicle change reapplies six fitted attachments");
        yield return Open();yield return Capture("80-F82-Eingebaut");
        File.WriteAllText(Path.Combine(output,"READY.txt"),"Ready for native mouse / keyboard inspection");
        float until=Time.realtimeSinceStartup+100;while(Time.realtimeSinceStartup<until)yield return null;
    }
    float StockGuideEmission()
    {
        var model=car.transform.Find("Selected car - bmw_m4_f82");
        foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            if(renderer.name=="Mesh.300"&&renderer.enabled)
                foreach(var material in renderer.sharedMaterials)
                    if(material.HasProperty("emissiveFactor"))return material.GetColor("emissiveFactor").r;
        throw new Exception("Original F82 tail guide missing or disabled");
    }
    void CheckAxlePair(int slot)
    {
        var model=car.transform.Find("Selected car - bmw_m4_f82");
        int found=0;
        foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            bool front=renderer.name=="Mesh.329"||renderer.name=="Mesh.016";
            bool rear=renderer.name=="Mesh.004"||renderer.name=="Mesh.033";
            if(front||rear){found++;Require(renderer.enabled!=(front?slot==3:slot==4),"axle pair state slot="+slot+" wheel="+renderer.name);}
        }
        Require(found==4,"all four original wheel anchors checked");
        Require(visual.LiveMeshCount==2,"axle upgrade replaces two wheels together");
    }
    IEnumerator CheckStockLightsOnRoad()
    {
        // The real controller intentionally suppresses driver brake lights
        // while the workshop holds the car. Test braking after leaving it.
        Call(shop,"FinishCloseShop",false);
        var body=car.GetComponent<Rigidbody>();body.isKinematic=true;
        body.position=NeonTuningWorkshop.ExitCenter+new Vector3(4,.75f,0);body.rotation=Quaternion.Euler(0,-90,0);Physics.SyncTransforms();car.enabled=true;
        car.ClearDriverInput();
        yield return null;
        car.ClearDriverInput();
        var camera=Camera.main;var follow=camera.GetComponent<PrototypeFollowCamera>();bool followEnabled=follow!=null&&follow.enabled;if(follow!=null)follow.enabled=false;
        Vector3 eye=car.transform.TransformPoint(new Vector3(-1.8f,.8f,-4.2f)),target=car.transform.TransformPoint(new Vector3(0,0,-1.95f));
        camera.fieldOfView=38;camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
        var lamps=car.GetComponent<NeonVehicleLightingSystem>();
        lamps.RestoreState(default);
        if(lamps.HeadlightsOn)lamps.SetControls(false,false,false,true,false);
        lamps.RefreshLights();Write("STOCK OFF tail="+lamps.PositionLightsOn+" brake="+lamps.BrakeLightsOn+" emission="+StockGuideEmission());Require(StockGuideEmission()==0,"stock rear guide off");yield return Capture("40-Serie-Aus");
        if(!lamps.HeadlightsOn)lamps.SetControls(false,false,false,true,false);
        lamps.RefreshLights();float tail=StockGuideEmission();Require(lamps.PositionLightsOn&&!lamps.BrakeLightsOn&&tail>0,"stock tail guide illuminates");yield return Capture("41-Serie-Ruecklicht");
        forceBrake=true;car.GetType().GetField("braking",Private).SetValue(car,true);lamps.RefreshLights();
        Require(lamps.BrakeLightsOn&&StockGuideEmission()>tail,"stock brake guide becomes brighter");yield return Capture("42-Serie-Bremslicht");
        forceBrake=false;car.GetType().GetField("braking",Private).SetValue(car,false);lamps.RefreshLights();Require(!lamps.BrakeLightsOn&&Mathf.Abs(StockGuideEmission()-tail)<.001f,"brake release restores stock tail brightness");
        lamps.SetControls(false,false,true,false,false);
        float until=Time.realtimeSinceStartup+2;while(!lamps.IndicatorIlluminated&&Time.realtimeSinceStartup<until)yield return null;
        lamps.RefreshLights();var indicators=(Renderer[])Field(lamps,"rearIndicators");
        Require(indicators[0].enabled&&indicators[1].enabled,"stock rear indicators remain enabled in hazard phase");yield return Capture("43-Serie-Warnblinker");
        lamps.SetControls(false,false,true,false,false);
        car.GetType().GetField("displayReverse",Private).SetValue(car,true);lamps.RefreshLights();
        var reverses=(Renderer[])Field(lamps,"reverses");Require(lamps.ReverseLightsOn&&reverses[0].enabled&&reverses[1].enabled,"stock reverse lamps remain enabled");yield return Capture("44-Serie-Rueckfahrlicht");
        car.GetType().GetField("displayReverse",Private).SetValue(car,false);
        if(follow!=null)follow.enabled=followEnabled;body.isKinematic=false;
    }
}
#endif
