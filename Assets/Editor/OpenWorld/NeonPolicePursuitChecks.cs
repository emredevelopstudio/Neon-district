using System;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NeonPolicePursuitChecks
{
    public static void BuildFleetAndRun()
    {
        NeonPoliceFleetAssets.Run();
        Run();
    }

    public static void Run()
    {
        RunPursuit();
        NeonThursdayChecks.Run();
        NeonUsedCarLotChecks.Run();
        Debug.Log("NEON POLICE PURSUIT PASS");
    }

    public static void RunPursuit()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run with -batchmode -neon-ui-isolated.");
        var json = Resources.Load<TextAsset>(NeonPolicePursuitData.Resource);
        Require(json != null && NeonPolicePursuitData.TryLoad(json.text, out _), "valid pursuit catalogue and prepared car assets");
        var book = NeonPolicePursuitData.Current;
        Require(!NeonPolicePursuitData.TryLoad(json.text.Replace("\"units\": 3", "\"units\": 4"), out _) &&
            !NeonPolicePursuitData.TryLoad(json.text.Replace("\"arrestSeconds\": 4", "\"arrestSeconds\": 0"), out _),
            "invalid fleet size and arrest duration rejected");
        Require(book.ForHeat(1) == null && book.ForHeat(2).units is 1 or 2 && book.ForHeat(3).units == 3 &&
            book.ForHeat(3).speedKmh > book.ForHeat(2).speedKmh, "heat tiers dispatch faster units as wanted level rises");
        CheckFleet(book);
        CheckPatrols(book);
        CheckSearchBoundary(book);
        CheckRam(book);
        CheckHunt(book);
        CheckSideRamAndRoadblock(book);
        CheckWarning(book.warning);
        CheckRules(book);
        NeonNightHeatChecks.Run();
        Debug.Log("NEON POLICE RADIUS AND PURSUIT PASS");
    }

    private static void CheckFleet(NeonPolicePursuitData.Book book)
    {
        string[] expectedIds = { "trinity_03", "gallo_99" };
        var owner = new GameObject("Isolated police fleet test");
        try
        {
            for (int i = 0; i < expectedIds.Length; i++)
            {
                var tier = book.ForHeat(2 + i);
                Require(tier.Model.Id == expectedIds[i], "correct interceptor for Heat " + tier.heat);
                var pose = new NeonPoliceRoads.Spawn(null, Vector3.zero, Vector3.forward);
                var patrol = NeonPolicePatrol.Create(owner.transform, pose, book, tier);
                var lights = patrol.GetComponentsInChildren<Light>();
                var beacon = patrol.GetComponentInChildren<NeonPoliceLightbar>();
                beacon.Show(0);
                Require(lights.Length == 2 && lights[0].enabled && !lights[1].enabled &&
                    lights[0].color.r > lights[0].color.b && lights[0].intensity >= 8f && lights[0].range >= 18f,
                    "red lens and reflected light: " + tier.Model.Id);
                beacon.Show(1);
                Require(!lights[0].enabled && lights[1].enabled && lights[1].color.b > lights[1].color.r,
                    "blue lens and reflected light: " + tier.Model.Id);
                patrol.Signal(false);
                Require(!lights[0].enabled && !lights[1].enabled, "lightbar can be turned off");
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var red = lights[0].GetComponentInChildren<MeshRenderer>();
                    var blue = lights[1].GetComponentInChildren<MeshRenderer>();
                    Require(red != null && blue != null && !red.enabled && !blue.enabled,
                        "additive daytime halos switch off with the lightbar");
                    beacon.Show(1);
                    Require(!red.enabled && blue.enabled, "only the blue halo flashes in the blue phase");
                }
                Require(patrol.GetComponentInChildren<VehicleNitro>() == null, "interceptor has no nitro");
                var chassis = patrol.GetComponent<BoxCollider>();
                Require(chassis != null && chassis.size.z > 3.6f, "usable patrol collision hull");
                for (int axle = 0; axle < 4; axle++)
                {
                    var wheel = patrol.transform.GetChild(0).Find(tier.Model.WheelPaths[axle]);
                    var renderer = wheel.GetComponentInChildren<MeshRenderer>();
                    float gap = renderer.bounds.min.y - pose.Point.y;
                    Require(Mathf.Abs(gap) < .025f && Mathf.Sign(wheel.localPosition.z) == (axle < 2 ? 1f : -1f),
                        "wheel has the correct axle and ground contact: " + tier.Model.Id + " " + axle + " gap=" + gap);
                }
                Object.DestroyImmediate(patrol.gameObject);
            }
        }
        finally { Object.DestroyImmediate(owner); }
    }

    private static void CheckPatrols(NeonPolicePursuitData.Book book)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var world = new GameObject("Isolated pursuit test");
        var player = new GameObject("Player");
        player.transform.SetParent(world.transform);
        player.transform.SetPositionAndRotation(book.qaPosition, Quaternion.Euler(0, book.qaYaw, 0));
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.SetParent(world.transform);
        ground.transform.position = book.qaPosition + Vector3.down * (book.qaPosition.y - NeonDestinations.RoadY + .5f);
        ground.transform.localScale = new Vector3(600, 1, 600);
        ground.AddComponent<NeonRoadMeshLifetime>();
        Physics.SyncTransforms();
        var chase = new NeonPolicePursuitController(player.transform, book);
        try
        {
            chase.Tick(1, book.qaPosition, 0, 0, 0, true);
            Require(chase.Count == 0, "Heat 1 spawns no patrol");
            chase.Tick(2, book.qaPosition, 0, 0, 1, true);
            Physics.SyncTransforms();
            chase.Tick(2, book.qaPosition, 0, 0, 1 + book.spawnRetrySeconds, true);
            Require(chase.Count is 1 or 2 && chase.HasContact, "Heat 2 dispatches from the baked network and detects line of sight");
            Physics.SyncTransforms();
            chase.Tick(3, book.qaPosition, 0, 0, 1 + book.spawnRetrySeconds * 2, true);
            Require(chase.Count == 3, "Heat 3 dispatches three patrols in the test district");
            Require(chase.ZoneCount == 3 && chase.Radius == 240f, "each active patrol supplies a 240 m map circle");
            for (int i = 0; i < chase.Count; i++) Require(chase.PatrolAt(i) == chase.ZoneAt(i), "icon and circle share a patrol position");
            foreach (var unit in world.GetComponentsInChildren<NeonPolicePatrol>())
            {
                var delta = unit.RoadPosition - book.qaPosition;
                float distance = new Vector2(delta.x, delta.z).magnitude;
                Require(distance >= book.spawnMinMetres && distance <= book.spawnMaxMetres && unit.HasPath,
                    "loaded patrol on a routable lane within the dispatch ring");
            }
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(world.transform);
            var eye = book.qaPosition + Vector3.up * .45f;
            var cameraPoint = eye + Vector3.right * 20f;
            wall.transform.position = eye + Vector3.right * 10f;
            wall.transform.localScale = new Vector3(1f, 4f, 8f);
            Physics.SyncTransforms();
            Require(!chase.ClearSight(cameraPoint, eye, null, player.transform), "building collider hides player");
            wall.SetActive(false);
            Physics.SyncTransforms();
            Require(chase.ClearSight(cameraPoint, eye, null, player.transform), "removing the occluder restores sight");
            wall.transform.position = eye;
            wall.transform.localScale = new Vector3(12, 5, 12);
            wall.SetActive(true);
            Physics.SyncTransforms();
            const float frame = 12f;
            chase.Tick(3, book.qaPosition, 30, 0, frame, true);
            Require(!chase.HasContact && chase.CooldownBlocked && chase.ZoneCount == chase.Count + 1 &&
                chase.ZoneAt(chase.ZoneCount - 1) == new Vector2(book.qaPosition.x, book.qaPosition.z),
                "occlusion holds cooldown inside the marked zones and displays the last known point");
            var heat = new NeonCityHeatState { level = 3, peak = 3, pending = 650 };
            heat.TickPursuitCooldown(12f, 1f, chase.CooldownBlocked);
            Require(heat.calm == 0, "no cooldown inside the search radius without line of sight");
            Vector3 outside = book.qaPosition + Vector3.right * (chase.Radius + book.spawnMaxMetres + 15f);
            chase.Tick(3, outside, 65, NeonPolicePursuitController.ExitConfirmationSeconds, frame + 1f, true);
            heat.TickPursuitCooldown(6f, 1f, chase.CooldownBlocked);
            Require(chase.State == NeonPolicePursuitController.Status.Searching && heat.calm == 6f, "leaving every radius starts cooldown");
            chase.Tick(3, book.qaPosition, 30, 0, frame + 2f, true);
            heat.TickPursuitCooldown(8f, 1f, chase.CooldownBlocked);
            Require(heat.calm == 6f, "re-entering immediately pauses remaining cooldown");
            chase.Tick(3, outside, 65, NeonPolicePursuitController.ExitConfirmationSeconds, frame + 3f, true);
            Require(heat.TickPursuitCooldown(48f, 1f, chase.CooldownBlocked) == 650 && heat.level == 0,
                "cooldown can finish outside the radius");
            chase.Interrupt();
            Require(chase.Count == 0 && world.GetComponentsInChildren<NeonPolicePatrol>().Length == 0, "interrupt removes patrols and physical contacts");
            chase.Tick(1, book.qaPosition, 0, 0, frame + 4f, true, book.qaPosition);
            Require(chase.Count == 0 && chase.ZoneCount == 1 && chase.CooldownBlocked, "a saved search circle survives the final Heat 1 stage");
        }
        finally { chase.Interrupt(); Object.DestroyImmediate(world); }
    }

    private static void CheckSearchBoundary(NeonPolicePursuitData.Book book)
    {
        var player = new GameObject("Isolated search boundary test");
        var chase = new NeonPolicePursuitController(player.transform, book);
        try
        {
            var anchor = book.qaPosition;
            var edge = anchor + Vector3.right * chase.Radius + Vector3.up * 2f;
            var outside = edge + Vector3.right * .25f;
            var heat = new NeonCityHeatState { level = 2, peak = 3, hasSearchCenter = true, searchCenter = anchor, calm = 8f };
            float frame = .2f;
            chase.Tick(heat.level, edge, 25f, frame, frame, false, anchor);
            heat.TickPursuitCooldown(frame, 3f, chase.CooldownBlocked);
            Require(chase.ZoneCount == 1 && chase.WithinRadius(edge) && chase.CooldownBlocked && heat.calm == 8f,
                "the exact map boundary is inside regardless of elevation and shelter rate");
            chase.Tick(heat.level, outside, 25f, frame, .4f, false, anchor);
            Require(!chase.WithinRadius(outside) && chase.CooldownBlocked, "a single outside sample cannot start cooldown");
            chase.Tick(heat.level, edge, 25f, frame, .6f, false, anchor);
            chase.Tick(heat.level, outside, 25f, frame, .8f, false, anchor);
            Require(chase.CooldownBlocked, "re-entry clears any partial exit confirmation");
            chase.Tick(heat.level, outside, 25f, frame, 1f, false, anchor);
            heat.TickPursuitCooldown(frame, 1f, chase.CooldownBlocked);
            Require(!chase.CooldownBlocked && heat.calm > 8f, "staying outside starts cooldown");
            float progress = heat.calm;
            chase.Tick(1, edge, 25f, frame, 1.2f, false, anchor);
            heat.TickPursuitCooldown(frame, 6f, chase.CooldownBlocked);
            Require(chase.CooldownBlocked && heat.calm == progress, "returning to the radius pauses accumulated progress immediately, even at Heat 1");
            chase.Interrupt();
            chase.Tick(1, outside, 25f, frame, 1.4f, false, anchor);
            Require(chase.ZoneCount == 1 && chase.CooldownBlocked, "restoring the search center requires a fresh confirmed exit");
        }
        finally { chase.Interrupt(); Object.DestroyImmediate(player); }
    }

    private static void CheckWarning(NeonPolicePursuitData.Warning settings)
    {
        var warning = new NeonPoliceWarning();
        float hit = settings.minimumImpulsePerKg + .2f;
        Require(warning.Register(hit * .1f, 0, settings) == NeonPoliceWarning.Impact.Ignored && warning.Fill == 0f,
            "minor rub against traffic does not warn");
        Require(warning.Register(hit, 1, settings) == NeonPoliceWarning.Impact.Warned && warning.Fill == .6f &&
            warning.Flash(1, settings) == 1f, "first impact flashes and fills only sixty percent");
        Require(warning.Register(hit, 1.1f, settings) == NeonPoliceWarning.Impact.Ignored && warning.Fill == .6f,
            "duplicate contact from the same impact does not escalate");
        var rested = warning;
        rested.Cool(1, 2, settings);
        Require(rested.Fill == .6f, "warning stays steady during its initial delay");
        rested.Cool(settings.decaySeconds * .5f, 1 + settings.decayDelay + settings.decaySeconds * .5f, settings);
        Require(rested.Fill > 0 && rested.Fill < .6f, "quiet driving drains the warning after its delay");
        rested.Cool(settings.decaySeconds, 1 + settings.decayDelay + settings.decaySeconds, settings);
        Require(rested.Fill == 0f && rested.Register(hit, 30, settings) == NeonPoliceWarning.Impact.Warned,
            "a fully cooled warning treats the next impact as a first one");
        Require(warning.Register(hit, 2, settings) == NeonPoliceWarning.Impact.Dispatch && warning.Fill == 1f,
            "a second distinct hit calls the patrol and fills the warning");
    }

    // Close-range moves only: Unity -batchmode -executeMethod NeonPolicePursuitChecks.RunTactics
    public static void RunTactics()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run with -batchmode.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        CheckRam(NeonPolicePursuitData.Current);
        CheckHunt(NeonPolicePursuitData.Current);
        CheckSideRamAndRoadblock(NeonPolicePursuitData.Current);
        Debug.Log("NEON POLICE TACTICS PASS");
    }

    private static void CheckRam(NeonPolicePursuitData.Book book)
    {
        var test = new GameObject("Isolated police contact test");
        var previous = Physics.simulationMode;
        try
        {
            Physics.simulationMode = SimulationMode.Script;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.SetParent(test.transform, false);
            ground.transform.localScale = new Vector3(24f, 1f, 900f);
            ground.transform.position = new Vector3(0f, -.5f, 400f);
            ground.AddComponent<NeonRoadMeshLifetime>();
            var target = Target(test.transform);
            float topKmh = NeonPolicePursuitController.SpeedLimit(book, 2, 39f);
            float limit = NeonPolicePursuitController.SpeedLimit(book, 3, 250f);
            Require(topKmh < 39f && limit == book.ForHeat(3).speedKmh,
                "top speed stays below the player limit and within the heat tier");

            var pit = Patrol(test.transform, book, new Vector3(2.9f, 0f, -12f));
            Place(target, 0f, 15f);
            Require(!Engage(pit, target, limit, 0f), "no close-range move without sight");
            pit.SeesPlayer = true;
            target.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            target.linearVelocity = Vector3.back * 15f;
            Physics.SyncTransforms();
            Require(!Engage(pit, target, limit, 0f), "no move against oncoming traffic");
            Place(target, 0f, -6f);
            Require(!Engage(pit, target, limit, 0f), "no move against a reversing target");
            Place(target, 0f, 15f);
            target.angularVelocity = Vector3.up * 2f;
            Require(!Engage(pit, target, limit, 0f), "no move against a car that is already spinning");
            target.angularVelocity = Vector3.zero;

            const float dt = .02f;
            bool engaged = false;
            float peak = 0f;
            for (int i = 0; i < 500 && pit.RamCount == 0; i++)
            {
                engaged |= Engage(pit, target, limit, 1f + i * dt);
                Step(pit, target, dt);
                peak = Mathf.Max(peak, pit.Speed);
            }
            float yaw = target.angularVelocity.y;
            float kept = Vector3.Dot(target.linearVelocity, target.transform.forward);
            Require(engaged && pit.RamCount == 1 && pit.Move == NeonPolicePatrol.Following && yaw > .6f && kept < 15f * .95f,
                $"a PIT from the right turns the car and bleeds its speed (yaw {yaw:F2} rad/s, {kept * 3.6f:F0} of 54 km/h)");
            Require(peak <= limit / 3.6f + .01f, $"the PIT keeps the speed cap (patrol {peak * 3.6f:F1} km/h)");
            Object.DestroyImmediate(pit.gameObject);

            Place(target, 0f, 15f);
            var block = Patrol(test.transform, book, new Vector3(3f, 0f, 10f));
            block.SeesPlayer = true;
            Physics.SyncTransforms();
            bool inPath = false, held = true;
            for (int i = 0; i < 400 && block.RamCount == 0; i++)
            {
                held &= Engage(block, target, limit, 30f + i * dt);
                var offset = block.transform.position - target.position;
                inPath |= Mathf.Abs(offset.x) < .8f && block.Speed < 15f - 2f;
                Step(block, target, dt);
            }
            float after = target.linearVelocity.z;
            Require(held, "a patrol ahead keeps blocking until contact");
            Require(inPath && block.RamCount == 1 && block.Move == NeonPolicePatrol.Block && after < 13f,
                $"a patrol ahead cuts in and brakes the car ({after * 3.6f:F0} of 54 km/h)");
        }
        finally { Physics.simulationMode = previous; Object.DestroyImmediate(test); }
    }

    // Hunt: open grass without any road surface. A patrol facing away behind a wall must turn, drive round the wall
    // without passing through it and stop beside a standing car; a second one must catch a car crossing the field.
    // A patrol level with the car one lane over slams into its side and shoves it away; a roadblock patrol stands still
    // while the car approaches and passes beside it, then joins the hunt.
    private static void CheckSideRamAndRoadblock(NeonPolicePursuitData.Book book)
    {
        var test = new GameObject("Isolated police side ram test");
        var previous = Physics.simulationMode;
        try
        {
            Physics.simulationMode = SimulationMode.Script;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.SetParent(test.transform, false);
            ground.transform.localScale = new Vector3(40f, 1f, 900f);
            ground.transform.position = new Vector3(0f, -.5f, 400f);
            ground.AddComponent<NeonRoadMeshLifetime>();
            var target = Target(test.transform);
            float limit = NeonPolicePursuitController.SpeedLimit(book, 3, 250f);
            const float dt = .02f;

            Place(target, 0f, 15f);
            var ram = Patrol(test.transform, book, new Vector3(2.9f, 0f, 0f));
            ram.SeesPlayer = true;
            bool engaged = false;
            for (int i = 0; i < 300 && ram.RamCount == 0; i++)
            {
                engaged |= Engage(ram, target, limit, 1f + i * dt) && ram.Move == NeonPolicePatrol.Ram;
                Step(ram, target, dt);
            }
            float shove = target.linearVelocity.x, kept = target.linearVelocity.z;
            Require(engaged && ram.RamCount == 1 && ram.Move == NeonPolicePatrol.Following && shove < -1.5f && kept < 15f * .97f,
                $"a patrol level with the car rams its side and shoves it away ({shove:F1} m/s sideways, {kept * 3.6f:F0} of 54 km/h)");
            Object.DestroyImmediate(ram.gameObject);

            Place(target, 0f, 20f);
            target.transform.position = new Vector3(6f, .76f, 0f);
            Physics.SyncTransforms();
            var block = NeonPolicePatrol.Create(test.transform,
                new NeonPoliceRoads.Spawn(null, new Vector3(0f, 0f, 100f), Vector3.right), book, book.ForHeat(3));
            block.Barricade(0f);
            Physics.SyncTransforms();
            var start = block.RoadPosition;
            bool held = true, released = false;
            for (int i = 0; i < 500 && !released; i++)
            {
                bool holding = block.HoldBlock(i * dt, target);
                if (holding) held &= (block.RoadPosition - start).sqrMagnitude < .0001f;
                else released = true;
                if (!released) Step(block, target, dt);
            }
            Require(held && released && block.Move == NeonPolicePatrol.Following && target.position.z > 120f,
                $"a roadblock stands still until the car has passed it, then hunts (released at {target.position.z - 100f:F0} m past)");
        }
        finally { Physics.simulationMode = previous; Object.DestroyImmediate(test); }
    }

    private static void CheckHunt(NeonPolicePursuitData.Book book)
    {
        var test = new GameObject("Isolated police hunt test");
        var previous = Physics.simulationMode;
        try
        {
            Physics.simulationMode = SimulationMode.Script;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.SetParent(test.transform, false);
            ground.transform.localScale = new Vector3(700f, 1f, 700f);
            ground.transform.position = Vector3.down * .5f;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(test.transform, false);
            wall.transform.localScale = new Vector3(30f, 4f, 1f);
            wall.transform.position = new Vector3(0f, 2f, 20f);
            var wallCollider = wall.GetComponent<BoxCollider>();
            var target = Target(test.transform);
            Place(target, 0f, 0f);
            float limit = NeonPolicePursuitController.SpeedLimit(book, 3, 250f);
            const float dt = .02f;

            var patrol = NeonPolicePatrol.Create(test.transform,
                new NeonPoliceRoads.Spawn(null, new Vector3(0f, 0f, 40f), Vector3.forward), book, book.ForHeat(3));
            var hull = patrol.GetComponent<BoxCollider>();
            Physics.SyncTransforms();
            bool clipped = false;
            float gap = float.PositiveInfinity, time = 0f;
            for (int i = 0; i < 1500 && !(gap < 9f && patrol.Speed < .5f); i++)
            {
                time = (i + 1) * dt;
                patrol.Hunt(dt, time, limit, target.position, target.linearVelocity, target);
                Step(patrol, target, dt);
                clipped |= Physics.ComputePenetration(hull, hull.transform.position, hull.transform.rotation,
                    wallCollider, wall.transform.position, wall.transform.rotation, out _, out _);
                var offset = patrol.RoadPosition - target.position;
                offset.y = 0f;
                gap = offset.magnitude;
            }
            Require(gap < 9f && patrol.Speed < .5f && !clipped && target.linearVelocity.magnitude < .1f,
                $"a patrol behind a wall turns, drives round it over grass and stops beside a standing car without hitting it ({gap:F1} m after {time:F1} s)");
            Object.DestroyImmediate(patrol.gameObject);
            Object.DestroyImmediate(wall);

            Place(target, 0f, 15f);
            target.linearVelocity = Vector3.right * 15f;
            patrol = NeonPolicePatrol.Create(test.transform,
                new NeonPoliceRoads.Spawn(null, new Vector3(-60f, 0f, -40f), Vector3.forward), book, book.ForHeat(3));
            Physics.SyncTransforms();
            gap = float.PositiveInfinity;
            for (int i = 0; i < 750 && gap >= 10f; i++)
            {
                time = (i + 1) * dt;
                patrol.Hunt(dt, time, limit, target.position, target.linearVelocity, target);
                Step(patrol, target, dt);
                var offset = patrol.RoadPosition - target.position;
                offset.y = 0f;
                gap = offset.magnitude;
            }
            Require(gap < 10f, $"a patrol catches a car crossing open ground at 54 km/h ({gap:F1} m after {time:F1} s)");
            // Then it follows without shoving the car along (a pushed car's speed used to raise the patrol's goal).
            float fastest = 0f;
            for (int i = 0; i < 250; i++)
            {
                time += dt;
                patrol.Hunt(dt, time, limit, target.position, target.linearVelocity, target);
                Step(patrol, target, dt);
                fastest = Mathf.Max(fastest, target.linearVelocity.magnitude);
            }
            Require(fastest < 15.3f, $"a following patrol does not push the car along (fastest {fastest * 3.6f:F0} km/h of 54)");

            // Far away on open ground it runs at its tier speed (off-road share), not at the old 105 km/h look-ahead cap.
            Object.DestroyImmediate(patrol.gameObject);
            Place(target, 300f, 0f);
            patrol = NeonPolicePatrol.Create(test.transform,
                new NeonPoliceRoads.Spawn(null, new Vector3(0f, 0f, -300f), Vector3.forward), book, book.ForHeat(3));
            Physics.SyncTransforms();
            float top = 0f;
            for (int i = 0; i < 600; i++)
            {
                time += dt;
                patrol.Hunt(dt, time, limit, target.position, Vector3.zero, target);
                Step(patrol, target, dt);
                top = Mathf.Max(top, patrol.Speed);
            }
            Require(top * 3.6f > 140f, $"a hunting patrol runs well above 105 km/h on open ground ({top * 3.6f:F0} km/h)");
        }
        finally { Physics.simulationMode = previous; Object.DestroyImmediate(test); }
    }

    private static Rigidbody Target(Transform owner)
    {
        var vehicle = new GameObject("Moving target");
        vehicle.transform.SetParent(owner, false);
        var hull = vehicle.AddComponent<BoxCollider>();
        hull.size = new Vector3(1.8f, .9f, 4.3f);
        var body = vehicle.AddComponent<Rigidbody>();
        body.mass = 1600f;
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ |
                           RigidbodyConstraints.FreezePositionY;
        return body;
    }

    private static void Place(Rigidbody target, float z, float speed)
    {
        target.transform.SetPositionAndRotation(new Vector3(0f, .76f, z), Quaternion.identity);
        target.linearVelocity = Vector3.forward * speed;
        target.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
    }

    private static NeonPolicePatrol Patrol(Transform owner, NeonPolicePursuitData.Book book, Vector3 point)
    {
        var patrol = NeonPolicePatrol.Create(owner, new NeonPoliceRoads.Spawn(null, point, Vector3.forward), book, book.ForHeat(3));
        patrol.Speed = 15f;
        Physics.SyncTransforms();
        return patrol;
    }

    // The target drifts without friction, so any change of its motion during a step is contact with the patrol.
    // Physics.Simulate sends no collision messages outside Play Mode: report that contact the way the game would.
    private static void Step(NeonPolicePatrol patrol, Rigidbody target, float dt)
    {
        var velocity = target.linearVelocity;
        var spin = target.angularVelocity;
        int contacts = patrol.RamCount;
        Physics.Simulate(dt);
        if (patrol.RamCount == contacts &&
            ((target.linearVelocity - velocity).sqrMagnitude > .0025f || (target.angularVelocity - spin).sqrMagnitude > .0025f))
            patrol.Touch(target);
    }

    private static bool Engage(NeonPolicePatrol patrol, Rigidbody target, float limit, float now)
    {
        bool pitTaken = false, blockTaken = false;
        return patrol.Chase(.02f, now, limit, target, 3, true, ref pitTaken, ref blockTaken);
    }

    private static void CheckRules(NeonPolicePursuitData.Book book)
    {
        float arrest = NeonPolicePursuitController.AdvanceArrest(book, 0, 3.9f, 8.9f, 9.9f, true);
        Require(arrest < book.arrestSeconds && NeonPolicePursuitController.AdvanceArrest(book, arrest, .2f, 8.9f, 9.9f, true) == 4f,
            "arrest needs four continuous seconds inside 9 m below 10 km/h");
        Require(NeonPolicePursuitController.AdvanceArrest(book, arrest, .2f, 9f, 2f, true) == 0 &&
            NeonPolicePursuitController.AdvanceArrest(book, arrest, .2f, 8f, 10f, true) == 0 &&
            NeonPolicePursuitController.AdvanceArrest(book, arrest, .2f, 8f, 2f, false) == 0, "distance, speed or cover interrupt arrest");
        var heat = new NeonCityHeatState { level = 2, pending = 400 };
        heat.MarkPursued();
        Require(heat.pursuitPeak == 2 && heat.Valid && heat.TickPursuitCooldown(9, 6, true) == 0 && heat.calm == 0,
            "sight contact holds cooldown even at a refuge");
        float publicRate = book.CoolingRate(3f, null);
        float villa = book.CoolingRate(3f, NeonMeditationVilla.PropertyId);
        float saCala = book.CoolingRate(3f, NeonVillaGarageStorage.PrimaryHomeId);
        var villaSample = heat;
        Require(publicRate == 3 && villa == 4.5f && saCala == 6f &&
            villaSample.TickPursuitCooldown(8, villa, false) == 400 && villaSample.level == 0 &&
            heat.TickPursuitCooldown(6, saCala, false) == 400 && heat.level == 0,
            "lost contact cools heat with the respective owned refuge multipliers");
        for (int exclusion = 0; exclusion < 4; exclusion++)
            Require(NeonCityHeatSystem.SuppressPursuit(exclusion == 0, exclusion == 1, exclusion == 2, exclusion == 3), "protected mode " + exclusion);
        Require(NeonPolicePursuitController.ProtectedArea(NeonUsedCarMarket.Lot.At(0, 20)) &&
            NeonPolicePursuitController.ProtectedArea(NeonDestinations.Drift.At(0, 130)) &&
            !NeonPolicePursuitController.ProtectedArea(book.qaPosition), "the market and Driftkai are protected on the world map");
    }

    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("NEON POLICE PURSUIT PASS · " + detail);
    }
}
