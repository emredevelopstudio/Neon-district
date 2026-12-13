using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The kilometre chunk owns the architecture. Expensive models live only
// around the visitor and are instantiated at most one per rendered frame.
internal sealed class NeonDestinationPresentation : MonoBehaviour
{
    private const float LoadDistance = 168f, ReleaseDistance = 224f;
    private NeonDestinations.Site site;
    private List<Light> lights, interiorLights;
    private List<TextMesh> reflectiveSigns;
    private Color[] daylightColors, nightColors;
    private bool nightTintsApplied;
    private float[] dayPower, nightPower;
    private readonly List<Light> keyLights = new(2);
    private NeonStreetSet dressing;
    private MeshRenderer cones;
    private Mesh coneMesh;
    static readonly List<NeonDestinationPresentation> wetLightSites = new();
    private Transform exhibits;
    private Coroutine preparation;
    private Camera view;
    private NeonCityLighting sky;
    private float nextCheck;
    private bool planted;
    private ReflectionProbe[] showroomProbes;
    private int reflectionRevision = -1;
    private readonly Transform[] meetingGuests = new Transform[2];
    private AudioSource meetEngine;
    private float nextListeningSession;

    internal int DisplayCount { get; private set; }
    static float showroomVisitorUntil = -1f;
    internal static bool ShowroomVisitor => Time.unscaledTime < showroomVisitorUntil;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetShowroomVisitor() => showroomVisitorUntil = -1f;
    internal NeonDealerSeller Seller { get; private set; }

    internal void Initialize(NeonDestinations.Site destination, List<Light> fixtures, List<Light> indoor)
    {
        site = destination;
        lights = fixtures;
        interiorLights = indoor;
        if (site.Use == NeonDestinations.Purpose.Dealer)
            return;
        reflectiveSigns = new List<TextMesh>();
        foreach (var sign in GetComponentsInChildren<TextMesh>(true))
        {
            string original = sign.text;
            NeonMeetingPresentation.UpdateFixedSign(sign);
            if (original == site.Sign || sign.text.Contains("MOTOR CLUB") || sign.text.Contains("DRIFTKAI"))
                reflectiveSigns.Add(sign);
        }
        daylightColors = new Color[lights.Count];
        nightColors = new Color[lights.Count];
        dayPower=new float[lights.Count]; nightPower=new float[lights.Count];
        var shafts = new List<Light>();
        for (int i=0; i<lights.Count; i++)
        {
            var lamp=lights[i];
            Vector3 local=transform.InverseTransformPoint(lamp.transform.position);
            daylightColors[i]=nightColors[i]=lamp.color;
            dayPower[i]=nightPower[i]=lamp.intensity;
            if (indoor.Contains(lamp) || local.y<4) continue;
            bool harbor=site.Use == NeonDestinations.Purpose.Drift;
            bool crane=harbor && local.y>14;
            if (keyLights.Count < 2 && (crane || (site.Use == NeonDestinations.Purpose.Meeting && local.y < 5f)))
                keyLights.Add(lamp);
            nightColors[i]=crane ? new Color(.54f,.84f,1f) : NeonYardLightCones.Sodium;
            // Quayside poles opposite the cranes, or the club canopy and its row of approach lamps.
            bool quay=harbor && !crane && local.x>100 && local.z<225;
            bool club=!harbor && (local.y<5 || (local.y>6 && local.z>75 && local.z<103));
            nightPower[i] = Mathf.Max(lamp.intensity,local.y*local.y*2.1f);
            if (quay || club || crane) shafts.Add(lamp);
        }
        CacheYardSurfaces();
        cones = NeonYardLightCones.Create(transform,shafts);
        if (cones) coneMesh = cones.GetComponent<MeshFilter>().sharedMesh;
    }

