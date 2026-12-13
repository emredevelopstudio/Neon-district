using System.Collections.Generic;
using UnityEngine;
using NeonDistrict.LivingCity;

// A guided drive uses the same directed, height-aware GPS polyline as the map.
// Keep its route cursor even when the actor is outside the player's streaming radius.
internal sealed class NeonStoryConvoy
{
    readonly List<Vector3> points = new List<Vector3>();
    readonly List<float> distances = new List<float>();
    float speed;
    float parkingStarts = float.PositiveInfinity;
    internal float Distance { get; private set; }
    internal float Length => distances[distances.Count - 1];
    internal bool Arrived => Distance >= Length;
    internal Vector3 Position => Sample(Distance);
    internal float ParkingStart => parkingStarts;
    internal bool NearParking(float lookAhead) => Distance + lookAhead >= parkingStarts;
    internal Quaternion Heading => HeadingAt(Distance);
    internal Quaternion HeadingAt(float distance)
    {
        Vector3 tangent = Sample(Mathf.Min(Length, distance + 2)) - Sample(Mathf.Max(0, distance - 1));
        return tangent.sqrMagnitude > .001f ? Quaternion.LookRotation(tangent, Vector3.up) : Quaternion.identity;
    }
    internal static NeonStoryConvoy Plan(NeonGpsRoute gps, Vector3 bay, Vector3 departure, Vector3 entrance, Vector3 end,
        int resume, Vector3? parkingDirection = null)
    {
        if (!gps.Calculate(departure, new Vector2(entrance.x, entrance.z), NeonGpsRoute.TargetLevel.Ground) ||
            gps.WorldPoints.Count < 2) return null;
        var leg = new NeonStoryConvoy();
        leg.Add(bay);
        foreach (var point in gps.WorldPoints) leg.Add(point);
        if (parkingDirection.HasValue)
        {
            float turnAt = Mathf.Max(0, leg.Length - 12);
            Vector3 start = leg.Sample(turnAt);
            int cut = leg.distances.BinarySearch(turnAt);
            if (cut < 0) cut = ~cut;
            leg.points.RemoveRange(cut, leg.points.Count - cut);
            leg.distances.RemoveRange(cut, leg.distances.Count - cut);
            leg.Add(start);
            leg.parkingStarts = leg.Length;
            Vector3 along = parkingDirection.Value;
            float length = Vector3.Dot(end - start, along);
            Vector3 across = end - start - along * length;
            // Parallel parking row with a continuous heading at both ends of the approach.
            for (int i = 1; i < 16; ++i)
            {
                float t = i / 16f;
                leg.Add(start + along * (length * t) + across * Mathf.SmoothStep(0, 1, t));
            }
        }
        leg.Add(end);
        if (leg.points.Count < 2) return null;
        leg.Distance = Mathf.Clamp(resume, 0, leg.Length);
        return leg;
    }

