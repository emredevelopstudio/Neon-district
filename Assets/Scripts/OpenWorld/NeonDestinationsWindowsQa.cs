using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-10000)]
internal sealed partial class NeonDestinationsWindowsQa : MonoBehaviour
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private string output;
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private GarageVehicleCollection garage;
    private NeonDestinationDialog dialog;
    private NeonWorldMap map;
    private NeonCityLighting sky;
    private Camera view;
    private RigidbodyConstraints drivingConstraints;
    private FieldInfo throttle, steering, braking, handbraking;
    private bool failed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        int flag = Array.IndexOf(args, "-neon-destinations-qa");
        if (flag < 0 || flag + 1 >= args.Length || SceneManager.GetActiveScene().name != "NeonDistrictOpenWorld") return;
        var owner = new GameObject("Native destination QA").AddComponent<NeonDestinationsWindowsQa>();
        owner.output = Path.GetFullPath(args[flag + 1]);
    }

    private IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        var routines = new Stack<IEnumerator>();
        routines.Push(Run());
        while (routines.Count != 0)
        {
            object next = null;
            bool more = false;
            Exception failure = null;
            try
            {
                more = routines.Peek().MoveNext();
                if (more) next = routines.Peek().Current;
            }
            catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Report("FAIL " + failure);
                Application.Quit(1);
                yield break;
            }
            if (!more) { routines.Pop(); continue; }
            if (next is IEnumerator nested && !(next is CustomYieldInstruction)) routines.Push(nested);
            else yield return next;
        }
        Report(failed ? "FAIL one or more scenarios failed" : "PASS destinations, garage, physics and native frame probes");
        Application.Quit(failed ? 1 : 0);
    }

    private IEnumerator Run()
    {
        for (int frame = 0; frame < 45; frame++) yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun, "Save protection is inactive");
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        int quality = QualitySettings.names.Length - 1;
        QualitySettings.SetQualityLevel(quality, true);
        NeonGraphicsQuality.Apply(quality);
        NeonGraphicsQuality.ApplyFrameLimit(-1, false);
        Time.timeScale = 1f;
        for (int frame = 0; frame < 8; frame++) yield return null;
        var urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        Require(Screen.width == 1920 && Screen.height == 1080 && urp != null && urp.renderScale == 1f, "Native framebuffer unavailable");
        File.WriteAllText(Path.Combine(output, "Einstellungen.txt"), FormattableString.Invariant(
            $"Build={Application.buildGUID}\nCPU={SystemInfo.processorType}\nGPU={SystemInfo.graphicsDeviceName}\nAPI={SystemInfo.graphicsDeviceType}\nProfile={QualitySettings.names[quality]}\nFramebuffer=1920x1080\nRenderScale={urp.renderScale:F2}\nUpscaler={urp.upscalingFilter}\nMSAA={urp.msaaSampleCount}\nVSync={QualitySettings.vSyncCount}\nCap={Application.targetFrameRate}\n"));
        car = FindFirstObjectByType<PrototypeCarController>();
        Require(car != null, "Driving controller unavailable");
        body = car.GetComponent<Rigidbody>();
        walker = car.GetComponent<GarageFirstPerson>();
        selection = car.GetComponent<VillaVehicleSelection>();
        garage = FindFirstObjectByType<GarageVehicleCollection>();
        dialog = car.GetComponent<NeonDestinationDialog>();
        map = FindFirstObjectByType<NeonWorldMap>();
        sky = FindFirstObjectByType<NeonCityLighting>();
        view = Camera.main;
        Require(walker != null && selection != null && garage != null && dialog != null && map != null && sky != null && view != null,
            "Gameplay dependencies unavailable");
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selection, new object[] { "bmw_m4_f82", false }),
            "Transient F82 not available");
        throttle = typeof(PrototypeCarController).GetField("throttle", Hidden);
        steering = typeof(PrototypeCarController).GetField("steering", Hidden);
        braking = typeof(PrototypeCarController).GetField("braking", Hidden);
        handbraking = typeof(PrototypeCarController).GetField("handbraking", Hidden);
        drivingConstraints = body.constraints;
        sky.SetNight(false);
        string initialInventory = garage.CaptureOwnershipJson();
        CheckInventory(initialInventory);

        foreach (var site in NeonDestinations.All)
        {
            var entry = Entry(site);
            var gps = new NeonGpsRoute();
            Require(gps.CalculateFastest(entry[0] + Vector3.up * .8f, site.GpsTarget, NeonGpsRoute.TargetLevel.Ground),
                "No GPS route to " + site.Name);
            Vector3 destination = gps.WorldPoints[gps.WorldPoints.Count - 1];
            Require(Vector2.Distance(new Vector2(destination.x, destination.z), site.GpsTarget) <= 4f,
                "GPS did not reach the private approach to " + site.Name);
            float localDistance = gps.Distance;
            Require(gps.CalculateFastest(new Vector3(3.5f, .83f, 210f), site.GpsTarget, NeonGpsRoute.TargetLevel.Ground),
                "No cross-map GPS route from downtown to " + site.Name);
            Report(FormattableString.Invariant($"PASS GPS {site.Name}, {localDistance:F1} m from public road, {gps.Distance:F1} m from downtown"));
            yield return Drive(entry, site.Id + "-Zufahrt", 34f, false);
            Require(!driveFailed, "Could not complete the public approach to " + site.Name);
            if (site == NeonDestinations.Drift)
            {
                map.RouteToDestination(site);
                if (map.TryOpenMap())
                {
                    yield return Capture("Weltkarte");
                    typeof(NeonWorldMap).GetMethod("CloseMap", Hidden).Invoke(map, null);
                }
                yield return Capture("Driftkai-Einfahrt");
                yield return HarborOverview();
                var course = NeonDestinations.DriftLine();
                course.Insert(0, course[0] - Vector3.forward * 30f);
                yield return Drive(course, "Driftkai-Physik", 51f, true);
                yield return Capture("Driftkai-Auslauf");
                map.ClearWaypoint();
                continue;
            }
            yield return Visit(site);
            Require(garage.CaptureOwnershipJson() == initialInventory, "An exhibition or preview changed ownership");
        }
        yield return GarageSale();
        Require(garage.CaptureOwnershipJson() == initialInventory, "Sale preview changed ownership");
    }

    private static List<Vector3> Entry(NeonDestinations.Site site)
    {
        var path = new List<Vector3>();
        for (int x = -70; x < -24; x += 3) path.Add(site.At(x, -3.5f, NeonDestinations.RoadY));
        Vector3 a = site.At(-24, -3.5f, NeonDestinations.RoadY), b = site.At(-7, -3.5f, NeonDestinations.RoadY);
        Vector3 c = site.At(2.5f, 2.5f, NeonDestinations.RoadY), d = site.At(2.5f, 22f, NeonDestinations.RoadY);
        for (int i = 0; i <= 24; i++)
        {
            float t = i / 24f, u = 1 - t;
            path.Add(a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t));
        }
        if (site == NeonDestinations.Drift)
        {
            for (int z = 24; z <= 41; z += 2) path.Add(site.At(2.5f, z, NeonDestinations.RoadY));
            return path;
        }
        bool meet = site == NeonDestinations.Meeting;
        float turnZ = meet ? 30f : 27f;
        path.Add(site.At(2.5f, turnZ, NeonDestinations.RoadY));
        AppendTurn(-11.5f, turnZ, 14f, 0f);
        float stallX = meet ? -38f : -34.4f;
        AppendTurn(stallX + 12f, turnZ + 2f, 12f, 90f);
        path.Add(site.At(stallX, meet ? 28f : 23f, NeonDestinations.RoadY));
        return path;

        void AppendTurn(float x, float z, float radius, float startAngle)
        {
            for (int i = 0; i <= 12; i++)
            {
                float angle = (startAngle + i * 7.5f) * Mathf.Deg2Rad;
                Vector3 p = site.At(x + Mathf.Cos(angle) * radius, z + Mathf.Sin(angle) * radius, NeonDestinations.RoadY);
                if ((path[path.Count - 1] - p).sqrMagnitude > .001f) path.Add(p);
            }
        }
    }

    private IEnumerator Visit(NeonDestinations.Site site)
    {
        var landmark = GameObject.Find(site.Name);
        var presentation = landmark != null ? landmark.GetComponent<NeonDestinationPresentation>() : null;
        Require(presentation != null, "Destination was not streamed: " + site.Name);
        double deadline = Time.realtimeSinceStartupAsDouble + 25;
        while (presentation.DisplayCount != site.Models.Length && Time.realtimeSinceStartupAsDouble < deadline)
            yield return null;
        Require(presentation.DisplayCount == site.Models.Length, "Missing exhibition vehicle at " + site.Name);
        Vector3 parked = body.position - site.Origin;
        bool meeting = site == NeonDestinations.Meeting;
        float stallX = meeting ? -38f : -34.4f;
        Require(Mathf.Abs(parked.x - stallX) <= 1.1f &&
            parked.z >= (meeting ? 27f : 22f) && parked.z <= (meeting ? 34f : 28f), "Vehicle did not park in the marked stall at " + site.Name);
        Report(FormattableString.Invariant($"PASS marked parking stall {site.Name} at local ({parked.x:F1}, {parked.z:F1})"));
        yield return Capture(site.Id + "-Parken");
        Require(walker.TryExitAtDestination(), "Normal exit from parked vehicle failed at " + site.Name);
        var foot = walker.PlayerTransform.GetComponent<CharacterController>();
        Vector3 door = site.At(2.5f, 60, NeonDestinations.RoadY + .05f);
        yield return Walk(foot, door);
        Vector3 photo = site.Use == NeonDestinations.Purpose.Dealer ? site.At(0, 57.5f) : site.At(0, 51f);
        yield return Walk(foot, photo);
        Aim(site.At(0, 80, 1.2f));
        yield return Capture(site.Id + "-Ausstellung-Tag");
        yield return Measure(site.Id + " Tag", 4f);
        if (site == NeonDestinations.Meeting || site.Id == "stadtblick")
        {
            presentation.SetExhibitRendering(false);
            yield return new WaitForSecondsRealtime(.65f);
            yield return Measure(site.Id + " Tag ohne ausgestellte Autos", 4f);
            presentation.SetExhibitRendering(true);
            sky.SetNight(true);
            yield return new WaitForSecondsRealtime(2f);
            yield return Capture(site.Id + "-Ausstellung-Nacht");
            yield return Measure(site.Id + " Nacht", 4f);
            sky.SetNight(false);
            yield return new WaitForSecondsRealtime(.75f);
        }
        if (site.Use == NeonDestinations.Purpose.Meeting)
        {
            yield return Walk(foot, site.At(0, 74));
            Aim(site.At(-8.6f, 79, 1.1f));
            yield return Capture(site.Id + "-Zwischen-den-Autos");
            yield return Walk(foot, photo);
        }

        if (site.Use == NeonDestinations.Purpose.Dealer)
        {
            Require(presentation.Seller != null && presentation.Seller.IdlePlaying, "Seller idle unavailable at " + site.Name);
            float aisleX=NeonDestinations.DealerBaseline?22:6.2f;
            float approachZ=NeonDestinations.DealerBaseline?63:57.5f;
            float deskX=NeonDestinations.DealerBaseline?22:11.7f;
            float deskZ=NeonDestinations.DealerBaseline?77.65f:83.1f;
            yield return Walk(foot, site.At(aisleX, approachZ));
            yield return Walk(foot, site.At(aisleX, deskZ));
            yield return Walk(foot, site.At(deskX, deskZ));
            Aim(presentation.Seller.transform.position + Vector3.up * 1.34f);
            yield return Capture(site.Id + "-Verkaeufer");
            Require(dialog.TryOpenSeller(view), "Visible seller did not respond at " + site.Name);
            yield return Capture(site.Id + "-Dialog");
            dialog.Choose(0);
            Require(dialog.CurrentPage == NeonDestinationDialog.Page.Offers, "Offer list missing");
            dialog.Choose(1);
            Require(dialog.CurrentPage == NeonDestinationDialog.Page.Details && dialog.CurrentModel == site.Models[1], "Wrong offer details");
            yield return Capture(site.Id + "-Fahrzeugdetails");
            dialog.Choose(0);
            Require(dialog.CurrentPage == NeonDestinationDialog.Page.Purchase, "Purchase confirmation missing");
            dialog.Choose(0);
            Require(!string.IsNullOrEmpty(dialog.Response), "Purchase status missing");
            yield return Capture(site.Id + "-Kaufvorschau");
            dialog.Close();
            yield return null;
            yield return Walk(foot, site.At(aisleX, deskZ));
            yield return Walk(foot, site.At(aisleX, approachZ));
            yield return Walk(foot, photo);
            Report("PASS showroom, standing seller, catalogue, details and purchase preview " + site.Name);
        }
        yield return Walk(foot, door);
        Vector3 beside = body.position - body.rotation * Vector3.right * 2.05f;
        yield return Walk(foot, beside);
        Require(walker.TryEnterNearbyVehicle(false), "Could not return to the player's car at " + site.Name);
    }

    private IEnumerator Walk(CharacterController foot, Vector3 target)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 20;
        Vector3 delta;
        do
        {
            delta = target - foot.transform.position; delta.y = 0;
            if (delta.sqrMagnitude < .16f) break;
            foot.Move((delta.normalized * 4f - Vector3.up * 2.5f) * Time.deltaTime);
            yield return null;
        } while (Time.realtimeSinceStartupAsDouble < deadline);
        Require(delta.sqrMagnitude < .26f, "Walking blocked at " + foot.transform.position + ", toward " + target);
    }

    private void Aim(Vector3 target)
    {
        Vector3 direction = target - view.transform.position;
        Vector3 flat = direction; flat.y = 0;
        walker.PlayerTransform.rotation = Quaternion.LookRotation(flat);
        view.transform.rotation = Quaternion.LookRotation(direction);
    }

    private IEnumerator GarageSale()
    {
        var villa = car.GetComponent<VillaGarageTransition>();
        Require(villa.EnterVilla() && walker.IsOnFoot, "Private garage unavailable");
        yield return null;
        var menu = car.GetComponent<GarageVehicleUI>();
        string model = null;
        foreach (string id in garage.OwnedVehicleIds)
        {
            if (id == selection.ActiveVehicleId) continue;
            var display = GameObject.Find("Villa parked - " + id);
            if (display == null) continue;
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 target = display.transform.position + display.transform.forward * (2.68f * side) + Vector3.up * .06f;
                if (!walker.TryTransferFoot(target, display.transform.rotation) || !selection.IsVehicleReachable(id)) continue;
                Aim(display.transform.position + Vector3.up * .75f);
                model = id;
                break;
            }
            if (model != null) break;
        }
        // The route through the public destinations was driven. This setup
        // places the walker beside a real garage bay for the menu check.
        Require(model != null, "No reachable owned display for sale");
        Require(menu.TryOpenTarget(model), "Garage vehicle actions failed");
        menu.PerformAction(4);
        Require(dialog.CurrentPage == NeonDestinationDialog.Page.Sale && dialog.CurrentModel == model,
            "Sale did not target the selected owned vehicle");
        Require(dialog.Response != null && dialog.Response.Contains("Verkaufserlös"), "Sale confirmation has no credit quote");
        yield return Capture("Garage-Verkaufsbestaetigung");
        dialog.Choose(1);
        Require(dialog.CurrentPage == NeonDestinationDialog.Page.Closed && garage.GetOwnedVehicle(model) != null,
            "Cancelling the sale removed the selected vehicle");
        Report("PASS garage sale confirmation and cancellation for exact selected vehicle " + model);
    }

    private IEnumerator HarborOverview()
    {
        var follow = view.GetComponent<PrototypeFollowCamera>();
        bool enabled = follow != null && follow.enabled;
        Vector3 position = view.transform.position;
        Quaternion rotation = view.transform.rotation;
        if (follow != null) follow.enabled = false;
        var site = NeonDestinations.Drift;
        view.transform.position = site.At(236f, 27f, 18.5f);
        view.transform.LookAt(site.At(157f, 153f, 1.3f));
        yield return Capture("Driftkai-Hafenbecken");
        view.transform.SetPositionAndRotation(position, rotation);
        if (follow != null) follow.enabled = enabled;
    }

    private void CheckInventory(string current)
    {
        var live = JsonUtility.FromJson<NeonGarageInventory>(current);
        Require(live.IsValid() && live.vehicles.Count >= 2, "Owned records invalid");
        var old = JsonUtility.FromJson<NeonGarageInventory>("{\"vehicleIds\":[\"bmw\",\"bmw_m4_f82\"]}");
        Require(old.IsValid(), "Legacy ownership shape rejected");
        old.Migrate();
        string before = JsonUtility.ToJson(old);
        string identity = old.ByModel("bmw").identity;
        Require(NeonOwnedVehicle.Legacy("bmw").identity == identity, "Legacy identity is unstable");
        Require(NeonVehicleTrade.TryPrepare(NeonVehicleTrade.Sale(old.ByModel("bmw")), before, "bmw_m4_f82", out var sale, out _),
            "Could not prepare a sale by instance identity");
        var afterSale = JsonUtility.FromJson<NeonGarageInventory>(sale.ReplacementInventory);
        Require(afterSale.IsValid() && afterSale.vehicles.Count == 1 && afterSale.ByIdentity(identity) == null &&
            afterSale.ByModel("bmw_m4_f82").identity == old.ByModel("bmw_m4_f82").identity, "Sale changed the wrong instance");
        var offer = NeonVehicleTrade.Offer(NeonDestinations.All[2], "bmw_m4_g82");
        Require(NeonVehicleTrade.TryPrepare(offer, before, "bmw", out var buy, out _), "Could not prepare a purchase");
        var afterBuy = JsonUtility.FromJson<NeonGarageInventory>(buy.ReplacementInventory);
        Require(afterBuy.IsValid() && afterBuy.vehicles.Count == 3 && afterBuy.ByIdentity(buy.AffectedIdentity).model == "bmw_m4_g82" &&
            afterBuy.ByModel("bmw").identity == identity, "Purchase did not append a unique stock record");
        Require(garage.CaptureOwnershipJson() == current, "Trade proposal modified the live collection");
        Report("PASS legacy migration, profile round-trip and dry-run buy/sell identity checks");
    }

    private IEnumerator Measure(string label, float seconds)
    {
        var times = new List<double>();
        yield return new WaitForEndOfFrame();
        bool focused = Application.isFocused;
        double start = Time.realtimeSinceStartupAsDouble, last = start;
        while (last - start < seconds)
        {
            yield return new WaitForEndOfFrame();
            double now = Time.realtimeSinceStartupAsDouble;
            times.Add((now - last) * 1000);
            last = now;
            focused &= Application.isFocused;
        }
        Require(view.scaledPixelWidth == 1920 && view.scaledPixelHeight == 1080, "Camera framebuffer lost native resolution");
        times.Sort();
        double sum = 0, slow = 0;
        int tail = Mathf.CeilToInt(times.Count * .01f);
        for (int i = 0; i < times.Count; i++)
        {
            sum += times[i];
            if (i >= times.Count - tail) slow += times[i];
        }
        Report(FormattableString.Invariant($"FPS {label}: avg={1000 * times.Count / sum:F2}, low1={1000 * tail / slow:F2}, p95ms={times[(times.Count - 1) * 95 / 100]:F2}, maxMs={times[times.Count - 1]:F2}, samples={times.Count}, focused={focused}"));
        if (!focused) failed = true;
    }

    private IEnumerator Capture(string file)
    {
        yield return new WaitForEndOfFrame();
        Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
        Require(frame != null && frame.width == 1920 && frame.height == 1080, "Screenshot did not use native 1080p");
        File.WriteAllBytes(Path.Combine(output, file + ".jpg"), frame.EncodeToJPG(96));
        Destroy(frame);
    }

    private void Report(string line)
    {
        Debug.Log("NEON DESTINATION QA " + line);
        File.AppendAllText(Path.Combine(output, "Windows-Pruefung.txt"), line + Environment.NewLine);
    }

    private static void Require(bool condition, string error)
    {
        if (!condition) throw new InvalidOperationException(error);
    }
}
