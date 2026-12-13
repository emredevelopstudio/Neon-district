#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Uses the real procedural streamer and mesh adapter. Synthetic impact
/// and observer relocation exercise lifecycle; these are not driving measurements.</summary>
[InitializeOnLoad]
public static class NeonEnvironmentStreamingValidation
{
    internal const string Flag="NeonEnvironmentStreamingValidation.Running";
    static NeonEnvironmentStreamingValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        NeonPhase5AIsolatedPrefs.Begin(Flag);
        try {EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
        catch {NeonPhase5AIsolatedPrefs.End(Flag);throw;}
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP actual chunk lifecycle audit").AddComponent<NeonEnvironmentStreamingRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
}
public sealed class NeonEnvironmentStreamingRunner : MonoBehaviour
{
    private bool done;private double deadline;
    private IEnumerator Start()
    {
        deadline=Time.realtimeSinceStartupAsDouble+150;
        yield return null;yield return null;yield return new WaitForSecondsRealtime(2);
        var stream=FindFirstObjectByType<NeonWorldStreamer>();
        var car=FindFirstObjectByType<PrototypeCarController>();
        if(stream==null||car==null){Finish(false,"missing world");yield break;}
        var body=car.GetComponent<Rigidbody>();
        var prop=NeonEnvironmentSystem.Props.FirstOrDefault(p=>p!=null&&p.kind==NeonEnvironmentProp.Kind.Signal&&p.fragments.Count>0&&p.GetComponentInParent<NeonWorldStreamer>()!=null&&
            Mathf.Abs(Mathf.Abs(p.transform.position.x)-10f)<.1f&&(Mathf.Abs(p.transform.position.z-90f)<.1f||Mathf.Abs(p.transform.position.z-110f)<.1f));
        if(prop==null){Finish(false,"no actual streamed workshop signal");yield break;}
        var originalTarget=stream.player;
        var originalConstraints=body.constraints;
        body.constraints=RigidbodyConstraints.FreezeAll;
        bool cityExpected=OptionalEnabled("NeonCity40"),city50Expected=OptionalEnabled("NeonCity50");
        double cityStop=Time.realtimeSinceStartupAsDouble+20;
        while(cityExpected&&!PublicRealmReady(stream)&&Time.realtimeSinceStartupAsDouble<cityStop)yield return null;
        bool cityPass=!cityExpected||ValidatePublicRealm(stream,city50Expected,body,true,"initial");
        if(!cityExpected)Debug.Log("ENVIRONMENT PUBLIC REALM VALIDATION SKIP optional City40 assembly disabled or absent");
        bool trafficExpected=Environment.GetCommandLineArgs().Contains("-livingCityPilot")&&OptionalType("NeonDistrict.LivingCity.CityIntersection")!=null;
        Component intersection=FindIntersection();
        double trafficStop=Time.realtimeSinceStartupAsDouble+10;
        while(trafficExpected&&intersection==null&&Time.realtimeSinceStartupAsDouble<trafficStop){yield return null;intersection=FindIntersection();}
        trafficExpected|=intersection!=null;
        bool trafficWasHealthy=intersection!=null&&!IntersectionFailed(intersection);
        var batch=prop.fragments[0].batch;
        var mesh=batch.GetComponent<MeshFilter>().sharedMesh;
        int originalIndices=mesh.triangles.Length;
        string id=prop.persistentId;
        var timer=System.Diagnostics.Stopwatch.StartNew();
        bool broke=prop.TryImpact(body,Vector3.forward*22.222f,prop.transform.position+Vector3.up*.8f,Vector3.back);
        timer.Stop();
        if(!broke){Finish(false,"synthetic lifecycle impact rejected");yield break;}
        Debug.Log("ENVIRONMENT MESH activation_ms="+timer.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" originalTriangles="+originalIndices/3+" brokenRenderers="+prop.GetComponentsInChildren<MeshRenderer>().Length);
        yield return new WaitForSecondsRealtime(3);
        bool trafficPass=!trafficExpected||(trafficWasHealthy&&IntersectionFailed(intersection));
        Debug.Log("ENVIRONMENT LIVING CITY SIGNAL "+(!trafficExpected?"SKIP optional pilot inactive":trafficPass?"PASS healthy junction became failed after workshop post impact":"FAIL junction did not enter failed state"));
        Capture(prop);
        prop.Freeze();
        Vector3 position=prop.transform.position;Quaternion rotation=prop.transform.rotation;
        bool meshPass=mesh.triangles.Length==originalIndices&&batch.GetComponent<MeshFilter>().sharedMesh!=mesh&&batch.GetComponent<MeshFilter>().sharedMesh.triangles.Length<originalIndices&&prop.GetComponentsInChildren<MeshRenderer>().Length>=4;
        var target=new GameObject("TEMP streaming observer");
        target.transform.position=new Vector3(4200,0,4200);stream.player=target.transform;
        double stop=Time.realtimeSinceStartupAsDouble+30;
        while(prop!=null&&Time.realtimeSinceStartupAsDouble<stop)yield return null;
        bool unloaded=prop==null;
        int retained=NeonEnvironmentSystem.RememberedCount;
        stream.player=originalTarget;
        stop=Time.realtimeSinceStartupAsDouble+30;
        NeonEnvironmentProp restored=null;
        while(Time.realtimeSinceStartupAsDouble<stop)
        {
            restored=NeonEnvironmentSystem.Props.FirstOrDefault(p=>p!=null&&p.persistentId==id&&p.IsBroken);
            if(restored!=null)break;
            yield return null;
        }
        bool restoredPass=restored!=null&&Vector3.Distance(restored.transform.position,position)<.01f&&Quaternion.Angle(restored.transform.rotation,rotation)<.1f&&!NeonEnvironmentSystem.IsSignalOperational(id);
        cityStop=Time.realtimeSinceStartupAsDouble+20;
        while(cityExpected&&!PublicRealmReady(stream)&&Time.realtimeSinceStartupAsDouble<cityStop)yield return null;
        cityPass&=!cityExpected||ValidatePublicRealm(stream,city50Expected,body,false,"reloaded");
        if(trafficExpected)trafficPass&=IntersectionFailed(FindIntersection());
        Debug.Log("ENVIRONMENT ACTUAL CHUNK "+(meshPass&&unloaded&&restoredPass?"PASS":"FAIL")+" originalMeshPreserved="+meshPass+" destroyedOnUnload="+unloaded+" restoredDamagePoseAndSignal="+restoredPass+" cached="+retained+" currentProps="+NeonEnvironmentSystem.Props.Count+" loadedChunks="+stream.LoadedCount);
        bool resumePass=false;
        if(restored!=null)
        {
            restored.TryImpact(body,Vector3.forward*5,restored.transform.position,Vector3.back);
            restored.Body.linearVelocity=Vector3.up*2;
            restored.Freeze(true);
            yield return new WaitForSecondsRealtime(1.1f);
            restored.Tick(.25f,restored.transform.position);
            resumePass=restored.Simulating;
            Debug.Log("ENVIRONMENT SUSPENDED RESUME "+(resumePass?"PASS":"FAIL"));
        }
        var stress=new GameObject("TEMP bounded debris audit");
        int peak=NeonEnvironmentSystem.SimulatedCount;
        for(int i=0;i<70;i++)
        {
            var go=new GameObject("Budget prop "+i);go.transform.SetParent(stress.transform,false);
            go.transform.position=new Vector3(100+i*2,5,100);
            go.AddComponent<BoxCollider>();
            var p=go.AddComponent<NeonEnvironmentProp>();p.Configure(NeonEnvironmentProp.Kind.SmallObject,"");
            p.TryImpact(body,Vector3.forward*8,go.transform.position,Vector3.back);
            peak=Mathf.Max(peak,NeonEnvironmentSystem.SimulatedCount);
        }
        bool budgetPass=peak<=NeonEnvironmentSystem.MaximumSimulatedBodies;
        Debug.Log("ENVIRONMENT BODY BUDGET "+(budgetPass?"PASS":"FAIL")+" peak="+peak+" limit="+NeonEnvironmentSystem.MaximumSimulatedBodies);
        Destroy(stress);Destroy(target);
        body.constraints=originalConstraints;
        Finish(meshPass&&unloaded&&restoredPass&&resumePass&&budgetPass&&cityPass&&trafficPass,"actual chunk unload/reload, mesh ownership, City40/50 coexistence, signal outage, resume and body budget; synthetic setup, not a driving test");
    }

