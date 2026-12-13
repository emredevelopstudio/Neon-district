using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonUsedCarLotChecks
{
    private const string Menu = "Neon District/Open World/TDU2 Gebrauchtwagenhof testen";

    [MenuItem(Menu, true)]
    private static bool CanPreview() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(Menu)]
    private static void Preview() =>
        NeonCustomerDeliveryQa.StartMarket();

    public static void Run()
    {
        Require(Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest, "Isolated batch editor");
        var input = Resources.Load<TextAsset>(NeonUsedCarMarket.Resource);
        Require(input != null && NeonUsedCarMarket.TryLoadCatalog(input.text, out _), "Valid extended catalogue");
        NeonUsedCarMarket.TryLoadCatalog(input.text, out var catalog);
        Require(!NeonUsedCarMarket.TryLoadCatalog(input.text.Replace("33000", "44999"), out _) &&
            !NeonUsedCarMarket.TryLoadCatalog(input.text.Replace("82400", "-1"), out _), "Bad price and mileage rejected");
        Require(!NeonUsedCarMarket.TryLoadCatalog(input.text.Replace("[4, 6, 9]", "[4, 4, 9]"), out _) &&
            !NeonUsedCarMarket.TryLoadCatalog(input.text.Replace("\"availableFromChapter\": 4", "\"availableFromChapter\": 6"), out _) &&
            NeonUsedCarMarket.TryLoadCatalog(input.text.Replace("[4, 6, 9]", "[4, 4, 9]"), out var fallback, true) &&
            fallback.rotating == null, "Invalid stock progression falls back to the starters");
        var starterRatings = catalog.offers.Select(offer => offer.Rating).ToArray();
        Require(catalog.offers.Select(o => o.price).SequenceEqual(new[] { 22000, 25000, 28000 }) &&
            starterRatings.All(rating => rating.Class == "B"),
            "Exact prologue starter prices and class B · " + string.Join(", ", starterRatings.Select(rating => rating.Label)));
        var first = NeonUsedCarMarket.Select(catalog, 0, 9);
        var next = NeonUsedCarMarket.Select(catalog, 1, 9);
        Require(first.Length == 6 && first.Take(3).SequenceEqual(next.Take(3)) &&
            !first.Skip(3).SequenceEqual(next.Skip(3)) &&
            next.SequenceEqual(NeonUsedCarMarket.Select(catalog, 1, 9)),
            "Six displays, stable starters and deterministic turnover");
        int[] counts = { 3, 3, 3, 4, 4, 5, 5, 5, 6 };
        for (int chapter = 1; chapter <= counts.Length; chapter++)
        {
            var stock = NeonUsedCarMarket.Select(catalog, 0, chapter);
            Require(stock.Length == counts[chapter - 1] && stock.Take(3).SequenceEqual(catalog.offers) &&
                stock.All(o => o.availableFromChapter <= chapter), $"Chapter {chapter}: {stock.Length} valid market displays");
        }
        Require(NeonUsedCarMarket.Select(catalog, 0, 4)[3] != NeonUsedCarMarket.Select(catalog, 1, 4)[3],
            "The first bonus stall rotates between the unlocked offers");
        Require(NeonUsedCarMarket.Select(catalog, 0, 6)[4].availableFromChapter == 6 &&
            first[5].availableFromChapter == 9 && next[5].availableFromChapter == 9 && first[5] != next[5],
            "New progression slots immediately display a vehicle from their tier");

        var checkpoint = new NeonMissionJournal.State { usedCarRotation = 1, usedCarRefreshAt = 5000 };
        var copy = JsonUtility.FromJson<NeonMissionJournal.State>(JsonUtility.ToJson(
            NeonMissionJournal.WithLateShift(checkpoint, null)));
        Require(NeonMissionJournal.Valid(copy) && copy.usedCarRotation == 1 && copy.usedCarRefreshAt == 5000,
            "Rotation and distance cooldown survive journal roundtrip");
        NeonMissionJournal.Restore(checkpoint);
        Require(NeonUsedCarMarket.VisibleAt("westbogen").Count == 3 && !NeonUsedCarMarket.TryRefresh() &&
            NeonUsedCarMarket.NextExpansionChapter == 2, "Legacy early-career save only shows the three starters (more from city chapter 2)");
        NeonSceneAwakens.SeedFinaleQaStory(checkpoint);
        Require(NeonUsedCarMarket.VisibleAt("westbogen").Select(o => o.model).SequenceEqual(next.Select(o => o.model)),
            "Story progress expands stock with the saved rotation cycle");
        var rotatingOffer = NeonUsedCarMarket.VisibleAt("westbogen")[4];
        checkpoint.prologue = NeonPrologueData.Phase.Shopping;
        Require(NeonUsedCarMarket.VisibleAt("westbogen").Count == 3 && !NeonUsedCarMarket.TryRefresh(),
            "Starter selection stays fixed through the prologue");
        NeonMissionJournal.Restore(new NeonMissionJournal.State());
        Require(NeonDealerTestDrive.Advance(120, 35, true) == 120 &&
            NeonDealerTestDrive.Advance(120, 35, false) == 85 &&
            NeonDealerTestDrive.Advance(3, 4, false) == 0, "120-second timer respects pause and zero");
        CheckSite();
        CheckDisplayAssets(first);
        CheckDisplayAssets(next);
        NeonSceneAwakens.SeedFinaleQaStory(NeonMissionJournal.Current);
        CheckPrice(rotatingOffer);
        NeonMissionJournal.Restore(new NeonMissionJournal.State());
        CheckLoan(first[1]);
        NeonCustomerDeliveryChecks.Run();
        Debug.Log("NEON USED CAR LOT PASS");
    }

    private static void CheckSite()
    {
        var lot = NeonUsedCarMarket.Lot;
        float separation = Vector3.Distance(lot.At(0, 19), NeonPrologueData.Destination);
        Require(separation >= 350f && !lot.Contains(NeonPrologueData.WestSpawn) &&
            !NeonFirstDrive.Dealer.Contains(lot.origin.x, lot.origin.z), $"Independent market {separation:F1} m from Westbogen");
        Require(NeonUsedCarLot.ClearGround(), "Market footprint clears all paved road and sidewalk corridors");
        Require(NeonMapUrbanLayout.Shared != null, "Production building footprints loaded");
        for (int z = -14; z <= 38; z += 2)
        for (int x = z < 0 ? -4 : -15; x <= (z < 0 ? 4 : 15); x += 2)
        {
            var p = lot.At(x, z);
            float y = NeonExactMapTerrain.SurfaceHeight(p.x, p.z);
            if (NeonMapUrbanLayout.VegetationOccupied(new Vector2(p.x, p.z), 1.5f) ||
                y > lot.origin.y + .02f || y < lot.origin.y - .65f)
                throw new InvalidOperationException($"Market or entrance obstructed/uneven at {p:F2}, terrain {y:F2}");
        }
        Require(!NeonMapVegetation.CanPlant(new Vector2(lot.origin.x, lot.origin.z), 3f),
            "Procedural planting respects the new paved entrance");
        var cell = NeonWorldStreamer.Cell(lot.origin);
        NeonForestChunk.Cell[] forest = null;
        var work = NeonMapVegetation.ReadCellsForEditorAudit(cell.x, cell.y, value => forest = value);
        while (work.MoveNext()) { }
        foreach (var tile in forest)
        foreach (var tree in tile.trees)
        {
            var p = Quaternion.Inverse(lot.Rotation) * (tree.position - lot.origin);
            if (Mathf.Abs(p.x) < (p.z < 0 ? 5 : 18) && p.z > -16 && p.z < 41)
                throw new InvalidOperationException("Market intersects tree at " + tree.position.ToString("F2"));
        }
        var gps = new NeonGpsRoute(NeonEuropeanRoadNetwork.RestoreExactBake(
            Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource)));
        Require(gps.CalculateCustomerDelivery(NeonPrologueData.WestSpawn, lot.road) &&
            Vector3.Distance(gps.WorldPoints[gps.WorldPoints.Count - 1], lot.road) < 4f,
            "Direct dealer map marker routes from the Westbogen handoff bay");
        var ride = NeonProloguePickup.Plan(gps);
        Require(ride != null && ride.Length is >= 400f and <= 800f &&
            lot.Contains(ride.Sample(ride.Length)), $"Pickup follows baked lanes to the yard ({ride?.Length:F1} m)");
        Require(gps.CalculatePrologueGarage(lot.Exit.position) &&
            gps.WorldPoints[gps.WorldPoints.Count - 1] == NeonFirstDrive.GarageDoor, "Market exit routes to Mira");
        CheckArchitecture(ride);
    }

    private static void CheckArchitecture(NeonStoryConvoy ride)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var site = NeonUsedCarMarket.Lot;
        var root = new GameObject("Isolated market architecture");
        try
        {
            var building = NeonUsedCarArchitecture.Install(root.transform);
            Physics.SyncTransforms();
            void ClearBox(Vector3 centre, Vector3 half, Quaternion rotation, string subject)
            {
                var hits = Physics.OverlapBox(centre, half, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (hits.Length > 0)
                    throw new InvalidOperationException($"{subject} at {centre:F2}: {hits[0].name}");
            }

            var hits = new RaycastHit[20];
            int adjusted = 0;
            for (int slot = 0; slot < NeonUsedCarLot.BayCount; slot++)
            {
                var pose = NeonUsedCarLot.Slot(slot);
                var bay = NeonUsedCarLot.Bay(slot);
                Vector3 towardAisle = site.Rotation * (Mathf.Sign(-bay.x) * Vector3.right);
                Require(Mathf.Abs(bay.x) > 6f && Vector3.Dot(pose.rotation * Vector3.forward, towardAisle) > .85f,
                    $"Bay {slot + 1} faces the central walkway");
                ClearBox(pose.position + Vector3.up * .80f, new Vector3(1.15f, .72f, 2.52f), pose.rotation, $"Market bay {slot + 1}");
                ClearBox(site.At(Mathf.Sign(bay.x) * 3.8f, bay.y, .96f), new Vector3(.38f, .84f, .34f), site.Rotation,
                    $"Bay {slot + 1} has an accessible inspection spot");
                var target = pose.position + Vector3.up * .92f;
                foreach (int pitch in new[] { 4, 15, 30, 44, 58 })
                for (int yaw = 0; yaw < 360; yaw += 6)
                foreach (float radius in new[] { 3.4f, 5.8f, 7.3f })
                {
                    var direction = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
                    var eye = NeonUsedCarInspection.OrbitEye(target, direction, radius, null, null, hits);
                    if (Vector3.Distance(eye, target) < radius - .04f) adjusted++;
                    if (!NeonUsedCarLot.InsideHall(eye) || Vector3.Distance(eye, target) < 2.6f ||
                        Physics.CheckSphere(eye, .18f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        throw new InvalidOperationException($"Tab camera crosses the hall at bay {slot + 1}, {yaw}°/{pitch}° and {radius} m");
                }
                Require(Physics.Raycast(pose.position + 2f * Vector3.up, Vector3.down, out var pad, 2.5f) &&
                    (pad.point - pose.position).sqrMagnitude < .0001f, $"Bay {slot + 1} is on the interior floor");
            }
            Require(adjusted > 0, "Indoor orbit contracts around walls, beams and roof");
            for (float z = -16f; z <= 9f; z += .50f)
                ClearBox(site.At(0f, z, .87f), new Vector3(1.37f, .78f, 1.20f), site.Rotation, "Entrance and loan-car exit");
            ClearBox(site.Exit.position, new Vector3(1.18f, .70f, 2.6f), site.Exit.rotation, "Test drive checkpoint");
            ClearBox(site.Foot.position + .90f * Vector3.up, new Vector3(.38f, .85f, .38f), site.Foot.rotation, "Prologue arrival on foot");
            for (float at = ride.Length - 24f; at < ride.Length + .50f; at += .5f)
                ClearBox(ride.Sample(at) + Vector3.up * .78f, new Vector3(1.07f, .67f, 2.35f), ride.HeadingAt(at), "Niko's approach");

            if (Resources.Load<GameObject>(NeonUsedCarLot.ShowroomResource) == null)
            {
                var glazing = Resources.Load<Shader>("UsedCarDealer/ShowroomGlass");
                Require(glazing != null && !ShaderUtil.ShaderHasError(glazing), "Transparent URP showroom shader compiles");
                var objects = building.GetComponentsInChildren<BoxCollider>();
                Require(objects.Count(c => c.name == "Sicherheitsglas") == 4 &&
                    objects.Count(c => c.name == "Glastür · geöffneter Flügel") == 2 &&
                    objects.Any(c => c.name == "Rückwand") && objects.Any(c => c.name == "Sektionaltor"),
                    "Closed warehouse envelope, approved glazing and solid service shutter");
                for (float z = 8.5f; z <= 13.45f; z += .25f)
                    ClearBox(site.At(0f, z, .95f), new Vector3(.40f, .84f, .26f), site.Rotation, "Showroom pedestrian entrance");
                for (float z = 13.35f; z <= 28.5f; z += .25f)
                    ClearBox(site.At(0f, z, .95f), new Vector3(2.10f, .84f, .26f), site.Rotation, "Central aisle between display rows");
                Require(Physics.Raycast(site.At(-8f, 31f, 8.1f), Vector3.down, out var roof, 8f) &&
                    roof.point.y - site.origin.y is > 6.6f and < 7.7f, "Clerestory shelters both rows");
                CheckHallFinishes(building, site);
                foreach (string id in new[] { "rollershutter_door", "old_tyre", "metal_tool_chest", "sofa_02", "mounted_fluorescent_lights" })
                    Require(Resources.Load<GameObject>("UsedCarDealer/" + id) != null &&
                        building.transform.Find(id)?.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled) == true,
                        "Licensed fixture in use · " + id);
            }
            Debug.Log("NEON USED CAR LOT PASS · Six bays, full inspection orbit, entrance, test-drive exit and Niko's arrival clear");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static void CheckHallFinishes(NeonUsedCarArchitecture building, NeonUsedCarMarket.Location site)
    {
        var finishes = building.GetComponentsInChildren<MeshRenderer>(true);
        foreach (var name in new[] { "Abgezogener Hallenbeton", "Halle · geripptes Dachblech" })
        {
            var material = finishes.Single(r => r.sharedMaterial.name == name).sharedMaterial;
            Require(material.GetTexture("_BaseMap") != null && material.GetTexture("_BumpMap") != null,
                "PBR surface imported · " + name);
        }
        var roofMaterial = finishes.Single(r => r.sharedMaterial.name == "Halle · mattes Oberlicht").sharedMaterial;
        var light = building.GetComponentsInChildren<Light>().Where(c => c.name == "Oberlicht · Tageslicht auf der Ausstellung").ToArray();
        building.SetLighting(true, false);
        float daytime = roofMaterial.GetColor("_EmissionColor").maxColorComponent;
        Require(light.Length == 2 && light.All(c => c.enabled), "Both roof sections light the floor during the day");
        building.SetLighting(true, true);
        Require(light.All(c => !c.enabled) && roofMaterial.GetColor("_EmissionColor").maxColorComponent < daytime,
            "Roof daylight yields to the night lighting");
        Require(building.GetComponentsInChildren<BoxCollider>().Count(c => c.name == "Beratungsglas") == 4 &&
            !Physics.CheckBox(site.At(-5.85f, 31.96f, 1.29f), new Vector3(.40f, .79f, .36f), site.Rotation, Physics.DefaultRaycastLayers),
            "Glazed counter keeps an accessible entrance to the rear platform");
        var source = Resources.Load<TextAsset>(NeonUsedCarMarket.Resource);
        Require(NeonUsedCarMarket.TryLoadCatalog(source.text, out var catalogue), "Price card offers fixture");
        var offer = catalogue.rotating.Single(value => value.model == "nissan_gtr_r35_nismo");
        for (int slot = 0; slot < NeonUsedCarLot.BayCount; slot++) building.ShowPriceStand(slot, offer);
        var cards = finishes.Where(r => r.name == "Einsteckrahmen").ToArray();
        Require(cards.Length == NeonUsedCarLot.BayCount && cards.Select((card, slot) =>
        {
            var point = NeonUsedCarLot.PricePoint(slot);
            return card.gameObject.activeInHierarchy && Vector3.Distance(card.bounds.center, site.At(point.x, point.y, .94f)) < .15f;
        }).All(value => value), "Price cards sit on their individual stands");
        foreach (var card in cards)
        {
            var lines = card.transform.parent.GetComponentsInChildren<TextMesh>();
            Require(lines.Length == 3 && lines.All(line => line.GetComponent<MeshRenderer>().sharedMaterial.shader.name == "Neon District/Autobahn World Text" &&
                WithinPriceCard(line)), "Long vehicle names, class and six-figure prices fit on the paper insert");
        }
        building.HidePriceStands();
        Require(cards.All(c => !c.gameObject.activeInHierarchy), "Empty spaces have no price stands");
    }

    private static bool WithinPriceCard(TextMesh line)
    {
        var bounds = line.GetComponent<MeshRenderer>().localBounds;
        var rect = line.transform.localPosition;
        var min = rect + Vector3.Scale(bounds.min, line.transform.localScale);
        var max = rect + Vector3.Scale(bounds.max, line.transform.localScale);
        return bounds.size.x > .001f && bounds.size.y > .001f && min.x >= -.35f && max.x <= .35f &&
            min.y >= -.194f && max.y <= .194f && min.z is < -.035f;
    }

    private static void CheckDisplayAssets(NeonUsedCarMarket.Offer[] stock)
    {
        var site = NeonFirstDrive.Dealer;
        Require(NeonUsedCarLot.ClearGround(), "Showroom geometry is outside the protected road corridor");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var parent = new GameObject("Isolated Westbogen displays");
        try
        {
            for (int i = 0; i < stock.Length; i++)
            {
                var offer = stock[i];
                Require(NeonVehicleLightProfile.For(offer.model) != null, offer.model + " has driving lights at delivery");
                var asset = Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(offer.model));
                var display = NeonUsedCarLot.Spawn(site, parent.transform, asset, offer, i);
                Require(display != null && display.Body != null && display.UsedOffer == offer, offer.model + " loads at its own bay");
                var pose = NeonUsedCarLot.Slot(i);
                var contacts = Contacts(display.transform, pose.position.y);
                Require(contacts.All(y => Mathf.Abs(y) < .02f), offer.model + " four tire contacts at " + pose.position +
                    " offsets(m): " + string.Join(", ", contacts.Select(y => y.ToString("F3"))));
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(parent); }
    }

    private static float[] Contacts(Transform car, float ground)
    {
        var contacts = Enumerable.Repeat(float.PositiveInfinity, 4).ToArray();
        foreach (var filter in car.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || !filter.GetComponent<Renderer>().enabled) continue;
            using var data = MeshUtility.AcquireReadOnlyMeshData(mesh);
            using var vertices = new NativeArray<Vector3>(data[0].vertexCount, Allocator.Temp);
            data[0].GetVertices(vertices);
            var local = car.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            foreach (var vertex in vertices)
            {
                var p = local.MultiplyPoint3x4(vertex);
                if (Mathf.Abs(p.x) < .60f || Mathf.Abs(p.x) > 1.17f || Mathf.Abs(p.z) < .80f || Mathf.Abs(p.z) > 1.88f) continue;
                int tyre = (p.x < 0 ? 0 : 1) + (p.z < 0 ? 2 : 0);
                contacts[tyre] = Mathf.Min(contacts[tyre], p.y + car.position.y - ground);
            }
        }
        return contacts;
    }

    private static void CheckLoan(NeonUsedCarMarket.Offer offer)
    {
        var path = Path.GetFullPath(Path.Combine("Temp", "UsedCarLot", Guid.NewGuid().ToString("N"), "save.json"));
        var key = NeonMapUiIsolation.SavePathKey;
        var previous = SessionState.GetString(key, "");
        var journal = NeonMissionJournal.Current;
        var homes = NeonVillaGarageStorage.Capture();
        var times = NeonRaceLeaderboard.Capture();
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(key, path);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var owner = new GameObject("Isolated Westbogen loan");
        var pavement = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            var car = owner.AddComponent<PrototypeCarController>();
            var selection = owner.AddComponent<VillaVehicleSelection>();
            var body = owner.GetComponent<Rigidbody>();
            body.isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            var tuning = owner.AddComponent<VehicleTuning>();
            var drive = owner.AddComponent<NeonDealerTestDrive>();
            var save = owner.AddComponent<NeonSaveSystem>();
            typeof(NeonSaveSystem).GetMethod("Awake", hidden).Invoke(save, null);
            typeof(NeonSaveSystem).GetMethod("CacheReferences", hidden).Invoke(save, null);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(NeonFinalEpilogueQa.Martin, path);
            Require(save.TryLoad(out _), "Legacy Martin checkpoint loads before a test drive");
            typeof(GarageVehicleCollection).GetMethod("LoadOwnership", hidden).Invoke(garage, null);
            save.BeginSession();
            int balance = garage.Credits, count = garage.OwnedVehicleIds.Count;
            var id = garage.GetOwnedVehicle("bmw").identity;
            var departure = NeonDealerTestDrive.Departure;
            pavement.transform.localScale = new Vector3(12, 1, 12);
            pavement.transform.position = departure.position - Vector3.up * 1.3f;
            Physics.SyncTransforms();
            Require(save.TryPrepareCustomerDeliveryCheckpoint(departure, out _), "Own vehicle has a recoverable checkpoint");
            typeof(NeonDealerTestDrive).GetField("car", hidden).SetValue(drive, car);
            typeof(NeonDealerTestDrive).GetField("body", hidden).SetValue(drive, body);
            typeof(NeonDealerTestDrive).GetField("selection", hidden).SetValue(drive, selection);
            var begin = typeof(NeonDealerTestDrive).GetMethod("Begin", hidden);
            var update = typeof(NeonDealerTestDrive).GetMethod("Update", hidden);
            var remaining = typeof(NeonDealerTestDrive).GetField("remaining", hidden);
            object[] args = { offer, departure, save, null };
            Require((bool)begin.Invoke(drive, args) && selection.ActiveVehicleId == offer.model &&
                selection.CheckpointVehicleId == "bmw" && car.EngineRunning && drive.Objective().Instruction.Contains("2:00"),
                "Starts in the selected temporary car with a full timer");
            Require(!tuning.TryOpenShop() && !selection.EndRaceSelection() && !selection.TrySelectRaceVehicle("bmw", garage) &&
                !save.Sell(NeonVehicleTrade.Sale(garage.GetOwnedVehicle("bmw")), out _) && garage.GetOwnedVehicle(offer.model) == null,
                "Workshop, sale and switch into a race are blocked while ownership remains unchanged");
            drive.Abort();
            Require(!NeonDealerTestDrive.Running && selection.ActiveVehicleId == "bmw" && body.position == departure.position,
                "Abort returns the owned car to the separate market exit");
            Require((bool)begin.Invoke(drive, args), "Starts again after abort");
            remaining.SetValue(drive, 0f);
            update.Invoke(drive, null);
            Require(!NeonDealerTestDrive.Running && selection.ActiveVehicleId == "bmw", "Expiry returns the owned car");
            Require((bool)begin.Invoke(drive, args) && save.TrySave(out _) && save.TryLoad(out _) &&
                NeonSaveSystem.TryConsumeVehiclePosition(out var position, out _) && position == departure.position &&
                !NeonDealerTestDrive.Running && selection.ActiveVehicleId == "bmw" && garage.Credits == balance &&
                garage.OwnedVehicleIds.Count == count && garage.GetOwnedVehicle("bmw").identity == id,
                "Save/load during a test drive restores the owned car and balance");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(owner);
            UnityEngine.Object.DestroyImmediate(pavement);
            NeonMissionJournal.Restore(journal);
            NeonVillaGarageStorage.Restore(homes, null);
            NeonRaceLeaderboard.Restore(times);
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetString(key, previous);
        }
    }

    private static void CheckPrice(NeonUsedCarMarket.Offer offer)
    {
        var inventory = NeonGarageInventory.Starter();
        inventory.AddCredits(100000);
        var quote = NeonVehicleTrade.UsedOffer(NeonFirstDrive.Dealer, offer);
        Require(NeonVehicleTrade.TryPrepare(quote, JsonUtility.ToJson(inventory), "bmw", out var result, out _),
            "Visible rotating offer can be purchased");
        var after = JsonUtility.FromJson<NeonGarageInventory>(result.ReplacementInventory);
        var purchased = after.ByModel(offer.model);
        Require(purchased != null && purchased.usedPurchasePrice == offer.price && result.Price == offer.price &&
            NeonVehicleTrade.SalePrice(purchased) == offer.price * 70 / 100,
            "Purchase price persists and sets the 70-percent sale value");
    }

    private static void Require(bool passed, string test)
    {
        if (!passed) throw new InvalidOperationException("Westbogen used car lot: " + test);
        Debug.Log("NEON USED CAR LOT PASS · " + test);
    }
}
