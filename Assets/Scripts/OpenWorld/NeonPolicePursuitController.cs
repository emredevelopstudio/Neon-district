using System.Collections.Generic;
using UnityEngine;

internal sealed class NeonPolicePursuitController
{
    internal enum Status { None, Pursued, InRadius, Searching, Arrest }
    internal const float ExitConfirmationSeconds = .35f;

    private readonly Transform player;
    private readonly Rigidbody playerBody;
    private readonly PrototypeCarController playerCar;
    private readonly NeonPolicePursuitData.Book book;
    private readonly List<NeonPolicePatrol> units = new(6);
    private readonly List<Vector3> route = new(128);
    private readonly RaycastHit[] sightHits = new RaycastHit[32];
    private readonly List<Vector2> patrols = new(3);
    private NeonPoliceRoads roads;
    private Vector3 lastKnown;
    private float nextSpawn, lastContact, outsideSeconds, huntSince, roadblockReadyAt;
    private NeonPoliceRoads.Spawn[] ahead;
    private float[] aheadScores;
    // Heat 3: a roadblock 300-420 m straight ahead of a player above 50 km/h, at most one every 40 s; a fourth
    // patrol joins after 40 s of pursuit.
    private const float RoadblockMin = 300f, RoadblockMax = 420f, RoadblockKmh = 50f, RoadblockPause = 40f, ReinforceSeconds = 40f;
    private bool foundPlayer, dispatched;
    internal Status State { get; private set; }
    internal int Count { get; private set; }
    internal float ArrestProgress { get; private set; }
    internal bool Detained => ArrestProgress >= 1f;
    internal bool HasContact { get; private set; }
    internal bool CooldownBlocked => outsideSeconds < ExitConfirmationSeconds;
    internal Vector3? SearchCenter => dispatched ? lastKnown : null;
    internal int ZoneCount => patrols.Count + (dispatched && !HasContact ? 1 : 0);
    internal float Radius => book.searchRadiusMetres;
    internal Vector2 PatrolAt(int index) => patrols[index];
    internal Vector2 ZoneAt(int index) => index < patrols.Count ? patrols[index] : Flat(lastKnown);

    internal bool WithinRadius(Vector3 position)
    {
        var point = Flat(position);
        float radiusSquared = Radius * Radius;
        for (int i = 0; i < ZoneCount; i++)
            if ((ZoneAt(i) - point).sqrMagnitude <= radiusSquared) return true;
        return false;
    }

    private static Vector2 Flat(Vector3 position) => new Vector2(position.x, position.z);

    internal NeonPolicePursuitController(Transform player, NeonPolicePursuitData.Book book)
    {
        this.player = player;
        this.book = book;
        playerBody = player.GetComponent<Rigidbody>();
        playerCar = player.GetComponent<PrototypeCarController>();
    }

