using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
internal sealed class NeonPolicePatrol : MonoBehaviour
{
    // Close-range moves while the player is in sight, travelling the same way on the road.
    // Pit: line up beside the player's rear quarter, then steer into it; the hit spins the car and bleeds speed.
    // Block: pass on the side (or start ahead), cut into the player's path and brake, so the player has to slow
    // down or swerve past. A rear-end ram is gone on purpose: it pushed the player's car forward instead of slowing it.
    // Ram: level with the player one lane over, slam into the side and shove the car off its line.
    // Roadblock: parked across the road ahead (Heat 3) until the player has passed or got away.
    internal const int Following = 0, Pit = 1, Block = 2, Ram = 3, Roadblock = 4;
    private const float RamGap = .6f, RamOverlap = .6f, RoadblockSeconds = 45f;
    internal const float PlayerHalfWidth = .96f, PlayerHalfLength = 2.3f;
    private const float PitGap = .8f, PitOverlap = .55f, PassGap = 1.1f, BlockGap = 3.2f, ApproachLateral = 2.4f;
    private const float MoveSeconds = 8f, StrikeSeconds = 1.6f, LostSightSeconds = .8f;
    // Hunt: free pursuit over any ground within this range of the player; beyond it the patrol uses the road network.
    internal const float HuntMetres = 450f;
    private const float OffRoadFactor = .82f, LateralGrip = 9f, MaxYaw = 110f, StopMetres = 7f, FollowMetres = 6.5f;

    private readonly List<Vector3> path = new(128);
    private readonly Transform[] wheels = new Transform[4];
    private readonly Quaternion[] wheelRest = new Quaternion[4];
    private readonly RaycastHit[] obstacles = new RaycastHit[16];
    private NeonPolicePursuitData.Book book;
    private Rigidbody body;
    private Rigidbody contactTarget;
    private BoxCollider hull;
    private NeonPoliceLightbar lightbar;
    private AudioSource siren;
    private Vector3 size;
    private float rideHeight, wheelRadius, speed, roll, flashPhase, ramAvailableAt;
    private float side, moveStarted, strikeStarted, blind;
    private float stuckTime, reverseUntil, avoidUntil, avoidSide, failureWindow, holdUntil;
    private Vector3 avoidDirection;
    private int next, move, approaches, huntFailures;
    private bool hard, striking;
    internal float HuntPausedUntil;
    internal int Move => move;
    internal float Speed { get => speed; set => speed = Mathf.Max(0f, value); }
    internal int Tier { get; private set; }
    internal bool Retiring { get; private set; }
    internal float ArrestTime { get; set; }
    internal float ReplanAt { get; set; }
    internal Vector3 RouteTarget { get; set; }
    internal bool SeesPlayer { get; set; }
    internal int RamCount { get; private set; }
    internal Vector3 RoadPosition => body.position - Vector3.up * rideHeight;
    internal Vector3 Eye => body.position + Vector3.up * (size.y - rideHeight + .12f);
    internal bool HasPath => next < path.Count;

    internal static NeonPolicePatrol Create(Transform owner, NeonPoliceRoads.Spawn pose,
        NeonPolicePursuitData.Book book, NeonPolicePursuitData.Tier tier)
    {
        var root = new GameObject(nameof(NeonPolicePatrol));
        root.transform.SetParent(owner, false);
        var patrol = root.AddComponent<NeonPolicePatrol>();
        patrol.Build(pose, book, tier);
        return patrol;
    }

    internal static float RideHeight(NeonDistrict.LivingCity.CityTrafficVehicleSpec model) => model.WheelPositions != null &&
        model.WheelPositions.Length > 0 ? model.WheelRadius - model.WheelPositions[0].y : model.Size.y * .45f;

