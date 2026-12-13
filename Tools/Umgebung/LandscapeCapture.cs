using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Standalone observer loaded only by the instrumented copy of the Windows player.
public sealed class LandscapeCapture : MonoBehaviour
{
    static readonly string[] Sites = { "Boulevard", "Wohnviertel", "Gewerbe", "Waldstrasse" };
    YieldInstruction end;
    Camera view;
    Vector3 eye, aim;
    float fov = 53;
    string output;
    long unexpectedUploads;
    [DllImport("renderdoc.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int RENDERDOC_GetAPI(int version,out IntPtr table);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void CaptureName([MarshalAs(UnmanagedType.LPStr)]string value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Trigger();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Overlay(uint andMask,uint orMask);
    static void FreezeGpuFrame(string name,string folder)
    {
        if(RENDERDOC_GetAPI(10000,out var table)!=1)throw new Exception("RenderDoc API missing");
        T Entry<T>(int slot) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table,slot*IntPtr.Size));
        Entry<Overlay>(8)(0,0);
        Entry<CaptureName>(11)(Path.Combine(folder,name));
        Entry<Trigger>(15)();
    }
    PrototypeCarController car;
    Rigidbody body;
    NeonCityLighting lighting;
    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Landscape capture");
        DontDestroyOnLoad(owner);
        owner.AddComponent<LandscapeCapture>();
    }
    void LateUpdate()
    {
        if (!view) return;
        view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim-eye));
        view.fieldOfView = fov;
    }
    void Photo(string label)
    {
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        if (image.width != 1920 || image.height != 1080) throw new Exception("Unexpected output resolution");
        File.WriteAllBytes(Path.Combine(output, label+".png"),image.EncodeToPNG());
        if(view && Environment.GetEnvironmentVariable("NEON_FIVE_VIEWS")=="1")
        {
            var t=view.transform;
            Debug.Log("FIX PHOTO "+label+" position="+t.position.ToString("F5",CultureInfo.InvariantCulture)+
                " rotation="+t.rotation.ToString("F7",CultureInfo.InvariantCulture)+" fov="+view.fieldOfView.ToString("F3",CultureInfo.InvariantCulture));
            foreach(var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                if(r.enabled && r.isVisible)
                    foreach(var m in r.sharedMaterials)
                        if(m && (!m.shader || !m.shader.isSupported || m.shader.name=="Hidden/InternalErrorShader"))
                            throw new Exception("Unsupported visible shader on "+r.name+"/"+m.name);
        }
        Destroy(image);
    }
    IEnumerator SurfaceAudit(string label)
    {
        if(Environment.GetEnvironmentVariable("NEON_SURFACE_AUDIT")!="1") yield break;
        var active=FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r=>r.enabled && r.isVisible).ToArray();
        foreach(var id in new[]{"terrain","parcels","paving","forest","grass"})
        {
            var group=active.Where(r=>id=="terrain"?r.name=="Map rebuilt terrain":id=="parcels"?r.sharedMaterials.Any(m=>m && m.name.Contains("Tagesboden")):
                id=="paving"?r.sharedMaterials.Any(m=>m && m.name=="Paving"):false).ToArray();
            var mats=id=="grass"||id=="forest"?Resources.FindObjectsOfTypeAll<Material>().Where(m=>m.shader && m.shader.name.Contains("Meadow Wind") &&
                (id=="grass"?m.GetFloat("_GroundedSward")>.5:m.name.IndexOf("view",StringComparison.OrdinalIgnoreCase)>=0)).ToDictionary(m=>m,m=>m.GetFloat("_Cutoff")):null;
            foreach(var r in group)r.forceRenderingOff=true;
            if(mats!=null)foreach(var m in mats.Keys)m.SetFloat("_Cutoff",2);
            yield return Settle(12); Photo(label+"-ohne-"+id);
            foreach(var r in group)r.forceRenderingOff=false;
            if(mats!=null)foreach(var pair in mats)pair.Key.SetFloat("_Cutoff",pair.Value);
            yield return Settle(12);
        }
    }
    void WheelAudit()
    {
        foreach(var hub in car.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Skyline Z-Tune rolling pivot ")))
        {
            Vector3 lowest=new Vector3(0,float.PositiveInfinity,0);
            foreach(var f in hub.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=f.sharedMesh;
                if(!mesh || !mesh.isReadable || !f.GetComponent<MeshRenderer>().enabled)continue;
                var vertices=mesh.vertices;
                foreach(int k in new System.Collections.Generic.HashSet<int>(mesh.triangles))
                {
                    var v=f.transform.TransformPoint(vertices[k]);
                    if(v.y<lowest.y)lowest=v;
                }
            }
            if(!float.IsFinite(lowest.y))throw new Exception("Missing referenced tyre triangles on "+hub.name);
            var floor=Physics.RaycastAll(lowest+Vector3.up*.65f,Vector3.down,1.4f,~0,QueryTriggerInteraction.Ignore)
                .Where(h=>!h.collider.attachedRigidbody && h.normal.y>.72f).OrderBy(h=>h.distance).First();
            Debug.Log("FIX TREAD "+hub.name+" surface="+floor.collider.name+" gapMm="+((lowest.y-floor.point.y)*1000).ToString("F3",CultureInfo.InvariantCulture));
        }
        foreach(var r in car.GetComponentsInChildren<MeshRenderer>())
        {
            var name=r.name.ToLowerInvariant();
            if(!r.enabled || !(name.Contains("tire")||name.Contains("tyre")||name.Contains("wheel")||name.Contains("reifen")))continue;
            var p=r.bounds.center;
            var hits=Physics.RaycastAll(p+Vector3.up*2,Vector3.down,4,~0,QueryTriggerInteraction.Ignore).Where(h=>!h.transform.IsChildOf(car.transform)).OrderBy(h=>h.distance);
            Debug.Log("FIX WHEEL "+r.name+" parent="+r.transform.parent.name+" size="+r.bounds.size.ToString("F3")+" min="+r.bounds.min.y.ToString("F4")+" floor="+string.Join("/",hits.Take(3).Select(h=>h.transform.name+"="+h.point.y.ToString("F4"))));
        }
        foreach(var c in car.GetComponentsInChildren<WheelCollider>())
        {
            c.GetWorldPose(out var p,out _);
            Debug.Log("FIX COLLIDER "+c.name+" pose="+p.ToString("F3")+" ground="+c.isGrounded+" radius="+c.radius);
        }
        foreach(var s in Resources.LoadAll<NeonStreetParking>("ExteriorPack/Parking"))
            Debug.Log("FIX PARK "+s.name+" near="+s.nearMesh.bounds.min.y+" far="+s.farMesh.bounds.min.y+" readable="+s.nearMesh.isReadable);
    }
    IEnumerator UrbanPhotos()
    {
        int i=0;
        foreach(var seed in new[]{new Vector2(-1267.797f,706.67f),new Vector2(-312.61f,2748.742f)})
        {
            var road=NeonExactRoadLayout.Shared.Nearest(seed);
            var pos=road.Position3D;
            yield return Prepare(pos+Vector3.up*.75f);body.detectCollisions=false;
            var along=new Vector3(road.TangentXZ.x,0,road.TangentXZ.y).normalized;
            var side=Vector3.Cross(Vector3.up,along);var direction=(along+side*.34f).normalized;
            eye=pos+side*1.5f+Vector3.up*(i==0?3.6f:5.2f)+direction*6;
            aim=eye+direction*50-Vector3.up*4.3f;fov=67;
            yield return Settle(150);
            Photo(i==0?"Wohnviertel":"Gewerbe");ParkingAudit();
            if(i++==0 && Environment.GetEnvironmentVariable("NEON_FIVE_VIEWS")=="1")
            {
                var maples=FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r=>r.enabled &&
                    r.sharedMaterials.Any(m=>m && m.name.StartsWith("maple_",StringComparison.Ordinal))).ToArray();
                foreach(var r in maples)r.forceRenderingOff=true;
                yield return Settle(40);Photo("Ahorn-Referenzmaske");
                foreach(var r in maples)r.forceRenderingOff=false;
            }
        }
        var club=new Vector3(1702,.78f,-1904);
        yield return Prepare(club);lighting.SetNight(false);
        eye=club+Vector3.up*2;aim=eye+Quaternion.Euler(0,115,0)*Vector3.forward*15;
        yield return Settle(100);
        var holders=FindObjectsByType<Transform>(FindObjectsInactive.Exclude).Where(t=>t.name=="Parked club cars");
        foreach(var holder in holders)
        foreach(Transform model in holder)
        {
            string id=model.localPosition.x<0?"traffic_bmw_e46":"traffic_vw_polo";
            var spec=NeonDistrict.LivingCity.CityTrafficVehicleCatalog.Get(id);
            foreach(string path in spec.WheelPaths)
            {
                var wheel=model.Find(path);var lowest=new Vector3(0,float.PositiveInfinity,0);
                foreach(var mf in wheel.GetComponentsInChildren<MeshFilter>())
                {
                    var mesh=mf.sharedMesh;if(!mesh || !mesh.isReadable)continue;
                    var vertices=mesh.vertices;
                    foreach(int k in new System.Collections.Generic.HashSet<int>(mesh.triangles)){
                        var p=mf.transform.TransformPoint(vertices[k]);if(p.y<lowest.y)lowest=p;
                    }
                }
                if(!float.IsFinite(lowest.y))throw new Exception("Club tyre missing "+id+"/"+path);
                var floor=Physics.RaycastAll(lowest+Vector3.up,Vector3.down,2,~0,QueryTriggerInteraction.Ignore)
                    .Where(h=>!h.collider.attachedRigidbody && h.normal.y>.72f).OrderBy(h=>h.distance).First();
                Debug.Log("FIX CLUB "+id+" "+path+" gapMm="+((lowest.y-floor.point.y)*1000).ToString("F2",CultureInfo.InvariantCulture));
            }
        }
    }
    void ParkingAudit()
    {
        foreach(var group in FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude))
        {
            if(group.name!="park-fox" && group.name!="park-vw_polo" && group.name!="park-toyota_yaris")continue;
            foreach(var level in group.GetLODs())
            {
                var r=level.renderers[0];var f=r.GetComponent<MeshFilter>();var m=f.sharedMesh;
                if(!m.isReadable)throw new Exception("Unreadable display mesh "+m.name);
                float[] gap={float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity};
                var points=new Vector3[4];
                var vertices=m.vertices;var bounds=m.bounds;
                foreach(int k in new System.Collections.Generic.HashSet<int>(m.triangles))
                {
                    var v=vertices[k]-bounds.center;
                    if(Mathf.Abs(v.x)<bounds.extents.x*.52f||Mathf.Abs(v.z)<bounds.extents.z*.25f)continue;
                    int corner=(v.x<0?0:1)+(v.z<0?0:2);
                    if(vertices[k].y<gap[corner]){gap[corner]=vertices[k].y;points[corner]=vertices[k];}
                }
                for(int n=0;n<4;n++){
                    var w=f.transform.TransformPoint(points[n]);
                    float slab=NeonExactMapTerrain.SurfaceHeight(w.x,w.z)+.084f;
                    var hits=Physics.RaycastAll(w+Vector3.up*.55f,Vector3.down,1f,~0,QueryTriggerInteraction.Ignore);
                    foreach(var h in hits)if(!h.collider.attachedRigidbody && h.normal.y>.72f)slab=Mathf.Max(slab,h.point.y);
                    gap[n]=1000*(w.y-slab);
                }
                Debug.Log("FIX STALL "+group.transform.parent.name+"/"+group.name+" "+group.transform.position+" "+r.name+" wheelMm="+string.Join(",",gap.Select(v=>v.ToString("F2",CultureInfo.InvariantCulture))));
            }
        }
    }
    void DrivePose(NeonExactRoadLayout.Footpoint road,float t)
    {
        var line=road.Line;
        double length=Math.Min(56,line.LengthMetres);
        double start=Math.Max(0,Math.Min(road.StationMetres-length*.5,line.LengthMetres-length));
        double station=start+t*length;
        int i=0;
        while(i<line.PointCount-2 && line.StationAtPoint(i+1)<station)i++;
        var a=line.GroundPointAt(i);
        var b=line.GroundPointAt(i+1);
        var tangent=(b-a).normalized;
        var side=Vector3.Cross(Vector3.up,tangent).normalized;
        float fraction=(float)((station-line.StationAtPoint(i))/Math.Max(.001,line.StationAtPoint(i+1)-line.StationAtPoint(i)));
        var p=Vector3.Lerp(a,b,fraction)+Vector3.up*.68f+side*Mathf.Min(1.6f,line.Width*.2f);
        body.position=p; car.transform.SetPositionAndRotation(p,Quaternion.LookRotation(tangent));
        eye=p-tangent*6.3f+Vector3.up*2.25f+side*(1.35f*Mathf.Sin(t*Mathf.PI*2));
        aim=p+tangent*5.5f+Vector3.up*.78f;
    }
    IEnumerator Prepare(Vector3 anchor)
    {
        // Streaming coverage follows the gameplay camera as well as the car.
        // Release the previous photo pose before moving to a different district.
        if (view)
        {
            var previousFollow = view.GetComponent<PrototypeFollowCamera>();
            if (previousFollow) previousFollow.enabled = true;
            view = null;
        }
        car.enabled = false;
        body.isKinematic = true;
        body.position = anchor;
        car.transform.position = anchor;
        Physics.SyncTransforms();
        var preparation = NeonWorldLoading.Prepare(anchor);
        yield return preparation;
        if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover();
        NeonWorldLoading.ClearGarageLaunchCover();
        NeonLaunchCover.Hide();
        body.isKinematic = true;
        body.position = anchor;
        car.transform.position = anchor;
        view = Camera.main;
        var follow = view.GetComponent<PrototypeFollowCamera>();
        if (follow) follow.enabled = false;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.renderMode != RenderMode.WorldSpace) canvas.enabled = false;
    }
    IEnumerator Settle(int frames)
    {
        for (int i=0; i<frames; i++) yield return end;
    }
    IEnumerator WideViews()
    {
        var forest=NeonExactRoadLayout.Shared.Nearest(new Vector2(2232,2187));
        yield return Prepare(forest.Position3D+Vector3.up*.75f);
        var dir=new Vector3(forest.TangentXZ.x,0,forest.TangentXZ.y).normalized;
        var side=Vector3.Cross(Vector3.up,dir);
        eye=forest.Position3D+dir*8-side*(forest.Line.Width*.5f+.75f)+Vector3.up*2.45f;
        aim=eye+dir*45-side*9-Vector3.up*1.7f;fov=66;
        yield return Settle(130);
        CheckDaylight(false);
        Photo("Waldstrasse-Weitwinkel");
        yield return SurfaceAudit("Waldstrasse-Weitwinkel");
        var meadow=NeonExactRoadLayout.Shared.Nearest(new Vector2(1780,2570));
        yield return Prepare(meadow.Position3D+Vector3.up*.75f);
        var offset=new Vector3(5,0,14);
        var ground=meadow.Position3D+offset;
        ground.y=NeonExactMapTerrain.SurfaceHeight(ground.x,ground.z);
        eye=ground+Vector3.up*5.2f;
        aim=eye+new Vector3(43,-3.3f,61);fov=68;
        yield return Settle(130);
        Photo("Offene-Wiese");
        eye+=Vector3.up*7.5f;
        aim=eye+new Vector3(57,-5.5f,38);
        yield return Settle(100);
        Photo("Offene-Wiese-Hoehe");
        eye+=Vector3.up*18;
        aim=eye+new Vector3(47,-10,89);
        yield return Settle(100);
        Photo("Landschaft-Panorama");
        yield return SurfaceAudit("Landschaft-Panorama");
        aim=eye+new Vector3(-65,-12,59);
        yield return Settle(80);
        Photo("Landschaft-Panorama-West");
    }
    IEnumerator NightViews(bool lockPose=false)
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        for(int s=0;s<3;s++)
        {
            var pos=s==0?new Vector3(1702,.78f,-1904):s==1?new Vector3(-1595,.78f,-3831):new Vector3(-929.147f,.78f,664.172f);
            if(s==2) pos=NeonExactRoadLayout.Shared.Nearest(new Vector2(pos.x,pos.z)).Position3D+Vector3.up*.78f;
            var heading=Quaternion.Euler(0,s==0?115f:s==1?32f:75f,0);
            body.rotation=heading;car.transform.rotation=heading;
            yield return Prepare(pos);
            lighting.SetNight(true);
            if(lockPose)
            {
                body.position=pos;body.rotation=heading;
                car.transform.SetPositionAndRotation(pos,heading);
                Physics.SyncTransforms();
            }
            eye=pos-heading*Vector3.forward*5.6f+Vector3.up*1.65f;
            aim=eye+heading*Quaternion.Euler(4,0,0)*Vector3.forward*15;fov=57;
            yield return Settle(lockPose?320:150);
            CheckDaylight(true);
            if(lockPose)NightOwners();
            string site=s==0?"Gleis-7-Nacht":s==1?"Driftkai-Nacht":"Boulevard-Nacht";
            Photo(site);
            var archive=Environment.GetEnvironmentVariable("NEON_FRAME_ARCHIVE");
            if(!string.IsNullOrEmpty(archive))
            {
                FreezeGpuFrame(site,archive);
                yield return Settle(8);
            }
            if(lockPose)
            {
                Debug.Log("ENV NIGHT POSE "+site+" "+car.name+" "+car.transform.position+" "+car.transform.eulerAngles);
                var visible=car.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
                foreach(var r in visible)r.enabled=false;
                yield return Settle(64);
                Photo(site+"-Umfeld");
                foreach(var r in visible)r.enabled=true;
            }
        }
    }
    void NightOwners()
    {
        if(Shader.IsKeywordEnabled("NEON_LOCAL_DAY"))throw new Exception("Local daylight variant selected at night");
        const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
        object Field(object value,string key)=>value.GetType().GetField(key,fields).GetValue(value);
        var forest=typeof(NeonDayLandscape).GetField("forestLods",fields);
        var seats=Type.GetType("NeonTyreSeating, Assembly-CSharp");
        var landscapes=typeof(NeonDayLandscape).GetField("patches",fields);
        int trees=0,cars=0,ground=0,canopy=0;
        foreach(var tuple in (IEnumerable)landscapes.GetValue(null))
        {
            var r=(Renderer)Field(tuple,"Item1");
            if(r && r.sharedMaterial!=(Material)Field(tuple,"Item2"))throw new Exception("Changed night parcel "+r.name);
            if(r)ground++;
        }
        foreach(var places in FindObjectsByType<NeonExteriorPlaces>(FindObjectsInactive.Exclude))
        foreach(var level in (IEnumerable)Field(places,"canopies"))
        {
            var r=(Renderer)Field(level,"renderer");
            if(r && !r.sharedMaterials.SequenceEqual((Material[])Field(level,"original")))throw new Exception("Changed night canopy "+r.name);
            if(r)canopy++;
        }
        if(forest!=null)foreach(var entry in (IEnumerable)forest.GetValue(null))
        {
            var g=(LODGroup)Field(entry,"Item1");if(!g)continue;trees++;
            var saved=(LOD[])Field(entry,"Item2");var active=g.GetLODs();
            if(active.Length!=saved.Length || active.Where((v,i)=>v.screenRelativeTransitionHeight!=saved[i].screenRelativeTransitionHeight || !v.renderers.SequenceEqual(saved[i].renderers)).Any())
                throw new Exception("Changed night LOD "+g.name);
        }
        if(seats!=null)foreach(var obj in Resources.FindObjectsOfTypeAll(seats))
        {
            var seat=(Component)obj;if(!seat || !seat.gameObject.activeInHierarchy)continue;cars++;
            if(!((Vector3)Field(seat,"bodyOffset")).Equals(Vector3.zero) || ((Vector3[])Field(seat,"applied")).Any(x=>!x.Equals(Vector3.zero)))
                throw new Exception("Changed night axle "+seat.name);
            var parked=(Transform[])Field(seat,"parked");
            if(parked!=null)
            {
                var positions=(Vector3[])Field(seat,"authored");
                if(parked.Where((t,i)=>!t.localPosition.Equals(positions[i]) ||
                    Quaternion.Angle(t.localRotation,Quaternion.identity)>.001f).Any() ||
                    !((Transform)Field(seat,"contact")).localPosition.Equals((Vector3)Field(seat,"authoredShadow")))
                    throw new Exception("Changed night car "+seat.name);
            }
            if(Field(seat,"clubWheels")!=null && (!seat.transform.localPosition.Equals((Vector3)Field(seat,"clubPosition")) ||
                Quaternion.Angle(seat.transform.localRotation,(Quaternion)Field(seat,"clubRotation"))>.01f))throw new Exception("Changed night club car "+seat.name);
        }
        Debug.Log("FIX NIGHT OWNERS original grounds="+ground+" canopies="+canopy+" forestLOD="+trees+" vehicleRigs="+cars);
    }
    void CheckDaylight(bool night)
    {
        var sun=RenderSettings.sun;
        if(!sun) sun=GameObject.Find("Sun")?.GetComponent<Light>();
        var enabled=Shader.GetGlobalFloat("_NeonLandDay");
        var habitat=Shader.GetGlobalTexture("_NeonHabitat");
        var exposure=VolumeManager.instance.stack.GetComponent<ColorAdjustments>();
        Debug.Log("ENV LIGHT "+(night?"night":"day")+" active="+enabled+" cookie="+sun?.cookie?.name+
            " controls="+habitat?.width+" exposure="+exposure?.postExposure.value+" cookieOffset="+
            (sun?sun.GetUniversalAdditionalLightData().lightCookieOffset:Vector2.zero));
        if(Path.GetFileName(output).StartsWith("Vorher",StringComparison.Ordinal)) return;
        foreach(var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if(!r.enabled || !r.isVisible) continue;
            foreach(var material in r.sharedMaterials)
                if(material && (!material.shader || !material.shader.isSupported || material.shader.name=="Hidden/InternalErrorShader"))
                    throw new Exception("Unsupported visible material: "+r.name+" / "+material.name);
        }
        if(night ? enabled!=0 || (sun && sun.cookie && sun.cookie.name=="CloudTransmission") :
            enabled!=1 || !habitat || habitat.width!=4096 || !sun || !sun.cookie || sun.cookie.name!="CloudTransmission")
            throw new Exception("Daylight resources or night restoration invalid.");
    }
    IEnumerator ForestGrassCost()
    {
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(2232,2187));
        yield return Prepare(road.Position3D + Vector3.up * .75f);
        body.detectCollisions = false;
        lighting.SetNight(false);
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        fov = 58;
        var pipe = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
        if (pipe.renderScale != 1) throw new Exception("Forest control requires native rendering");
        var landscape = FindAnyObjectByType<NeonDayLandscape>();
        var fern = typeof(NeonDayLandscape).GetField("fern", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var grass = typeof(NeonInstancedGrass).GetProperty("DiagnosticHidden", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var fernMesh = (Mesh)fern.GetValue(landscape);
        var hidden = (bool)grass.GetValue(null);
        if (hidden || !fernMesh) throw new Exception("Forest control requires active vegetation");
        try
        {
            foreach (var stage in new[]{"Vegetation-1", "Ohne-Gras-und-Farne", "Vegetation-2"})
            {
                bool omit = stage == "Ohne-Gras-und-Farne";
                grass.SetValue(null,omit);
                fern.SetValue(landscape,omit ? null : fernMesh);
                var times = new double[360];
                double previous = 0;
                for (int i = -100; i < times.Length; i++)
                {
                    DrivePose(road,Mathf.Max(i,0)/359f);
                    yield return end;
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (i >= 0) times[i] = (now-previous)*1000;
                    previous = now;
                }
                File.WriteAllLines(Path.Combine(output,stage+".csv"),times.Select(x=>x.ToString("F4",CultureInfo.InvariantCulture)));
                Array.Sort(times);
                Debug.Log("FOREST GRASS CONTROL "+stage+" median="+((times[179]+times[180])*.5).ToString("F3",CultureInfo.InvariantCulture));
            }
        }
        finally
        {
            grass.SetValue(null,hidden);
            fern.SetValue(landscape,fernMesh);
        }
    }

    IEnumerator Start()
    {
        end = new WaitForEndOfFrame();
        Application.runInBackground = true;
        output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        for (int i=0;i<55;i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        body = car.GetComponent<Rigidbody>();
        lighting = FindFirstObjectByType<NeonCityLighting>();
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        var hud = car.GetComponent<PrototypeDrivingHUD>();
        if (hud) hud.enabled = false;
        var uploads = Recorder.Get("Shader.CreateGPUProgram");
        if (!uploads.isValid || !SystemInfo.graphicsDeviceName.Contains("Intel"))
            throw new Exception("Expected Intel GPU and program recorder");
        uploads.enabled = true;
        GraphicsSettings.logWhenShaderIsCompiled = true;
        Debug.Log("ENV DEVICE " + SystemInfo.graphicsDeviceName + " build=" + Application.buildGUID);
        if (Environment.GetEnvironmentVariable("NEON_FOREST_GRASS_CONTROL")=="1")
        {
            yield return ForestGrassCost();
            Debug.Log("LandscapeCapture COMPLETE");
            Application.Quit(0);
            yield break;
        }
        if (Environment.GetEnvironmentVariable("NEON_ENV_NIGHT")=="1")
        {
            yield return NightViews(true);
            Debug.Log("LandscapeCapture COMPLETE");
            Application.Quit(0);
            yield break;
        }
        if (Environment.GetEnvironmentVariable("NEON_GRASS_INSPECT")=="1")
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
            var road=NeonExactRoadLayout.Shared.Nearest(new Vector2(-312.61f,2748.742f));
            var along=new Vector3(road.TangentXZ.x,0,road.TangentXZ.y).normalized;
            var side=Vector3.Cross(Vector3.up,along);
            yield return Prepare(road.Position3D+Vector3.up*.75f);
            lighting.SetNight(false);
            var dir=(along+side*.34f).normalized;
            eye=road.Position3D+side*1.5f+Vector3.up*5.2f+dir*6;
            aim=eye+dir*50-Vector3.up*4.3f;fov=67;
            yield return Settle(130);
            Photo("Original");
            var all=Resources.FindObjectsOfTypeAll<Material>().Where(m=>m.shader && m.shader.name=="NeonDistrict/Instanced Meadow Wind").ToArray();
            foreach(var m in all) Debug.Log("ENV GRASS "+m.name+" sward="+m.GetFloat("_GroundedSward")+" lawn="+m.GetFloat("_Lawn")+" tex="+m.GetTexture("_BaseMap")?.name);
            foreach(var label in new[]{"Native","Grass","Alle"})
            {
                var selected=all.Where(m=>label=="Alle" || m.name.IndexOf(label,StringComparison.OrdinalIgnoreCase)>=0).ToDictionary(m=>m,m=>m.GetFloat("_Cutoff"));
                foreach(var m in selected.Keys)m.SetFloat("_Cutoff",2);
                yield return Settle(60);
                Photo(label);
                foreach(var item in selected) item.Key.SetFloat("_Cutoff",item.Value);
            }
            Debug.Log("LandscapeCapture COMPLETE");
            Application.Quit(0);
            yield break;
        }
        if (Environment.GetEnvironmentVariable("NEON_ENV_SURVEY")=="1")
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
            lighting.SetNight(false);
            yield return WideViews();
            Debug.Log("LandscapeCapture COMPLETE");
            Application.Quit(0);
            yield break;
        }
        if (Path.GetFileName(output).EndsWith("-Details",StringComparison.Ordinal))
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
            var refRoad=NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f,664.172f));
            var dir=new Vector3(refRoad.TangentXZ.x,0,refRoad.TangentXZ.y).normalized;
            var right=Vector3.Cross(Vector3.up,dir);
            var pos=refRoad.Position3D+Vector3.up*.58f;
            yield return Prepare(pos);
            body.detectCollisions=false;
            body.rotation=Quaternion.LookRotation(dir);
            car.transform.SetPositionAndRotation(pos,body.rotation);
            lighting.SetNight(false);
            eye=pos+right*5.7f-dir*3.8f+Vector3.up*1.72f;
            aim=pos+Vector3.up*.61f; fov=46;
            yield return Settle(160);
            CheckDaylight(false);
            Photo("Lack-und-Umgebung");
            WheelAudit();
            if(Environment.GetEnvironmentVariable("NEON_FIVE_VIEWS")=="1")ParkingAudit();
            if(Environment.GetEnvironmentVariable("NEON_CONTACT_ONLY")=="1")
            {
                ParkingAudit();yield return UrbanPhotos();
                Debug.Log("LandscapeCapture COMPLETE");Application.Quit(0);yield break;
            }
            var vehicle=car.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
            foreach(var r in vehicle)r.enabled=false;
            yield return Settle(80);
            Photo("Messmaske");
            foreach(var r in vehicle) r.enabled=true;
            // A reserved viewpoint inside the map frame, looking across the northern hill pass.
            var openRoad=NeonExactRoadLayout.Shared.Nearest(new Vector2(2680,2670));
            yield return Prepare(openRoad.Position3D+Vector3.up*.75f);
            eye=openRoad.Position3D+new Vector3(2.7f,8.2f,5.2f);
            aim=eye+new Vector3(39,-3,63); fov=67;
            yield return Settle(150);
            Photo("Huegelpass");
            yield return WideViews();
            if(Environment.GetEnvironmentVariable("NEON_FIVE_VIEWS")=="1")yield return UrbanPhotos();
            if(Environment.GetEnvironmentVariable("NEON_FIVE_VIEWS")!="1" &&
               !Path.GetFileName(output).StartsWith("Vorher",StringComparison.Ordinal)) yield return NightViews();
            Debug.Log("LandscapeCapture COMPLETE");
            Application.Quit(0);
            yield break;
        }
        var seeds = new[]{ new Vector2(-929.147f,664.172f), new Vector2(-1267.797f,706.67f),
            new Vector2(-312.61f,2748.742f), new Vector2(2232,2187), new Vector2(3014,3240) };
        for (int site=0;site<seeds.Length;site++)
        {
            var road=NeonExactRoadLayout.Shared.Nearest(seeds[site]);
            var origin=road.Position3D;
            var along=new Vector3(road.TangentXZ.x,0,road.TangentXZ.y).normalized;
            var side=Vector3.Cross(Vector3.up,along);
            yield return Prepare(origin+Vector3.up*.75f);
            body.detectCollisions=false;
            lighting.SetNight(false);
            foreach (var level in new[]{5,3})
            {
                if (site==4 && level==3) continue;
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
                var pipe = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                if(Mathf.Abs(pipe.renderScale-(level==3?.9f:1))>.001f ||
                    (level==3 && pipe.upscalingFilter!=UpscalingFilterSelection.STP))
                    throw new Exception("Graphics preset mismatch");
                if (level==5 && site>0)
                {
                    // Look diagonally along the verges with the vehicle behind the camera.
                    eye=origin+(site==3?Vector3.zero:side*1.5f)+Vector3.up*(site==4?7.5f:site==2?5.2f:3.6f);
                    var direction = site==3 ? new Vector3(.82f,0,.57f) :
                        site==4 ? new Vector3(.80f,0,.60f) : (along+side*.34f).normalized;
                    eye+=direction*6;
                    aim=eye+direction*50+Vector3.up*(site==4?-3:-4.3f);
                    fov=67;
                    yield return Settle(150);
                    CheckDaylight(false);
                    string name=site==4?"Landschaft-Horizont":Sites[site];
                    Photo(name);
                    foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                        if(r.enabled && r.isVisible && r.bounds.SqrDistance(eye)<95*95 && r.sharedMaterials.Any(m=>m && (m.shader.name.Contains("Landscape") || m.shader.name.Contains("Canopy"))))
                            Debug.Log("ENV SURFACE "+name+" "+r.name+" "+string.Join(",", r.sharedMaterials.Select(m=>m?m.name:"-")));
                }
                if (site==4) continue;
                var key=Sites[site]+"-"+(level==3?"Hoch":"Ultra");
                var times=new double[360];
                long count=0;
                double previous=0;
                fov=58;
                for(int i=-100;i<360;i++)
                {
                    DrivePose(road,Mathf.Max(i,0)/359f);
                    yield return end;
                    double now=Time.realtimeSinceStartupAsDouble;
                    if(i>=0)
                    {
                        times[i]=(now-previous)*1000;
                        int programs=uploads.sampleBlockCount;
                        count+=programs;
                        if(programs>0) Debug.Log("ENV UPLOAD "+key+" frame="+i+" count="+programs);
                    }
                    previous=now;
                }
                File.WriteAllLines(Path.Combine(output,key+".csv"),times.Select(x=>x.ToString("F4",CultureInfo.InvariantCulture)));
                Array.Sort(times);
                Debug.Log("ENV DRIVE "+key+" median="+((times[179]+times[180])*.5).ToString("F3",CultureInfo.InvariantCulture)+" uploads="+count+" scale="+pipe.renderScale+" filter="+pipe.upscalingFilter);
                unexpectedUploads+=count;
            }
        }
        yield return NightViews();
        if (unexpectedUploads!=0) Debug.LogWarning("ENV measured uploads="+unexpectedUploads);
        Debug.Log("LandscapeCapture COMPLETE");
        Application.Quit(0);
    }
}