    // Each streamed batch keeps a shared material. Build at most one detailed finish per
    // surface and site, even when the quay consists of several separate concrete slabs.
    sealed class YardFinish
    {
        internal readonly Material original;
        internal readonly List<Renderer> batches = new();
        readonly float relief, smoothness;
        readonly string normalMap;
        Material detailed;
        internal YardFinish(Material source, float relief, float smoothness, string normalMap = null)
        {
            original = source;
            this.relief = relief;
            this.smoothness = smoothness;
            this.normalMap = normalMap;
        }
        internal void Apply(bool premium)
        {
            if (batches.Count == 0) return;
            if (premium && !detailed)
            {
                detailed = new Material(original);
                if (normalMap != null)
                {
                    detailed.SetTexture("_BumpMap", Resources.Load<Texture2D>(normalMap));
                    detailed.EnableKeyword("_NORMALMAP");
                }
                detailed.SetFloat("_BumpScale",relief);
                detailed.SetFloat("_Smoothness",smoothness);
            }
            foreach (var batch in batches)
                if (batch) batch.sharedMaterial = premium ? detailed : original;
        }
        internal void Release() { if (detailed) Object.Destroy(detailed); }
    }
    YardFinish[] yardFinishes;
    bool premiumSurfaces;
    MeshRenderer plaza;
    Material plazaPavers,wetPlazaPavers;
    void CacheYardSurfaces()
    {
        if (site == NeonDestinations.Meeting)
        {
            plaza = transform.Find("Motor club photo plaza")?.GetComponent<MeshRenderer>();
            if (plaza) plazaPavers=plaza.sharedMaterial;
        }
        yardFinishes = new[] {
            new YardFinish(Resources.Load<Material>("NeonAutobahn20/Concrete"),.78f,.92f),
            new YardFinish(NeonCity40.Material("MetalDark"),.22f,.53f,"WorkshopRealistic/metal_plate_nor_gl_2k"),
            new YardFinish(NeonCity40.Material("BrickRed"),1.12f,.36f)
        };
        foreach (var batch in GetComponentsInChildren<MeshRenderer>(true))
            foreach (var finish in yardFinishes)
                if (finish.original && batch.sharedMaterial == finish.original) finish.batches.Add(batch);
    }
    void UpdateYardSurfaces(bool premium)
    {
        if (yardFinishes == null || premium == premiumSurfaces) return;
        premiumSurfaces = premium;
        foreach (var finish in yardFinishes) finish.Apply(premium);
        if (plaza && plazaPavers)
        {
            if (premium && !wetPlazaPavers)
            {
                // Retain the paving scan on the club plaza while allowing water to reflect the canopy.
                wetPlazaPavers=new Material(NeonRoadSurface.Shared) {name="Midnight Yard wet plaza pavers"};
                foreach (string slot in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap"})
                    wetPlazaPavers.SetTexture(slot,plazaPavers.GetTexture(slot));
                wetPlazaPavers.SetColor("_BaseColor",plazaPavers.GetColor("_BaseColor"));
                wetPlazaPavers.SetFloat("_MetresPerTile",plazaPavers.GetFloat("_MetresPerTile"));
                wetPlazaPavers.SetFloat("_AlbedoContrast",1.1f);
            }
            plaza.sharedMaterial=premium ? wetPlazaPavers : plazaPavers;
        }
    }

    void OnEnable() => wetLightSites.Add(this);
    void OnDisable()
    {
        wetLightSites.Remove(this);
        if (cones) cones.enabled = false;
        ApplyNightTints(false);
    }
    void ApplyNightTints(bool night)
    {
        if (nightColors == null || night == nightTintsApplied) return;
        var colors=night ? nightColors : daylightColors;
        for (int i=0; i<colors.Length; i++) if (lights[i])
        {
            lights[i].color=colors[i];
            lights[i].intensity=night ? nightPower[i] : dayPower[i];
        }
        nightTintsApplied=night;
    }
    void OnDestroy()
    {
        if (coneMesh) Destroy(coneMesh);
        if (wetPlazaPavers) Destroy(wetPlazaPavers);
        if (yardFinishes != null) foreach (var finish in yardFinishes) finish.Release();
    }

    internal static void CollectWetLights(NeonWetLightEmitters capture)
    {
        foreach (var yard in wetLightSites)
        {
            if (yard.site == null || yard.site.Use == NeonDestinations.Purpose.Dealer) continue;
            Vector3 local = capture.Eye-yard.site.Origin;
            var area=yard.site.Yard;
            if ((new Vector2(local.x-Mathf.Clamp(local.x,area.xMin,area.xMax),
                local.z-Mathf.Clamp(local.z,area.yMin,area.yMax))).sqrMagnitude > capture.Range*capture.Range) continue;
            foreach (var text in yard.reflectiveSigns)
            {
                var r=text.GetComponent<MeshRenderer>();
                float width=r.localBounds.size.x*text.transform.lossyScale.x;
                capture.Panel(r.bounds.center,text.transform.right,width,.42f,yard.site.Accent*3.1f);
            }
            foreach (var lamp in yard.lights)
                capture.Bulb(lamp.transform.position,lamp.color*3.8f);
        }
    }

    private void Update()
    {
        if (site == null || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .22f;
        if (view == null) view = Camera.main;
        if (view == null) return;
        if (!planted && NeonNaturePresentation.CanRegisterTreeInstances)
            planted = NeonNaturePresentation.RegisterTreeInstances(transform, NeonDestinations.EdgePlanting(site));
        if (sky == null) sky = FindFirstObjectByType<NeonCityLighting>();
        Vector3 eye = view.transform.position;
        // Camera inside the showroom hall (graphics look uses its interior grade there).
        if (site.Use == NeonDestinations.Purpose.Dealer)
        {
            Vector3 local = eye - site.Origin-site.GalleryOffset;
            if (Mathf.Abs(local.x) < 21f && local.z > 54f && local.z < 90f && local.y < 12f) showroomVisitorUntil = Time.unscaledTime + .5f;
        }
        bool night = sky != null && sky.IsNight;
        if (site == NeonDestinations.Meeting || site == NeonDestinations.Drift)
        {
            bool club = site == NeonDestinations.Meeting;
            Vector3 focus = club ? site.At(31,78) : site.At(125,203);
            bool visible = (eye-focus).sqrMagnitude < 190*190 && NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel());
            if (visible && !dressing)
            {
                Quaternion yaw = club && NeonMapRebuildMode.Enabled ? Quaternion.Euler(0,90,0) : Quaternion.identity;
                Vector3 origin = club ? (NeonMapRebuildMode.Enabled ? site.At(44-13.3f,78) : site.At(0,111.7f)) : site.Origin;
                dressing = NeonStreetSet.Build(transform,origin+Vector3.up*NeonDestinations.RoadY,yaw,site);
            }
            if (dressing)
            {
                dressing.gameObject.SetActive(visible);
                if (visible) dressing.SetNight(night);
            }
        }
        UpdateYardSurfaces(NeonGraphicsQuality.PremiumSurfacesActive);
        ApplyNightTints(night);
        if (cones) cones.enabled = night && NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()) &&
            cones.bounds.SqrDistance(eye) < 135f*135f;
        foreach (Light light in lights)
        {
            float distance = light.range + 24f;
            bool interior=interiorLights.Contains(light);
            bool wholeShowroom=interior && site.Use==NeonDestinations.Purpose.Dealer && !NeonDestinations.DealerBaseline &&
                (eye-site.ContentAt(0,72)).sqrMagnitude<LoadDistance*LoadDistance;
            bool overcastMeet = site.Use == NeonDestinations.Purpose.Meeting && NeonWeatherSystem.Wetness > .45f;
            light.enabled = wholeShowroom || (night || interior || overcastMeet) &&
                (eye - light.transform.position).sqrMagnitude <= distance * distance;
        }
        int resolution = night ? NeonGraphicsQuality.LocalShadowResolution(QualitySettings.GetQualityLevel()) : 0;
        foreach (var lamp in keyLights)
            NeonGraphicsQuality.ConfigureLocalShadow(lamp, lamp.enabled ? resolution : 0);
        if (site.Models.Length == 0) return;
        float distanceSquared = (eye - site.ContentAt(0f, 72f)).sqrMagnitude;
        if (exhibits != null && distanceSquared > ReleaseDistance * ReleaseDistance) ClearExhibits();
        if (exhibits == null && distanceSquared < LoadDistance * LoadDistance)
            preparation = StartCoroutine(PrepareExhibits());
        if (meetEngine != null && NeonSaveSystem.SessionRunning && !NeonPauseMenu.IsPaused && Time.timeScale > 0)
            UpdateMeeting(eye);
        if (showroomProbes != null && preparation == null && sky != null && reflectionRevision != sky.EnvironmentRevision)
        {
            reflectionRevision = sky.EnvironmentRevision;
            foreach (var probe in showroomProbes) if (probe != null) probe.RenderProbe();
        }
    }

