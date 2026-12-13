using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Pose = NeonCharacterMotion.Pose;

[DisallowMultipleComponent]
internal sealed class NeonCharacterPresence : MonoBehaviour
{
    private sealed class Limb
    {
        internal Transform Joint, End;
        internal Quaternion Rest;
        internal void Aim(Vector3 direction, float weight = 1)
        {
            if (Joint == null || End == null || direction.sqrMagnitude < .001f) return;
            var turn = Quaternion.FromToRotation(End.position - Joint.position, direction);
            Joint.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * Joint.rotation;
        }
        internal void Reset() { if (Joint != null) Joint.localRotation = Rest; }
    }

    private static readonly RaycastHit[] groundHits = new RaycastHit[24];
    private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Renderer> eyeMeshes = new List<Renderer>();
    private readonly Limb[] arms = new Limb[4], legs = new Limb[4];
    private NeonCharacterMotion motion;
    private Transform visual, head, chest;
    private Quaternion headRest, chestRest, authoredHeading;
    private Pose pose;
    private bool procedural, followVisitor, isPlayer, fullBody;
    private float phase, headYaw, headPitch, playerPitch, playerYaw, playerFacing, moveCycle;
    private float playerTurnVelocity, strideRate;
    private Vector3 visualOffset;
    internal float Height { get; private set; }
    internal bool HasIdle => motion.Has(Pose.Idle);
    internal bool HasWalk => motion.Has(Pose.Walk);
    internal bool HasSeat => motion.Has(Pose.Seat);
    internal Transform Head => head;
    internal Transform ModelRoot => visual;

    internal static NeonCharacterPresence Create(NeonCharacterRegistry.Model source, Transform parent)
    {
        if (source.Asset == null) return null;
        var actor = new GameObject(source.Entry.name);
        actor.transform.SetParent(parent, false);
        var presence = actor.AddComponent<NeonCharacterPresence>();
        if (presence.Initialize(source)) return presence;
        Remove(actor);
        return source.Override ? Create(NeonCharacterRegistry.LoadFallback(source.Entry), parent) : null;
    }

    private bool Initialize(NeonCharacterRegistry.Model source)
    {
        var model = Instantiate(source.Asset, transform, false);
        model.name = "Humanoid model";
        visual = model.transform;
        foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        if (source.Override) visual.localRotation = Quaternion.Euler(0, source.Entry.importYaw, 0) * visual.localRotation;
        foreach (var node in model.GetComponentsInChildren<Transform>(true))
        {
            string name = node.name;
            int ns = name.LastIndexOf(':');
            if (ns >= 0) name = name.Substring(ns + 1);
            bones.TryAdd(name, node);
        }
        var animator = model.GetComponentInChildren<Animator>(true);
        head = HumanBone(animator, HumanBodyBones.Head, "head", "Head", "CC_Base_Head");
        chest = HumanBone(animator, HumanBodyBones.UpperChest, "spine_03", "spine03", "Spine2", "chest", "upper_chest");
        FindLimbs(animator);
        TuneRenderers(source, model);
        motion = new NeonCharacterMotion(model, source);
        Stand();
        motion.Sample();
        if (procedural) ApplyRelaxedArms();
        if (!Measure(model, out var bounds) || !float.IsFinite(bounds.size.sqrMagnitude) || bounds.size.y < .05f) return false;
        float scale = source.Entry.height / bounds.size.y;
        visual.localScale *= scale;
        visual.localPosition = visual.localPosition * scale - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        visualOffset = visual.localPosition;
        Height = source.Entry.height;
        if (head != null) headRest = Quaternion.Inverse(transform.rotation) * head.rotation;
        if (chest != null) chestRest = chest.localRotation;
        phase = (source.Entry.id[0] * .31f + source.Entry.id.Length * .48f) % (Mathf.PI * 2f);
        return true;
    }