    internal static NeonStoryConvoy Plan(NeonGpsRoute gps, Vector3[] exit, Vector3[] roads, Vector3[] arrival, int resume)
    {
        var leg = new NeonStoryConvoy();
        foreach (var point in exit) leg.Add(point);
        for (int i = 1; i < roads.Length; ++i)
        {
            var gate = roads[i];
            if (!gps.Calculate(roads[i - 1], new Vector2(gate.x, gate.z), NeonGpsRoute.TargetLevel.Ground) ||
                gps.WorldPoints.Count < 2) return null;
            foreach (var point in gps.WorldPoints) leg.Add(point);
        }
        leg.parkingStarts = leg.Length;
        foreach (var point in arrival) leg.Add(point);
        if (leg.points.Count < 2) return null;
        leg.Distance = Mathf.Clamp(resume, 0, leg.Length);
        return leg;
    }
    internal NeonStoryConvoy WithParking(Vector3[] parking, float start)
    {
        var branch = new NeonStoryConvoy();
        for (int i = 0; i < points.Count && distances[i] <= parkingStarts; ++i) branch.Add(points[i]);
        branch.parkingStarts = branch.Length;
        foreach (var point in parking) branch.Add(point);
        branch.Distance = Mathf.Clamp(start, 0, branch.Length);
        return branch;
    }
    void Add(Vector3 point)
    {
        float segment = points.Count == 0 ? 0 : Vector3.Distance(points[points.Count - 1], point);
        if (points.Count > 0 && segment < .04f) return;
        distances.Add(points.Count == 0 ? 0 : Length + segment);
        points.Add(point);
    }
    internal Vector3 Sample(float at)
    {
        int i = distances.BinarySearch(Mathf.Clamp(at, 0, Length));
        if (i >= 0) return points[i];
        i = ~i;
        return Vector3.Lerp(points[i - 1], points[i], Mathf.InverseLerp(distances[i - 1], distances[i], at));
    }
    internal float Advance(float dt, Vector3 player, bool blocked, float stationLimit = float.PositiveInfinity)
    {
        float gap = Vector3.Distance(player, Position);
        Vector3 ahead = Sample(Mathf.Min(Length, Distance + 10)) - Position;
        float cornerSpeed = Mathf.Lerp(15, 5, Mathf.Clamp01(Vector3.Angle(Heading * Vector3.forward, ahead) / 65));
        float pace = Mathf.Min(cornerSpeed, Mathf.Sqrt(5 * (Length - Distance))) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(30, 66, gap)));
        float remaining = Mathf.Max(0, Mathf.Min(Length, stationLimit) - Distance);
        pace = Mathf.Min(pace, Mathf.Sqrt(5 * remaining));
        if (blocked || gap >= 70 || remaining <= .005f) speed = 0;
        else speed = Mathf.MoveTowards(speed, pace, dt * (pace < speed ? 5 : 2.6f));
        Distance += Mathf.Min(remaining, speed * dt);
        if (Length - Distance < .09f && gap < 70) Distance = Length;
        return speed;
    }
}