    private void Build(NeonPoliceRoads.Spawn pose, NeonPolicePursuitData.Book settings, NeonPolicePursuitData.Tier tier)
    {
        book = settings;
        Tier = tier.heat;
        var definition = tier.Model;
        size = definition.Size;
        rideHeight = RideHeight(definition);
        wheelRadius = definition.WheelRadius;
        transform.SetPositionAndRotation(pose.Point + Vector3.up * rideHeight, Quaternion.LookRotation(pose.Direction));
        var model = Instantiate(definition.Prefab, transform, false);
        foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (var light in model.GetComponentsInChildren<Light>(true)) light.enabled = false;
        foreach (var audio in model.GetComponentsInChildren<AudioSource>(true)) audio.enabled = false;
        for (int i = 0; i < wheels.Length && i < definition.WheelPaths.Length; i++)
        {
            wheels[i] = model.transform.Find(definition.WheelPaths[i]);
            if (wheels[i] != null) wheelRest[i] = wheels[i].localRotation;
        }
        foreach (var lamp in definition.Lamps ?? System.Array.Empty<NeonDistrict.LivingCity.CityTrafficLampBinding>())
        {
            if (lamp.Kind is not (NeonDistrict.LivingCity.CityTrafficLampKind.Headlight or NeonDistrict.LivingCity.CityTrafficLampKind.Tail)) continue;
            var renderer = model.transform.Find(lamp.RendererPath)?.GetComponent<Renderer>();
            if (renderer != null && lamp.OnMaterial != null) renderer.sharedMaterial = lamp.OnMaterial;
        }
        lightbar = model.GetComponent<NeonPoliceLightbar>();
        flashPhase = Time.time + Random.value * settings.flashSeconds * 2f;
        var clip = string.IsNullOrEmpty(book.sirenResource) ? null : Resources.Load<AudioClip>(book.sirenResource);
        if (clip != null)
        {
            siren = gameObject.AddComponent<AudioSource>();
            siren.clip = clip;
            siren.loop = true;
            siren.playOnAwake = false;
            siren.spatialBlend = 1f;
            siren.maxDistance = 75f;
            siren.volume = .22f;
        }
        body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        hull = gameObject.AddComponent<BoxCollider>();
        hull.size = new Vector3(size.x * .89f, size.y * .62f, size.z * .94f);
        hull.center = new Vector3(0f, .08f, 0f);
    }

    internal void SetPath(List<Vector3> route)
    {
        path.Clear();
        path.AddRange(route);
        next = 1;
    }

    internal void Retire()
    {
        Retiring = true;
        move = Following;
        striking = false;
        contactTarget = null;
        hull.enabled = false;
        Signal(false);
    }

    internal void Signal(bool enabled)
    {
        int active = enabled ? Mathf.FloorToInt((Time.time - flashPhase) / book.flashSeconds) & 1 : -1;
        lightbar?.Show(active);
        if (siren != null && siren.isPlaying != enabled)
        {
            if (enabled) siren.Play();
            else siren.Stop();
        }
    }

