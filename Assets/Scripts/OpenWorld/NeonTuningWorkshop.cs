using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// A separate drive-in workshop beside the existing north-south road. The
// original villa, road, terrain and garage transition stay untouched.
public sealed class NeonTuningWorkshop : MonoBehaviour
{
    public static Vector3 BayCenter => NeonExactPoiLayout.Workshop(new Vector3(-43f, .1f, -90f));
    public static Vector3 ExitCenter => NeonExactPoiLayout.Workshop(new Vector3(-30f, .09f, -90f));
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Light> lights = new List<Light>();
    private Transform player;
    private Transform southDoor, northDoor;
    private float gateOpen;
    public float GateOpenFraction => gateOpen;
    private static bool firstSceneSeen;

    // The entire marked bay is inside the shell. The car's centre must be on
    // this bay, not on the adjoining road or villa garage, to start tuning.
    public static bool IsAtEntrance(Vector3 position)
    {
        position=NeonExactPoiLayout.WorkshopSource(position);
        return position.x >= -48f && position.x <= -38f &&
               position.z >= -94f && position.z <= -86f &&
               position.y >= -.2f && position.y <= 3f;
    }

    // A fast car can cross the entire bay between rendered frames. Test the
    // swept segment so the workshop opens even when neither endpoint is inside.
    public static bool CrossedEntrance(Vector3 from, Vector3 to)
    {
        var bay = NeonExactPoiLayout.Workshop(new Bounds(new Vector3(-43f, 1.4f, -90f), new Vector3(10f, 3.2f, 8f)));
        Vector3 delta = to - from;
        float length = delta.magnitude;
        return length > .001f && bay.IntersectRay(new Ray(from, delta / length), out float distance) && distance <= length;
    }

    // The workbench stands on the back wall; its interaction area is in
    // front of it. E is prioritized for the bench where car ranges overlap.
    public static bool IsAtWorkBench(Vector3 position)
    {
        position=NeonExactPoiLayout.WorkshopSource(position);
        return position.x >= -47f && position.x <= -41f &&
               position.z >= -85f && position.z <= -80f &&
               position.y >= -.2f && position.y <= 3f;
    }