// Presentation is the game's prepared traffic rig with its wheels, lamps, weather and engine.
internal sealed class NeonStoryMotorist
{
    readonly Transform owner;
    readonly string name, model;
    readonly Vector3 outdoorOffset;
    GameObject root, person;
    NeonCharacterRegistry.Request characterLoad;
    NeonCharacterPresence presence;
    bool standing, posed, cabinMoving;
    bool seatMeasured;
    float cabinStarted;
    float approachStarted = -1f, boardingStarted = -1f, walkingSpeed;
    Vector3 cabinFrom, cabinTo, seatPosition;
    Quaternion cabinFacing, headRest;
    CityVehiclePresentation rig;
    NeonR34DriverDoor boardingDoor;
    BoxCollider carBody;
    Transform driverSeat;
    Transform crown;
    Transform head;
    Transform upperArm, forearm, hand;
    float roofHeight;
    static readonly RaycastHit[] obstacles = new RaycastHit[12];
    static readonly Collider[] occupied = new Collider[16];
    const float ChassisHeight = .67f;
    internal bool Visible => rig != null && rig.ModelAvailable;
    internal bool Standing => person != null && standing && !cabinMoving;
    internal bool Seated => person != null && posed && !standing && !cabinMoving;
    internal Transform Car => root != null ? root.transform : null;
    internal Transform Person => person != null ? person.transform : null;
    internal NeonStoryMotorist(Transform owner, string name, string model, Vector3? outdoorOffset = null)
    {
        this.owner = owner;
        this.name = name;
        this.model = model;
        this.outdoorOffset = outdoorOffset ?? new Vector3(-1.55f, -ChassisHeight, .45f);
    }
    internal void Show(Vector3 position, Quaternion rotation, bool outside, float speed, bool braking, bool animateCabin = false)
    {
        if (root == null)
        {
            root = new GameObject(name + " · " + model);
            characterLoad = NeonCharacterRegistry.LoadAsync(name);
            root.transform.SetParent(owner, true);
            root.transform.SetPositionAndRotation(position + Vector3.up * ChassisHeight, rotation);
            var definition = CityTrafficVehicleCatalog.Get(model);
            if (definition == null) return;
            roofHeight = definition.Size.y - ChassisHeight;
            rig = CityVehiclePresentation.Create(root.transform, model, definition.Size.z, definition.Size.x);
            driverSeat = rig.transform.Find("Civilian model " + model + "/DriverSeat");
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false;
            carBody = root.AddComponent<BoxCollider>();
            carBody.size = new Vector3(definition.Size.x * .9f, definition.Size.y * .82f, definition.Size.z * .94f);
            carBody.center = Vector3.up * .06f;
        }
        float steering = Vector3.SignedAngle(root.transform.forward, rotation * Vector3.forward, Vector3.up);
        root.transform.SetPositionAndRotation(position + Vector3.up * ChassisHeight, rotation);
        rig?.Apply(speed, Mathf.Clamp(steering * 5, -28, 28), braking, 0, false, speed > 1 ? .35f : 0);
        if (person == null && characterLoad != null && characterLoad.Ready)
        {
            presence = NeonCharacterPresence.Create(characterLoad.Model, root.transform);
            characterLoad = null;
            if (presence != null)
            {
                person = presence.gameObject;
                crown = presence.Bone("CabinCrown");
                head = presence.Head;
                if (head != null) headRest = Quaternion.Inverse(person.transform.rotation) * head.rotation;
                if (name == "Niko")
                {
                    upperArm = presence.Bone("upperarm_r") ?? presence.Bone("RightArm");
                    forearm = presence.Bone("lowerarm_r") ?? presence.Bone("RightForeArm");
                    hand = presence.Bone("hand_r") ?? presence.Bone("RightHand");
                }
            }
            else Debug.LogError("Figurenmodell fehlt: " + name);
        }
        if (person == null) return;
        if (!posed || standing != outside)
        {
            var pose = person.transform;
            cabinFrom = pose.localPosition;
            cabinFacing = pose.localRotation;
            cabinTo = outside ? outdoorOffset : SeatPosition();
            cabinMoving = animateCabin && posed && !cabinMoving && presence.HasSeat;
            cabinStarted = Time.time;
            standing = outside;
            posed = true;
            SetCabinPose(cabinMoving ? 0f : 1f);
        }
        else if (cabinMoving) SetCabinPose(Mathf.Clamp01((Time.time - cabinStarted) / .85f));
    }

    Vector3 SeatPosition()
    {
        if (seatMeasured) return seatPosition;
        seatPosition = driverSeat != null ? root.transform.InverseTransformPoint(driverSeat.position) : new Vector3(-.33f, -.53f, .13f);
        if (crown != null || head != null)
        {
            var previousPosition = person.transform.localPosition;
            var previousRotation = person.transform.localRotation;
            person.transform.localPosition = seatPosition;
            person.transform.localRotation = Quaternion.identity;
            presence.Seat(.5f);
            // Fit the seated character under the roof of this vehicle.
            Vector3 top = crown != null ? crown.position : head.position + Vector3.up * (presence.Height / 10f);
            float excess = root.transform.InverseTransformPoint(top).y - (roofHeight - .075f);
            seatPosition.y -= Mathf.Max(0, excess);
            person.transform.SetLocalPositionAndRotation(previousPosition, previousRotation);
        }
        seatMeasured = true;
        return seatPosition;
    }

