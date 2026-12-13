using UnityEngine;
using UnityEngine.Rendering;

internal sealed class NeonVillaRemotePlayer
{
    private readonly GameObject avatar;
    private readonly NeonRemotePoseTimeline timeline = new NeonRemotePoseTimeline();
    private GameObject visual;
    private ResourceRequest modelLoad;
    private NeonRemoteVehicleSilhouette silhouette;
    private GameObject pedestrianProxy;
    private BoxCollider contact;
    private Animation animation;
    private Renderer[] shadowCasters;
    private NeonVillaPresence.Peer pose;
    private string clip;
    private Vector3 velocity;
    private bool modelUnavailable, shadows, labelVisible, touching;
    private bool shadowRangeActive=true;
    private double lastDetail, nextLabelCheck;
    private readonly GUIContent label = new GUIContent();
    private float labelWidth;
    private static int lastBuildFrame = -1;

    internal long UpdatedAt => pose.updatedAt;
    internal Vector3 FpsProbePosition => avatar.transform.position;
    internal bool IsVisible => IsDetailed || (silhouette != null && silhouette.Root.activeSelf) || (pedestrianProxy!=null&&pedestrianProxy.activeSelf);
    internal bool WantDetail { get; set; }
    internal float DetailPriority { get; private set; }
    internal bool IsDetailed => visual != null && visual.activeSelf;
    internal bool IsDriving => Driving;
    private bool Driving => pose.drive != null;

    internal NeonVillaRemotePlayer(NeonVillaPresence.Peer initial, long serverNow)
    {
        avatar = new GameObject("Online-Spieler");
        pose = initial;
        timeline.Push(initial, serverNow, true);
        avatar.transform.SetPositionAndRotation(initial.WorldPosition, initial.WorldRotation);
        UpdateLabel();
    }

    internal void Receive(NeonVillaPresence.Peer sample, long serverNow)
    {
        if (sample.updatedAt <= pose.updatedAt) return;
        bool changedMode = (sample.drive == null) != (pose.drive == null);
        bool changedModel = changedMode || (sample.drive != null && sample.vehicle != pose.vehicle);
        if (changedModel)
        {
            DropDetail();
            modelUnavailable = false;
        }
        if (sample.drive != null && sample.appearance != pose.appearance)
        {
            if (visual != null) NeonTuningProfile.ApplyOnlineAppearance(visual, sample.vehicle, sample.appearance);
            silhouette?.Repaint(sample.appearance);
        }
        bool labelChanged = sample.name != pose.name || sample.vehicle != pose.vehicle;
        bool reset = timeline.Push(sample, serverNow, changedMode || sample.ghost != pose.ghost);
        pose = sample;
        if (reset)
        {
            avatar.transform.SetPositionAndRotation(pose.WorldPosition, pose.WorldRotation);
            touching = false;
        }
        if (labelChanged) UpdateLabel();
    }

    private void UpdateLabel()
    {
        label.text = pose.name + (NeonVillaPresence.InFleet(pose.vehicle) ? " · " + VillaVehicleSelection.DisplayName(pose.vehicle) : "");
        labelWidth = 0;
        nextLabelCheck = 0;
    }

    private void DropDetail()
    {
        if (visual != null)
        {
            visual.SetActive(false);
            Object.Destroy(visual);
        }
        visual = null;
        modelLoad = null;
        animation = null;
        shadowCasters = null;
        clip = null;
    }

