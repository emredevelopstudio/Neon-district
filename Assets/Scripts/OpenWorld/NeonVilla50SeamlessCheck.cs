using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Opt-in diagnostic in the actual OpenWorld scene. Movement uses the real
// CharacterController; no position or camera transfer is used for the route.
[DefaultExecutionOrder(-31000)]
public sealed class NeonVilla50SeamlessCheck : MonoBehaviour
{
    public Action<bool> Completed;
    private GarageFirstPerson walker;
    private Camera view;
    private CharacterController character;
    private string folder;
    private Vector3 previous;
    private static bool Has(string x) => Array.IndexOf(Environment.GetCommandLineArgs(),x)>=0;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Application.isEditor || !Has("-neon-villa50-check")) return;
        new GameObject("Villa 5.0 player diagnostic").AddComponent<NeonVilla50SeamlessCheck>();
    }
    private IEnumerator Start()
    {
        foreach(var engine in FindObjectsByType<M4F82FmodEngine>(FindObjectsInactive.Include,FindObjectsSortMode.None)) engine.enabled=false;
        var stack=new Stack<IEnumerator>(); stack.Push(Run());
        while(stack.Count>0)
        {
            IEnumerator work=stack.Peek(); bool more=false; Exception failure=null;
            try { more=work.MoveNext(); } catch(Exception e) { failure=e; }
            if(failure!=null) { Debug.LogError("VILLA 50 FAIL: "+failure); Finish(false); yield break; }
            if(!more) { stack.Pop(); continue; }
            if(work.Current is IEnumerator child) { stack.Push(child); continue; }
            yield return work.Current;
        }
    }
    private IEnumerator Run()
    {
        yield return null; yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"diagnostic save suppression missing");
        var transition=FindFirstObjectByType<VillaGarageTransition>();
        walker=FindFirstObjectByType<GarageFirstPerson>();
        Check(transition!=null && walker!=null,"villa controls missing");
        if(NeonPauseMenu.IsPaused)
        {
            var pause=FindFirstObjectByType<NeonPauseMenu>();
            Check(pause!=null && pause.StartInHouse(),"normal house start failed");
        }
        else Check(transition.EnterVillaForHouseStart(),"house transition failed");
        yield return null; yield return new WaitForFixedUpdate();
        Check(transition.InVilla && walker.IsOnFoot && walker.PlayerTransform!=null,"house start did not create walker");
        var interior=FindFirstObjectByType<VillaInteriorEnvironment>();
        Check(interior!=null && Vector3.Distance(interior.transform.position,VillaInteriorEnvironment.WorldOrigin)<.02f,"villa not anchored in the real world");
        Check(FindFirstObjectByType<NeonVillaCityWindow>()==null,"auxiliary city window remains active");
        var streamer=FindFirstObjectByType<NeonWorldStreamer>();
        Check(streamer!=null && streamer.LoadedCount>0,"world chunks missing");
        character=walker.PlayerTransform.GetComponent<CharacterController>();
        view=walker.PlayerTransform.GetComponentInChildren<Camera>(true);
        Check(character!=null && view!=null && view==Camera.main,"real walking camera/controller missing");
        Check(GameObject.Find("Villa detailed media cabinet")!=null && GameObject.Find("Villa detailed bedside lamp")!=null,
              "premium furniture models were not instantiated");
        int windows=0,lowerWindows=0,pendants=0;
        foreach(var part in interior.GetComponentsInChildren<Transform>(true))
        { if(part.name=="Villa facade real window")windows++; if(part.name=="Villa lower real window")lowerWindows++; if(part.name=="Villa garage CC0 pendant")pendants++; }
        Check(windows==3 && lowerWindows==2 && pendants==8,"premium windows or garage pendants missing");
        CheckStairGeometry(interior);
        var floor=GameObject.Find("Villa living floor left");var seam=GameObject.Find("Living stone floor seam");
        Check(floor!=null && floor.GetComponent<Renderer>()!=null && floor.GetComponent<Renderer>().sharedMaterial.GetTexture("_BaseMap")!=null &&
              seam!=null && !seam.GetComponent<Renderer>().enabled,"living stone finish was not applied");
        var disableLook=typeof(GarageFirstPerson).GetMethod("SetLooking",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        if(disableLook!=null)disableLook.Invoke(walker,new object[]{false});
        var light=FindFirstObjectByType<NeonCityLighting>(); if(light!=null)light.SetNight(false);
        string project=Path.GetFullPath(Path.Combine(Application.dataPath,Application.isEditor?"..":"../../.."));
        folder=Path.Combine(project,"Projektmaterial","Vorschauen","Villa50-"+(Application.isEditor?"Editor":"Windows")+"-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        CheckNear(new Vector2(0f,20f),.25f,"house spawn");
        yield return Walk(new Vector2(0f,28.3f),"living corridor");
        yield return Walk(new Vector2(9.4f,28.3f),"city window approach");
        Aim(VillaInteriorEnvironment.LocalToWorld(new Vector3(-11.25f,VillaInteriorEnvironment.HouseElevation+1.2f,22f))); yield return null;
        Capture("09-wohnraum-moebel.png");
        Aim(SaCalaExteriorRoofDetails.CityFocus); yield return null;
        Capture("01-wohnzimmer-echte-stadt.png");
        CheckCityVisibility("living room");
        var door=FindFirstObjectByType<NeonVillaBalconyDoor>();
        Check(door!=null,"sliding balcony door missing");
        float deadline=Time.realtimeSinceStartup+8f;
        while(!door.FullyOpen && Time.realtimeSinceStartup<deadline) yield return null;
        Check(door.FullyOpen,"automatic balcony door did not open");
        Capture("02-balkontuer-offen.png");
        yield return Walk(new Vector2(14f,28.3f),"living room to balcony");
        Aim(SaCalaExteriorRoofDetails.CityFocus); yield return null;
        Capture("03-balkon-echte-stadt.png");
        CheckCityVisibility("balcony");
#if UNITY_EDITOR
        CheckSaveRoundtrip();
#endif
        if (!Application.isEditor) yield return MeasureFrames();
        yield return Walk(new Vector2(22.5f,28.3f),"balcony east approach");
        ExpectBarrier(Vector3.right,"balcony east",true);
        yield return Walk(new Vector2(18f,21.1f),"balcony south approach");
        ExpectBarrier(Vector3.back,"balcony south",false);
        yield return Walk(new Vector2(18f,30.9f),"balcony north approach");
        ExpectBarrier(Vector3.forward,"balcony north",false);
        yield return Walk(new Vector2(14f,28.3f),"return to balcony door");
        deadline=Time.realtimeSinceStartup+8f; while(!door.FullyOpen && Time.realtimeSinceStartup<deadline)yield return null;
        Check(door.FullyOpen,"balcony door did not reopen");
        yield return Walk(new Vector2(9.4f,28.3f),"balcony to living room");
        Aim(VillaInteriorEnvironment.LocalToWorld(new Vector3(0f,VillaInteriorEnvironment.HouseElevation+1.6f,20f))); yield return null;
        Capture("04-rueckweg-wohnen.png");
        yield return Walk(new Vector2(0f,28.3f),"living return");
        yield return Walk(new Vector2(0f,18.8f),"front door corridor");
        yield return Walk(new Vector2(-10.5f,18.8f),"front door approach");
        var access=FindFirstObjectByType<NeonVillaPedestrianAccess>();
        Check(access!=null && access.TryToggleDoor(),"front door opening request failed");
        deadline=Time.realtimeSinceStartup+8f; while(!access.DoorFullyOpen && Time.realtimeSinceStartup<deadline)yield return null;
        Check(access.DoorFullyOpen,"front door did not open");
        yield return Walk(new Vector2(-13.5f,18.8f),"front door outside landing");
        yield return Walk(new Vector2(-33.2f,18.8f),"front stair down to world");
        Check(walker.PlayerTransform.position.y<.5f,"front stair does not reach world ground");
        yield return Walk(new Vector2(-13.5f,18.8f),"front stair back to house");
        yield return Walk(new Vector2(-10.5f,18.8f),"outside to house through front door");
        yield return Walk(new Vector2(0f,18.8f),"front corridor return");
        yield return Walk(new Vector2(0f,14.55f),"stair landing approach");
        yield return Walk(new Vector2(7.95f,14.55f),"side stair upper landing");
        Aim(VillaInteriorEnvironment.LocalToWorld(new Vector3(7.95f,4.6f,21f))); yield return null;
        Capture("08-verbindung-haus-garage.png");
        yield return Walk(new Vector2(7.95f,21.83f),"upper side stair descent");
        yield return Walk(new Vector2(4.8f,22.18f),"side stair turn");
        yield return Walk(new Vector2(4.8f,14.5f),"lower side stair descent");
        yield return Walk(new Vector2(-8f,14.5f),"clear garage doorway approach");
        yield return new WaitForSeconds(2f);
        // Walk to the opposite side of the lower lobby for a real first-person
        // view of both the stair flight and the garage doorway.
        yield return Walk(new Vector2(0f,23.1f),"lower lobby photo approach");
        yield return Walk(new Vector2(10f,23.1f),"lower lobby photo position");
        Aim(VillaInteriorEnvironment.LocalToWorld(new Vector3(-1.5f,1.5f,14.2f))); yield return null;
        Capture("10-treppe-und-garagentuer.png");
        yield return Walk(new Vector2(0f,23.1f),"lower lobby photo return");
        yield return Walk(new Vector2(-8f,14.5f),"garage doorway return");
        yield return Walk(new Vector2(-8f,12f),"house to garage");
        Check(Mathf.Abs(walker.PlayerTransform.position.y)<.35f,"garage floor height wrong");
        Aim(VillaInteriorEnvironment.LocalToWorld(new Vector3(0f,1.2f,0f))); yield return null;
        Capture("05-garage.png");
        AuditIntrusions(interior);
        yield return Walk(new Vector2(-8f,14.5f),"garage to house stair");
        yield return Walk(new Vector2(4.8f,14.5f),"lower side stair approach");
        yield return Walk(new Vector2(4.8f,22.18f),"lower side stair ascent");
        yield return Walk(new Vector2(7.95f,22.18f),"side stair landing return");
        yield return Walk(new Vector2(7.95f,14.5f),"upper side stair ascent");
        Aim(VillaInteriorEnvironment.LocalToWorld(new Vector3(7.95f,VillaInteriorEnvironment.HouseElevation+1.3f,11.8f))); yield return null;
        Capture("11-treppe-oberes-podest-und-ausgang.png");
        yield return Walk(new Vector2(7.95f,12f),"straight ahead through stair exit");
        yield return Walk(new Vector2(3.15f,12f),"stair exit to existing roof bridge");
        yield return Walk(new Vector2(7.95f,12f),"roof bridge to stair exit");
        yield return Walk(new Vector2(7.95f,14.5f),"return through upper stair exit");
        yield return Walk(new Vector2(3.15f,14.5f),"upper landing to living room and roof bridge");
        yield return Walk(new Vector2(0f,14.5f),"upper landing into living room");
        yield return Walk(new Vector2(0f,18.8f),"living room continuation");
        yield return Walk(new Vector2(0f,14.5f),"return from living room to upper landing");
        yield return Walk(new Vector2(3.15f,14.5f),"return from upper landing to roof bridge");
        yield return Walk(new Vector2(3.15f,-1.6f),"physical roof bridge");
        Check(walker.PlayerTransform.position.y>7f && walker.PlayerTransform.position.y<8f,"roof bridge height wrong");
        yield return Walk(new Vector2(3.3f,-3f),"existing roof arrival");
        Aim(SaCalaExteriorRoofDetails.CityFocus); yield return null;
        Capture("06-dachpool-stadt.png");
        CheckCityVisibility("roof");
        CaptureExterior();
        Check(streamer.player==walker.PlayerTransform,"streamer does not follow the walking player");
        Debug.Log("VILLA 50 PASS: "+Path.GetFullPath(folder)+"; physical house/balcony/stairs/garage/roof, live world city, safety, actual camera; automated CharacterController movement, no keyboard, listening or load/save test.");
        Finish(true);
    }
    private static void CheckStairGeometry(VillaInteriorEnvironment interior)
    {
        var lower=new List<Transform>(); var upper=new List<Transform>();
        foreach(var part in interior.GetComponentsInChildren<Transform>(true))
        {
            if(part.name=="Villa stair lower tread")lower.Add(part);
            if(part.name=="Villa stair upper tread")upper.Add(part);
        }
        Check(lower.Count==22 && upper.Count==22,"stair flight has wrong number of treads");
        lower.Sort((a,b)=>a.localPosition.y.CompareTo(b.localPosition.y));
        upper.Sort((a,b)=>a.localPosition.y.CompareTo(b.localPosition.y));
        float rise=VillaInteriorEnvironment.HouseElevation/44f;
        foreach(var flight in new[]{lower,upper})
            for(int i=0;i<flight.Count;i++)
            {
                var tread=flight[i]; var collider=tread.GetComponent<BoxCollider>();
                Check(collider!=null && collider.enabled,"stair tread lacks its collision");
                if(i==0)continue;
                Check(Mathf.Abs(tread.localPosition.y-flight[i-1].localPosition.y-rise)<.001f &&
                      Mathf.Abs(Mathf.Abs(tread.localPosition.z-flight[i-1].localPosition.z)-.28f)<.001f,
                      "stair tread spacing is irregular");
            }
        Check(GameObject.Find("Villa upper stair exit deck")!=null && GameObject.Find("Villa upper stair cross deck")!=null,
              "upper stair has no continuous exit");
        Debug.Log("VILLA STAIR GEOMETRY PASS: 22 even treads per flight, actual colliders, continuous upper exit");
    }
    private void AuditIntrusions(VillaInteriorEnvironment interior)
    {
        Bounds garage=new Bounds(new Vector3(-26f,2.75f,2f),new Vector3(27.7f,5.4f,31.6f));
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.None))
        {
            if(r.enabled && r.bounds.Intersects(garage))
            {
                string origin=r.name; for(var parent=r.transform.parent;parent!=null;parent=parent.parent) origin=parent.name+"/"+origin;
                string lower=origin.ToLowerInvariant();
                Check(!lower.Contains("roadside tree"),"roadside tree crown still intersects garage volume: "+origin);
                if(lower.Contains("foliage") || lower.Contains("plant") || lower.Contains("palm") || lower.Contains("roadside tree") || lower.Contains("/tree crown"))
                    Debug.Log("VILLA 50 GARAGE PLANT OVERLAP: "+origin+" bounds="+r.bounds);
            }
            if (!r.enabled || r.transform.IsChildOf(interior.transform) || r.bounds.size.x>10f || r.bounds.size.z>10f) continue;
            string path=r.name; for(var p=r.transform.parent;p!=null;p=p.parent) path=p.name+"/"+path;
            if(path.Contains("parked") || path.Contains("vehicle") || path.Contains("Vehicle") || path.Contains("Car")) continue;
            Vector3 pLocal=VillaInteriorEnvironment.WorldToLocal(r.bounds.center);
            if(pLocal.x>-15f && pLocal.x<15f && pLocal.z>-13f && pLocal.z<13f && pLocal.y>.3f && pLocal.y<5f)
                Debug.Log("VILLA 50 FOREIGN GARAGE RENDERER: "+path+" center="+pLocal+" size="+r.bounds.size);
        }
    }
    private IEnumerator MeasureFrames()
    {
        var samples=new List<float>();
        for(int i=0;i<150;i++) { float before=Time.realtimeSinceStartup; yield return null; if(i>=30)samples.Add((Time.realtimeSinceStartup-before)*1000f); }
        samples.Sort(); float sum=0f; foreach(float x in samples)sum+=x;
        Debug.Log("VILLA 50 PERFORMANCE: "+Screen.width+"x"+Screen.height+" GPU="+SystemInfo.graphicsDeviceName+" mean_ms="+(sum/samples.Count).ToString("F2")+" p95_ms="+samples[(int)(samples.Count*.95f)].ToString("F2")+" frames="+samples.Count+"; diagnostic camera, local machine, not a reference-hardware certification");
    }