    // The prologue holds both cars while the actor reaches the real driver's
    // side. Keep this separate from the quick cabin cuts in existing convoys.
    internal bool BoardDriverSeat()
    {
        if (Seated) return true;
        if (person == null || root == null) return false;
        if (boardingStarted < 0f)
        {
            if (approachStarted < 0f) approachStarted = Time.time;
            var seat = driverSeat != null ? root.transform.InverseTransformPoint(driverSeat.position) : new Vector3(-.33f, 0, .13f);
            float side = Mathf.Sign(seat.x);
            float doorWidth = carBody.size.x / 1.8f;
            var besideDoor = root.transform.TransformPoint(new Vector3(side * (doorWidth + .51f), -ChassisHeight, seat.z - .44f));
            if (!WalkTo(besideDoor, ease: true) && Time.time - approachStarted < 4.2f) return false;
            presence.Stand();
            cabinFrom = person.transform.localPosition;
            cabinFacing = person.transform.localRotation;
            cabinTo = SeatPosition();
            // Seat measurement samples the clip. Restore its standing end
            // before the animated entry begins on the following frame.
            presence.Seat(0f);
            if (model == CityTrafficVehicleCatalog.NikoSkyline) boardingDoor = NeonR34DriverDoor.Open(root.transform);
            boardingStarted = Time.time;
            cabinMoving = true;
            standing = false;
            return false;
        }

        float t = Mathf.Clamp01((Time.time - boardingStarted) / 1.7f);
        float stepIn = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.23f, .79f, t));
        float turn = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.27f, .74f, t));
        person.transform.SetLocalPositionAndRotation(Vector3.Lerp(cabinFrom, cabinTo, stepIn),
            Quaternion.Slerp(cabinFacing, Quaternion.identity, turn));
        presence.Seat(.5f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.18f, .84f, t)));
        float opening = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.05f, .29f, t));
        float closing = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.78f, 1f, t));
        boardingDoor?.SetOpening(opening * (1 - closing));
        if (t < 1f) return false;
        boardingDoor?.Dispose();
        boardingDoor = null;
        cabinMoving = false;
        return true;
    }

    void SetCabinPose(float progress)
    {
        float blend = Mathf.SmoothStep(0, 1, progress);
        var outsideFacing = Quaternion.Euler(0, -65, 0);
        var destination = standing ? outsideFacing : Quaternion.identity;
        person.transform.localPosition = Vector3.Lerp(cabinFrom, cabinTo, blend);
        person.transform.localRotation = Quaternion.Slerp(cabinFacing, destination, blend);
        if (progress < 1)
        {
            presence.Seat((standing ? 1 - blend : blend) * .5f);
            return;
        }
        cabinMoving = false;
        if (!standing) presence.Seat(.5f);
        else
        {
            var personTransform = presence.transform;
            personTransform.rotation = Quaternion.Euler(0f, personTransform.eulerAngles.y, 0f);
            presence.Stand();
            presence.Ground(root.transform);
        }
    }
    internal bool Blocked(Vector3 position, Quaternion heading, float lookAhead, Transform paceCar = null)
    {
        var nose = position + Vector3.up * .8f + heading * Vector3.forward * 2.25f;
        int count = Physics.SphereCastNonAlloc(nose, .48f, heading * Vector3.forward, obstacles, lookAhead,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == obstacles.Length) return true;
        for (int i = 0; i < count; i++)
        {
            var hit = obstacles[i];
            if (hit.normal.y >= .65f || root != null && hit.transform.IsChildOf(root.transform) ||
                paceCar != null && hit.transform.IsChildOf(paceCar)) continue;
            return true;
        }
        return false;
    }

    internal bool Blocked(NeonStoryConvoy path, float lookAhead, Transform paceCar = null)
    {
        if (!path.NearParking(lookAhead) || carBody == null)
            return Blocked(path.Position, path.Heading, lookAhead, paceCar);
        // On the private turn-in the nose swings away from the through lane. Check
        // the rotating chassis at its real future poses, including the corners and tail.
        const float spacing = .5f;
        float end = Mathf.Min(path.Distance + lookAhead, path.Length);
        Vector3 extent = carBody.size * .5f + new Vector3(.13f, 0f, spacing * .5f + .06f);
        for (float at = path.Distance; ; at = Mathf.Min(end, at + spacing))
        {
            Quaternion pose = path.HeadingAt(at);
            if (ParkingContact(path.Sample(at), pose, extent)) return true;
            if (at >= end) return false;
        }
    }

    bool ParkingContact(Vector3 surface, Quaternion pose, Vector3 extent)
    {
        Vector3 origin = surface + Vector3.up * ChassisHeight;
        Vector3 center = origin + pose * carBody.center;
        int count = Physics.OverlapBoxNonAlloc(center, extent, occupied, pose,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == occupied.Length) return true;
        // The Yaris's imported body intersects its road by 5 cm at its normal ride height.
        // Only its low, static support contact may be cleared. Dynamic actors always stop it.
        const float roadAllowance = .075f;
        float lowContact = roadAllowance - (center.y - extent.y - surface.y);
        bool checkUpperBody = false;
        for (int i = 0; i < count; ++i)
        {
            var hit = occupied[i];
            if (hit.transform.IsChildOf(root.transform)) continue;
            if (hit.attachedRigidbody != null || lowContact <= 0) return true;
            // At the club two coplanar asphalt meshes meet. PhysX can separate an
            // embedded bumper across the triangle's edge instead of up through the face.
            // A completely flat shape beneath road level cannot have an exposed wall.
            Bounds bounds = hit.bounds;
            if (bounds.size.y < .025f && bounds.max.y <= surface.y + .025f) continue;
            if (Physics.ComputePenetration(carBody, origin, pose, hit, hit.transform.position, hit.transform.rotation,
                out var separation, out float depth) && (separation.y < .8f || depth > lowContact)) return true;
            checkUpperBody = true;
        }
        if (!checkUpperBody) return false;
        // Even when one mesh contains both asphalt and a wall, its upper faces still block.
        float lift = Mathf.Min(lowContact * .5f, extent.y - .01f);
        extent.y -= lift;
        count = Physics.OverlapBoxNonAlloc(center + Vector3.up * lift, extent, occupied, pose,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == occupied.Length) return true;
        for (int i = 0; i < count; ++i)
            if (!occupied[i].transform.IsChildOf(root.transform)) return true;
        return false;
    }
    internal bool WalkTo(Vector3 destination, bool ease = false)
    {
        if (!Standing) return false;
        var feet = person.transform;
        Vector3 direction = destination - feet.position;
        direction.y = 0;
        float distance = direction.magnitude;
        if (distance < .07f) { walkingSpeed = 0f; if (ease) presence.Stand(); return true; }
        float speed = 1.65f;
        if (ease)
        {
            walkingSpeed = Mathf.MoveTowards(walkingSpeed, Mathf.Min(speed, Mathf.Sqrt(6f * distance)), 4.6f * Time.deltaTime);
            speed = walkingSpeed;
        }
        var stride = Mathf.Min(distance, speed * Time.deltaTime);
        direction /= distance;
        if (stride <= 0) return false;
        int count = Physics.SphereCastNonAlloc(feet.position + Vector3.up * .8f, .21f, direction,
            obstacles, stride + .15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (obstacles[i].normal.y < .6f && !obstacles[i].transform.IsChildOf(root.transform))
            {
                walkingSpeed = 0f;
                StandFacing(direction);
                return false;
            }
        Vector3 next = feet.position + direction * stride;
        // Sample static footing only. Parked and passing cars cannot become ground.
        count = Physics.RaycastNonAlloc(next + Vector3.up * .55f, Vector3.down, obstacles, 1.4f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float highest = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
            if (obstacles[i].normal.y > .72f && obstacles[i].collider.attachedRigidbody == null)
                highest = Mathf.Max(highest, obstacles[i].point.y);
        if (float.IsNegativeInfinity(highest)) { walkingSpeed = 0f; if (ease) presence.Stand(); return false; }
        presence.Walk(ease ? Mathf.Clamp(speed / 1.32f, .25f, 1.25f) : 1.25f);
        next.y = Mathf.MoveTowards(next.y, highest, 1.4f * Time.deltaTime);
        feet.SetPositionAndRotation(next, Quaternion.RotateTowards(feet.rotation, Quaternion.LookRotation(direction), (ease ? 165f : 290f) * Time.deltaTime));
        return false;
    }
    internal void StandFacing(Vector3 direction)
    {
        if (!Standing || direction.sqrMagnitude < .001f) return;
        person.transform.rotation = Quaternion.RotateTowards(person.transform.rotation,
            Quaternion.LookRotation(direction), 105 * Time.deltaTime);
        presence.Stand();
    }

    internal void Attend(Vector3 visitor)
    {
        if (!Standing) return;
        Vector3 direction = Vector3.ProjectOnPlane(visitor - person.transform.position, Vector3.up);
        if (direction.sqrMagnitude > .35f && direction.sqrMagnitude < 30)
        {
            StandFacing(direction);
            LookAtSpeaker(visitor + Vector3.up, .7f);
        }
    }
    internal void GlanceAtDeck(float weight)
    {
        if (Seated && head != null)
            head.rotation = person.transform.rotation * Quaternion.Euler(19f * weight, 22f * weight, 0f) * headRest;
    }

    internal void LookAtSpeaker(Vector3 target, float weight)
    {
        if (!Standing || head == null || weight <= 0) return;
        Vector3 offset = target - head.position;
        Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
        if (flat.sqrMagnitude < .2f || flat.sqrMagnitude > 24) return;
        float yaw = Vector3.SignedAngle(person.transform.forward, flat, Vector3.up);
        if (Mathf.Abs(yaw) > 70) return;
        float pitch = Mathf.Clamp(Mathf.Atan2(offset.y, flat.magnitude) * Mathf.Rad2Deg, -12, 12);
        head.rotation = Quaternion.AngleAxis(Mathf.Clamp(yaw, -19, 19) * weight, Vector3.up) *
            Quaternion.AngleAxis(-pitch * weight, person.transform.right) * person.transform.rotation * headRest;
    }
    // Applied after the authored idle clip. Bend the existing two arm segments
    // towards the moving handle without changing either bone's length.
    internal void Reach(Vector3 target, float weight)
    {
        if (!Standing || upperArm == null || forearm == null || hand == null || weight <= 0) return;
        Vector3 direction = target - upperArm.position;
        if (direction.sqrMagnitude < .001f) return;
        float a = Vector3.Distance(upperArm.position, forearm.position);
        float b = Vector3.Distance(forearm.position, hand.position);
        float distance = Mathf.Clamp(direction.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
        direction.Normalize();
        float towards = (a * a - b * b + distance * distance) / (2 * distance);
        var bend = Vector3.ProjectOnPlane(forearm.position - upperArm.position, direction);
        if (bend.sqrMagnitude < .0001f) bend = Vector3.ProjectOnPlane(Vector3.down, direction);
        Vector3 elbow = upperArm.position + direction * towards + bend.normalized * Mathf.Sqrt(Mathf.Max(0, a * a - towards * towards));
        var shoulderTurn = Quaternion.FromToRotation(forearm.position - upperArm.position, elbow - upperArm.position);
        upperArm.rotation = Quaternion.Slerp(Quaternion.identity, shoulderTurn, weight) * upperArm.rotation;
        var elbowTurn = Quaternion.FromToRotation(hand.position - forearm.position, target - forearm.position);
        forearm.rotation = Quaternion.Slerp(Quaternion.identity, elbowTurn, weight) * forearm.rotation;
    }
    internal void Honk() => rig?.Honk();
    internal void Clear()
    {
        boardingDoor?.Dispose(); boardingDoor = null;
        if (root != null) { root.SetActive(false); Object.Destroy(root); }
        root = person = null; rig = null; carBody = null; driverSeat = crown = null; characterLoad = null; presence = null;
        upperArm = forearm = hand = head = null;
        standing = posed = cabinMoving = seatMeasured = false;
        approachStarted = boardingStarted = -1f;
        walkingSpeed = 0f;
    }
}