    // Runs a close-range move when one is possible. Returns false while the patrol should follow its route instead.
    // pitTaken / blockTaken keep a second patrol from starting the same move at the same time.
    internal bool Chase(float dt, float now, float limitKmh, Rigidbody target, int heat, bool allowed,
        ref bool pitTaken, ref bool blockTaken)
    {
        blind = SeesPlayer ? 0f : blind + dt;
        if (!allowed || target == null || ArrestTime > 0f) { End(now); return false; }
        var forward = Vector3.ProjectOnPlane(target.rotation * Vector3.forward, Vector3.up);
        if (forward.sqrMagnitude < .01f) { End(now); return false; }
        forward.Normalize();
        var right = Vector3.Cross(Vector3.up, forward);
        var delta = body.position - target.position;
        float along = Vector3.Dot(delta, forward), across = Vector3.Dot(delta, right);
        var velocity = Vector3.ProjectOnPlane(target.linearVelocity, Vector3.up);
        float playerSpeed = Vector3.Dot(velocity, forward);
        bool steady = playerSpeed * 3.6f >= book.ram.minimumKmh && Vector3.Angle(velocity, forward) < 22f &&
            Mathf.Abs(Vector3.Dot(target.angularVelocity, Vector3.up)) < .9f;
        float aligned = Vector3.Dot(body.rotation * Vector3.forward, forward);
        bool near = Mathf.Abs(delta.y) <= 1.4f && Mathf.Abs(across) <= 8f && along >= -book.ram.rangeMetres - 4f && along <= 32f;
        float lane = PlayerHalfWidth + size.x * .5f;
        float behind = -PlayerHalfLength * .55f - size.z * .5f;     // patrol nose level with the player's rear axle
        float clearAhead = PlayerHalfLength + size.z * .5f + .8f;   // patrol tail clear of the player's nose
        if (move == Following)
        {
            if (now < ramAvailableAt || !SeesPlayer || !steady || !near || aligned < .77f || along < -book.ram.rangeMetres ||
                along > 24f || !Drivable(target.position, target) || !Drivable(body.position, target)) return false;
            int plan;
            // Level with the player, one lane over: slam into the side. Pit and Ram share one contact slot.
            bool beside = Mathf.Abs(along) <= 3f && Mathf.Abs(across) >= lane - .3f && Mathf.Abs(across) <= lane + 3.5f;
            if (beside) plan = pitTaken ? Following : Ram;
            else if (along > -1f) plan = blockTaken ? Following : Block;
            else
            {
                plan = approaches % 2 == 0 ? Pit : Block;
                if (plan == Pit && pitTaken) plan = blockTaken ? Following : Block;
                else if (plan == Block && blockTaken) plan = pitTaken ? Following : Pit;
            }
            if (plan == Following) return false;
            float preferred = across >= 0f ? 1f : -1f;
            if (plan == Ram && !Drivable(target.position + right * (preferred * (lane + RamGap)), target)) return false;
            if (plan == Pit || plan == Block && along < clearAhead)
            {
                var slot = target.position + forward * (plan == Pit ? behind : 0f);
                float offset = lane + (plan == Pit ? PitGap : PassGap);
                if (!Drivable(slot + right * (preferred * offset), target))
                {
                    if (!Drivable(slot - right * (preferred * offset), target)) return false;
                    preferred = -preferred;
                }
            }
            side = preferred;
            move = plan;
            approaches++;
            hard = heat >= 3;
            moveStarted = now;
            striking = false;
            blind = 0f;
        }
        else if (!steady || !near || aligned < .6f || blind > LostSightSeconds || now - moveStarted > MoveSeconds ||
                 striking && now - strikeStarted > StrikeSeconds || !Drivable(body.position, target))
        {
            End(now);
            return false;
        }
        if (move == Block) blockTaken = true;
        else pitTaken = true;
        contactTarget = target;

        float closing = book.ForHeat(Mathf.Clamp(heat, 2, 3)).ramClosingKmh / 3.6f;
        float slotAlong, slotSide, lateral, goal;
        if (move == Pit)
        {
            if (!striking && Mathf.Abs(along - behind) < 1.3f && Mathf.Abs(across - side * (lane + PitGap)) < 1f)
            {
                striking = true;
                strikeStarted = now;
            }
            slotAlong = behind;
            slotSide = side * (striking ? lane - PitOverlap : lane + PitGap);
            lateral = striking ? (hard ? 3.2f : 2.6f) : ApproachLateral;
            goal = playerSpeed + Mathf.Clamp((behind - along) * 1.3f, -4f, closing);
        }
        else if (move == Ram)
        {
            if (!striking && Mathf.Abs(along) < 1.2f && Mathf.Abs(across - side * (lane + RamGap)) < 1f)
            {
                striking = true;
                strikeStarted = now;
            }
            slotAlong = 0f;
            slotSide = side * (striking ? lane - RamOverlap : lane + RamGap);
            lateral = striking ? (hard ? 4f : 3.2f) : ApproachLateral;
            goal = playerSpeed + Mathf.Clamp(-along * 1.3f, -4f, closing);
        }
        else
        {
            bool ahead = along >= clearAhead;
            slotAlong = PlayerHalfLength + size.z * .5f + BlockGap;
            slotSide = ahead ? 0f : side * (lane + PassGap);
            lateral = ahead ? (hard ? 3f : 2.3f) : ApproachLateral;
            // In the player's path: brake below the player's speed. Otherwise hold the slot ahead.
            goal = ahead && Mathf.Abs(across) < 1.4f ? playerSpeed - (hard ? 7.5f : 5f) :
                playerSpeed + Mathf.Clamp((slotAlong - along) * 1.1f, -4f, closing);
        }
        // Still in line behind the player: hold a gap until the patrol is out to the side. Closing in while touching the
        // rear pushed the car along, and its rising speed raised the patrol's goal again.
        if (!striking && along < 0f && Mathf.Abs(across) < lane + .2f)
            goal = Mathf.Min(goal, playerSpeed + Mathf.Clamp((-(PlayerHalfLength + size.z * .5f + 1.5f) - along) * 1.3f, -4f, closing));
        var point = target.position + forward * slotAlong + right * slotSide;
        if (slotSide != 0f && !striking && !Drivable(point, target)) { End(now); return false; }
        Steer(dt, point, forward, goal, limitKmh, lateral, target);
        return true;
    }

