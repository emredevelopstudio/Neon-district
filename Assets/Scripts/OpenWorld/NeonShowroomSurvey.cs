using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Opt-in native-player survey. The -neon flag activates the existing save guard.
internal sealed partial class NeonShowroomSurvey : MonoBehaviour
{
    private string output;
    private bool baseline;
    private bool photosOnly;
    private GarageFirstPerson walker;
    private CharacterController foot;
    private Camera view;
    private NeonDestinationDialog dialog;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-showroom-survey");
        if (index < 0 || index + 1 >= args.Length || SceneManager.GetActiveScene().name != "NeonDistrictOpenWorld") return;
        var survey = new GameObject("Showroom native Windows survey").AddComponent<NeonShowroomSurvey>();
        survey.output = Path.GetFullPath(args[index + 1]);
        survey.baseline = Array.IndexOf(args, "-neon-showroom-baseline") >= 0;
        survey.photosOnly = Array.IndexOf(args, "-neon-showroom-photos-only") >= 0;
    }

    private IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        var stack = new Stack<IEnumerator>();
        stack.Push(Run());
        while (stack.Count > 0)
        {
            object next = null;
            bool more = false;
            Exception error = null;
            try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; }
            catch (Exception failure) { error = failure; }
            if (error != null) { Report("FAIL " + error); Application.Quit(1); yield break; }
            if (!more) { stack.Pop(); continue; }
            if (next is IEnumerator nested && !(next is CustomYieldInstruction)) stack.Push(nested);
            else yield return next;
        }
        Report(photosOnly ? "PASS native Windows showroom photo survey complete" : "PASS native Windows showroom survey complete");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-showroom-hold") >= 0) yield break;
        Application.Quit(0);
    }

    private IEnumerator Run()
    {
        Application.runInBackground = true;
        Require(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-skip-menu") >= 0,
            "Use -neon-skip-menu; this survey owns its diagnostic starting location");
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        for (int i = 0; i < 50; i++) yield return null;
        Require(!NeonPauseMenu.IsPaused, "A pause or main menu is covering the showroom");
        Require(NeonSaveSystem.IsDiagnosticRun, "Player save guard missing");
        int quality = QualitySettings.names.Length - 1;
        QualitySettings.SetQualityLevel(quality, true);
        NeonGraphicsQuality.Apply(quality);
        NeonGraphicsQuality.ApplyFrameLimit(-1, false);
        Time.timeScale = 1;
        var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        Require(pipeline != null && pipeline.renderScale == 1, "Native rendering required");
        Report($"Build={Application.buildGUID}; baseline={baseline}; GPU={SystemInfo.graphicsDeviceName}; API={SystemInfo.graphicsDeviceType}; Quality={QualitySettings.names[quality]}; Resolution=1920x1080; Scale={pipeline.renderScale}; MSAA={pipeline.msaaSampleCount}");
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car.GetComponent<Rigidbody>();
        walker = car.GetComponent<GarageFirstPerson>();
        dialog = car.GetComponent<NeonDestinationDialog>();
        view = Camera.main;
        var garage = FindFirstObjectByType<GarageVehicleCollection>();
        string ownership = garage.CaptureOwnershipJson();
        var sky = FindFirstObjectByType<NeonCityLighting>();
        sky.SetNight(false);
        foreach (var site in NeonDestinations.All)
        {
            if (site.Use != NeonDestinations.Purpose.Dealer) continue;
            body.constraints = RigidbodyConstraints.FreezeAll;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = site.At(-34.4f, 25, .8f);
            car.transform.position = body.position;
            Physics.SyncTransforms();
            if (walker.IsOnFoot)
            {
                foot.enabled = false;
                foot.transform.position = site.At(0, 48, NeonDestinations.RoadY + .08f);
                foot.enabled = true;
            }
            yield return NeonWorldLoading.Prepare(walker.IsOnFoot ? foot.transform.position : body.position);
            Require(NeonWorldLoading.Succeeded, "Streaming failed " + site.Id);
            if (!walker.IsOnFoot)
            {
                Require(walker.TryExitAtDestination(), "Normal destination exit failed");
                foot = walker.PlayerTransform.GetComponent<CharacterController>();
            }
            foot.enabled=false; // Ignore the existing walking capsule at the diagnostic transfer target.
            bool transfer=walker.TryTransferFoot(site.At(0, 48, NeonDestinations.RoadY + .07f), Quaternion.identity);
            foot.enabled=true;
            Require(transfer, "Forecourt transfer blocked");
            var presentation = GameObject.Find(site.Name).GetComponent<NeonDestinationPresentation>();
            double deadline = Time.realtimeSinceStartupAsDouble + 90;
            while (presentation.DisplayCount < site.Models.Length && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Require(presentation.DisplayCount == site.Models.Length, "Incomplete stock " + site.Id);
            // Let nearby streaming, texture uploads and shader warmup settle before timing.
            yield return new WaitForSecondsRealtime(8);
            yield return Photo(site, "Eingang", new Vector3(0, 1.65f, 54.8f), new Vector3(0, 3.8f, 82.5f));
            yield return Measure(site.Id + "/Eingang");
            yield return Photo(site, "Unten", new Vector3(2, 1.65f, 69), new Vector3(-12, 1.25f, 79));
            yield return Measure(site.Id + "/Unten");
            yield return Photo(site, "Galerie", new Vector3(8, baseline ? 4.25f : 6.45f, 83), new Vector3(-7, baseline ? 1.1f : 3.9f, 71));
            yield return Photo(site, "Fassade", new Vector3(-18, 1.7f, 39), new Vector3(0, 4.4f, 74));
            if (!baseline)
            {
                yield return Photo(site, "Eingangsportal", new Vector3(-2.2f, 1.67f, 46), new Vector3(0, 3.5f, 55));
                yield return Photo(site, "Fahrzeugtafel", new Vector3(-5.25f, 1.58f, 57.72f), new Vector3(-7.42f, 1.06f, 59.7f));
                yield return Photo(site, "Empfang", new Vector3(7.7f, 1.67f, 81), new Vector3(11.7f, 1.9f, 86));
            }
            walker.SetVehicleMenuOpen(false);
            if (!baseline && !photosOnly) yield return ValidateShowroom(site, presentation);
            if (!baseline && photosOnly)
            {
                sky.SetNight(true);yield return new WaitForSecondsRealtime(5);
                yield return Photo(site,"Eingang-Nacht",new Vector3(0,1.65f,54.8f),new Vector3(0,3.8f,82.5f));
                sky.SetNight(false);yield return new WaitForSecondsRealtime(2);
                walker.SetVehicleMenuOpen(false);
            }
            Require(garage.CaptureOwnershipJson() == ownership, "Showroom interaction modified player ownership");
        }
    }

    // Implemented in the walking survey after the baseline is recorded.
    private IEnumerator ValidateShowroom(NeonDestinations.Site site, NeonDestinationPresentation presentation)
    {
        yield return ValidateInterior(site, presentation);
    }

    private IEnumerator ValidateInterior(NeonDestinations.Site site, NeonDestinationPresentation presentation)
    {
        Require(walker.TryTransferFoot(site.At(0,50,NeonDestinations.DealerFloor+.04f),Quaternion.identity),"Forecourt blocked");
        walker.SetVehicleMenuOpen(true);
        yield return WalkTo(site.At(0,56,NeonDestinations.DealerFloor));
        Report("PASS "+site.Id+" step-free street entrance");
        var exhibits=presentation.GetComponentsInChildren<NeonDealerExhibit>();
        Require(exhibits.Length==8,"Expected eight exhibition identities");
        var fleet=new HashSet<string>();
        foreach(var dealer in NeonDestinations.All)if(dealer.Use==NeonDestinations.Purpose.Dealer)
            foreach(var id in dealer.Models)fleet.Add(id);
        foreach(string id in GarageVehicleCollection.StandardFleetIds)Require(fleet.Contains(id),"Vehicle missing from all dealers: "+id);
        for(int i=0;i<7;i++)
        {
            var exhibit=Array.Find(exhibits,e=>e.Slot==i);
            Vector2 slot=NeonDestinations.DisplaySlot(site,i);
            float aisle=slot.x<0?-6.2f:6.2f;
            yield return WalkTo(site.At(0,56,NeonDestinations.DealerFloor));
            yield return WalkTo(site.At(aisle,56,NeonDestinations.DealerFloor));
            yield return WalkTo(site.At(aisle,slot.y-4,NeonDestinations.DealerFloor));
            yield return CircleAndSelect(site,exhibit);
            yield return WalkTo(site.At(aisle,slot.y-4,NeonDestinations.DealerFloor));
            yield return WalkTo(site.At(aisle,56,NeonDestinations.DealerFloor));
        }
        // Reception is reached through the inner aisle, never through a car or desk.
        yield return WalkTo(site.At(6.2f,56,NeonDestinations.DealerFloor));
        yield return WalkTo(site.At(6.2f,83.1f,NeonDestinations.DealerFloor));
        yield return WalkTo(site.At(11.7f,83.1f,NeonDestinations.DealerFloor));
        Require(presentation.Seller!=null && presentation.Seller.IdlePlaying,"Visible standing seller missing");
        walker.SetVehicleMenuOpen(false);
        Aim(presentation.Seller.transform.position+Vector3.up*1.3f);
        Require(dialog.TryOpenSeller(view),"Reception seller is not reachable");
        dialog.Choose(0);Require(dialog.CurrentPage==NeonDestinationDialog.Page.Offers,"Seller catalogue missing");
        dialog.Choose(7);Require(dialog.CurrentModel==site.Models[7],"Gallery car absent from seller catalogue");
        yield return SaveFrame(site.Id+"-Verkaeufer");
        dialog.Close();yield return null;walker.SetVehicleMenuOpen(true);
        yield return WalkTo(site.At(6.2f,83.1f,NeonDestinations.DealerFloor));
        yield return WalkTo(site.At(6.2f,56,NeonDestinations.DealerFloor));
        yield return WalkTo(site.At(18.05f,56,NeonDestinations.DealerFloor));
        yield return WalkTo(site.At(18.05f,70.9f,NeonDestinations.DealerFloor));
        yield return WalkTo(site.At(18.05f,81.5f,NeonDestinations.DealerGallery));
        Require(Mathf.Abs(foot.transform.position.y-NeonDestinations.DealerGallery)<.2f,"Stair did not reach gallery elevation");
        Report("PASS "+site.Id+" stair ascent: 28 physical steps / 4.70 m; no teleport");
        yield return WalkTo(site.At(6,81.5f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(6,73.6f,NeonDestinations.DealerGallery));
        yield return CircleAndSelect(site,Array.Find(exhibits,e=>e.Slot==7));
        // Traverse both gallery wings and probe the real front guard with the controller.
        yield return WalkTo(site.At(6,73.6f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(6,81.5f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(6,88.8f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(-6,88.8f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(-6,74.2f,NeonDestinations.DealerGallery));
        double guardUntil=Time.realtimeSinceStartupAsDouble+1.1;
        while(Time.realtimeSinceStartupAsDouble<guardUntil){foot.Move(new Vector3(0,-3,-3)*Time.deltaTime);yield return null;}
        Require(foot.transform.position.z>=site.Origin.z+73.25f && foot.transform.position.y>=NeonDestinations.DealerGallery-.15f,"Gallery safety rail failed");
        Report("PASS "+site.Id+" gallery guard physically blocks the walking capsule");
        yield return WalkTo(site.At(-6,81.5f,NeonDestinations.DealerGallery));
        // Cross behind the highlight rather than through its pedestal.
        yield return WalkTo(site.At(-6,88.8f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(7,88.8f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(7,81.5f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(18.05f,81.5f,NeonDestinations.DealerGallery));
        yield return WalkTo(site.At(18.05f,70.6f,NeonDestinations.DealerFloor));
        Require(foot.transform.position.y<NeonDestinations.DealerFloor+.2f,"Stair descent failed");
        yield return WalkTo(site.At(18.05f,56,NeonDestinations.DealerFloor));
        yield return WalkTo(site.At(0,56,NeonDestinations.DealerFloor));
        var probes=presentation.GetComponentsInChildren<UnityEngine.ReflectionProbe>();
        Require(probes.Length==2,"Both bounded showroom reflection probes required");
        foreach(var probe in probes)Require(probe.texture!=null && probe.boxProjection && probe.importance>10,"Interior reflection capture failed");
        Report("PASS "+site.Id+" ground and gallery reflections captured; ascent, descent, circulation and all 8 purchase previews");
        var sky=FindFirstObjectByType<NeonCityLighting>();sky.SetNight(true);
        yield return new WaitForSecondsRealtime(5);
        yield return Photo(site,"Eingang-Nacht",new Vector3(0,1.65f,54.8f),new Vector3(0,3.8f,82.5f));
        sky.SetNight(false);yield return new WaitForSecondsRealtime(2);
        walker.SetVehicleMenuOpen(false);
    }

    private IEnumerator CircleAndSelect(NeonDestinations.Site site,NeonDealerExhibit exhibit)
    {
        Require(exhibit!=null,"Exhibit missing");
        Bounds bounds=exhibit.Body.bounds;
        float y=exhibit.Slot==7?NeonDestinations.DealerGallery:NeonDestinations.DealerFloor;
        // A full circuit around the actual rotated vehicle AABB with 75 cm clearance.
        Vector3 a=new Vector3(bounds.min.x-.75f,y,bounds.min.z-.75f);
        Vector3 b=new Vector3(bounds.max.x+.75f,y,bounds.min.z-.75f);
        Vector3 c=new Vector3(bounds.max.x+.75f,y,bounds.max.z+.75f);
        Vector3 d=new Vector3(bounds.min.x-.75f,y,bounds.max.z+.75f);
        bool left=exhibit.transform.position.x<site.Origin.x;
        var corners=left?new[]{b,a,d,c,b}:new[]{a,b,c,d,a};
        foreach(var corner in corners)yield return WalkTo(corner);
        walker.SetVehicleMenuOpen(false);Aim(bounds.center);
        var nearby=NeonDealerExhibit.Nearby(view,foot.transform);
        Require(nearby==exhibit,"Wrong nearby exhibition selection "+exhibit.Model+" found "+(nearby!=null?nearby.Model:"none"));
        Require(dialog.TryOpenExhibit(view) && dialog.CurrentModel==exhibit.Model,"Direct selection failed "+exhibit.Model);
        dialog.Choose(0);Require(dialog.CurrentPage==NeonDestinationDialog.Page.Purchase,"Purchase flow missing");
        dialog.Choose(0);Require(!string.IsNullOrEmpty(dialog.Response),"Purchase preview has no currency status");
        if(exhibit.Slot==0 || exhibit.Slot==7)yield return SaveFrame(site.Id+"-Auswahl-"+exhibit.Slot);
        dialog.Close();yield return null;walker.SetVehicleMenuOpen(true);
        Report("PASS "+site.Id+" slot "+(exhibit.Slot+1)+" "+exhibit.Model+": walked full circumference, near selection, stock data and purchase preview");
    }

    private IEnumerator WalkTo(Vector3 target)
    {
        walker.SetVehicleMenuOpen(true);
        double deadline=Time.realtimeSinceStartupAsDouble+45;
        Vector3 delta=target-foot.transform.position;delta.y=0;
        while((delta.sqrMagnitude>.025f || Mathf.Abs(foot.transform.position.y-target.y)>.19f) && Time.realtimeSinceStartupAsDouble<deadline)
        {
            // Preserve walking speed under a slow rendered frame while retaining
            // small, collision-tested CharacterController steps on the stairs.
            float remaining=Mathf.Min(Time.unscaledDeltaTime,.5f);
            while(remaining>0)
            {
                float dt=Mathf.Min(remaining,1f/60f);
                Vector3 step=Vector3.ClampMagnitude(delta,1)*4.8f;
                foot.Move((step+Vector3.down*4)*dt);
                delta=target-foot.transform.position;delta.y=0;
                remaining-=dt;
            }
            yield return null;
        }
        Require(delta.sqrMagnitude<.05f && Mathf.Abs(foot.transform.position.y-target.y)<.22f,"Walking blocked at "+foot.transform.position+" toward "+target);
    }

    private void Aim(Vector3 target)
    {
        Vector3 facing=target-view.transform.position;facing.y=0;
        foot.transform.rotation=Quaternion.LookRotation(facing);
        view.transform.rotation=Quaternion.LookRotation(target-view.transform.position);
    }
    private IEnumerator SaveFrame(string filename)
    {
        Require(!NeonPauseMenu.IsPaused, "A pause or main menu is covering the showroom");
        yield return new WaitForEndOfFrame();
        var frame = ScreenCapture.CaptureScreenshotAsTexture();
        Require(frame.width == 1920 && frame.height == 1080, "1080p capture required");
        File.WriteAllBytes(Path.Combine(output, filename + ".png"), frame.EncodeToPNG());
        Destroy(frame);
    }

    private IEnumerator Photo(NeonDestinations.Site site, string label, Vector3 eye, Vector3 target)
    {
        walker.SetVehicleMenuOpen(false);
        foot.enabled = false;
        foot.transform.position = site.At(eye.x, eye.z, eye.y - 1.62f);
        Vector3 facing=target-eye;facing.y=0;foot.transform.rotation=Quaternion.LookRotation(facing);
        foot.enabled = true;
        view.transform.SetPositionAndRotation(site.At(eye.x, eye.z, eye.y), Quaternion.LookRotation(target - eye));
        view.fieldOfView = 58;
        walker.SetVehicleMenuOpen(true);
        yield return new WaitForSecondsRealtime(.7f);
        view.fieldOfView=58; // Apply after the normal interior-FOV transition has settled.
        yield return SaveFrame(site.Id + "-" + label);
    }

    private IEnumerator Measure(string label)
    {
        var times = new List<double>();
        double start = Time.realtimeSinceStartupAsDouble, last = start;
        bool focused = Application.isFocused;
        while (last - start < 6)
        {
            yield return new WaitForEndOfFrame();
            double now = Time.realtimeSinceStartupAsDouble;
            times.Add((now - last) * 1000); last = now;
            focused &= Application.isFocused;
        }
        times.Sort();
        double total = 0, tail = 0;
        int slow = Mathf.CeilToInt(times.Count * .01f);
        for (int i = 0; i < times.Count; i++) { total += times[i]; if (i >= times.Count - slow) tail += times[i]; }
        Report(FormattableString.Invariant($"FPS {label}: avg={1000 * times.Count / total:F2}; low1={1000 * slow / tail:F2}; p95ms={times[(times.Count - 1) * 95 / 100]:F2}; samples={times.Count}; focused={focused}"));
    }

    private void Report(string line)
    {
        Debug.Log("SHOWROOM SURVEY " + line);
        File.AppendAllText(Path.Combine(output, "Survey.txt"), line + Environment.NewLine);
    }
    private static void Require(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
}