    private static Type OptionalType(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name,false)).FirstOrDefault(t=>t!=null);
    private static bool OptionalEnabled(string name)=>OptionalType(name)?.GetProperty("Enabled",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static)?.GetValue(null,null) is bool enabled&&enabled;
    private static Component FindIntersection()=>FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).FirstOrDefault(c=>c!=null&&c.GetType().FullName=="NeonDistrict.LivingCity.CityIntersection");
    private static bool IntersectionFailed(Component intersection)=>intersection!=null&&intersection.GetType().GetProperty("Failed")?.GetValue(intersection,null) is bool failed&&failed;
    private static Transform PublicRealm(NeonWorldStreamer stream)=>stream.transform.Find("Chunk 05-05/City 4.0 public realm");
    private static bool PublicRealmReady(NeonWorldStreamer stream){var realm=PublicRealm(stream);return realm!=null&&realm.GetComponent<NeonEnvironmentAdapter>()!=null;}
    private static bool ValidatePublicRealm(NeonWorldStreamer stream,bool city50,Rigidbody body,bool exercise,string stage)
    {
        var realm=PublicRealm(stream);
        if(realm==null||realm.GetComponent<NeonEnvironmentAdapter>()==null){Debug.LogError("ENVIRONMENT PUBLIC REALM "+stage+" FAIL not adapted");return false;}
        var trees=realm.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("City40 branching tree ",StringComparison.Ordinal)||t.name.StartsWith("City50 upright hornbeam ",StringComparison.Ordinal)||t.name.StartsWith("City50 spreading lime ",StringComparison.Ordinal)).ToArray();
        bool fixedTrees=trees.Length==(city50?7:5)&&trees.All(t=>t.GetComponentsInChildren<Collider>(true).Any(c=>c.enabled&&!c.isTrigger)&&t.GetComponentsInChildren<Rigidbody>(true).Length==0);
        var bins=NeonEnvironmentSystem.Props.Where(p=>p!=null&&p.kind==NeonEnvironmentProp.Kind.Bin&&p.transform.IsChildOf(realm)).ToArray();
        bool binsPass=bins.Length==3&&bins.All(p=>p.GetComponents<Collider>().Any(c=>c.enabled&&!c.isTrigger));
        var chunk=realm.parent;
        var trim=chunk.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f.name=="Showcase facade frames and roof detail");
        bool omissionsPass=!city50||NoRemovedPlazaGeometry(chunk,trim);
        bool releasedPass=true;
        if(exercise&&binsPass)
        {
            var bin=bins[0];
            releasedPass=bin.TryImpact(body,Vector3.forward*8,bin.transform.position+Vector3.up*.4f,Vector3.back)&&bin.IsBroken&&
                bin.GetComponentsInChildren<MeshRenderer>().Length==2&&bin.GetComponents<Collider>().Any(c=>c.enabled&&!c.isTrigger);
            bin.Freeze();
            // Exercise the shared original trim after City50 has removed obsolete plaza props.
            if(city50)
            {
                var originalBin=NeonEnvironmentSystem.Props.FirstOrDefault(p=>p!=null&&!p.IsBroken&&p.kind==NeonEnvironmentProp.Kind.Bin&&p.transform.IsChildOf(chunk)&&
                    p.fragments.Count>0&&p.fragments[0].batch!=null&&p.fragments[0].batch.GetComponent<MeshFilter>()==trim&&p.GetComponents<Collider>().Any(c=>c.enabled));
                if(originalBin==null)releasedPass=false;
                else
                {
                    Mesh owned=trim.sharedMesh;
                    releasedPass&=originalBin.TryImpact(body,Vector3.forward*8,originalBin.transform.position+Vector3.up*.4f,Vector3.back)&&originalBin.IsBroken&&trim.sharedMesh==owned;
                    originalBin.Freeze();
                    NeonEnvironmentMeshBatch.RefreshExternalMeshes();
                    releasedPass&=originalBin.GetComponents<Collider>().Any(c=>c.enabled&&!c.isTrigger);
                }
                omissionsPass&=NoRemovedPlazaGeometry(chunk,trim);
            }
        }
        bool pass=fixedTrees&&binsPass&&omissionsPass&&releasedPass;
        Debug.Log("ENVIRONMENT PUBLIC REALM "+stage+" "+(pass?"PASS":"FAIL")+" trees="+trees.Length+" fixedTrees="+fixedTrees+" bins="+bins.Length+" binsReady="+binsPass+" noRemovedGhosts="+omissionsPass+" releasedBins="+releasedPass);
        return pass;
    }
    private static bool NoRemovedPlazaGeometry(Transform chunk,MeshFilter trim)
    {
        if(trim==null||trim.sharedMesh==null||!trim.sharedMesh.isReadable)return false;
        var removed=new[]{new Bounds(new Vector3(196f,2.3f,148f),new Vector3(9f,5.4f,6f)),new Bounds(new Vector3(232.4f,2.3f,144f),new Vector3(2.8f,5.4f,9f)),new Bounds(new Vector3(232.4f,2.3f,180f),new Vector3(2.8f,5.4f,9f))};
        foreach(var collider in chunk.GetComponentsInChildren<Collider>(true))
            if(collider.name=="Fixed city tree"&&collider.enabled&&collider.gameObject.activeInHierarchy&&removed.Any(b=>b.Contains(collider.bounds.center)))return false;
        var vertices=trim.sharedMesh.vertices;var indices=trim.sharedMesh.triangles;
        for(int i=0;i<indices.Length;i+=3)
        {
            Vector3 a=trim.transform.TransformPoint(vertices[indices[i]]),b=trim.transform.TransformPoint(vertices[indices[i+1]]),c=trim.transform.TransformPoint(vertices[indices[i+2]]);
            foreach(var volume in removed)if(volume.Contains(a)&&volume.Contains(b)&&volume.Contains(c))return false;
        }
        return true;
    }

    private static void Capture(NeonEnvironmentProp prop)
    {
        if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
        var go=new GameObject("TEMP actual street collision camera");
        RenderTexture rt=null;Texture2D pixels=null;var previous=RenderTexture.active;
        try
        {
            var camera=go.AddComponent<Camera>();camera.enabled=false;
            Vector3 subject=prop.GetBounds().center;
            camera.transform.position=subject+new Vector3(-8,6,-10);
            camera.transform.LookAt(subject);camera.fieldOfView=54;camera.farClipPlane=300;
            rt=new RenderTexture(1600,900,24);camera.targetTexture=rt;camera.Render();
            RenderTexture.active=rt;pixels=new Texture2D(1600,900,TextureFormat.RGB24,false);
            pixels.ReadPixels(new Rect(0,0,1600,900),0,0);pixels.Apply();
            string directory=System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../Projektmaterial/Vorschauen"));
            System.IO.Directory.CreateDirectory(directory);
            string path=System.IO.Path.Combine(directory,"EnvironmentPhysics-ActualStreet-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".png");
            System.IO.File.WriteAllBytes(path,pixels.EncodeToPNG());Debug.Log("ENVIRONMENT ACTUAL STREET EVIDENCE "+path);
        }
        finally
        {
            RenderTexture.active=previous;
            if(rt!=null){rt.Release();Destroy(rt);}
            if(pixels!=null)Destroy(pixels);
            Destroy(go);
        }
    }

    private void Update(){if(!done&&deadline>0&&Time.realtimeSinceStartupAsDouble>deadline)Finish(false,"lifecycle timeout");}
    private void Finish(bool passed,string detail)
    {
        if(done)return;done=true;
        Debug.Log("ENVIRONMENT STREAMING VALIDATION "+(passed?"PASS ":"FAIL ")+detail);
        NeonPhase5AIsolatedPrefs.Complete(NeonEnvironmentStreamingValidation.Flag,passed);
    }
}
#endif


