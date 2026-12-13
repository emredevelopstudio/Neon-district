using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit Windows diagnostics. No real save access or input injection.
public sealed class NeonVillaPrivateSuiteCheck : MonoBehaviour
{
    private string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Application.isEditor || SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" || Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-private-suite-check")<0)return;
        new GameObject("Private suites and water acceptance").AddComponent<NeonVillaPrivateSuiteCheck>();
    }
    private IEnumerator Start()
    {
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            var current=stack.Peek();bool more=false;Exception error=null;
            try{more=current.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("VILLA PRIVATE SUITE FAIL: "+error);Application.Quit(1);yield break;}
            if(!more){stack.Pop();continue;}if(current.Current is IEnumerator nested)stack.Push(nested);else yield return current.Current;
        }
    }
    private static void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    private IEnumerator Run()
    {
        Application.runInBackground = true;
        for(int i=0;i<20;i++)yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"diagnostic save suppression missing");
        var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-neon-private-suite-output");
        output=Path.GetFullPath(index>=0 && index+1<args.Length?args[index+1]:"Projektmaterial/VillaPrivateSuite-Abnahme");Directory.CreateDirectory(output);
        Screen.SetResolution(1280,720,false);yield return null;
        var car=FindFirstObjectByType<PrototypeCarController>();var transition=car!=null?car.GetComponent<VillaGarageTransition>():null;var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
        Check(car!=null && transition!=null && walker!=null,"controllers missing");
        Check(FindObjectsByType<NeonPrivateSuiteFinish>(FindObjectsSortMode.None).Length==2,"saved private suites missing");
        Check(GameObject.Find("CC0 leather reading chair")==null,"unwanted reading chair remains");
        foreach(var item in FindObjectsByType<Transform>(FindObjectsSortMode.None))Check(!item.name.StartsWith("Meditation upper stair ") && item.name!="Meditation aquarium balcony" && item.name!="Meditation balcony railing" && item.name!="Meditation balcony side railing","upper gallery geometry/collision remains");
        var second=FindFirstObjectByType<NeonMeditationVilla>();Check(second!=null && second.transform.Find("Meditation stair tread 1")!=null && second.transform.Find("Meditation stair tread 28")!=null,"garage connector stair was removed");
        var pool=FindFirstObjectByType<SaCalaPoolSurface>();Check(pool!=null && pool.Water!=null,"actual roof water not installed");
        Check(pool.Water.GetComponent<Renderer>().sharedMaterial.shader.name=="UberStylizedWater","imported Unity-6 water asset missing");
        Check(pool.Water.GetComponent<Renderer>().sharedMaterial.shader.isSupported,"water asset has no supported compiled shader");
        Check(pool.Water.GetComponent<MeshFilter>().sharedMesh.vertexCount>1000 && SaCalaPoolSurface.SurfaceHeight-SaCalaPoolSurface.BottomHeight>1f,"water grid or visible basin depth missing");
        var floor=GameObject.Find("Deep tiled pool floor");Check(floor!=null && Mathf.Abs(floor.GetComponent<Renderer>().bounds.max.y-SaCalaPoolSurface.BottomHeight)<.02f,"basin floor height wrong");
        foreach(var renderer in pool.GetComponentsInChildren<Renderer>(true))if(renderer.name=="Roof pool glint" || renderer.name=="Roof pool water")Check(!renderer.enabled,"old opaque water/glints visible");
        Check(GameObject.Find("Villa roof pool boundary").GetComponent<Collider>().enabled,"pool safety collider missing");
        foreach(var suite in FindObjectsByType<NeonPrivateSuiteFinish>(FindObjectsSortMode.None))
            foreach(string name in new[]{"Detailed sliding wardrobe","Detailed double vanity","Honed stone basin and mixer taps","Sculpted ceramic WC","Freestanding soaking tub"})Check(suite.transform.Find(name)!=null,"detailed suite asset missing: "+name);
        Check(transition.EnterVilla(),"first house entry failed");yield return null;yield return new WaitForFixedUpdate();
        var interior=FindFirstObjectByType<VillaInteriorEnvironment>();
        foreach(var p in new[]{new Vector3(-3.2f,VillaInteriorEnvironment.HouseElevation+.08f,36.5f),new Vector3(3.1f,VillaInteriorEnvironment.HouseElevation+.08f,36.5f),new Vector3(7,VillaInteriorEnvironment.HouseElevation+.08f,37.4f)})
            Check(walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.LocalToWorld(p),VillaInteriorEnvironment.WorldRotation,interior.transform),"first room walking area blocked at "+p);
        yield return RoomViews(false);
        Vector3 roofSpot=new Vector3(-23.2f,7.31f,-4.2f);
        Check(walker.TryTransferFoot(roofSpot,Quaternion.identity),"safe pool-side standing area blocked");
        yield return Photograph("03-Pool-Wasser",new Vector3(-23.2f,9.0f,-4.2f),new Vector3(-18.8f,6.85f,1.1f));
        yield return new WaitForSecondsRealtime(1.5f);
        yield return Photograph("04-Pool-Wasser-Bewegung",new Vector3(-23.2f,9.0f,-4.2f),new Vector3(-18.8f,6.85f,1.1f));
        typeof(GarageFirstPerson).GetMethod("EnterCar",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(walker,null);
        float deadline=Time.realtimeSinceStartup+8f;while(!transition.LeaveVilla() && Time.realtimeSinceStartup<deadline)yield return null;
        Check(!transition.InVilla,"first-villa departure blocked");yield return new WaitForSeconds(.4f);Check(transition.EnterMeditation(),"second-villa entry failed");yield return null;yield return new WaitForFixedUpdate();
        Check(transition.TryCaptureInteriorState(out var state),"second-villa state missing");
        state.playerPosition=NeonMeditationVilla.Point(new Vector3(7.4f,NeonMeditationVilla.HouseFloor+4.07f,16.5f));
        Check(VillaGarageTransition.IsValidInteriorState(state) && transition.TryRestoreInteriorState(state),"old upper-gallery save cannot restore");
        Check(Vector3.Distance(walker.PlayerTransform.position,second.HouseSpawn)<.2f,"old upper-gallery save was not moved to the supported house floor");
        foreach(var p in new[]{new Vector3(-3,NeonMeditationVilla.HouseFloor+.08f,37),new Vector3(3,NeonMeditationVilla.HouseFloor+.08f,37),new Vector3(9.9f,NeonMeditationVilla.HouseFloor+.08f,22)})
            Check(walker.TryRestoreVillaFootPose(NeonMeditationVilla.Point(p),NeonMeditationVilla.Rotation,second.transform),"second-villa room/old stair area blocked at "+p);
        yield return RoomViews(true);
        yield return Photograph("07-Zweite-Villa-ohne-Galerie",NeonMeditationVilla.Point(new Vector3(-9.8f,NeonMeditationVilla.HouseFloor+1.7f,25.1f)),NeonMeditationVilla.Point(new Vector3(8,NeonMeditationVilla.HouseFloor+2.9f,18)));
        Check(!NeonSaveSystem.Instance.TrySave(out _),"diagnostic save suppression failed");
        Debug.Log("VILLA PRIVATE SUITE PASS: actual deep pool, water shader and grid, preserved safety, two detailed rooms/bathrooms, removed chairs/gallery and upper-stair colliders, retained garage stair, supported room foot poses and old-gallery central-state migration. API/physics setup simulated; production-scene screenshots captured, no manual input/swimming/driving/hearing or real save modification. Captures: "+output);
        Application.Quit(0);
    }
    private IEnumerator RoomViews(bool second)
    {
        float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
        Vector3 from=new Vector3(-3.1f,h+1.7f,34.9f),target=new Vector3(-8,h+1.2f,39.8f);
        yield return Photograph(second?"05-Zweite-Villa-Schlafzimmer":"01-Erste-Villa-Schlafzimmer",second?NeonMeditationVilla.Point(from):VillaInteriorEnvironment.LocalToWorld(from),second?NeonMeditationVilla.Point(target):VillaInteriorEnvironment.LocalToWorld(target));
        from=new Vector3(4.5f,h+1.7f,37);target=new Vector3(8.2f,h+1.4f,40.5f);
        yield return Photograph(second?"06-Zweite-Villa-Bad":"02-Erste-Villa-Bad",second?NeonMeditationVilla.Point(from):VillaInteriorEnvironment.LocalToWorld(from),second?NeonMeditationVilla.Point(target):VillaInteriorEnvironment.LocalToWorld(target));
    }
    private IEnumerator Photograph(string name,Vector3 from,Vector3 to)
    {
        var car=FindFirstObjectByType<PrototypeCarController>();var walker=car.GetComponent<GarageFirstPerson>();var transition=car.GetComponent<VillaGarageTransition>();Vector3 foot=from-Vector3.up*1.62f;
        if(walker.PlayerTransform!=null && Vector3.Distance(walker.PlayerTransform.position,foot)>.7f)
        {
            Vector3 facing=Vector3.ProjectOnPlane(to-from,Vector3.up);Quaternion rotation=Quaternion.LookRotation(facing);
            if(name.Contains("Pool"))Check(walker.TryTransferFoot(foot,rotation),"pool camera foot pose blocked");
            else Check(walker.TryRestoreVillaFootPose(foot,rotation,transition.InMeditation?FindFirstObjectByType<NeonMeditationVilla>().transform:FindFirstObjectByType<VillaInteriorEnvironment>().transform),"room camera foot pose blocked: "+name);
        }
        var source=Camera.main;var photo=new GameObject("TEMP room acceptance camera").AddComponent<Camera>();photo.CopyFrom(source);source.tag="Untagged";source.enabled=false;photo.tag="MainCamera";photo.enabled=true;photo.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from));
        yield return new WaitForSecondsRealtime(2);yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return new WaitForSecondsRealtime(.3f);
        photo.enabled=false;photo.tag="Untagged";source.tag="MainCamera";source.enabled=true;Destroy(photo.gameObject);
    }
}