    // AfterSceneLoad callbacks alone only run on the first scene at startup.
    // Subscribe before that first load so a later scene reload also recreates
    // the workshop; remove first to avoid duplicate subscriptions with domain
    // reload disabled in the Editor.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        firstSceneSeen = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        bool isReload = firstSceneSeen;
        firstSceneSeen = true;
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (FindInScene<NeonTuningWorkshop>(scene) == null)
        {
            var workshop = new GameObject("Neon tuning workshop");
            SceneManager.MoveGameObjectToScene(workshop, scene);
            workshop.AddComponent<NeonTuningWorkshop>();
        }
        // Existing bootstrap methods handle the first scene at startup. Recreate
        // only their missing instances on later scene loads, with the walking
        // component installed before the transition that depends on it.
        if (!isReload) return;
        var car = FindInScene<PrototypeCarController>(scene);
        if (car != null)
        {
            if (car.GetComponent<GarageFirstPerson>() == null) car.gameObject.AddComponent<GarageFirstPerson>();
            if (car.GetComponent<GarageWorkshopInteractions>() == null) car.gameObject.AddComponent<GarageWorkshopInteractions>();
            if (car.GetComponent<VillaGarageTransition>() == null) car.gameObject.AddComponent<VillaGarageTransition>();
            if (car.GetComponent<GarageVehicleUI>() == null) car.gameObject.AddComponent<GarageVehicleUI>();
            if (car.GetComponent<M4F82FmodEngine>() == null) car.gameObject.AddComponent<M4F82FmodEngine>();
            if (car.GetComponent<NeonM4EngineAudio>() == null) car.gameObject.AddComponent<NeonM4EngineAudio>();
            if (car.GetComponent<M4ExhaustBubbles>() == null) car.gameObject.AddComponent<M4ExhaustBubbles>();
            // Engine recordings that are bootstrapped only once at startup.
            // Without these the menu reload left the Chiron (and C63 W204,
            // M3 E92 V22, G82 KCMIR0 banks) silent for the rest of the session.
            if (car.GetComponent<ChironEngineAudio>() == null) car.gameObject.AddComponent<ChironEngineAudio>();
            if (car.GetComponent<C63RVW204FmodEngine>() == null) car.gameObject.AddComponent<C63RVW204FmodEngine>();
            if (car.GetComponent<M3E92V22FmodEngine>() == null) car.gameObject.AddComponent<M3E92V22FmodEngine>();
            if (car.GetComponent<M4G82KCMIR0FmodEngine>() == null) car.gameObject.AddComponent<M4G82KCMIR0FmodEngine>();
        }
        if (FindInScene<GarageVehicleCollection>(scene) == null)
        {
            var collection = new GameObject("Garage vehicle collection");
            SceneManager.MoveGameObjectToScene(collection, scene);
            collection.AddComponent<GarageVehicleCollection>();
        }
        if (FindInScene<NeonVillaExterior>(scene) == null && GameObject.Find("Garage floor") != null)
        {
            var exterior = new GameObject("Villa exterior");
            SceneManager.MoveGameObjectToScene(exterior, scene);
            exterior.AddComponent<NeonVillaExterior>();
        }
    }

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T component = root.GetComponentInChildren<T>(true);
            if (component != null) return component;
        }
        return null;
    }

    private void Start()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null) player = car.transform;
        Build();
        if (GetComponent<NeonWorkshopStations>() == null) gameObject.AddComponent<NeonWorkshopStations>();
    }

    private Material Surface(string name, Color color, float metallic = 0f, float smoothness = .3f, bool emissive = false)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        var material = new Material(shader) { name = "Tuning workshop " + name, color = color };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (emissive)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 2f);
        }
        materials.Add(material);
        return material;
    }

    private void Build()
    {
        var concrete = Surface("concrete", new Color(.28f,.30f,.31f), .08f, .35f);
        var walls = Surface("walls", new Color(.20f,.22f,.23f), .1f);
        var steel = Surface("roof", new Color(.12f,.13f,.14f), .4f, .35f);
        var red = Surface("red", new Color(.53f,.045f,.04f), .25f, .4f);
        var bright = Surface("fixtures", new Color(.72f,.74f,.73f), .05f, .3f);
        // Plot: 85 x 75 m, with a 60 x 45 m hall. The original road stays clear.
        Box("Workshop forecourt", new Vector3(-57.5f,.045f,-87.5f), new Vector3(85f,.09f,75f), concrete, true);
        Box("Driveway apron", new Vector3(-11.5f,.045f,-75f), new Vector3(7f,.09f,9f), NeonRoadSurface.Shared, true);
        Box("Workshop floor", new Vector3(-67f,.075f,-100.5f), new Vector3(60f,.05f,45f), concrete, true);
        Box("Workshop rear wall", new Vector3(-97f,3.75f,-100.5f), new Vector3(.3f,7.5f,45f), walls, true);
        Box("Workshop south wall", new Vector3(-67f,3.75f,-123f), new Vector3(60f,7.5f,.3f), walls, true);
        Box("Workshop north wall", new Vector3(-67f,3.75f,-78f), new Vector3(60f,7.5f,.3f), walls, true);
        Box("Workshop roof", new Vector3(-67f,7.6f,-100.5f), new Vector3(60.2f,.2f,45.2f), steel, true);
        // The 12 m east-facing entrance remains aligned with the road approach.
        Box("Front south pier", new Vector3(-37f,3.75f,-109.5f), new Vector3(.35f,7.5f,27f), walls, true);
        Box("Front north pier", new Vector3(-37f,3.75f,-81f), new Vector3(.35f,7.5f,6f), walls, true);
        Box("Front header", new Vector3(-37f,6.2f,-90f), new Vector3(.35f,2.6f,12f), red, true);
        southDoor = MakeGateLeaf("Workshop gate south", -93f, steel);
        northDoor = MakeGateLeaf("Workshop gate north", -87f, steel);
        Box("Front fascia", new Vector3(-36.79f,5.05f,-100.5f), new Vector3(.08f,.35f,44.8f), red, false);
        Box("Work bench", new Vector3(-45f,.65f,-79.3f), new Vector3(2.6f,1.3f,1.0f), steel, true);
        foreach(float x in new[]{-90f,-80f,-70f,-60f,-50f,-40f})
            Box("Roof beam", new Vector3(x,7.15f,-100.5f), new Vector3(.22f,.38f,44.4f), steel, false);
        foreach(float x in new[]{-89f,-77f,-65f,-53f,-41f}) foreach(float z in new[]{-117f,-105f,-93f,-82f})
            Box("Ceiling luminaire", new Vector3(x,7.0f,z), new Vector3(2.4f,.055f,.16f), bright, false);
        AddLight("Bay light", new Vector3(-50f,6.6f,-90f), new Color(1f,.97f,.94f), 5f, 15f);
        AddLight("Entrance light", new Vector3(-37f,6.2f,-90f), new Color(1f,.96f,.92f), 3f, 12f);
    }

    private void Box(string name, Vector3 position, Vector3 size, Material material, bool collidable)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(transform, false);
        part.transform.position = NeonExactPoiLayout.Workshop(position);
        part.transform.localScale = size;
        part.GetComponent<Renderer>().sharedMaterial = material;
        if (!collidable) Destroy(part.GetComponent<Collider>());
    }

    private Transform MakeGateLeaf(string name, float z, Material material)
    {
        GameObject leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leaf.name = name;
        leaf.transform.SetParent(transform, false);
        leaf.transform.position = NeonExactPoiLayout.Workshop(new Vector3(-36.8f, 2.5f, z));
        leaf.transform.localScale = new Vector3(.20f, 5f, 5.96f);
        leaf.GetComponent<Renderer>().sharedMaterial = material;
        return leaf.transform;
    }

    private static bool NearGate(Vector3 position)
    {
        position=NeonExactPoiLayout.WorkshopSource(position);
        return position.x >= -52f && position.x <= -13f &&
               position.z >= -103f && position.z <= -68f && position.y >= -1f && position.y <= 5f;
    }

    private bool GateOccupied()
    {
        // Do not close on a vehicle or character crossing the doorway.
        Collider[] hits = Physics.OverlapBox(NeonExactPoiLayout.Workshop(new Vector3(-37f, 2.4f, -90f)),
            new Vector3(1.5f, 2.4f, 6f), Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider hit in hits)
            if (hit != null && !hit.transform.IsChildOf(transform) &&
                (hit.attachedRigidbody != null || hit is CharacterController)) return true;
        return false;
    }

    private void Update()
    {
        if (player == null)
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            if (car != null) player = car.transform;
        }
        var walker = player != null ? player.GetComponent<GarageFirstPerson>() : null;
        bool approach = player != null && NearGate(player.position);
        if (walker != null && walker.IsOnFoot && walker.PlayerTransform != null)
            approach |= NearGate(walker.PlayerTransform.position);
        bool shouldOpen = approach || GateOccupied();
        // Clear the vehicle entrance immediately, including high-speed approaches.
        bool vehicleApproach = player != null && NearGate(player.position) && (walker == null || !walker.IsOnFoot);
        gateOpen = vehicleApproach ? 1f : Mathf.MoveTowards(gateOpen, shouldOpen ? 1f : 0f, Time.deltaTime / 1.25f);
        if (southDoor != null) southDoor.position = NeonExactPoiLayout.Workshop(new Vector3(-36.8f, 2.5f, -93f - 6f * gateOpen));
        if (northDoor != null) northDoor.position = NeonExactPoiLayout.Workshop(new Vector3(-36.8f, 2.5f, -87f + 6f * gateOpen));
    }

    private void AddLight(string name, Vector3 position, Color color, float intensity, float range)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(transform, false);
        obj.transform.position = NeonExactPoiLayout.Workshop(position);
        var light = obj.AddComponent<Light>();
        light.type = LightType.Spot;
        light.spotAngle=110f; light.innerSpotAngle=75f;
        obj.transform.rotation=Quaternion.Euler(90f,0f,0f);
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        lights.Add(light);
    }

    private void LateUpdate()
    {
        bool near = player != null && (player.position - BayCenter).sqrMagnitude < 80f * 80f;
        foreach (Light light in lights) if (light != null) light.enabled = near;
    }

    private void OnDestroy()
    {
        foreach (Material material in materials) if (material != null) Destroy(material);
    }
}