    private IEnumerator PrepareExhibits()
    {
        exhibits = new GameObject("Exhibition vehicles and staff").transform;
        exhibits.SetParent(transform, false);
        if (site.Use == NeonDestinations.Purpose.Dealer)
        {
            var request = NeonCharacterRegistry.LoadAsync(site.Seller);
            while (!request.Ready) yield return null;
            var avatar = NeonCharacterPresence.Create(request.Model, exhibits);
            if (avatar != null)
            {
                avatar.transform.SetPositionAndRotation(NeonDestinations.SellerPosition(site), Quaternion.Euler(0, 180, 0));
                avatar.Ground();
                avatar.EnableVisitorTracking();
                Seller = avatar.gameObject.AddComponent<NeonDealerSeller>();
                Seller.Initialize(site, avatar);
            }
            else Debug.LogError("Seller model unavailable at " + site.Name);
        }
        if (site.Use == NeonDestinations.Purpose.Meeting)
        {
            Vector2 slot = NeonDestinations.DisplaySlot(site, 0);
            for (int i = 0; i < meetingGuests.Length; i++)
            {
                var request = NeonCharacterRegistry.LoadAsync(i == 0 ? "leon" : "david");
                while (!request.Ready) yield return null;
                var guest = NeonCharacterPresence.Create(request.Model, exhibits);
                if (guest == null) continue;
                Vector3 stand = site.At(slot.x - 2.8f, slot.y + (i == 0 ? 1.5f : -.65f), NeonDestinations.RoadY + .04f);
                guest.transform.SetPositionAndRotation(stand, Quaternion.Euler(0, i == 0 ? 118 : 66, 0));
                guest.Ground();
                guest.name = i == 0 ? "Gast am Kotfluegel" : "Gast am Seitenfenster";
                meetingGuests[i] = guest.transform;
                yield return null;
            }
            var engine = new GameObject("Midnight Yard · Hoerprobe");
            engine.transform.SetParent(exhibits, false);
            engine.transform.position = site.At(slot.x, slot.y - 1.8f, .6f);
            meetEngine = engine.AddComponent<AudioSource>();
            meetEngine.playOnAwake = false; meetEngine.spatialBlend = 1f;
            meetEngine.minDistance = 3f; meetEngine.maxDistance = 32f;
            meetEngine.clip = Resources.Load<AudioClip>("FirstDriveAudio/ThrottleBlip");
            nextListeningSession = Time.time + 3;
        }
        for (int i = 0; i < site.Models.Length; i++)
        {
            string id = site.Models[i];
            var request = Resources.LoadAsync<GameObject>(VillaVehicleSelection.ResourcePath(id));
            yield return request;
            if (!(request.asset is GameObject asset))
            {
                Debug.LogError($"Exhibition asset unavailable at {site.Name}: {id}");
                continue;
            }
            GameObject model = VillaVehicleSelection.CreateStaticDisplay(asset, "Exhibition only / " + id, id);
            if (model == null) continue;
            var renderers = model.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            var collider = model.AddComponent<BoxCollider>();
            collider.center = model.transform.InverseTransformPoint(bounds.center);
            collider.size = bounds.size;
            var lod = model.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.036f, renderers) });
            lod.RecalculateBounds();
            Vector2 slot = NeonDestinations.DisplaySlot(site, i);
            model.transform.SetParent(exhibits, false);
            model.transform.SetPositionAndRotation(site.ContentAt(slot.x, slot.y, NeonDestinations.DisplayHeight(site,i)),
                Quaternion.Euler(0, NeonDestinations.DisplayYaw(site,i,slot.x), 0));
            // Exhibits cast no shadows; a soft footprint grounds them on the showroom floor.
            NeonVehicleContactShadow.Attach(model);
            if (site.Use == NeonDestinations.Purpose.Dealer && !NeonDestinations.DealerBaseline)
                model.AddComponent<NeonDealerExhibit>().Initialize(site,id,i,collider);
            DisplayCount++;
            yield return null;
        }
        preparation = null;
        if (site.Use == NeonDestinations.Purpose.Dealer && !NeonDestinations.DealerBaseline)
        {
            showroomProbes = new ReflectionProbe[2];
            for(int i=0;i<2;i++)
            {
                var owner=new GameObject(i==0?"Showroom ground reflection":"Showroom gallery reflection");
                owner.transform.SetParent(exhibits,false);
                owner.transform.position=site.ContentAt(0,i==0?72:81.5f,i==0?2.4f:7.3f);
                var probe=owner.AddComponent<ReflectionProbe>();showroomProbes[i]=probe;
                probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
                probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
                probe.resolution=128;probe.importance=12;probe.boxProjection=true;
                probe.size=new Vector3(42,i==0?4.5f:5.7f,i==0?36:17);
                probe.nearClipPlane=.15f;probe.farClipPlane=43;probe.hdr=true;
                probe.RenderProbe();
            }
            reflectionRevision=sky!=null?sky.EnvironmentRevision:-1;
        }
    }

    private void ClearExhibits()
    {
        if (preparation != null) StopCoroutine(preparation);
        preparation = null;
        if (exhibits != null) Destroy(exhibits.gameObject);
        exhibits = null;
        Seller = null;
        DisplayCount = 0;
        showroomProbes = null;
        meetEngine = null;
    }

    void UpdateMeeting(Vector3 eye)
    {
        Vector3 source = meetEngine.transform.position;
        if ((eye - source).sqrMagnitude > 32 * 32) return;
        meetEngine.volume = .52f * NeonGameSettings.WorldAudioVolume;
        if (Time.time >= nextListeningSession && (eye - source).sqrMagnitude < 22 * 22)
        {
            if (meetEngine.clip != null) meetEngine.Play();
            nextListeningSession = Time.time + 85;
        }
        for (int i = 0; i < meetingGuests.Length; i++)
        {
            var guest = meetingGuests[i];
            if (guest == null) continue;
            Vector3 look = !meetEngine.isPlaying && (eye - guest.position).sqrMagnitude < 8 * 8 ? eye : source;
            Vector3 direction = Vector3.ProjectOnPlane(look - guest.position, Vector3.up);
            if (direction.sqrMagnitude > .2f)
                guest.rotation = Quaternion.RotateTowards(guest.rotation, Quaternion.LookRotation(direction), 70f * Time.deltaTime);
        }
    }

    internal void SetExhibitRendering(bool visible)
    {
        if (exhibits == null || !NeonSaveSystem.IsDiagnosticRun) return;
        foreach (Transform child in exhibits)
            if (child.name.StartsWith("Exhibition only / ", System.StringComparison.Ordinal))
                foreach (var renderer in child.GetComponentsInChildren<Renderer>())
                    renderer.forceRenderingOff = !visible;
    }
}

