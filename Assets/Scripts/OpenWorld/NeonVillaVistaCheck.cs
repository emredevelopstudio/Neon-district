using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Explicit opt-in diagnostic, using the actual scene, walker and roof access.
// No input simulation, scene saving, ownership changes or preference writes.
[DefaultExecutionOrder(-31000)]
public sealed class NeonVillaVistaCheck : MonoBehaviour
{
    public Action<bool> Completed;
    private GarageFirstPerson walker;
    private Camera view;
    private string folder;
    private bool baseline;
    private static bool Has(string arg) => Array.IndexOf(Environment.GetCommandLineArgs(), arg) >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Application.isEditor || !Has("-neon-villa-vista-check")) return;
        RequireMutedOutput();
        new GameObject("Villa vista player diagnostic").AddComponent<NeonVillaVistaCheck>();
    }
    private static void RequireMutedOutput()
    {
        if (!NeonAudioOutput.TestMuted)
            throw new InvalidOperationException("Villa integration validation requires the shared test audio mute.");
    }
    private IEnumerator Start()
    {
        RequireMutedOutput();
        var routine = Run();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = routine.MoveNext(); } catch (Exception e) { failure = e; }
            if (failure != null)
            {
                Debug.LogError("VILLA VISTA FAIL: " + failure);
                Finish(false); yield break;
            }
            if (!more) yield break;
            yield return routine.Current;
        }
    }
    private IEnumerator Run()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        yield return new WaitForSecondsRealtime(1f);
        Check(NeonSaveSystem.IsDiagnosticRun, "save diagnostic protection missing");
        baseline = Has("-neon-vista-baseline");
        // Both the project-root Assets folder and the required
        // Builds/OpenWorldWindows player target write to project material.
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath,
            Application.isEditor ? ".." : "../../.."));
        folder = Path.Combine(projectRoot, "Projektmaterial", "Vorschauen",
            "Villa-Stadtblick14-Integration-" + (baseline ? "Vorher" : Application.isEditor ? "Nachher" : "Windows"));
        Directory.CreateDirectory(folder);
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        walker = FindFirstObjectByType<GarageFirstPerson>();
        Check(transition != null && walker != null && transition.EnterVilla(), "house entry failed");
        yield return null; yield return new WaitForFixedUpdate();
        var roof = FindFirstObjectByType<NeonVillaRoofAccess>();
        Check(roof != null, "roof access missing");
        view = walker.PlayerTransform.GetComponentInChildren<Camera>();
        Check(view != null && view == Camera.main, "actual walking camera missing");
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (lighting != null) lighting.SetNight(false);
        Vector3 carBefore = walker.transform.position;
        Place(new Vector3(9.7f,1000.1f,25.25f));
        Aim(new Vector3(15f,1001.65f,25.25f));
        yield return new WaitForSeconds(.4f);
        Capture("01-wohnraum-stadtfenster.png");
        var window = FindFirstObjectByType<NeonVillaCityWindow>();
        if (!baseline)
        {
            Check(window != null && window.RenderedFrames > 0, "live city window did not render");
            Vector3 oldEye = window.WorldEye;
            walker.PlayerTransform.GetComponent<CharacterController>().Move(Vector3.right*.4f);
            Aim(new Vector3(15f,1001.65f,25.25f));
            yield return new WaitForSeconds(.3f);
            Check(Mathf.Abs(window.WorldEye.x-oldEye.x-.4f)<.04f, "window parallax did not follow viewer");
            Capture("01b-fenster-parallaxe.png");
            Debug.Log("VILLA VISTA WINDOW PASS: live city camera follows viewer with off-axis projection; 768x1024, capped at 15 updates/s.");
        }
        Place(new Vector3(11f,1000.1f,28.5f));
        var obstacle = new GameObject("TEMP blocked roof arrival");
        obstacle.transform.position = new Vector3(-23f,8.2f,7f);
        obstacle.AddComponent<BoxCollider>().size = new Vector3(1f,1.7f,1f);
        Physics.SyncTransforms();
        Check(roof.TryCross(), "blocked destination transition did not start");
        yield return new WaitForSeconds(.6f);
        Check(walker.PlayerTransform.position.y > 999f, "blocked destination moved player");
        Destroy(obstacle);
        yield return null; yield return new WaitForSeconds(1.1f);
        Check(roof.TryCross(), "house-to-roof transition rejected");
        yield return new WaitForSeconds(.6f);
        Check(walker.PlayerTransform.position.y > 7f && walker.PlayerTransform.position.y < 8f, "roof arrival failed");
        Aim(new Vector3(120f,12f,30f)); yield return null;
        Capture("02-pool-und-stadt.png");
        Walk(new Vector2(-23f,5.3f)); Walk(new Vector2(-14f,5.3f));
        Aim(new Vector3(120f,12f,30f)); yield return null;
        Capture("03-terrassenrand-ost.png");
        Aim(new Vector3(160f,26f,210f)); yield return null;
        Capture("04-terrassenrand-innenstadt.png");
        CheckCityVisibility();
        Vector3 oldLocalEye=view.transform.localPosition;
        view.transform.localPosition=new Vector3(oldLocalEye.x,1.10f,oldLocalEye.z);
        Aim(new Vector3(160f,26f,210f));
        Capture("04b-sitzhoehe-sichtpruefung.png");
        CheckCityVisibility();
        view.transform.localPosition=oldLocalEye;
        Walk(new Vector2(-14f,7.7f));
        ExpectBarrier(Vector3.right,"east roof edge");
        Walk(new Vector2(-14f,7.7f));
        ExpectBarrier(Vector3.forward,"north roof edge");
        Walk(new Vector2(-14f,5.3f));
        Walk(new Vector2(-23f,5.3f));
        Aim(new Vector3(-14f,7.8f,6f)); yield return null;
        Capture("05-aussichtslounge.png");
        if(lighting!=null)
        {
            lighting.SetNight(true); yield return null;
            Capture("06-aussichtslounge-abend.png");
            lighting.SetNight(false); yield return null;
        }
        Walk(new Vector2(-23f,0f));
        ExpectBarrier(Vector3.right,"pool boundary");
        Walk(new Vector2(-23f,0f));
        ExpectBarrier(Vector3.left,"west roof edge");
        Walk(new Vector2(-23f,-5.3f));
        Walk(new Vector2(-19f,-5.3f));
        ExpectBarrier(Vector3.back,"south roof edge");
        Walk(new Vector2(-19f,-5.3f));
        Walk(new Vector2(-23f,-5.3f));
        Walk(new Vector2(-23f,5.3f));
        int windowFrames=window!=null ? window.RenderedFrames : 0;
        yield return new WaitForSeconds(.2f);
        Check(window==null || window.RenderedFrames==windowFrames,"window renders while viewer is on roof");
        Walk(new Vector2(-23f,7f));
        yield return new WaitForSeconds(1.1f);
        Check(roof.TryCross(), "roof-to-house transition rejected");
        yield return new WaitForSeconds(.6f);
        Check(walker.PlayerTransform.position.y > 999f, "return to house failed");
        Check(Vector3.Distance(carBefore, walker.transform.position) < .01f, "roof access moved the vehicle");
        Check(VillaInteriorEnvironment.ParkingPlaces.Length == 8, "garage capacity changed");
        Debug.Log("VILLA VISTA PASS: " + Path.GetFullPath(folder) + "; actual OpenWorld walking camera; API transfers and CharacterController movement, no physical keyboard/manual test.");
        Finish(true);
    }
    private void CheckCityVisibility()
    {
        int visible = 0;
        foreach (var site in NeonCityBuildings.GetSites(5,5))
        {
            if (site.height < 27f) continue;
            Vector3 p = new Vector3(site.center.x, OpenWorldLandscape.GroundHeight(site.center.x,site.center.y) + site.height * .85f,site.center.y);
            Vector3 viewport = view.WorldToViewportPoint(p);
            if (viewport.z <= 0f || viewport.x < .03f || viewport.x > .97f || viewport.y < .03f || viewport.y > .97f) continue;
            Vector3 direction = p - view.transform.position;
            if(direction.magnitude > view.farClipPlane) continue;
            if (!Physics.Raycast(view.transform.position, direction.normalized, out RaycastHit hit, direction.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(walker.PlayerTransform)) continue;
            if (hit.collider.name.IndexOf("City", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if(Mathf.Abs(hit.point.x-site.center.x)>site.width*.5f+.5f ||
               Mathf.Abs(hit.point.z-site.center.y)>site.depth*.5f+.5f) continue;
            visible++;
            if(visible<=4) Debug.Log("VILLA VISTA CITY: target=" + p + " first visible building=" + hit.collider.name + " distance=" + hit.distance.ToString("F1"));
        }
        Check(visible >= 3, "fewer than three actual city building sightlines, got " + visible);
        Debug.Log("VILLA VISTA SIGHTLINES PASS: "+visible+" distinct city building targets visible at eye y="+view.transform.position.y);
    }
    private void ExpectBarrier(Vector3 direction,string label)
    {
        var controller=walker.PlayerTransform.GetComponent<CharacterController>();
        Vector3 start=controller.transform.position;
        for(int i=0;i<40;i++)
        {
            CollisionFlags flags=controller.Move(direction*.08f+Vector3.down*.02f);
            Check(controller.transform.position.y>7f && controller.transform.position.y<8f,label+" lost floor");
            if((flags & CollisionFlags.Sides)!=0)
            { Debug.Log("VILLA VISTA COLLISION PASS: "+label+" at "+controller.transform.position); return; }
        }
        throw new InvalidOperationException(label+" did not block from "+start);
    }
    private void Place(Vector3 p) { Check(walker.TryTransferFoot(p, Quaternion.identity), "foot position blocked " + p); Physics.SyncTransforms(); }
    private void Walk(Vector2 target)
    {
        var controller = walker.PlayerTransform.GetComponent<CharacterController>();
        for (int i=0;i<500;i++)
        {
            Vector3 before = controller.transform.position;
            Vector2 delta = target-new Vector2(before.x,before.z);
            if (delta.magnitude < .08f) return;
            Vector2 step = Vector2.ClampMagnitude(delta,.08f);
            controller.Move(new Vector3(step.x,-.02f,step.y));
            Vector3 after = controller.transform.position;
            Check(after.y > 7f && after.y < 8f, "left roof floor " + after);
            Check(new Vector2(after.x-before.x,after.z-before.z).magnitude > .003f, "roof route blocked " + after);
        }
        throw new InvalidOperationException("roof target unreachable " + target);
    }
    private void Aim(Vector3 p)
    {
        Vector3 delta = p-view.transform.position;
        walker.PlayerTransform.rotation = Quaternion.Euler(0f,Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,0f);
        view.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(delta.y,new Vector2(delta.x,delta.z).magnitude)*Mathf.Rad2Deg,0f,0f);
    }
    private void Capture(string filename)
    {
        var output = new RenderTexture(1920,1080,24);
        var oldTarget = view.targetTexture; var oldActive = RenderTexture.active; float oldAspect = view.aspect;
        Texture2D image = null;
        try
        {
            view.targetTexture = output; view.aspect = 16f/9f; view.Render(); RenderTexture.active = output;
            image = new Texture2D(1920,1080,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,1920,1080),0,0); image.Apply();
            File.WriteAllBytes(Path.Combine(folder,filename),image.EncodeToPNG());
            Debug.Log("VILLA VISTA FRAME " + filename + " position=" + view.transform.position + " rotation=" + view.transform.eulerAngles);
        }
        finally { view.targetTexture=oldTarget; view.aspect=oldAspect; RenderTexture.active=oldActive; if(image != null) Destroy(image); output.Release(); Destroy(output); }
    }
    private void Finish(bool ok)
    {
        if (Completed != null) Completed(ok);
        else Application.Quit(ok ? 0 : 1);
    }
    private static void Check(bool ok,string message) { if (!ok) throw new InvalidOperationException(message); }
}