    internal void Drive(float dt, float limitKmh, bool stop)
    {
        contactTarget = null;
        Vector3 road = RoadPosition;
        while (HasPath && (path[next] - road).sqrMagnitude < .0225f) next++;
        if (stop || !HasPath) { speed = 0; return; }
        var offset = path[next] - road;
        var heading = Vector3.ProjectOnPlane(offset, Vector3.up);
        if (heading.sqrMagnitude < .0001f)
        {
            body.MovePosition(path[next++] + Vector3.up * rideHeight);
            return;
        }
        var direction = heading.normalized;
        float corner = Vector3.Angle(body.rotation * Vector3.forward, direction);
        if (next + 1 < path.Count && offset.sqrMagnitude < 36f)
            corner = Mathf.Max(corner, Vector3.Angle(heading, path[next + 1] - path[next]));
        float goal = Mathf.Lerp(limitKmh, Mathf.Min(limitKmh, book.cornerKmh), Mathf.InverseLerp(7f, 48f, corner)) / 3.6f;
        float clear = Clearance(direction, Mathf.Max(2.5f, speed * speed / (2f * book.braking) + 1.6f), null);
        goal = Mathf.Min(goal, Mathf.Sqrt(2f * book.braking * Mathf.Max(0f, clear - 1.5f)));
        speed = Mathf.Min(limitKmh / 3.6f, Mathf.MoveTowards(speed, goal, dt * (speed > goal ? book.braking : book.acceleration)));
        float step = Mathf.Min(speed * dt, Mathf.Max(0f, clear - .35f), offset.magnitude);
        body.MovePosition(road + offset.normalized * step + Vector3.up * rideHeight);
        body.MoveRotation(Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(direction), dt * 155f));
        Roll(step);
    }

    // Car-like steering towards a slot beside or ahead of the player. The heading may leave the player's course only
    // as far as the lateral speed allows, so the patrol slides over instead of jumping sideways.
    private void Steer(float dt, Vector3 slot, Vector3 forward, float goal, float limitKmh, float lateral, Rigidbody target)
    {
        var aim = Vector3.ProjectOnPlane(slot + forward * Mathf.Max(7f, speed * .7f) - body.position, Vector3.up);
        float turn = aim.sqrMagnitude > .01f ? Vector3.SignedAngle(forward, aim, Vector3.up) : 0f;
        float reach = Mathf.Asin(Mathf.Clamp01(lateral / Mathf.Max(lateral, speed))) * Mathf.Rad2Deg;
        var direction = Quaternion.AngleAxis(Mathf.Clamp(turn, -reach, reach), Vector3.up) * forward;
        var rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(direction), dt * 120f);
        var heading = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up).normalized;
        float clear = Clearance(heading, Mathf.Max(2.5f, speed * speed / (2f * book.braking) + 1.6f), target);
        goal = Mathf.Min(Mathf.Clamp(goal, 0f, limitKmh / 3.6f), Mathf.Sqrt(2f * book.braking * Mathf.Max(0f, clear - 1.5f)));
        speed = Mathf.Min(limitKmh / 3.6f, Mathf.MoveTowards(speed, goal, dt * (speed > goal ? book.braking : book.acceleration)));
        float step = Mathf.Min(speed * dt, Mathf.Max(0f, clear - .35f));
        Vector3 from = RoadPosition, road = from + heading * step;
        road.y = Mathf.MoveTowards(from.y, Ground(road, from.y), dt * 5f);
        body.MovePosition(road + Vector3.up * rideHeight);
        body.MoveRotation(rotation);
        Roll(step);
    }

    private void Roll(float step)
    {
        roll = Mathf.Repeat(roll + step * Mathf.Rad2Deg / Mathf.Max(.1f, wheelRadius), 360f);
        for (int i = 0; i < wheels.Length; i++)
            if (wheels[i] != null) wheels[i].localRotation = wheelRest[i] * Quaternion.Euler(roll, 0, 0);
    }

    private void End(float now)
    {
        if (move == Following) return;
        move = Following;
        striking = false;
        contactTarget = null;
        ramAvailableAt = now + book.ram.cooldownSeconds;
        ReplanAt = now;
        // The route was left behind during the move: continue at its nearest point ahead until the next replan.
        Vector3 road = RoadPosition, heading = body.rotation * Vector3.forward;
        float best = float.PositiveInfinity;
        int found = path.Count;
        for (int i = next; i < path.Count; i++)
        {
            var offset = path[i] - road;
            if (Vector3.Dot(offset, heading) > 1f && offset.sqrMagnitude < best)
            {
                best = offset.sqrMagnitude;
                found = i;
            }
        }
        next = found;
    }

    // A hit from the side: bleeds a share of the player's speed, shoves the car away from the patrol and turns it.
    // PIT from the right: the rear goes left and the nose turns right (mostly turn). Side ram: mostly shove.
    private void Kick(Rigidbody target, float bleed, float shove, float turn)
    {
        var forward = Vector3.ProjectOnPlane(target.rotation * Vector3.forward, Vector3.up).normalized;
        var right = Vector3.Cross(Vector3.up, forward);
        var velocity = target.linearVelocity;
        velocity -= forward * (Mathf.Max(0f, Vector3.Dot(velocity, forward)) * bleed);
        velocity -= right * (side * shove);
        target.linearVelocity = velocity;
        target.angularVelocity += Vector3.up * (side * turn);
    }

    // Parks the patrol across the road as half of a roadblock.
    internal void Barricade(float now)
    {
        move = Roadblock;
        holdUntil = now + RoadblockSeconds;
        speed = 0f;
        striking = false;
    }

    // Holds the roadblock until the player has driven past it, got far away or the time is up; then it hunts.
    internal bool HoldBlock(float now, Rigidbody target)
    {
        if (move != Roadblock) return false;
        contactTarget = target;
        speed = 0f;
        bool release = target == null || now > holdUntil;
        if (!release)
        {
            var delta = Vector3.ProjectOnPlane(target.position - body.position, Vector3.up);
            var heading = Vector3.ProjectOnPlane(target.linearVelocity, Vector3.up);
            release = delta.sqrMagnitude > 520f * 520f ||
                      heading.sqrMagnitude > 4f && Vector3.Dot(delta, heading.normalized) > 25f;
        }
        if (!release) return true;
        move = Following;
        contactTarget = null;
        ReplanAt = now;
        ramAvailableAt = now + 2f;
        return false;
    }

    private void OnCollisionEnter(Collision hit) => Touch(hit.rigidbody);

    // Contact during a move. The editor checks call it directly: Physics.Simulate sends no messages outside Play Mode.
    internal void Touch(Rigidbody other)
    {
        if (contactTarget == null || other != contactTarget) return;
        RamCount++;
        if (move == Following)
        {
            // A hunting patrol that ran into the player does not keep shoving: it drops below the player's pace.
            speed = Mathf.Clamp(Vector3.Dot(other.linearVelocity, transform.forward) - 2f, 0f, speed);
            return;
        }
        if (move != Pit && move != Ram) return; // a blocking patrol or a roadblock stays where it is
        if (striking && move == Pit) Kick(contactTarget, hard ? .14f : .09f, hard ? 1.1f : .8f, hard ? 1.15f : .85f);
        else if (striking) Kick(contactTarget, hard ? .1f : .06f, hard ? 3.2f : 2.4f, hard ? .35f : .25f);
        speed = Mathf.Clamp(Vector3.Dot(contactTarget.linearVelocity, transform.forward), 0f, speed);
        End(Time.fixedTime);
    }

    private float Ground(Vector3 road, float fallback) => Surface(road, out var hit) ? hit.point.y : fallback;

    // Nearest static surface below a ground point (cars, props and the player are skipped).
    private bool Surface(Vector3 road, out RaycastHit surface)
    {
        surface = default;
        float nearest = 3.6f;
        bool found = false;
        int count = Physics.RaycastNonAlloc(road + Vector3.up * 1.8f, Vector3.down, obstacles, nearest,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = obstacles[i];
            if (hit.collider == null || hit.distance >= nearest || hit.collider.attachedRigidbody != null) continue;
            nearest = hit.distance;
            surface = hit;
            found = true;
        }
        return found;
    }

    // Road, grass or terrain a car can stand on: ground right below, not steeper than about 45 degrees, inside the world.
    private bool Drivable(Vector3 position, Rigidbody target)
    {
        var road = position;
        road.y -= rideHeight;
        return NeonWorldBounds.Playable(road) && Surface(road, out var hit) && hit.normal.y >= .7f;
    }

    // Free pursuit over any ground (roads, grass, terrain), like a chasing driver instead of a car on rails.
    // Steers round buildings, trees and traffic, follows the ground and backs out of dead ends.
    // Returns false when it keeps getting stuck, so the controller can recycle the patrol or use the roads.
    internal bool Hunt(float dt, float now, float limitKmh, Vector3 goal, Vector3 goalVelocity, Rigidbody target)
    {
        contactTarget = target;
        Vector3 ground = RoadPosition;
        var forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up);
        forward = forward.sqrMagnitude > .01f ? forward.normalized : Vector3.forward;
        var toGoal = Vector3.ProjectOnPlane(goal - ground, Vector3.up);
        float distance = toGoal.magnitude;
        var pace = Vector3.ProjectOnPlane(goalVelocity, Vector3.up);
        float lead = Mathf.Clamp(distance / Mathf.Max(8f, speed + 4f), 0f, 1.6f);
        var aim = Vector3.ProjectOnPlane(goal + pace * lead - ground, Vector3.up);
        var desired = aim.sqrMagnitude > .25f ? aim.normalized : forward;
        if (avoidSide == 0f) avoidSide = 1f;

        if (now < reverseUntil)
        {
            // Back out of the dead end and swing the nose towards the player.
            speed = 0f;
            float back = Mathf.Min(4f * dt, Mathf.Max(0f, Probe(-forward, 4f, target) - .5f));
            var swing = Vector3.RotateTowards(forward, Quaternion.AngleAxis(90f * avoidSide, Vector3.up) * forward,
                40f * Mathf.Deg2Rad * dt, 0f);
            Place(ground - forward * back, swing, dt);
            return true;
        }

        // Look as far as the stopping distance: a 45 m cap held every hunting patrol at 105 km/h.
        float look = Mathf.Clamp(speed * speed / (2f * book.braking) + 7f, 9f, 140f);
        var direction = desired;
        float clear = Probe(desired, look, target);
        if (clear < look)
        {
            if (now < avoidUntil)
            {
                direction = avoidDirection;
                clear = Probe(direction, look, target);
            }
            else
            {
                // Try ever wider detours, the last chosen side first, and keep the freest one.
                float best = clear;
                for (int i = 1; i <= 6 && best < look; i++)
                    for (int s = 0; s < 2 && best < look; s++)
                    {
                        float sign = s == 0 ? avoidSide : -avoidSide;
                        var candidate = Quaternion.AngleAxis(20f * i * sign, Vector3.up) * desired;
                        float free = Probe(candidate, look, target);
                        if (free <= best + .5f) continue;
                        best = free;
                        direction = candidate;
                        if (free >= look) avoidSide = sign;
                    }
                clear = best;
                avoidDirection = direction;
                avoidUntil = now + .25f;
            }
        }

        float limit = limitKmh / 3.6f * (OnRoad(body.position, target) ? 1f : OffRoadFactor);
        float turn = Vector3.Angle(forward, direction);
        float goalSpeed = Mathf.Lerp(limit, Mathf.Min(limit, 9f), Mathf.InverseLerp(20f, 100f, turn));
        goalSpeed = Mathf.Min(goalSpeed, Mathf.Sqrt(2f * book.braking * Mathf.Max(0f, clear - 2.5f)));
        // Close in only as fast as the brakes can still take off, and keep a gap: stop beside a standing car, follow a
        // moving one. The patrol never shoves the player along (matching a pushed car's speed made it push harder).
        var toPlayer = distance > .01f ? toGoal / distance : forward;
        float gap = pace.magnitude < 4f ? StopMetres : FollowMetres;
        float envelope = Mathf.Sqrt(2f * .8f * book.braking * Mathf.Max(0f, distance - gap));
        goalSpeed = Mathf.Min(goalSpeed, Mathf.Max(0f, Vector3.Dot(pace, toPlayer) + envelope - (distance < gap ? 2f : 0f)));
        speed = Mathf.MoveTowards(speed, goalSpeed, dt * (speed > goalSpeed ? book.braking : book.acceleration));
        float yaw = Mathf.Min(MaxYaw, speed * 25f, LateralGrip / Mathf.Max(1f, speed) * Mathf.Rad2Deg);
        var heading = Vector3.RotateTowards(forward, direction, yaw * Mathf.Deg2Rad * dt, 0f);
        // The nose still points along the old heading while turning: only move as far as that way is free.
        float room = Vector3.Angle(heading, direction) > 5f ? Probe(heading, Mathf.Max(3f, speed * .6f), target) : clear;
        float step = Mathf.Min(speed * dt, Mathf.Max(0f, room - .6f));
        if (room < 1.5f) speed = Mathf.Min(speed, 2f);
        Place(ground + heading * step, heading, dt);

        // Stuck against something while the player is still away: back out, then try the other side.
        stuckTime = distance > StopMetres + 4f && step < dt ? stuckTime + dt : Mathf.Max(0f, stuckTime - dt);
        if (stuckTime < 1.4f) return true;
        stuckTime = 0f;
        reverseUntil = now + 1.3f;
        avoidSide = -avoidSide;
        avoidUntil = 0f;
        if (now > failureWindow)
        {
            huntFailures = 0;
            failureWindow = now + 12f;
        }
        if (++huntFailures < 3) return true;
        huntFailures = 0;
        return false;
    }

    // Free distance in a direction. A car-sized box above kerb height finds walls, trees, fences and cars; ground
    // and ramps (upward-facing hits) do not block. Ground samples stop at drops, steep slopes and the world edge.
    private float Probe(Vector3 direction, float look, Rigidbody target)
    {
        Vector3 ground = RoadPosition;
        var start = ground + direction * (size.z * .35f) + Vector3.up * .85f;
        var extents = new Vector3(size.x * .45f, .38f, .1f);
        float clear = look;
        int count = Physics.BoxCastNonAlloc(start, extents, direction, obstacles, Quaternion.LookRotation(direction), look,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = obstacles[i];
            var other = hit.collider;
            if (other == null || hit.distance >= clear || hit.distance > 0f && hit.normal.y > .55f ||
                other.attachedRigidbody == body || target != null && other.attachedRigidbody == target ||
                other.transform.IsChildOf(transform)) continue;
            clear = hit.distance;
        }
        float level = ground.y, reached = 0f;
        for (float s = 5f; s < clear; s += s < 30f ? 5f : 10f)
        {
            var point = ground + direction * s;
            point.y = level;
            if (!NeonWorldBounds.Playable(point) || !Surface(point, out var surface) || surface.normal.y < .7f ||
                Mathf.Abs(surface.point.y - level) > (s < 30f ? 1.6f : 3.2f)) return reached;
            level = surface.point.y;
            reached = s;
        }
        return clear;
    }

    // Moves the patrol to a ground point, following the surface height and tilt.
    private void Place(Vector3 road, Vector3 heading, float dt)
    {
        Vector3 from = RoadPosition, normal = Vector3.up;
        if (Surface(road, out var surface))
        {
            road.y = Mathf.MoveTowards(from.y, surface.point.y, dt * 6f);
            normal = surface.normal;
        }
        else road.y = from.y;
        var up = Vector3.Slerp(body.rotation * Vector3.up, normal, Mathf.Clamp01(dt * 8f));
        body.MovePosition(road + Vector3.up * rideHeight);
        body.MoveRotation(Quaternion.LookRotation(Vector3.ProjectOnPlane(heading, up), up));
        Roll(Vector3.Distance(from, road));
    }

    private bool OnRoad(Vector3 position, Rigidbody target)
    {
        float nearest = 2.4f;
        bool road = false;
        int count = Physics.RaycastNonAlloc(position + Vector3.up * .7f, Vector3.down, obstacles, nearest,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = obstacles[i];
            if (hit.collider == null || hit.distance >= nearest || hit.collider.attachedRigidbody == target ||
                hit.collider.attachedRigidbody == body) continue;
            nearest = hit.distance;
            road = NeonRoadFastTravel.IsRoadSurface(hit.collider);
        }
        return road;
    }

    private float Clearance(Vector3 direction, float distance, Rigidbody ignore)
    {
        var rotation = Quaternion.LookRotation(direction);
        var nose = body.position + direction * (size.z * .48f) + Vector3.up * .2f;
        var extents = new Vector3(size.x * .42f, .29f, .09f);
        int count = Physics.BoxCastNonAlloc(nose, extents, direction, obstacles, rotation, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = obstacles[i];
            // Road surfaces, grass and ramps (upward-facing hits) are driven over, not braked for.
            if (hit.collider == null || ignore != null && hit.collider.attachedRigidbody == ignore ||
                hit.collider.transform.IsChildOf(transform) || NeonRoadFastTravel.IsRoadSurface(hit.collider) ||
                hit.distance > 0f && hit.normal.y > .55f) continue;
            distance = Mathf.Min(distance, hit.distance);
        }
        return distance;
    }
}