#if UNITY_EDITOR
    private void CheckSaveRoundtrip()
    {
        var save=NeonSaveSystem.Instance; Check(save!=null,"central save system missing");
        var type=typeof(NeonSaveSystem); const System.Reflection.BindingFlags inst=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        const System.Reflection.BindingFlags stat=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
        var capture=type.GetMethod("Capture",inst); var write=type.GetMethod("WriteVerified",stat);
        var read=type.GetMethod("TryRead",stat); var apply=type.GetMethod("ApplySnapshot",stat);
        Check(capture!=null && write!=null && read!=null && apply!=null,"save test methods missing");
        Vector3 saved=walker.PlayerTransform.position; float yaw=walker.PlayerTransform.eulerAngles.y;
        object snapshot=capture.Invoke(save,null); string payload=JsonUtility.ToJson(snapshot);
        Check(payload.Contains("\"insideVilla\":true"),"villa state not captured");
        string dir=Path.Combine(Path.GetTempPath(),"NeonVilla50-"+Guid.NewGuid().ToString("N"));
        try
        {
            string path=Path.Combine(dir,"save.json"), backup=Path.Combine(dir,"backup.json");
            write.Invoke(null,new object[]{path,backup,payload}); object[] args={path,null};
            Check((bool)read.Invoke(null,args),"central save disk read failed");
            Vector3 spawn=VillaInteriorEnvironment.LocalToWorld(new Vector3(0f,VillaInteriorEnvironment.HouseElevation+.12f,20f));
            Check(walker.TryTransferFoot(spawn,Quaternion.identity),"save test safe start failed");
            object[] load={args[1],false,null}; Check((bool)apply.Invoke(null,load),"central snapshot apply failed");
            object[] pending={null};
            Check(NeonSaveSystem.TryConsumeInteriorState(out var interiorState) && FindFirstObjectByType<VillaGarageTransition>().TryRestoreInteriorState(interiorState),"saved villa pose restore failed");
            Check(Vector3.Distance(saved,walker.PlayerTransform.position)<.15f && Mathf.Abs(Mathf.DeltaAngle(yaw,walker.PlayerTransform.eulerAngles.y))<1f,"restored villa pose differs");
            Debug.Log("VILLA 50 SAVE PASS: isolated preferences; central verified file write/read, apply and safe balcony pose restore; no user save or scene reload");
        }
        finally { if(Directory.Exists(dir))Directory.Delete(dir,true); }
    }