    internal void Tick(int heat, Vector3 position, float speed, float dt, float now, bool canRespond, Vector3? savedCenter = null)
    {
        bool seen = false, pitTaken = false, blockTaken = false;
        int blockers = 0;
        bool mobile = canRespond && heat >= 2 && playerBody != null && speed >= book.ram.minimumKmh &&
                      !ProtectedArea(position);
        Count = 0;
        ArrestProgress = 0;
        patrols.Clear();
        for (int i = units.Count - 1; i >= 0; i--)
        {
            var unit = units[i];
            if (unit == null || unit.Retiring && CanRemove(unit))
            {
                Remove(i);
                continue;
            }
            if (unit.Retiring) { unit.Drive(dt, book.retireKmh, false); continue; }
            Count++;
            patrols.Add(Flat(unit.RoadPosition));
            Vector3 target = position + Vector3.up * .45f;
            float distance = Vector3.Distance(unit.Eye, target);
            bool contact = distance <= book.ForHeat(unit.Tier).sightMetres && ClearSight(unit.Eye, target, unit.transform, player);
            unit.SeesPlayer = contact;
            seen |= contact;
            unit.ArrestTime = AdvanceArrest(book, unit.ArrestTime, dt, distance, speed, contact);
            ArrestProgress = Mathf.Max(ArrestProgress, Mathf.Clamp01(unit.ArrestTime / book.arrestSeconds));
            pitTaken |= unit.Move is NeonPolicePatrol.Pit or NeonPolicePatrol.Ram;
            if (unit.Move == NeonPolicePatrol.Roadblock) blockers++;
            blockTaken |= unit.Move == NeonPolicePatrol.Block;
        }
        if (seen)
        {
            lastKnown = position;
            lastContact = now;
            foundPlayer = true;
        }
        HasContact = seen;
        var tier = book.ForHeat(heat);
        if (heat == 0) { State = Status.None; outsideSeconds = 0f; return; }
        if (!dispatched && (savedCenter.HasValue || tier != null && canRespond))
        {
            dispatched = true;
            lastContact = now;
            huntSince = now;
            lastKnown = savedCenter ?? position;
        }
        bool inRadius = WithinRadius(position);
        if (tier != null && dispatched && canRespond && (inRadius || seen) && (!foundPlayer || seen) &&
            Count - blockers < tier.units + (tier.heat >= 3 && now - huntSince > ReinforceSeconds ? 1 : 0) &&
            units.Count < book.ForHeat(3).units * 2 && now >= nextSpawn)
        {
            nextSpawn = now + book.spawnRetrySeconds;
            if (Spawn(position, tier, now))
            {
                Count++;
                patrols.Add(Flat(units[units.Count - 1].RoadPosition));
                inRadius = WithinRadius(position);
            }
        }
        if (tier != null && tier.heat >= 3 && seen && canRespond && speed >= RoadblockKmh && blockers == 0 && now >= roadblockReadyAt &&
            playerBody != null && !ProtectedArea(position))
            TryRoadblock(position, now, tier);

        // The map and cooldown use the same patrol and last-known circles.
        // Require consecutive outside samples after spawning or restoring the scene.
        outsideSeconds = dispatched && !seen && !inRadius
            ? Mathf.Min(ExitConfirmationSeconds, outsideSeconds + dt)
            : 0f;

        bool searching = dispatched && now - lastContact < book.searchSeconds;
        Vector3 routeGoal = lastKnown;
        if (mobile && seen) routeGoal += Vector3.ProjectOnPlane(playerBody.linearVelocity, Vector3.up) * book.routeRefreshSeconds;
        foreach (var unit in units)
        {
            if (unit.Retiring) continue;
            float limit = SpeedLimit(book, Mathf.Max(unit.Tier, heat), playerCar != null ? playerCar.EffectiveElectronicSpeedLimitKmh : 0f);
            // A roadblock stands until the player has passed it; then its patrols hunt like the others.
            if (unit.HoldBlock(now, playerBody)) continue;
            // Close range: a patrol beside the rear quarter tries a PIT, one level with the player rams the side,
            // one ahead cuts in and brakes.
            if (unit.Chase(dt, now, limit, playerBody, Mathf.Max(unit.Tier, heat), mobile, ref pitTaken, ref blockTaken))
                continue;
            // Within range the patrol hunts the player directly over any ground instead of following the lane graph,
            // whose one-way lanes sent it on long detours away from the player. Off the road there is no lane to follow.
            // Without sight it drives to the last known position and waits there (it used to stop where it was).
            if (dispatched && unit.ArrestTime <= 0f && now >= unit.HuntPausedUntil)
            {
                Vector3 goal = seen ? position : lastKnown;
                var gap = goal - unit.RoadPosition;
                gap.y = 0f;
                if (gap.sqrMagnitude < NeonPolicePatrol.HuntMetres * NeonPolicePatrol.HuntMetres || !unit.HasPath)
                {
                    if (unit.Hunt(dt, now, limit, goal, seen && playerBody != null ? playerBody.linearVelocity : Vector3.zero, playerBody))
                        continue;
                    // Stuck again and again: out of view it is recycled (a fresh patrol spawns on a road), in view it
                    // tries the road network for a moment.
                    if (CanRemove(unit)) { unit.Retire(); continue; }
                    unit.HuntPausedUntil = now + 4f;
                    unit.ReplanAt = now;
                }
            }
            if ((seen || searching) && now >= unit.ReplanAt &&
                (!unit.HasPath || (unit.RouteTarget - routeGoal).sqrMagnitude >= 36f))
            {
                unit.ReplanAt = now + book.routeRefreshSeconds;
                if (roads.Route(unit.RoadPosition, routeGoal, route) || routeGoal != lastKnown && roads.Route(unit.RoadPosition, lastKnown, route))
                {
                    unit.SetPath(route);
                    unit.RouteTarget = routeGoal;
                }
            }
            unit.Drive(dt, limit, !seen && !searching || unit.ArrestTime > 0f);
        }
        State = ArrestProgress > 0f ? Status.Arrest : seen ? Status.Pursued : !dispatched ? Status.None :
            inRadius ? Status.InRadius : Status.Searching;
    }