    private void CreateVisual()
    {
        if (modelUnavailable) return;
        modelLoad ??= Resources.LoadAsync<GameObject>(Driving ? VillaVehicleSelection.ResourcePath(pose.vehicle) : "GarageCharacter/sam-locomotion");
        if (!modelLoad.isDone || lastBuildFrame == Time.frameCount) return;
        var model = modelLoad.asset as GameObject;
        modelLoad = null;
        lastBuildFrame = Time.frameCount;
        if (Driving)
        {
            if (model == null) { modelUnavailable = true; return; }
            visual = VillaVehicleSelection.CreateModel(model, -.7f, "Online-Auto · " + pose.vehicle, pose.vehicle);
            if (visual == null) { modelUnavailable = true; return; }
            if (pose.vehicle == "audi_r8_v10_gt")
                visual.AddComponent<AudiOriginalAppearance>().Configure();
            if (pose.vehicle == "porsche_911_gt2_rs") visual.AddComponent<PorscheGt2Appearance>().Configure();
            if (pose.vehicle == "bmw")
                visual.AddComponent<E92GtsGlass>().Configure();
            if (pose.vehicle == "bmw_m8_f92")
            {
                visual.AddComponent<M8OriginalAppearance>().Configure();
                visual.AddComponent<M8RearGuideAppearance>().Configure();
            }
            if (pose.appearance != 0) NeonTuningProfile.ApplyOnlineAppearance(visual, pose.vehicle, pose.appearance);
            visual.transform.SetParent(avatar.transform, false);
            var renderers = new System.Collections.Generic.List<Renderer>();
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true))
                if (renderer.shadowCastingMode == ShadowCastingMode.On) renderers.Add(renderer);
            shadowCasters = renderers.ToArray();
            shadows = true;
        }
        else
        {
            if (model != null) visual = Object.Instantiate(model, avatar.transform, false);
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.GetComponent<MeshRenderer>().material.color = NeonGarageMenuTheme.Accent;
                visual.transform.SetParent(avatar.transform, false);
                visual.transform.localPosition = Vector3.up;
            }
            animation = visual.GetComponentInChildren<Animation>(true);
            if (animation != null){animation.playAutomatically = false;if(NeonMultiplayerPerformance.Enabled)animation.cullingType=AnimationCullingType.BasedOnRenderers;}
            if(NeonMultiplayerPerformance.Enabled)foreach(var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))skin.updateWhenOffscreen=false;
            if(NeonMultiplayerPerformance.Enabled&&!NeonRemotePedestrianProxy.Ready)
            {
                if(animation!=null&&animation["Idle_Standing"]!=null){animation.Play("Idle_Standing");animation["Idle_Standing"].time=0;animation.Sample();animation.Stop();}
                NeonRemotePedestrianProxy.Capture(visual);
            }
        }
        foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (var body in visual.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.detectCollisions = false;
        }
    }

    internal void Animate(float elapsed, long serverNow)
    {
        timeline.Evaluate(serverNow, elapsed, Driving, out var position, out var rotation, out velocity);
        avatar.transform.SetPositionAndRotation(position, rotation);
    }

    internal bool RankDetail(Vector3 observer,Plane[] planes=null)
    {
        WantDetail = false;
        if (pose.ghost || modelUnavailable || (!Driving&&!NeonMultiplayerPerformance.Enabled)) return false;
        float distance = Vector3.Distance(avatar.transform.position, observer);
        DetailPriority = distance - (IsDetailed ? 4f : 0f);
        if(NeonMultiplayerPerformance.Enabled)
        {
            // A generous margin keeps entering silhouettes and near shadows
            // stable while avoiding model construction behind the camera.
            var bounds=new Bounds(avatar.transform.position+Vector3.up,(Driving?new Vector3(7,5,10):new Vector3(4,5,4)));
            if(planes!=null&&!GeometryUtility.TestPlanesAABB(planes,bounds))return false;
            if(!Driving)return distance<(!NeonRemotePedestrianProxy.Ready?70f:IsDetailed?27f:23f);
        }
        return distance < (IsDetailed ? 41f : 34f);
    }

    internal void Present(Vector3 observer, double now)
    {
        bool driving = Driving;
        float distance = (avatar.transform.position - observer).sqrMagnitude;
        bool visible = !pose.ghost && distance < (driving ? 380f * 380f : 70f * 70f);
        bool detailed = visible && (NeonMultiplayerPerformance.Enabled?WantDetail:(!driving||WantDetail));
        if (detailed)
        {
            lastDetail = now;
            if (visual == null) CreateVisual();
        }
        else if (visual != null && now - lastDetail > 5)
            DropDetail();
        if (visual != null && visual.activeSelf != detailed)
        {
            visual.SetActive(detailed);
            clip = null;
        }
        bool cast = distance < ((NeonMultiplayerPerformance.Enabled?shadowRangeActive:shadows) ? 21f * 21f : 17f * 17f);
        shadowRangeActive=cast;
        bool shadowProxy=NeonMultiplayerPerformance.Enabled&&driving&&IsDetailed&&cast&&distance>10f*10f;
        bool proxy = visible && driving && (!IsDetailed||shadowProxy);
        if (proxy && silhouette == null) silhouette = new NeonRemoteVehicleSilhouette(avatar.transform, pose.appearance);
        if(silhouette!=null)silhouette.SetShadowOnly(shadowProxy);
        if (silhouette != null && silhouette.Root.activeSelf != proxy) silhouette.Root.SetActive(proxy);
        bool simplePerson=visible&&!driving&&!IsDetailed;
        if(simplePerson&&pedestrianProxy==null)
            pedestrianProxy=NeonRemotePedestrianProxy.Create(avatar.transform);
        if(pedestrianProxy!=null&&pedestrianProxy.activeSelf!=simplePerson)pedestrianProxy.SetActive(simplePerson);
        if (!IsDetailed) return;
        cast &= !shadowProxy;
        if (shadowCasters != null && cast != shadows)
        {
            shadows = cast;
            foreach (var renderer in shadowCasters)
                if (renderer != null) renderer.shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
        string next = velocity.sqrMagnitude > .1f ? "Walk_Relaxed" : "Idle_Standing";
        if (animation == null || clip == next || animation[next] == null) return;
        animation[next].wrapMode = WrapMode.Loop;
        animation.CrossFade(next, .15f);
        clip = next;
    }

    // Each driver simulates their own car. A query-only copy of the shared
    // chassis supplies the contact, so a delayed packet cannot move or damage
    // world objects, NPC cars or the other client's rigidbody directly.
    internal void ApplyVehicleContact(Rigidbody driver, BoxCollider chassis, long serverNow)
    {
        if (pose.ghost || !Driving || serverNow - pose.updatedAt > 480 ||
            (avatar.transform.position - driver.position).sqrMagnitude > 144f) { touching = false; return; }
        if (contact == null)
        {
            contact = avatar.AddComponent<BoxCollider>();
            contact.isTrigger = true;
            contact.excludeLayers = ~0;
            contact.layerOverridePriority = int.MaxValue;
            contact.center = chassis.center;
            contact.size = chassis.size;
        }
        Vector3 remoteVelocity = velocity;
        Vector3 localVelocity = driver.linearVelocity;
        Vector3 localPosition = chassis.transform.position;
        Vector3 remotePosition = avatar.transform.position;
        Vector3 direction = default;
        float depth = 0;
        bool hit = false;
        for (int step = 0; step <= 2; step++)
        {
            float lookahead = Time.fixedDeltaTime * .5f * step;
            if (Physics.ComputePenetration(chassis, localPosition + localVelocity * lookahead,
                chassis.transform.rotation, contact, remotePosition + remoteVelocity * lookahead,
                avatar.transform.rotation, out direction, out depth)) { hit = true; break; }
        }
        if (!hit) { touching = false; return; }
        direction.y = 0;
        if (direction.sqrMagnitude < .05f)
        {
            direction = driver.position - remotePosition;
            direction.y = 0;
            if (direction.sqrMagnitude < .001f) return;
        }
        direction.Normalize();
        float closing = -Vector3.Dot(localVelocity - remoteVelocity, direction);
        // A delayed contact may persist for multiple physics ticks. Apply the
        // impact once, then only a small separation push while overlapping.
        float separation = Mathf.Clamp(depth * 1.5f, 0f, .65f);
        float change = Mathf.Clamp((touching ? 0f : .45f * Mathf.Max(0f, closing)) + separation, 0f, 8f);
        touching = true;
        if (change > .01f) driver.AddForce(direction * change, ForceMode.VelocityChange);
    }

    internal void DrawLabel(Camera camera, GUIStyle style, double now)
    {
        if (!IsVisible) return;
        bool driving = Driving;
        Vector3 above = avatar.transform.position + Vector3.up * (driving ? 1.35f : 2.05f);
        Vector3 screen = camera.WorldToScreenPoint(above);
        if (screen.z <= 0f || screen.z > (driving ? 60f : 16f) || screen.x < 0 || screen.x > Screen.width ||
            screen.y < 0 || screen.y > Screen.height) return;
        if (now >= nextLabelCheck)
        {
            labelVisible = !Physics.Linecast(camera.transform.position, above, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            nextLabelCheck = now + .12;
        }
        if (!labelVisible) return;
        if (labelWidth <= 0) labelWidth = style.CalcSize(label).x + 20;
        var rect = new Rect(screen.x - labelWidth * .5f, Screen.height - screen.y - 11, labelWidth, 23);
        NeonGarageMenuTheme.Fill(rect, NeonGarageMenuTheme.Paper);
        GUI.Label(rect, label, style);
    }

    internal void Dispose() => Object.Destroy(avatar);
}