internal sealed class NeonDealerSeller : MonoBehaviour
{
    private static readonly List<NeonDealerSeller> Active = new List<NeonDealerSeller>();
    internal NeonDestinations.Site Site { get; private set; }
    internal bool IdlePlaying { get; private set; }

    internal void Initialize(NeonDestinations.Site site, NeonCharacterPresence presence)
    {
        Site = site;
        gameObject.name = site.Seller + " / " + site.Name;
        presence.Stand();
        IdlePlaying = presence.HasIdle;
        var capsule = gameObject.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(0, presence.Height * .5f, 0);
        capsule.radius = .25f;
        capsule.height = presence.Height;
    }

    private void OnEnable() => Active.Add(this);
    private void OnDisable() => Active.Remove(this);

    internal static NeonDealerSeller Nearby(Camera camera, Transform walker)
    {
        if (camera == null || walker == null) return null;
        Vector3 origin = camera.transform.position;
        float nearest = 3.15f * 3.15f;
        NeonDealerSeller selected = null;
        foreach (NeonDealerSeller seller in Active)
        {
            if (seller.Site == null) continue;
            Vector3 chest = seller.transform.position + Vector3.up * 1.28f;
            Vector3 delta = chest - origin;
            float distance = delta.sqrMagnitude;
            if (distance >= nearest || Vector3.Dot(camera.transform.forward, delta.normalized) < .57f) continue;
            if (Physics.Linecast(origin, chest, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                !hit.transform.IsChildOf(seller.transform) && !hit.transform.IsChildOf(walker)) continue;
            nearest = distance;
            selected = seller;
        }
        return selected;
    }
}