    private bool Measure(GameObject model, out Bounds bounds)
    {
        bounds = default;
        bool valid = false;
        var temp = new Mesh();
        try
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                Bounds local;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    // Compensate for the current hierarchy scale in the bake.
                    // The renderer-to-actor matrix below applies it once.
                    skin.BakeMesh(temp, true);
                    if (temp.vertexCount == 0) continue;
                    local = temp.bounds;
                }
                else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh != null)
                    local = mesh.sharedMesh.bounds;
                else continue;
                var matrix = transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var extents = local.extents;
                    var point = matrix.MultiplyPoint3x4(local.center + new Vector3((i & 1) == 0 ? -extents.x : extents.x,
                        (i & 2) == 0 ? -extents.y : extents.y, (i & 4) == 0 ? -extents.z : extents.z));
                    if (!valid) { bounds = new Bounds(point, Vector3.zero); valid = true; }
                    else bounds.Encapsulate(point);
                }
            }
        }
        finally { Remove(temp); }
        return valid;
    }

    internal bool TryMeasureVisible(out Bounds bounds) => Measure(visual.gameObject, out bounds);

    private void TuneRenderers(NeonCharacterRegistry.Model source, GameObject model)
    {
        var properties = new MaterialPropertyBlock();
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            string node = renderer.name.ToLowerInvariant();
            if (!source.Override && (node.Contains("held accessory") || node == "phone"))
            { renderer.enabled = false; continue; }
            if (renderer.enabled && (node.Contains("anatomical body") || node.Contains("eyebrow") || node.Contains("eyelash") ||
                node.Contains("hair") || node.Contains("pony") || node.Contains("muetze") || node.Contains("teeth") ||
                node.Contains("face") || node.Contains("head") || node == "low-poly" || node == "short01")) eyeMeshes.Add(renderer);
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null) continue;
                string name = material.name.ToLowerInvariant();
                if (name.Contains("eye") || name.Contains("teeth") || name.Contains("metal") || name.Contains("accessory")) continue;
                bool skinSurface = name.Contains("skin") || name.Contains("body.body") || name.Contains("face");
                renderer.GetPropertyBlock(properties, i);
                Matte(material, properties, skinSurface ? .37f : .22f);
                if (!source.Override && source.Entry.tints != null)
                    foreach (var tint in source.Entry.tints)
                        if (name.Contains(tint.part.ToLowerInvariant()) && ColorUtility.TryParseHtmlString(tint.color, out var color))
                        {
                            string key = material.HasProperty("baseColorFactor") ? "baseColorFactor" : "_BaseColor";
                            if (material.HasProperty(key))
                            {
                                color.a = material.GetColor(key).a;
                                properties.SetColor(key, color);
                            }
                            break;
                        }
                renderer.SetPropertyBlock(properties, i);
                properties.Clear();
            }
        }
        // Some humanoid imports use one skin for face, hands and body.
        // Keep it in the reflection, and avoid placing the view inside the mesh.
        if (eyeMeshes.Count == 0)
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (renderer.enabled && head != null && Array.Exists(renderer.bones, bone => bone == head)) eyeMeshes.Add(renderer);
    }

    private static void Matte(Material material, MaterialPropertyBlock block, float ceiling)
    {
        foreach (string key in new[] { "_Smoothness", "smoothnessFactor", "glossinessFactor" })
            if (material.HasProperty(key)) block.SetFloat(key, Mathf.Min(ceiling, material.GetFloat(key)));
        if (material.HasProperty("roughnessFactor"))
            block.SetFloat("roughnessFactor", Mathf.Max(1 - ceiling, material.GetFloat("roughnessFactor")));
        foreach (string key in new[] { "_Metallic", "metallicFactor" })
            if (material.HasProperty(key)) block.SetFloat(key, 0f);
    }

    internal Transform Bone(string name) => bones.TryGetValue(name, out var value) ? value : null;
    private Transform HumanBone(Animator animator, HumanBodyBones bone, params string[] keys)
    {
        if (animator != null && animator.avatar != null && animator.avatar.isValid && animator.isHuman)
        {
            var humanoid = animator.GetBoneTransform(bone);
            if (humanoid != null) return humanoid;
        }
        foreach (string key in keys) if (Bone(key) is Transform joint) return joint;
        return null;
    }

    private void FindLimbs(Animator animator)
    {
        for (int i = 0; i < 2; i++)
        {
            bool left = i == 0;
            string side = left ? "Left" : "Right", suffix = left ? "l" : "r";
            var upper = HumanBone(animator, left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, "upperarm_" + suffix, side + "Arm", "upper_arm." + suffix);
            var lower = HumanBone(animator, left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, "lowerarm_" + suffix, side + "ForeArm", "forearm." + suffix);
            var hand = HumanBone(animator, left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, "hand_" + suffix, side + "Hand", "hand." + suffix);
            var thigh = HumanBone(animator, left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, "upperleg_" + suffix, "thigh_" + suffix, side + "UpLeg", "thigh." + suffix);
            var shin = HumanBone(animator, left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, "lowerleg_" + suffix, "calf_" + suffix, side + "Leg", "shin." + suffix);
            var foot = HumanBone(animator, left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, "foot_" + suffix, side + "Foot", "foot." + suffix);
            arms[i * 2] = Segment(upper, lower); arms[i * 2 + 1] = Segment(lower, hand);
            legs[i * 2] = Segment(thigh, shin); legs[i * 2 + 1] = Segment(shin, foot);
        }
    }

    private static Limb Segment(Transform joint, Transform end) => new Limb
    { Joint = joint, End = end, Rest = joint != null ? joint.localRotation : Quaternion.identity };

    internal void Stand() => SetPose(Pose.Idle, 1);
    internal void Walk(float speed = 1) => SetPose(Pose.Walk, speed);
    internal void Seat(float progress)
    {
        pose = Pose.Seat;
        procedural = !motion.SampleSeat(progress);
        if (procedural) ApplyProcedural(0f);
    }

    private void SetPose(Pose next, float speed)
    {
        pose = next;
        procedural = !motion.Play(next, speed);
    }

    internal void EnableVisitorTracking()
    {
        authoredHeading = transform.rotation;
        followVisitor = true;
    }

    internal void PlayerMovement(Vector3 localVelocity, bool running, float pitch)
    {
        isPlayer = true;
        float speed = localVelocity.magnitude;
        bool run = pose == Pose.Run && speed >= 2.6f || running && speed >= 3.15f && motion.Has(Pose.Run);
        float stride = Mathf.Clamp(speed / (run ? 4.8f : 2.2f), .24f, 1.48f);
        bool backwards = localVelocity.z < -.15f;
        strideRate = Mathf.MoveTowards(strideRate, backwards ? -stride : stride, 9f * Time.deltaTime);
        if (speed < (pose == Pose.Idle ? .27f : .15f)) { Stand(); strideRate = 0f; }
        else SetPose(run ? Pose.Run : Pose.Walk, strideRate);
        playerYaw = speed < .15f ? 0 : Mathf.Clamp(Mathf.Atan2(localVelocity.x, Mathf.Abs(localVelocity.z) + .3f) * Mathf.Rad2Deg, -48, 48);
        playerPitch = Mathf.Clamp(pitch * .55f, -30, 32);
    }

    internal void ConfigureFirstPerson()
    {
        isPlayer = true;
        if (visual.GetComponentInChildren<Animation>() is Animation legacy) legacy.cullingType = AnimationCullingType.AlwaysAnimate;
        if (visual.GetComponentInChildren<Animator>() is Animator animator) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        visual.localPosition = visualOffset + Vector3.back * .18f;
        SetFullBody(false);
    }

    internal void SetFullBody(bool visible)
    {
        fullBody = visible;
        foreach (var renderer in eyeMeshes) if (renderer != null) renderer.enabled = visible;
    }

    internal void RenderFullReflection(bool insideReflection)
    {
        if (fullBody) return;
        foreach (var renderer in eyeMeshes) if (renderer != null) renderer.enabled = insideReflection;
    }

    internal bool Ground(Transform ignore = null)
    {
        if (!TryGround(transform.position, out var point, ignore ?? transform)) return false;
        transform.position = point;
        return true;
    }

    internal static bool TryGround(Vector3 at, out Vector3 point, Transform ignore = null)
    {
        point = at;
        int count = Physics.RaycastNonAlloc(at + Vector3.up * .45f, Vector3.down, groundHits, .83f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider == null || hit.collider.attachedRigidbody != null || hit.normal.y < .78f ||
                ignore != null && hit.transform.IsChildOf(ignore) || hit.distance >= nearest) continue;
            nearest = hit.distance;
            point.y = hit.point.y + .003f;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (motion == null || dt <= 0) return;
        motion.Tick(dt);
        if (isPlayer)
        {
            playerFacing = Mathf.SmoothDampAngle(playerFacing, playerYaw, ref playerTurnVelocity, .13f, 250f, dt);
            transform.localRotation = Quaternion.Euler(0, playerFacing, 0);
        }
        if (procedural) ApplyProcedural(dt);
        float lookYaw = isPlayer ? -playerFacing * .7f : 0f, lookPitch = isPlayer ? playerPitch : 0f;
        if (followVisitor && pose == Pose.Idle && Camera.main is Camera camera)
        {
            var delta = camera.transform.position - transform.position;
            var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (flat.sqrMagnitude > .15f && flat.sqrMagnitude < 36)
            {
                float yaw = Vector3.SignedAngle(authoredHeading * Vector3.forward, flat, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.AngleAxis(Mathf.Clamp(yaw, -58, 58), Vector3.up) * authoredHeading, dt * 65);
                lookYaw = Mathf.Clamp(Vector3.SignedAngle(transform.forward, flat, Vector3.up), -22, 22);
                lookPitch = Mathf.Clamp(Mathf.Atan2(delta.y - Height * .88f, flat.magnitude) * Mathf.Rad2Deg, -12, 12);
            }
            else transform.rotation = Quaternion.RotateTowards(transform.rotation, authoredHeading, dt * 35);
        }
        if (head != null && (followVisitor || isPlayer))
        {
            headYaw = Mathf.Lerp(headYaw, lookYaw, 1 - Mathf.Exp(-8 * dt));
            headPitch = Mathf.Lerp(headPitch, lookPitch, 1 - Mathf.Exp(-8 * dt));
            head.rotation = Quaternion.AngleAxis(headYaw, Vector3.up) * Quaternion.AngleAxis(headPitch, transform.right) * transform.rotation * headRest;
        }
    }

    private void ApplyRelaxedArms()
    {
        for (int i = 0; i < arms.Length; i++) arms[i].Reset();
        for (int i = 0; i < 2; i++)
        {
            var side = (i == 0 ? -1 : 1) * transform.right;
            arms[i * 2].Aim(-transform.up + .16f * side + .06f * transform.forward);
            arms[i * 2 + 1].Aim(-transform.up + .035f * side + .23f * transform.forward);
        }
    }

    private void ApplyProcedural(float dt)
    {
        ApplyRelaxedArms();
        foreach (var leg in legs) leg.Reset();
        if (pose == Pose.Seat)
        {
            for (int i = 0; i < 2; i++)
            {
                legs[i * 2].Aim(transform.forward - .15f * transform.up);
                legs[i * 2 + 1].Aim(-transform.up + .1f * transform.forward);
                arms[i * 2].Aim(-transform.up + .55f * transform.forward);
                arms[i * 2 + 1].Aim(transform.forward + .35f * transform.up);
            }
            return;
        }
        moveCycle += dt * (pose == Pose.Run ? 11f : 7f);
        float sway = Mathf.Sin(Time.time * 1.4f + phase);
        if (chest != null) chest.localRotation = chestRest * Quaternion.Euler(sway * .65f, 0, sway * .8f);
        if (pose == Pose.Idle) return;
        float swing = Mathf.Sin(moveCycle);
        for (int i = 0; i < 2; i++)
        {
            float stride = swing * (i == 0 ? 1 : -1);
            legs[i * 2].Aim(-transform.up + .32f * stride * transform.forward);
            legs[i * 2 + 1].Aim(-transform.up - .26f * Mathf.Max(0, -stride) * transform.forward);
            arms[i * 2].Joint?.Rotate(transform.right, -stride * 13f, Space.World);
        }
    }

    private static void Remove(UnityEngine.Object item)
    {
        if (Application.isPlaying) Destroy(item);
        else DestroyImmediate(item);
    }

    private void OnDestroy() => motion?.Dispose();
}