    internal static float AdvanceArrest(NeonPolicePursuitData.Book book, float progress, float dt, float distance, float speed, bool contact) =>
        contact && distance < book.arrestMetres && speed < book.arrestMaxKmh ? Mathf.Min(book.arrestSeconds, progress + dt) : 0f;

    internal static float SpeedLimit(NeonPolicePursuitData.Book book, int heat, float playerLimitKmh)
    {
        float tierLimit = book.ForHeat(heat).speedKmh;
        return float.IsFinite(playerLimitKmh) && playerLimitKmh > 0f ?
            Mathf.Min(tierLimit, playerLimitKmh * book.ram.playerSpeedFactor) : tierLimit;
    }

    internal bool ClearSight(Vector3 from, Vector3 to, Transform source, Transform target)
    {
        Vector3 delta = to - from;
        float distance = delta.magnitude;
        if (distance < .01f) return true;
        int count = Physics.RaycastNonAlloc(from, delta / distance, sightHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == sightHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var hit = sightHits[i].collider;
            if (hit == null || source != null && hit.transform.IsChildOf(source) || target != null && hit.transform.IsChildOf(target)) continue;
            return false;
        }
        return true;
    }

    private bool Spawn(Vector3 position, NeonPolicePursuitData.Tier tier, float now)
    {
        roads ??= new NeonPoliceRoads(NeonEuropeanRoadNetwork.Shared);
        return roads.TrySpawn(position, player.forward, book.spawnMinMetres, book.spawnMaxMetres, pose =>
        {
            if (ProtectedArea(pose.Point) || !Physics.Raycast(pose.Point + Vector3.up * 1.6f, Vector3.down, out var surface, 2.3f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !NeonRoadFastTravel.IsRoadSurface(surface.collider)) return false;
            var size = tier.Model.Size;
            if (Physics.CheckBox(pose.Point + Vector3.up * .9f, new Vector3(size.x * .53f, .64f, size.z * .62f),
                    Quaternion.LookRotation(pose.Direction), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            // No lane route (player off the road, on a hill, ...) is fine: the patrol hunts over open ground.
            if (!roads.Route(pose.Point + Vector3.up * NeonPolicePatrol.RideHeight(tier.Model), lastKnown, route)) route.Clear();
            var unit = NeonPolicePatrol.Create(player.parent, pose, book, tier);
            unit.ReplanAt = now + book.routeRefreshSeconds;
            unit.RouteTarget = lastKnown;
            unit.SetPath(route);
            units.Add(unit);
            return true;
        });
    }

    internal static bool ProtectedArea(Vector3 position) => NeonDriftZoneController.Contains(position) ||
        NeonUsedCarMarket.Lot?.Contains(position) == true || NeonSuzukaSite.Contains(position);

    internal void ShowSignals(bool visible)
    {
        foreach (var unit in units)
            if (unit != null && !unit.Retiring) unit.Signal(visible);
    }

    internal void Retire()
    {
        foreach (var unit in units)
        {
            if (unit == null || unit.Retiring) continue;
            unit.Retire();
            float distance = (unit.RoadPosition - player.position).sqrMagnitude;
            roads.TrySpawn(unit.RoadPosition, -unit.transform.forward, book.spawnMinMetres, book.spawnMaxMetres, pose =>
            {
                if ((pose.Point - player.position).sqrMagnitude <= distance || ProtectedArea(pose.Point) ||
                    !roads.Route(unit.RoadPosition, pose.Point, route)) return false;
                unit.SetPath(route);
                return true;
            });
        }
        ClearStatus();
    }

    private bool CanRemove(NeonPolicePatrol unit)
    {
        if ((unit.RoadPosition - player.position).sqrMagnitude >= book.retireMetres * book.retireMetres) return true;
        var view = Camera.main;
        if (view == null) return true;
        var screen = view.WorldToViewportPoint(unit.Eye);
        return screen.z < -3f || screen.x is < -.12f or > 1.12f || screen.y is < -.12f or > 1.12f ||
            !ClearSight(view.transform.position, unit.Eye, player, unit.transform);
    }

    internal void Interrupt()
    {
        for (int i = units.Count - 1; i >= 0; i--) Remove(i);
        ClearStatus();
    }

    private void Remove(int index)
    {
        var unit = units[index];
        units.RemoveAt(index);
        if (unit == null) return;
        unit.gameObject.SetActive(false);
        if (Application.isPlaying) Object.Destroy(unit.gameObject);
        else Object.DestroyImmediate(unit.gameObject);
    }

    private void ClearStatus()
    {
        foundPlayer = dispatched = false;
        HasContact = false;
        patrols.Clear();
        Count = 0;
        ArrestProgress = nextSpawn = outsideSeconds = 0f;
        State = Status.None;
    }

    // Two patrols across the road straight ahead: one on the player's lane, one on the lane beside it.
    private void TryRoadblock(Vector3 position, float now, NeonPolicePursuitData.Tier tier)
    {
        roadblockReadyAt = now + 2f;
        var heading = Vector3.ProjectOnPlane(playerBody.linearVelocity, Vector3.up);
        if (heading.sqrMagnitude < 100f || units.Count + 2 > book.ForHeat(3).units * 2) return;
        roads ??= new NeonPoliceRoads(NeonEuropeanRoadNetwork.Shared);
        ahead ??= new NeonPoliceRoads.Spawn[6];
        aheadScores ??= new float[6];
        int count = roads.Ahead(position, heading, RoadblockMin, RoadblockMax, ahead, aheadScores);
        float spacing = tier.Model.Size.z * 1.02f;
        for (int i = 0; i < count; i++)
        {
            var pose = ahead[i];
            var across = Vector3.Cross(Vector3.up, pose.Direction);
            if (ProtectedArea(pose.Point) || !Parkable(pose.Point, across, tier)) continue;
            // Right-hand traffic: the oncoming lane lies to the left of the player's lane.
            var second = pose.Point - across * spacing;
            if (!Parkable(second, across, tier))
            {
                second = pose.Point + across * spacing;
                if (!Parkable(second, across, tier)) continue;
            }
            Barricade(pose, pose.Point, across, tier, now);
            Barricade(pose, second, -across, tier, now);
            roadblockReadyAt = now + RoadblockPause;
            return;
        }
    }

    private static bool Parkable(Vector3 point, Vector3 facing, NeonPolicePursuitData.Tier tier)
    {
        if (!Physics.Raycast(point + Vector3.up * 1.6f, Vector3.down, out var surface, 2.3f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || !NeonRoadFastTravel.IsRoadSurface(surface.collider)) return false;
        var size = tier.Model.Size;
        return !Physics.CheckBox(surface.point + Vector3.up * .9f, new Vector3(size.x * .53f, .64f, size.z * .53f),
            Quaternion.LookRotation(facing), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private void Barricade(NeonPoliceRoads.Spawn pose, Vector3 point, Vector3 facing, NeonPolicePursuitData.Tier tier, float now)
    {
        var unit = NeonPolicePatrol.Create(player.parent, new NeonPoliceRoads.Spawn(pose.Lane, point, facing), book, tier);
        unit.Barricade(now);
        route.Clear();
        unit.SetPath(route);
        units.Add(unit);
    }
}