#endif
    private IEnumerator Walk(Vector2 target,string label)
    {
        int stuck=0;
        for(int i=0;i<1200;i++)
        {
            Vector3 before=character.transform.position, p=VillaInteriorEnvironment.WorldToLocal(before);
            Vector2 delta=target-new Vector2(p.x,p.z);
            if(delta.magnitude<.09f) { Debug.Log("VILLA 50 WALK PASS: "+label+" at "+before); yield break; }
            Vector2 step=Vector2.ClampMagnitude(delta,.08f);
            Vector3 motion=VillaInteriorEnvironment.WorldRotation*new Vector3(step.x,0f,step.y)+Vector3.down*.04f;
            character.Move(motion);
            Vector3 after=character.transform.position;
            Check(Vector3.Distance(after,before)<.30f,label+" moved discontinuously");
            Check(after.y>-.5f && after.y<9f,label+" left safe height "+after);
            if(new Vector2(after.x-before.x,after.z-before.z).magnitude<.003f) stuck++; else stuck=0;
            if(stuck>20)throw new InvalidOperationException(label+" blocked at local "+VillaInteriorEnvironment.WorldToLocal(after));
            previous=after;
            yield return null;
        }
        throw new InvalidOperationException(label+" did not reach "+target);
    }
    private void CheckNear(Vector2 target,float tolerance,string label)
    {
        Vector3 p=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);
        Check(Vector2.Distance(new Vector2(p.x,p.z),target)<tolerance,label+" wrong "+p);
    }
    private void ExpectBarrier(Vector3 localDirection,string label,bool simulatedJump)
    {
        Vector3 direction=VillaInteriorEnvironment.WorldRotation*localDirection;
        Vector3 start=character.transform.position; bool blocked=false;
        if(simulatedJump) for(int i=0;i<8;i++)character.Move(Vector3.up*.10f);
        for(int i=0;i<35;i++)
        {
            CollisionFlags flags=character.Move(direction*.08f+Vector3.down*.01f);
            if((flags & CollisionFlags.Sides)!=0){blocked=true;break;}
        }
        for(int i=0;i<20;i++)character.Move(Vector3.down*.08f);
        Check(blocked && character.transform.position.y>7f,label+" did not stop the character from "+start);
        Debug.Log("VILLA 50 BARRIER PASS: "+label+"; simulated jump="+simulatedJump);
    }
    private void CheckCityVisibility(string location)
    {
        int visible=0;
        foreach(var site in NeonCityBuildings.GetSites(5,5))
        {
            if(site.height<27f)continue;
            Vector3 p=new Vector3(site.center.x,OpenWorldLandscape.GroundHeight(site.center.x,site.center.y)+site.height*.85f,site.center.y);
            Vector3 vp=view.WorldToViewportPoint(p);
            if(vp.z<=0f || vp.x<.03f || vp.x>.97f || vp.y<.03f || vp.y>.97f)continue;
            Vector3 d=p-view.transform.position;
            var hits=Physics.RaycastAll(view.transform.position,d.normalized,d.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)
            {
                if(hit.collider==null || hit.transform.IsChildOf(walker.PlayerTransform))continue;
                string n=hit.collider.name;
                // These invisible collision guards correspond to transparent
                // glazing and do not occlude the rendered world.
                if(n=="Terrace window safety" || n.StartsWith("City balcony") || n.StartsWith("Villa balcony sliding glass") ||
                   (n.StartsWith("Villa roof ") && n.Contains("safety")))continue;
                if(n.IndexOf("City",StringComparison.OrdinalIgnoreCase)>=0 && Mathf.Abs(hit.point.x-site.center.x)<=site.width*.5f+.5f && Mathf.Abs(hit.point.z-site.center.y)<=site.depth*.5f+.5f)visible++;
                break;
            }
        }
        Check(visible>=3,location+": fewer than three actual city sightlines: "+visible);
        Debug.Log("VILLA 50 CITY PASS: "+location+" actual building sightlines="+visible);
    }
    private void Aim(Vector3 p)
    {
        Vector3 d=p-view.transform.position;
        walker.PlayerTransform.rotation=Quaternion.Euler(0f,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,0f);
        view.transform.localRotation=Quaternion.Euler(-Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg,0f,0f);
    }
    private void CaptureExterior()
    {
        var obj=new GameObject("TEMP exterior overview camera"); var camera=obj.AddComponent<Camera>();
        camera.CopyFrom(view); camera.enabled=false; camera.fieldOfView=62f;
        Vector3 eye=new Vector3(1f,18f,37f); camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(new Vector3(-38f,7f,3f)-eye));
        Camera old=view; view=camera;
        try { Capture("07-villa-aussen-diagnosekamera.png"); } finally { view=old; Destroy(obj); }
    }
    private void Capture(string name)
    {
        var target=new RenderTexture(1600,900,24);var old=view.targetTexture;var active=RenderTexture.active;float aspect=view.aspect;Texture2D image=null;
        try { view.targetTexture=target;view.aspect=16f/9f;view.Render();RenderTexture.active=target;image=new Texture2D(1600,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();File.WriteAllBytes(Path.Combine(folder,name),image.EncodeToPNG());Debug.Log("VILLA 50 FRAME "+name+" camera="+view.transform.position); }
        finally { view.targetTexture=old;view.aspect=aspect;RenderTexture.active=active;if(image!=null)Destroy(image);target.Release();Destroy(target); }
    }
    private void Finish(bool ok) { if(Completed!=null)Completed(ok); else Application.Quit(ok?0:1); }
    private static void Check(bool value,string error) { if(!value)throw new InvalidOperationException(error); }
}
