using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One physically anchored villa in the streamed world. Local floor-plan
// coordinates are transformed once; the player never crosses a scene portal.
public sealed class VillaInteriorEnvironment : MonoBehaviour
{
    public const float Level = 0f;
    public const float HouseElevation = 7.28f;
    public static Vector3 WorldOrigin => NeonExactPoiLayout.Home(new Vector3(-26f, 0f, 2f));
    public static readonly Quaternion WorldRotation = Quaternion.Euler(0f, -90f, 0f);
    public static Vector3 LocalToWorld(Vector3 point) => WorldOrigin + WorldRotation * point;
    public static Vector3 WorldToLocal(Vector3 point) => Quaternion.Inverse(WorldRotation) * (point - WorldOrigin);
    // Former lower-lobby save positions can lie in the newly closed central
    // opening or in the now-partitioned empty rear storey. Keep the player on
    // the same side of the old doorway, or bring them into the safe lobby.
    public static Vector3 ResolvePreviousLobbyFootPosition(Vector3 worldPosition)
    {
        Vector3 local=WorldToLocal(worldPosition);
        if(local.y<2f && Mathf.Abs(local.x)<1.5f && Mathf.Abs(local.z-14f)<.75f)
            local.z=local.z<14f ? 13.15f : 14.85f;
        if(local.y<1.5f && Mathf.Abs(local.x)<11.5f && local.z>=26f && local.z<42f)
        { local.x=0f; local.z=25.2f; }
        return LocalToWorld(local);
    }
    public static bool IsStairConnectorPosition(Vector3 worldPosition)
    {
        Vector3 local=WorldToLocal(worldPosition);
        return local.x>=3.8f && local.x<=9.2f && local.z>=14.1f && local.z<=25f && local.y>=0f && local.y<=HouseElevation+.3f;
    }
    // Temporary house-entry staging pose, clear even with all six positions occupied.
    public static Vector3 GarageEntry => LocalToWorld(new Vector3(0f, .8f, 0f));
    public static Vector3 GarageExitCenter => LocalToWorld(new Vector3(0f, 0f, -13f));
    public static Vector3 LiftCenter => LocalToWorld(new Vector3(0f, 0f, 3f));
    public static Vector3 DynoCenter => LocalToWorld(new Vector3(0f, 0f, -2f));
    public static Vector3 HouseSpawn => LocalToWorld(new Vector3(0f, HouseElevation + .06f, 20f));
    // Individually composed vehicle poses; the Sa Cala reference does not
    // establish measured original vehicle positions. Coordinates are metres.
    private static readonly Vector3[] LocalParkingPlaces = {
        new Vector3(-7.7f, .04f, 4f), new Vector3(-11.7f, .04f, -3.3f),
        new Vector3(-5.3f, .04f, -8.9f), new Vector3(2.4f, .04f, -6.9f),
        new Vector3(10.4f, .04f, -4f), new Vector3(8.2f, .04f, 3.7f),
        new Vector3(-3.5f, .04f, 9.25f), new Vector3(12.05f, .04f, 8.60f),
        // 2026-12-04: bays nine and ten - beside the house wall between bays seven and eight,
        // and in the free corner left of the gate. Both keep the gate lane and the house door clear.
        new Vector3(4.2f, .04f, 10.3f), new Vector3(-12.0f, .04f, -10.4f)
    };
    private static Vector3[] resolvedParkingPlaces;
    private static bool resolvedParkingRelocated;
    public static Vector3[] ParkingPlaces
    {
        get
        {
            bool relocated=NeonExactPoiLayout.Enabled;
            if(resolvedParkingPlaces==null||resolvedParkingRelocated!=relocated)
            {resolvedParkingPlaces=System.Array.ConvertAll(LocalParkingPlaces,LocalToWorld);resolvedParkingRelocated=relocated;}
            return resolvedParkingPlaces;
        }
    }
    private static readonly float[] ParkingYaw = { -32f, 72f, 33f, -28f, -65f, -34f, 0f, 22f, -8f, 62f };
    public static Quaternion ParkingRotation(int index)
    {
        return index >= 0 && index < ParkingYaw.Length ? WorldRotation * Quaternion.Euler(0f, ParkingYaw[index], 0f) : WorldRotation;
    }
    public Collider GarageFloor { get; private set; }
    public Transform HouseWingRoot { get; private set; }
    private readonly List<Material> generatedMaterials = new List<Material>();
    private readonly List<Texture2D> generatedTextures = new List<Texture2D>();
    private readonly List<Mesh> generatedMeshes = new List<Mesh>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= SceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += SceneLoaded;
    }

    private static void SceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (scene.path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity") EnsureCreated();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInOpenWorld()
    {
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity")
            EnsureCreated();
    }

    public static VillaInteriorEnvironment EnsureCreated()
    {
        var existing = FindFirstObjectByType<VillaInteriorEnvironment>();
        if (existing != null) return existing;
        var root = new GameObject("Villa Interior (world connected)");
        return root.AddComponent<VillaInteriorEnvironment>();
    }

    private Material MakeMaterial(string label, Color color, float smooth = .2f, float metallic = 0f, bool emission = false)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        var material = new Material(shader) { name = "Villa interior " + label, color = color };
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smooth);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (emission && material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 1.5f);
        }
        generatedMaterials.Add(material);
        return material;
    }

    private void Awake()
    {
        transform.SetPositionAndRotation(WorldOrigin, WorldRotation);
        var plaster = MakeMaterial("warm plaster", new Color(.88f,.86f,.82f), .12f);
        ApplyGalleryPlaster(plaster);
        var white = MakeMaterial("ceiling", new Color(.92f,.91f,.88f), .14f);
        // Real CC0 Poly Haven surface with normal and smoothness maps; the
        // former procedural surface remains a fallback if the asset is missing.
        var concrete = MakeGarageFloorMaterial();
        var stone = MakeMaterial("stone", new Color(.79f,.77f,.72f), .42f);
        var garageJoint = MakeMaterial("garage floor joint", new Color(.20f,.225f,.23f), .25f);
        var wallPanel = MakeMaterial("garage wall panels", new Color(.23f,.27f,.30f), .44f, .12f);
        var showroomWall = MakeMaterial("showroom wall", new Color(.76f,.77f,.76f), .28f);
        ApplyGalleryStone(showroomWall, new Vector2(8f, 2f));
        var black = MakeMaterial("charcoal", new Color(.055f,.065f,.07f), .35f, .15f);
        var steel = MakeMaterial("brushed steel", new Color(.35f,.39f,.40f), .6f, .65f);
        var wood = MakeMaterial("walnut", new Color(.22f,.12f,.065f), .28f);
        var showroomWood = MakeMaterial("showroom walnut", new Color(.22f,.12f,.065f), .32f);
        ApplyWoodTexture(showroomWood);
        var leather = MakeMaterial("sand leather", new Color(.79f,.76f,.69f), .28f);
        var green = MakeMaterial("foliage", new Color(.10f,.24f,.12f), .13f);
        var accent = MakeMaterial("brass", new Color(.55f,.40f,.19f), .55f, .65f);
        var glow = MakeMaterial("warm light", new Color(1f,.85f,.61f), .5f, 0f, true);
        var diffuser = MakeMaterial("showroom diffuser", new Color(.76f,.68f,.55f), .32f, 0f, true);
        var ceilingInset = MakeMaterial("warm recessed plaster", new Color(.78f,.74f,.67f), .18f);
        var coolGlow = MakeMaterial("garage light", new Color(.72f,.85f,1f), .5f, 0f, true);
        var panelGlow = MakeMaterial("LED diffuser", new Color(.88f,.95f,1f), .45f, 0f, true);
        // Emission is kept below clipping; the local lights illuminate the cars.
        SetLocalEmission(diffuser, new Color(.25f,.21f,.16f));
        SetLocalEmission(panelGlow, new Color(.32f,.30f,.26f));
        var windows = MakeMaterial("night glass", new Color(.045f,.10f,.12f), .85f, .1f);

        // The floor is also the common bounds anchor for the foot controller.
        var garageFloor = Box("Villa Interior Garage Floor", new Vector3(0,-.04f,0), new Vector3(32f,.16f,28f), concrete, true);
        GarageFloor = garageFloor.GetComponent<Collider>();
        Box("Garage ceiling", new Vector3(0,5.5f,0), new Vector3(32.3f,.25f,28.2f), white, true);
        Box("Garage west wall", new Vector3(-16f,2.75f,0), new Vector3(.3f,5.5f,28f), showroomWall, true);
        Box("Garage east wall", new Vector3(16f,2.75f,0), new Vector3(.3f,5.5f,28f), showroomWall, true);
        // The entrance is 8 m wide; a transition handles driving back outside.
        Box("Garage entrance left", new Vector3(-10f,2.75f,-14), new Vector3(12f,5.5f,.3f), plaster, true);
        Box("Garage entrance right", new Vector3(10f,2.75f,-14), new Vector3(12f,5.5f,.3f), plaster, true);
        Box("Garage entrance lintel", new Vector3(0,4.75f,-14), new Vector3(8f,1.5f,.3f), black, true);
        Box("Entrance frame L", new Vector3(-4.15f,2.2f,-13.82f), new Vector3(.16f,4.4f,.14f), accent, false);
        Box("Entrance frame R", new Vector3(4.15f,2.2f,-13.82f), new Vector3(.16f,4.4f,.14f), accent, false);
        Box("Entrance header", new Vector3(0,4.35f,-13.82f), new Vector3(8.4f,.12f,.14f), accent, false);
        // A short, enclosed threshold hides the sky beyond the interior while
        // leaving space for the drive-out transition in the central aisle.
        // Keep the open vehicle threshold aligned with the existing world gate.
        Box("Garage exit threshold", new Vector3(0,-.04f,-14.35f), new Vector3(8f,.16f,.7f), concrete, true);
        // No end wall: the real exterior gate is at the garage mouth.
        Box("Exit vestibule light", new Vector3(0,4.28f,-16f), new Vector3(4f,.04f,.1f), coolGlow, false);
        // Single, human-scale automatic passage. The vehicle gate stays intact.
        Box("Garage dividing wall left", new Vector3(-12.375f,2.75f,14), new Vector3(7.25f,5.5f,.3f), showroomWall, true);
        Box("Garage dividing wall right", new Vector3(4.375f,2.75f,14), new Vector3(23.25f,5.5f,.3f), showroomWall, true);
        Box("Garage dividing lintel", new Vector3(-8f,4.025f,14), new Vector3(1.5f,2.95f,.3f), showroomWall, true);
        Box("House passage trim L", new Vector3(-8.80f,1.275f,13.82f), new Vector3(.10f,2.55f,.1f), accent, false);
        Box("House passage trim R", new Vector3(-7.20f,1.275f,13.82f), new Vector3(.10f,2.55f,.1f), accent, false);
        Box("House passage trim top", new Vector3(-8f,2.60f,13.82f), new Vector3(1.70f,.10f,.1f), accent, false);
        var leftHinge = new GameObject("House passage left hinge").transform;
        leftHinge.SetParent(transform, false); leftHinge.localPosition = new Vector3(-8.65f, 0f, 14f);
        var leftLeaf = Box("House passage left door", new Vector3(-7.95f,1.30f,14f), new Vector3(1.30f,2.44f,.12f), showroomWood, true);
        leftLeaf.transform.SetParent(leftHinge, true);
        gameObject.AddComponent<NeonVillaDoor>().Initialize(leftHinge, leftLeaf.GetComponent<BoxCollider>());

        // The reference uses an uninterrupted plaster ceiling with a broad,
        // shallow warm recess. Hanging lamps supply the identifiable rhythm.
        Box("Sa Cala ceiling recess", new Vector3(0,5.34f,0), new Vector3(24.0f,.05f,24.0f), ceilingInset, false);
        foreach (float side in new[] { -1f, 1f })
        {
            Box("Sa Cala ceiling cove edge", new Vector3(side*12.05f,5.30f,0), new Vector3(.08f,.08f,24.0f), white, false);
            Box("Sa Cala wall skirting", new Vector3(side*15.78f,.20f,0), new Vector3(.06f,.25f,27.4f), black, false);
        }
        // Deep red plaster reads as a continuous architectural surface rather
        // than a row of framed showroom advertisements. Colliders stay local.
        var galleryRed = MakeMaterial("Sa Cala continuous red plaster", new Color(.47f,.065f,.055f), .25f);
        ApplyGalleryPlaster(galleryRed);
        foreach (float side in new[] { -1f, 1f })
            Box("Sa Cala continuous red side wall", new Vector3(side*15.80f,2.7f,0),
                new Vector3(.045f,4.65f,27.3f), galleryRed, false);
        // Real walnut-textured pilaster strips break up the long red surfaces
        // and give the asymmetric gallery a human scale without parking mats.
        foreach(float side in new[]{-1f,1f}) foreach(float z in new[]{-11f,-5.5f,0f,5.5f,11f})
            Box("Sa Cala walnut wall pilaster",new Vector3(side*15.72f,2.7f,z),
                new Vector3(.08f,4.6f,.14f),showroomWood,false);

        // Sa Cala's garage uses pale branching supports and red feature walls.
        var garageRed = MakeMaterial("Sa Cala red garage", new Color(.47f,.065f,.055f), .25f);
        ApplyGalleryPlaster(garageRed);
        foreach (float side in new[] { -1f, 1f })
        {
            if(side<0f)
            {
                // Split the finish around the relocated single-door opening.
                Box("Sa Cala house-end red panel",new Vector3(-10.15f,2.75f,13.64f),new Vector3(2.7f,4.5f,.035f),garageRed,false);
                Box("Sa Cala house-end red panel",new Vector3(-5.35f,2.75f,13.64f),new Vector3(3.7f,4.5f,.035f),garageRed,false);
            }
            else Box("Sa Cala house-end red panel",new Vector3(7.5f,2.75f,13.64f),new Vector3(8f,4.5f,.035f),garageRed,false);
            Box("Sa Cala entry-end red panel", new Vector3(side*8f,2.75f,-13.64f), new Vector3(7.4f,4.5f,.035f), garageRed, false);
            Box("Sa Cala entry lower trim", new Vector3(side*8f,.40f,-13.58f),
                new Vector3(7.4f,.07f,.06f), steel, false);
        }
        BuildGarageArches(white);
        // Keep the complete existing house together without changing its pose.
        // BuildHouse uses shared garage helpers, so adopt only the children that
        // it creates after it has completed, preserving their world transforms.
        HouseWingRoot = new GameObject("HouseWingRoot").transform;
        HouseWingRoot.SetParent(transform, false);
        int firstHouseChild = transform.childCount;
        BuildHouse(plaster, white, stone, wood, leather, black, steel, accent, glow, windows, green);
        while (transform.childCount > firstHouseChild)
            transform.GetChild(firstHouseChild).SetParent(HouseWingRoot, true);
        HouseWingRoot.localPosition = Vector3.up * HouseElevation;
        BuildPhysicalConnector(stone, black, steel);
        gameObject.AddComponent<NeonVillaArchitecturalFinish>();

        // Downward spots illuminate paint and floor without washing out the
        // pale ceiling. The lights remain local to this separate garage.
        foreach (Vector3 place in LocalParkingPlaces)
            GarageDownlight(new Vector3(place.x,5.05f,place.z));
        // Two low, warm fills gently lift the red walls and cabin details.
        PointLight(new Vector3(-8f,1.8f,1f), new Color(1f,.88f,.72f), 8f, 14f);
        PointLight(new Vector3(8f,1.8f,1f), new Color(1f,.88f,.72f), 8f, 14f);
        SpotFill(new Vector3(-8f,2.0f,5f), new Vector3(-8f,1.0f,0f));
        SpotFill(new Vector3(8f,2.0f,5f), new Vector3(8f,1.0f,0f));
        PointLight(new Vector3(-5,HouseElevation + 4.5f,24), new Color(1f,.80f,.57f), 5, 16).transform.SetParent(HouseWingRoot, true);
        PointLight(new Vector3(6,HouseElevation + 4.5f,24), new Color(1f,.85f,.67f), 5, 16).transform.SetParent(HouseWingRoot, true);
        CreateGarageReflectionProbe();
        HouseWingRoot.gameObject.AddComponent<SaCalaFurniture>();
        HouseWingRoot.gameObject.AddComponent<NeonVillaPremiumDetails>();
        HouseWingRoot.gameObject.AddComponent<SaCalaLivingFinish>();
        HouseWingRoot.gameObject.AddComponent<SaCalaRoomDetails>();
        HouseWingRoot.gameObject.AddComponent<SaCalaTerraceDetails>();
        HouseWingRoot.gameObject.AddComponent<NeonVillaBalconyDoor>();
        HouseWingRoot.gameObject.AddComponent<SaCalaLoungeSofa>();
        gameObject.AddComponent<SaCalaGaragePanorama>();
        gameObject.AddComponent<SaCalaGarageBrickwork>();
        gameObject.AddComponent<SaCalaGarageRibbedFloor>();
        gameObject.AddComponent<SaCalaGaragePendantDetails>();
        HouseWingRoot.gameObject.AddComponent<SaCalaBedroomFurnishings>();
        HouseWingRoot.gameObject.AddComponent<SaCalaTerraceLoungers>();
        HouseWingRoot.gameObject.AddComponent<SaCalaDiningRug>();
        // 2026-12-04: CC0 furnishing layer (bundle neonvillen); the living floor top is .04 above HouseWingRoot.
        NeonVillaEinrichtung.Mount(HouseWingRoot, "SaCala", new Vector3(0f, .04f, 0f));
    }

    private Material MakeGarageFloorMaterial()
    {
        Material asset = Resources.Load<Material>("SaCalaGarageFloor");
        if (asset == null)
        {
            var fallback = MakeMaterial("garage concrete", new Color(.44f,.44f,.43f), .55f, .02f);
            ApplyGarageFloorTexture(fallback);
            return fallback;
        }
        // Clone so local tint/tiling never alters the shared project asset.
        var result = new Material(asset) { name = "Villa garage finished stone" };
        // Polished neutral stone and the existing normal map reflect the
        // muted charcoal floor in the Sa Cala reference.
        result.color = new Color(.72f,.75f,.76f);
        Vector2 scale = new Vector2(16f,14f);
        result.mainTextureScale = scale;
        if (result.HasProperty("_BumpMap")) result.SetTextureScale("_BumpMap", scale);
        if (result.HasProperty("_MetallicGlossMap")) result.SetTextureScale("_MetallicGlossMap", scale);
        if (result.HasProperty("_Smoothness")) result.SetFloat("_Smoothness", .72f);
        if (result.HasProperty("_BumpScale")) result.SetFloat("_BumpScale", .30f);
        generatedMaterials.Add(result);
        return result;
    }

    private static void ApplyGalleryPlaster(Material material)
    {
        // The existing Poly Haven facade resource is CC0; keep the tint local.
        var diffuse = Resources.Load<Texture2D>("Phase4Facade/textures/modular_urban_apartments_facade_plaster_diff_1k");
        if (diffuse == null) return;
        material.mainTexture = diffuse;
        material.mainTextureScale = new Vector2(2f, 1f);
    }

    private static void ApplyGalleryStone(Material material, Vector2 scale)
    {
        // CC0 Poly Haven marble_01 is already used by the villa room assets.
        var stone = Resources.Load<Texture2D>("SaCalaRoomDetails/Marble01/marble_01_diff_1k");
        if (stone == null) return;
        material.mainTexture = stone;
        material.mainTextureScale = scale;
    }

    private void BuildGalleryStoneInlays(Material trim)
    {
        // Flush visual stone, with no collider or raised platform: vehicles and
        // the CharacterController still use the original, unchanged floor.
        var finish = MakeMaterial("garage gallery stone inlays", new Color(.67f,.69f,.72f), .42f);
        ApplyGalleryStone(finish, Vector2.one);
        if (finish.mainTexture == null) return;
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        foreach (Vector3 bay in ParkingPlaces)
            AppendGalleryFloorQuad(vertices, uv, triangles, bay.x - 2.04f, bay.x + 2.04f,
                                   bay.z - 3.10f, bay.z + 3.10f, 2f, 3f);
        // A central visiting route visually joins the door to the car row.
        AppendGalleryFloorQuad(vertices, uv, triangles, -1.8f, 1.8f, 3.30f, 12.85f, 2f, 4.5f);
        var mesh = new Mesh { name = "Villa gallery stone floor inlays" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        var surface = new GameObject("Villa gallery flush stone inlays");
        surface.transform.SetParent(transform, false);
        surface.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = surface.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = finish;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
        // Thin metallic edge lines are also render-only meshes, never colliders.
        var edgeVertices = new List<Vector3>();
        var edgeUv = new List<Vector2>();
        var edgeTriangles = new List<int>();
        foreach (float side in new[] { -1f, 1f })
            AppendGalleryFloorQuad(edgeVertices, edgeUv, edgeTriangles,
                                   side*1.80f-.0175f, side*1.80f+.0175f,
                                   3.30f, 12.85f, 1f, 4f, .052f);
        var edgeMesh = new Mesh { name = "Villa gallery walkway edge inlays" };
        edgeMesh.SetVertices(edgeVertices); edgeMesh.SetUVs(0, edgeUv); edgeMesh.SetTriangles(edgeTriangles, 0);
        edgeMesh.RecalculateNormals(); edgeMesh.RecalculateBounds();
        generatedMeshes.Add(edgeMesh);
        var edges = new GameObject("Villa gallery walkway edge inlays");
        edges.transform.SetParent(transform, false);
        edges.AddComponent<MeshFilter>().sharedMesh = edgeMesh;
        var edgeRenderer = edges.AddComponent<MeshRenderer>();
        edgeRenderer.sharedMaterial = trim;
        edgeRenderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private static void AppendGalleryFloorQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
                                                float left, float right, float near, float far, float tilesX, float tilesZ,
                                                float height = .049f)
    {
        int first = vertices.Count;
        vertices.Add(new Vector3(left,height,near)); vertices.Add(new Vector3(right,height,near));
        vertices.Add(new Vector3(left,height,far)); vertices.Add(new Vector3(right,height,far));
        uv.Add(Vector2.zero); uv.Add(new Vector2(tilesX,0));
        uv.Add(new Vector2(0,tilesZ)); uv.Add(new Vector2(tilesX,tilesZ));
        triangles.Add(first); triangles.Add(first+2); triangles.Add(first+1);
        triangles.Add(first+1); triangles.Add(first+2); triangles.Add(first+3);
    }

    private void BuildGalleryStoneReturns()
    {
        var stone = MakeMaterial("garage entrance limestone", new Color(.76f,.78f,.80f), .32f);
        ApplyGalleryStone(stone, Vector2.one);
        if (stone.mainTexture == null) return;
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        foreach (float side in new[] { -1f, 1f })
        {
            AppendGalleryWallQuad(vertices, uv, triangles, side*4.32f, .34f, .42f, 4.96f);
            AppendGalleryWallQuad(vertices, uv, triangles, side*11.92f, .50f, .42f, 4.96f);
        }
        var mesh = new Mesh { name = "Villa gallery limestone entrance returns" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        var returns = new GameObject("Villa gallery stone entrance returns");
        returns.transform.SetParent(transform, false);
        returns.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = returns.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = stone;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
    }

    private static void AppendGalleryWallQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
                                               float centerX, float width, float bottom, float top)
    {
        // Slightly in front of the red wall; x remains outside the 8 m gate.
        int first = vertices.Count;
        const float z = -13.50f;
        vertices.Add(new Vector3(centerX-width*.5f,bottom,z)); vertices.Add(new Vector3(centerX+width*.5f,bottom,z));
        vertices.Add(new Vector3(centerX-width*.5f,top,z)); vertices.Add(new Vector3(centerX+width*.5f,top,z));
        uv.Add(Vector2.zero); uv.Add(new Vector2(.3f,0)); uv.Add(new Vector2(0,2f)); uv.Add(new Vector2(.3f,2f));
        triangles.Add(first); triangles.Add(first+1); triangles.Add(first+2);
        triangles.Add(first+1); triangles.Add(first+3); triangles.Add(first+2);
    }

    private static void SetLocalEmission(Material material, Color emission)
    {
        if (material != null && material.HasProperty("_EmissionColor"))
            material.SetColor("_EmissionColor", emission);
    }

    private void ApplyGarageFloorTexture(Material material)
    {
        // Small repeatable flecks make the large floor read as finished stone.
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        texture.name = "Villa garage stone detail";
        texture.wrapMode = TextureWrapMode.Repeat;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float grain = Mathf.PerlinNoise(x * .19f, y * .19f) * .13f + .87f;
            float speck = ((x * 73 + y * 151 + x * y * 17) % 173 == 0) ? .16f : 0f;
            float value = Mathf.Clamp01(grain + speck);
            texture.SetPixel(x, y, new Color(value, value, value, 1f));
        }
        texture.Apply(true, false);
        generatedTextures.Add(texture);
        material.mainTexture = texture;
        material.mainTextureScale = new Vector2(12f, 14f);
    }

    private void ApplyWoodTexture(Material material)
    {
        // Warm, understated grain avoids a flat single-colour wall finish.
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        texture.name = "Villa walnut grain";
        texture.wrapMode = TextureWrapMode.Repeat;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float wave = Mathf.Sin((x * .23f + Mathf.Sin(y * .05f) * .45f)) * .025f;
            float grain = Mathf.PerlinNoise(x * .11f, y * .012f) * .11f;
            float value = Mathf.Clamp01(.85f + grain + wave);
            texture.SetPixel(x, y, new Color(value, value, value, 1f));
        }
        texture.Apply(true, false);
        generatedTextures.Add(texture);
        material.mainTexture = texture;
        material.mainTextureScale = new Vector2(2f, 1f);
    }

    private void CeilingDisc(Vector3 position, float radius, Material rim, Material light)
    {
        // Primitive cylinders lie flush beneath the ceiling and have no collider.
        Disc("Showroom ceiling bezel", position, radius, rim);
        Disc("Showroom ceiling diffuser", position + Vector3.down * .025f, radius * .91f, light);
    }

    private void Disc(string name, Vector3 position, float radius, Material material)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        obj.name = name; obj.transform.SetParent(transform, false);
        obj.transform.localPosition = position;
        obj.transform.localScale = new Vector3(radius * 2f, .012f, radius * 2f);
        obj.GetComponent<Renderer>().sharedMaterial = material;
        Destroy(obj.GetComponent<Collider>());
    }

    private void BuildHouse(Material wall, Material white, Material stone, Material wood, Material leather, Material black, Material steel, Material brass, Material glow, Material window, Material green)
    {
        // The stairwell is recessed into the kitchen side of the house, leaving
        // the front-door sightline and the central living area unobstructed.
        Box("Villa living floor left", new Vector3(-2.585f,-.04f,23f), new Vector3(18.83f,.16f,18f), stone, true);
        Box("Villa living floor right", new Vector3(10.525f,-.04f,23f), new Vector3(2.95f,.16f,18f), stone, true);
        Box("Villa living floor behind stair", new Vector3(7.975f,-.04f,28.15f), new Vector3(2.3f,.16f,7.7f), stone, true);
        Box("Villa living ceiling", new Vector3(0,5.5f,23f), new Vector3(24.3f,.25f,18.1f), white, true);
        // The front door at z=18.8 needs a real opening in the house wall.
        // A shallow enclosed vestibule behind it avoids exposing the isolated
        // interior to the sky if the opened leaf is approached from inside.
        Box("Villa left wall south", new Vector3(-12f,2.75f,15.875f), new Vector3(.3f,5.5f,3.75f), wall, true);
        Box("Villa left wall north", new Vector3(-12f,2.75f,25.925f), new Vector3(.3f,5.5f,12.15f), wall, true);
        Box("Villa front doorway lintel", new Vector3(-12f,4.2f,18.8f), new Vector3(.3f,2.6f,2.1f), wall, true);
        Box("Villa front vestibule floor", new Vector3(-13.15f,-.04f,18.8f), new Vector3(2.3f,.16f,2.1f), stone, true);
        Box("Villa front vestibule side south", new Vector3(-13.15f,1.45f,17.7f), new Vector3(2.3f,2.9f,.1f), wall, true);
        Box("Villa front vestibule side north", new Vector3(-13.15f,1.45f,19.9f), new Vector3(2.3f,2.9f,.1f), wall, true);
        // The vestibule opens directly onto the physical exterior stair.
        Box("Villa front vestibule ceiling", new Vector3(-13.15f,2.95f,18.8f), new Vector3(2.3f,.1f,2.1f), white, true);
        // Open a four-metre terrace passage in the existing east wall.  The
        // remaining wall pieces and header stay physical; no garage coordinates move.
        Box("Villa right wall south", new Vector3(12f,2.75f,19f), new Vector3(.3f,5.5f,10f), wall, true);
        // A glazed opening reveals the real pool terrace while a solid,
        // invisible collider keeps the walkable entrance at z=26.5..30.5.
        Box("Terrace window sill wall", new Vector3(12f,.30f,25.25f), new Vector3(.3f,.6f,2.5f), wall, true);
        Box("Terrace window lintel wall", new Vector3(12f,4.75f,25.25f), new Vector3(.3f,1.5f,2.5f), wall, true);
        InvisibleBarrier("Terrace window safety", new Vector3(12f,2.3f,25.25f), new Vector3(.16f,3.4f,2.5f));
        Material realGlass = Resources.Load<Material>("NeonVillaOutlookGlass");
        if (realGlass != null) Box("Terrace real-world window", new Vector3(11.98f,2.3f,25.25f), new Vector3(.025f,3.35f,2.42f), realGlass, false);
        foreach (float z in new[] { 24.04f, 25.25f, 26.46f })
            Box("Terrace window upright", new Vector3(11.80f,2.3f,z), new Vector3(.09f,3.4f,.08f), black, false);
        foreach (float y in new[] { .62f, 3.98f })
            Box("Terrace window frame", new Vector3(11.80f,y,25.25f), new Vector3(.09f,.08f,2.48f), black, false);
        Box("Villa right wall north", new Vector3(12f,2.75f,31.25f), new Vector3(.3f,5.5f,1.5f), wall, true);
        Box("Terrace opening lintel", new Vector3(12f,4.75f,28.5f), new Vector3(.3f,1.5f,4f), wall, true);
        // A clear central passage connects the living room to private rooms.
        Box("Villa far wall left", new Vector3(-6.65f,2.75f,32f), new Vector3(10.7f,5.5f,.3f), wall, true);
        Box("Villa far wall right", new Vector3(6.65f,2.75f,32f), new Vector3(10.7f,5.5f,.3f), wall, true);
        Box("Private hallway lintel", new Vector3(0,4.25f,32f), new Vector3(2.6f,2.5f,.3f), wall, true);
        BuildPrivateRooms(wall, white, stone, wood, leather, black, steel, brass, glow);
        // Minimal pale finishes and an inset display wall stay clear of
        // the garage passage and existing furniture colliders.
        var linen = MakeMaterial("Ibiza linen", new Color(.91f,.89f,.84f), .18f);
        // The former opaque block artwork occupied the facade openings. The
        // new glazed wall provides actual views across the roof and bridge.

        // 13.12.2026: x = -4/4 lay on the facade glass and in the bridge opening (they floated in the air);
        // both now sit on the solid pier between them (x -2.5 .. 2.1).
        foreach (float x in new[] { -1.75f, 1.35f })
        {
            Box("Home wall sconce plate", new Vector3(x,2.3f,14.19f), new Vector3(.4f,.8f,.07f), wood, false);
            Box("Home wall sconce light", new Vector3(x,2.3f,14.24f), new Vector3(.12f,.55f,.04f), glow, false);
        }
        // Floor seams and skirting give the large floor a readable human scale.
        for (float x=-10f; x<=10f; x+=2f)
            Box("Living stone floor seam", new Vector3(x,.046f,23), new Vector3(.018f,.006f,18f), black, false);
        for (float z=16f; z<=30f; z+=2f)
            Box("Living stone floor seam", new Vector3(0,.047f,z), new Vector3(24f,.006f,.018f), black, false);
        Box("Living skirting left south", new Vector3(-11.82f,.16f,15.875f), new Vector3(.08f,.3f,3.75f), wood, false);
        Box("Living skirting left north", new Vector3(-11.82f,.16f,25.925f), new Vector3(.08f,.3f,12.15f), wood, false);
        Box("Living skirting right south", new Vector3(11.82f,.16f,20.25f), new Vector3(.08f,.3f,12.5f), wood, false);
        Box("Living skirting right north", new Vector3(11.82f,.16f,31.25f), new Vector3(.08f,.3f,1.5f), wood, false);
        BuildIbizaTerrace(white, stone, wood, black, steel);
        // The east glazing faces the live streamed world; no panorama texture
        // or auxiliary city camera is placed in the living room.
        // Left-side lounge, with circulation left clear across the centre.
        Box("Lounge rug", new Vector3(-6,.054f,24.5f), new Vector3(7f,.012f,5.5f), leather, false);
        Box("Sofa base", new Vector3(-7.2f,.46f,27f), new Vector3(5f,.55f,1.55f), leather, true);
        Box("Sofa back", new Vector3(-7.2f,.95f,27.65f), new Vector3(5f,.85f,.25f), leather, true);
        foreach (float x in new[] {-9.55f,-4.85f})
            Box("Sofa arm", new Vector3(x,.75f,27f), new Vector3(.3f,.75f,1.55f), leather, true);
        // Loose cushions and a woven border add detail to the existing sofa
        // and rug without changing their footprints.
        foreach (float x in new[] { -8.75f, -7.2f, -5.65f })
        {
            Box("Lounge seat cushion", new Vector3(x,.755f,27f), new Vector3(1.35f,.08f,1.25f), linen, false);
            Box("Lounge back cushion", new Vector3(x,1.05f,27.48f), new Vector3(1.3f,.48f,.13f), linen, false);
        }
        foreach (float z in new[] { 21.85f, 27.15f })
            Box("Lounge rug border", new Vector3(-6f,.065f,z), new Vector3(6.7f,.004f,.035f), brass, false);
        Box("Coffee table", new Vector3(-7.2f,.47f,24.5f), new Vector3(2.7f,.12f,1.2f), wood, true);
        Box("Coffee table book", new Vector3(-7.65f,.55f,24.45f), new Vector3(.62f,.035f,.42f), linen, false);
        Disc("Coffee table decorative bowl", new Vector3(-6.72f,.55f,24.5f), .22f, brass);
        foreach (float x in new[] {-8.25f,-6.15f})
            Box("Coffee table leg", new Vector3(x,.23f,24.5f), new Vector3(.08f,.46f,.9f), brass, false);
        Box("Media feature wall", new Vector3(-11.78f,2.1f,22), new Vector3(.06f,3.4f,6f), wood, false);
        Box("Media screen", new Vector3(-11.69f,2.2f,22), new Vector3(.06f,1.75f,3f), black, false);
        Box("Media low console", new Vector3(-11.25f,.38f,22), new Vector3(1.1f,.65f,4.3f), wood, true);
        // Dining and kitchen elements opposite the lounge.
        // The reference has a dark dining table and six pale chairs.
        Box("Dining rug", new Vector3(6.5f,.054f,25.5f), new Vector3(6.3f,.012f,5.1f), stone, false);
        Box("Dining tabletop", new Vector3(6.5f,.8f,25.5f), new Vector3(4.5f,.12f,2f), black, true);
        foreach (float x in new[] {4.65f,8.35f}) foreach (float z in new[] {24.75f,26.25f})
            Box("Dining table leg", new Vector3(x,.4f,z), new Vector3(.1f,.8f,.1f), black, false);
        foreach (float x in new[] {5f,6.5f,8f}) foreach (float z in new[] {23.95f,27.05f})
        {
            Box("Dining chair seat", new Vector3(x,.45f,z), new Vector3(.75f,.12f,.75f), leather, true);
            Box("Dining chair back", new Vector3(x,.87f,z+(z<25.5f?-.32f:.32f)), new Vector3(.75f,.75f,.1f), leather, false);
        }
        // Finish the kitchen before the city-facing aperture at z=24.04.
        // The old backsplash overlapped the window and masked its sightline.
        Box("Kitchen low cabinet", new Vector3(10.95f,.57f,20.65f), new Vector3(1.7f,1.1f,6.6f), white, true);
        Box("Kitchen stone counter", new Vector3(10.92f,1.16f,20.65f), new Vector3(1.8f,.1f,6.7f), white, false);
        Box("Kitchen backsplash", new Vector3(11.80f,1.8f,20.65f), new Vector3(.05f,1.2f,6.6f), black, false);
        foreach (float z in new[] {18.4f,20.0f,21.6f,23.2f})
        {
            Box("Cabinet face", new Vector3(10.07f,.55f,z), new Vector3(.04f,.95f,1.45f), linen, false);
            Box("Kitchen cabinet pull", new Vector3(10.035f,.91f,z), new Vector3(.025f,.035f,.65f), brass, false);
        }
        Box("Kitchen sink inset", new Vector3(10.85f,1.22f,19.1f), new Vector3(.72f,.02f,.95f), steel, false);
        Box("Kitchen faucet", new Vector3(11.33f,1.40f,19.1f), new Vector3(.06f,.42f,.06f), steel, false);
        Box("Kitchen faucet spout", new Vector3(11.13f,1.60f,19.1f), new Vector3(.42f,.06f,.06f), steel, false);
        Box("Kitchen cooktop", new Vector3(10.88f,1.22f,22f), new Vector3(1.0f,.02f,1.2f), black, false);
        foreach (float z in new[] { 21.7f, 22.3f }) foreach (float x in new[] { 10.65f, 11.12f })
            Disc("Kitchen burner", new Vector3(x,1.24f,z), .17f, steel);
        foreach (float x in new[] {-9f,-6f,-3f,3f,6f,9f})
            Box("Living ceiling light", new Vector3(x,5.34f,23), new Vector3(.08f,.04f,5f), glow, false);
        foreach (float x in new[] {-10.5f,10.5f})
        {
            Box("Planter", new Vector3(x,.35f,29.3f), new Vector3(.8f,.65f,.8f), brass, true);
            Box("Planter stem", new Vector3(x,1.15f,29.3f), new Vector3(.09f,1.3f,.09f), wood, false);
            for (int i=0;i<3;i++)
                Box("Planter foliage", new Vector3(x+(i-1)*.28f,1.6f+i*.22f,29.3f), new Vector3(.68f,.6f,.6f), green, false);
        }
    }

    // The private wing is behind the existing living area, leaving the garage,
    // parking bays, spawn and central route untouched. Openings are 2 m wide.
    private void BuildPrivateRooms(Material wall, Material white, Material stone, Material wood,
                                   Material leather, Material black, Material steel, Material brass, Material glow)
    {
        Box("Private wing floor", new Vector3(0,-.04f,37f), new Vector3(24f,.16f,10f), stone, true);
        Box("Private wing ceiling", new Vector3(0,3.2f,37f), new Vector3(24f,.25f,10f), white, true);
        Box("Private wing left wall", new Vector3(-12f,2.75f,37f), new Vector3(.3f,5.5f,10f), wall, true);
        Box("Private wing right wall", new Vector3(12f,2.75f,37f), new Vector3(.3f,5.5f,10f), wall, true);
        Box("Private wing rear wall", new Vector3(0,2.75f,42f), new Vector3(24f,5.5f,.3f), wall, true);
        foreach (float side in new[] { -1f, 1f })
        {
            Box("Hall partition front", new Vector3(side*2f,2.75f,33.5f), new Vector3(.2f,5.5f,3f), wall, true);
            Box("Hall partition rear", new Vector3(side*2f,2.75f,40f), new Vector3(.2f,5.5f,4f), wall, true);
            Box("Private room doorway lintel", new Vector3(side*2f,4.25f,36.5f), new Vector3(.2f,2.5f,3f), wall, true);
            Box("Private room doorway trim", new Vector3(side*2.12f,3.02f,36.5f), new Vector3(.08f,.08f,3f), wood, false);
            Box("Hall ceiling strip", new Vector3(side*1.45f,3.04f,37f), new Vector3(.08f,.04f,8f), glow, false);
        }

        // Bedroom furnishings are offset from the opening and circulation route.
        Box("Bedroom rug", new Vector3(-7f,.052f,39f), new Vector3(6f,.01f,4.7f), leather, false);
        Box("Bedroom bed frame", new Vector3(-7f,.30f,40.3f), new Vector3(2.05f,.38f,2.2f), wood, true);
        Box("Bedroom mattress", new Vector3(-7f,.59f,40.3f), new Vector3(1.95f,.20f,2.1f), white, false);
        Box("Bedroom headboard", new Vector3(-7f,.95f,41.5f), new Vector3(2.25f,1.35f,.18f), leather, false);
        foreach (float x in new[] { -7.48f, -6.52f })
            Box("Bedroom pillow", new Vector3(x,.76f,40.96f), new Vector3(.70f,.14f,.45f), white, false);
        Box("Bedroom wardrobe", new Vector3(-11.2f,1.2f,39f), new Vector3(.70f,2.4f,2.8f), wood, true);
        Box("Bedroom bedside table", new Vector3(-5.55f,.42f,40.75f), new Vector3(.7f,.8f,.7f), wood, true);
        Box("Bedroom lamp", new Vector3(-5.55f,1.02f,40.75f), new Vector3(.25f,.4f,.25f), glow, false);

        // Bathroom fittings sit on the back wall, clear of the entrance.
        Box("Bathroom vanity", new Vector3(8.5f,.48f,41.25f), new Vector3(2.2f,.9f,.9f), wood, true);
        Box("Bathroom counter", new Vector3(8.5f,.98f,41.2f), new Vector3(2.3f,.1f,1.0f), white, false);
        Box("Bathroom basin", new Vector3(8.5f,1.07f,41.05f), new Vector3(1.1f,.12f,.65f), stone, false);
        Box("Bathroom mirror", new Vector3(8.5f,2.15f,41.81f), new Vector3(1.8f,1.3f,.04f), steel, false);
        Box("Bathroom shower tray", new Vector3(4.05f,.12f,40.95f), new Vector3(1.4f,.18f,1.6f), white, true);
        Box("Bathroom shower column", new Vector3(3.35f,1.45f,41.7f), new Vector3(.08f,2.3f,.08f), steel, false);
        Box("Bathroom shower head", new Vector3(3.7f,2.55f,41.7f), new Vector3(.7f,.06f,.45f), steel, false);
        Box("Bathroom toilet base", new Vector3(11f,.33f,38.9f), new Vector3(.65f,.6f,1.0f), white, true);
        Box("Bathroom toilet cistern", new Vector3(11.5f,.85f,38.9f), new Vector3(.3f,.8f,.8f), white, false);
        // Finish layers sit against existing surfaces; no extra colliders in walkways.
        var bedroomOak = MakeMaterial("bedroom oak", new Color(.38f,.24f,.14f), .30f);
        ApplyWoodTexture(bedroomOak);
        var linen = MakeMaterial("bed linen", new Color(.75f,.72f,.65f), .12f);
        var tile = MakeMaterial("bathroom porcelain", new Color(.71f,.70f,.65f), .35f);
        var grout = MakeMaterial("bathroom grout", new Color(.38f,.39f,.37f), .18f);
        var satin = MakeMaterial("satin nickel", new Color(.56f,.58f,.56f), .82f, .72f);
        var mirror = MakeMaterial("bathroom mirror", new Color(.48f,.55f,.57f), .97f, .8f);
        Box("Bedroom wood floor finish", new Vector3(-7f,.044f,37f), new Vector3(9.7f,.006f,9.7f), bedroomOak, false);
        for (float x = -11.7f; x <= -2.3f; x += .6f)
            Box("Bedroom floor board joint", new Vector3(x,.049f,37f), new Vector3(.014f,.004f,9.6f), black, false);
        // Vertical timber slats and soft brass lines frame the upholstered headboard.
        Box("Bedroom headboard wall", new Vector3(-7f,1.55f,41.82f), new Vector3(7.6f,3.0f,.05f), bedroomOak, false);
        for (float x = -10.55f; x <= -3.45f; x += .45f)
            Box("Bedroom headboard slat", new Vector3(x,1.55f,41.77f), new Vector3(.025f,2.9f,.025f), black, false);
        foreach (float x in new[] { -9.1f, -4.9f })
            Box("Bedroom wall reading light", new Vector3(x,2.0f,41.70f), new Vector3(.08f,.75f,.05f), glow, false);
        Box("Bed linen duvet", new Vector3(-7f,.71f,40.02f), new Vector3(1.88f,.11f,1.5f), linen, false);
        Box("Bed folded throw", new Vector3(-7f,.78f,39.45f), new Vector3(1.90f,.08f,.35f), leather, false);
        foreach (float x in new[] { -7.48f, -6.52f })
            Box("Bedroom cushion", new Vector3(x,.84f,40.82f), new Vector3(.60f,.16f,.35f), leather, false);
        foreach (float z in new[] { 37.98f, 38.66f, 39.34f, 40.02f })
        {
            Box("Wardrobe inset door", new Vector3(-10.84f,1.2f,z), new Vector3(.035f,2.25f,.63f), bedroomOak, false);
            Box("Wardrobe door handle", new Vector3(-10.80f,1.2f,z+.22f), new Vector3(.035f,.42f,.035f), brass, false);
        }
        Box("Bedside table drawer face", new Vector3(-5.55f,.49f,40.38f), new Vector3(.58f,.27f,.035f), bedroomOak, false);
        Box("Bedside table drawer pull", new Vector3(-5.55f,.49f,40.35f), new Vector3(.22f,.035f,.035f), brass, false);
        Box("Bedroom ceiling cove", new Vector3(-7f,3.02f,38.5f), new Vector3(7.8f,.035f,6.5f), wood, false);
        foreach (float x in new[] { -10.6f, -3.4f })
            Box("Bedroom cove light", new Vector3(x,2.97f,38.5f), new Vector3(.05f,.025f,6f), glow, false);

        // Large porcelain tiles, narrow grout and a feature wall define the wet area.
        Box("Bathroom porcelain floor", new Vector3(7f,.045f,37f), new Vector3(9.6f,.006f,9.7f), tile, false);
        for (float x = 2.4f; x <= 11.6f; x += 1f)
            Box("Bathroom floor grout", new Vector3(x,.050f,37f), new Vector3(.015f,.004f,9.6f), grout, false);
        for (float z = 32.2f; z <= 41.8f; z += 1f)
            Box("Bathroom floor grout", new Vector3(7f,.050f,z), new Vector3(9.5f,.004f,.015f), grout, false);
        Box("Bathroom tiled rear wall", new Vector3(7f,2f,41.82f), new Vector3(9.7f,4f,.04f), tile, false);
        for (float x = 2.4f; x <= 11.6f; x += 1f)
            Box("Bathroom wall grout vertical", new Vector3(x,2f,41.79f), new Vector3(.015f,4f,.015f), grout, false);
        for (float y = .5f; y <= 3.5f; y += .5f)
            Box("Bathroom wall grout horizontal", new Vector3(7f,y,41.79f), new Vector3(9.6f,.015f,.015f), grout, false);
        Box("Bathroom framed mirror", new Vector3(8.5f,2.10f,41.76f), new Vector3(1.84f,1.42f,.045f), black, false);
        Box("Bathroom mirror face", new Vector3(8.5f,2.10f,41.72f), new Vector3(1.70f,1.28f,.025f), mirror, false);
        Box("Bathroom mirror light", new Vector3(8.5f,2.86f,41.69f), new Vector3(1.65f,.05f,.05f), glow, false);
        Box("Bathroom basin rim", new Vector3(8.5f,1.12f,41.02f), new Vector3(1.2f,.08f,.72f), white, false);
        Box("Bathroom faucet upright", new Vector3(8.5f,1.28f,41.43f), new Vector3(.07f,.37f,.07f), satin, false);
        Box("Bathroom faucet spout", new Vector3(8.5f,1.46f,41.27f), new Vector3(.07f,.07f,.36f), satin, false);
        Box("Bathroom faucet lever", new Vector3(8.64f,1.17f,41.43f), new Vector3(.2f,.04f,.04f), satin, false);
        foreach (float x in new[] { 7.82f, 8.5f, 9.18f })
        {
            Box("Bathroom vanity front", new Vector3(x,.5f,40.77f), new Vector3(.62f,.75f,.035f), wood, false);
            Box("Bathroom vanity handle", new Vector3(x,.73f,40.73f), new Vector3(.32f,.035f,.035f), satin, false);
        }
        Box("Bathroom shower panel", new Vector3(3.33f,1.6f,40.95f), new Vector3(.025f,2.7f,1.6f), satin, false);
        Box("Bathroom shower mixer", new Vector3(3.38f,1.1f,41.4f), new Vector3(.2f,.12f,.3f), satin, false);
        Box("Bathroom towel rail", new Vector3(11.79f,1.5f,36.7f), new Vector3(.04f,.04f,1.3f), satin, false);
        Box("Bathroom folded towel", new Vector3(11.72f,1.25f,36.7f), new Vector3(.1f,.42f,.65f), linen, false);
        Box("Bedroom ceiling strip", new Vector3(-7f,3.04f,38f), new Vector3(5f,.04f,.08f), glow, false);
        Box("Bathroom ceiling strip", new Vector3(7f,3.04f,38f), new Vector3(5f,.04f,.08f), glow, false);
        PointLight(new Vector3(-7f,2.25f,38f), new Color(1f,.85f,.68f), 2f, 8f);
        PointLight(new Vector3(7f,2.25f,38f), new Color(1f,.92f,.80f), 2f, 8f);
    }
    // Keep only the front transverse arch seen from the house-side overview.
    // Its two reference columns flank the central driving aisle; the rear
    // half of the garage stays open without another support row.
    private void BuildGarageArches(Material material)
    {
        const float z = 4.8f;
        foreach (float x in new[] { 4.4f, -4.4f })
        {
            var support = Box("Sa Cala freestanding structural support", new Vector3(x, 2.0f, z),
                new Vector3(.7f, 3.92f, .7f), material, true);
            support.GetComponent<Renderer>().enabled = false;
            BuildGarageSupportShell(material, x, z);

            Vector2 origin = new Vector2(x, z);
            // Each pair meets at x=0: no branch ends freely inside the room.
            BuildGarageArchBranch(material, origin, new Vector2(0f, z),
                3.78f, 1.10f, "Sa Cala short arch branch");
            BuildGarageArchBranch(material, origin, new Vector2(Mathf.Sign(x) * 15.8f, z),
                3.78f, 1.10f, "Sa Cala long arch branch");
            // High wall bearings finish the frame without low wall posts at
            // the vehicle entrance or the automatic house door.
            Box("Sa Cala arch wall junction", new Vector3(Mathf.Sign(x) * 15.78f, 5.10f, z),
                new Vector3(.24f, .60f, 1.10f), material, false);
        }
    }

    private void BuildGarageSupportShell(Material material, float x, float z)
    {
        // Rounded cross sections keep the walk-level appearance aligned with
        // the .7 x .7 m collider. The head flares above 2.8 m.
        float[] heights = { .04f, 2.8f, 3.20f, 3.50f, 3.78f, 4.05f, 4.30f, 4.48f };
        float[] halfX = { .35f, .35f, .38f, .47f, .65f, .89f, 1.12f, 1.27f };
        float[] halfZ = { .35f, .35f, .37f, .40f, .44f, .48f, .52f, .53f };
        const int cornerSteps = 5, perimeter = 4 * cornerSteps;
        var vertices = new Vector3[heights.Length * perimeter];
        var triangles = new List<int>();
        for (int ring = 0; ring < heights.Length; ring++)
        {
            float radius = Mathf.Min(.19f, halfX[ring] * .45f, halfZ[ring] * .45f);
            for (int corner = 0; corner < 4; corner++)
            {
                float cx = (corner == 0 || corner == 3 ? 1f : -1f) * (halfX[ring] - radius);
                float cz = (corner < 2 ? 1f : -1f) * (halfZ[ring] - radius);
                for (int step = 0; step < cornerSteps; step++)
                {
                    float angle = (corner * 90f + step * 90f / (cornerSteps - 1)) * Mathf.Deg2Rad;
                    int index = ring * perimeter + corner * cornerSteps + step;
                    vertices[index] = new Vector3(cx + radius * Mathf.Cos(angle), heights[ring],
                                                  cz + radius * Mathf.Sin(angle));
                }
            }
            if (ring == heights.Length - 1) continue;
            for (int i = 0; i < perimeter; i++)
            {
                int next = (i + 1) % perimeter;
                int a = ring * perimeter + i, b = (ring + 1) * perimeter + i;
                int c = ring * perimeter + next, d = (ring + 1) * perimeter + next;
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(c); triangles.Add(b); triangles.Add(d);
            }
        }
        // Close the upper surface, which intersects the existing arch meshes.
        int top = (heights.Length - 1) * perimeter;
        for (int i = 1; i < perimeter - 1; i++)
        { triangles.Add(top); triangles.Add(top + i + 1); triangles.Add(top + i); }
        var mesh = new Mesh { name = "Sa Cala rounded structural support mesh" };
        mesh.vertices = vertices;
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        var shell = new GameObject("Sa Cala rounded structural support casing");
        shell.transform.SetParent(transform, false);
        shell.transform.localPosition = new Vector3(x, 0f, z);
        shell.AddComponent<MeshFilter>().sharedMesh = mesh;
        shell.AddComponent<MeshRenderer>().sharedMaterial = material;
    }

    private void BuildGarageArchBranch(Material material, Vector2 origin, Vector2 end,
                                       float startY, float width, string label)
    {
        const int segments = 36;
        Vector2 direction = end - origin;
        float length = direction.magnitude;
        var vertices = new Vector3[(segments + 1) * 4];
        var triangles = new List<int>();
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float x = length * t;
            float y = Mathf.Lerp(startY, 5.00f, Mathf.Sqrt(t));
            float height = Mathf.Lerp(.50f, .40f, t);
            int n = i * 4;
            vertices[n] = new Vector3(x, y, -width * .5f);
            vertices[n + 1] = new Vector3(x, y + height, -width * .5f);
            vertices[n + 2] = new Vector3(x, y, width * .5f);
            vertices[n + 3] = new Vector3(x, y + height, width * .5f);
            if (i == segments) continue;
            int[] faces = { n,n+4,n+1, n+1,n+4,n+5, n+2,n+3,n+6, n+3,n+7,n+6,
                            n,n+2,n+4, n+2,n+6,n+4, n+1,n+5,n+3, n+3,n+5,n+7 };
            for (int k = 0; k < faces.Length; k += 3)
            {
                triangles.Add(faces[k+2]); triangles.Add(faces[k+1]); triangles.Add(faces[k]);
            }
        }
        int last = segments * 4;
        triangles.AddRange(new[] { 0,2,1, 1,2,3,
            last,last+1,last+2, last+1,last+3,last+2 });
        var mesh = new Mesh { name = label + " mesh" };
        mesh.vertices = vertices;
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        var branch = new GameObject(label);
        branch.transform.SetParent(transform, false);
        branch.transform.localPosition = new Vector3(origin.x, 0f, origin.y);
        branch.transform.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, 0f);
        branch.AddComponent<MeshFilter>().sharedMesh = mesh;
        branch.AddComponent<MeshRenderer>().sharedMaterial = material;
    }
    // Real world balcony: the floor crosses the house wall at the same height.
    // Glass uses the existing serialized URP material; collider rails are solid.
    private void BuildIbizaTerrace(Material white, Material stone, Material wood, Material black, Material metal)
    {
        var deck = MakeMaterial("balcony limestone", new Color(.79f,.78f,.74f), .22f);
        ApplyGalleryStone(deck, new Vector2(4f, 4f));
        Material glass = Resources.Load<Material>("NeonVillaOutlookGlass");
        Box("City balcony floor", new Vector3(18f,-.04f,26f), new Vector3(12f,.16f,12f), deck, true);
        foreach (float z in new[] { 26.58f, 30.42f })
            Box("Balcony portal upright", new Vector3(12f,1.99f,z), new Vector3(.16f,4f,.12f), black, false);
        Box("Balcony portal header", new Vector3(12f,3.98f,28.5f), new Vector3(.16f,.13f,3.95f), black, false);
        Box("Balcony threshold", new Vector3(12f,.05f,28.5f), new Vector3(.45f,.02f,3.8f), metal, false);
        // Continuous colliders exceed the standing player height so jumping
        // cannot bypass an otherwise visually transparent balustrade.
        InvisibleBarrier("City balcony east safety", new Vector3(23.94f,1.15f,26f), new Vector3(.12f,2.3f,12f));
        InvisibleBarrier("City balcony south safety", new Vector3(18f,1.15f,20.06f), new Vector3(12f,2.3f,.12f));
        InvisibleBarrier("City balcony north safety", new Vector3(18f,1.15f,31.94f), new Vector3(12f,2.3f,.12f));
        foreach (float z in new[] {20.1f,22.1f,24.05f,26f,27.95f,29.9f,31.9f})
            Box("Balcony glass post", new Vector3(23.9f,.58f,z), new Vector3(.05f,1.16f,.05f), metal, false);
        foreach (float x in new[] {12.1f,14.1f,16.05f,18f,19.95f,21.9f,23.9f})
            foreach (float z in new[] {20.1f,31.9f})
                Box("Balcony end post", new Vector3(x,.58f,z), new Vector3(.05f,1.16f,.05f), metal, false);
        Box("Balcony edge cap", new Vector3(23.9f,1.16f,26f), new Vector3(.055f,.055f,11.8f), metal, false);
        foreach (float z in new[] {20.1f,31.9f})
            Box("Balcony end cap", new Vector3(18f,1.16f,z), new Vector3(11.8f,.055f,.055f), metal, false);
        if (glass != null)
        {
            Box("Balcony clear glass east", new Vector3(23.88f,.59f,26f), new Vector3(.025f,1.08f,11.7f), glass, false);
            foreach (float z in new[] {20.12f,31.88f})
                Box("Balcony clear glass end", new Vector3(18f,.59f,z), new Vector3(11.7f,1.08f,.025f), glass, false);
        }
        // Existing detailed CC0 loungers are placed by SaCalaTerraceLoungers.
    }

    // Switchback stair and upper bridge physically connect garage, living room
    // and the pre-existing roof. All step rises are below the controller stepOffset.
    private void BuildPhysicalConnector(Material stone, Material dark, Material metal)
    {
        // A real lower storey supports the residential wing and encloses the
        // switchback stair. The new upper wall frames the roof-bridge opening.
        foreach(float x in new[] {-12f,12f}) BuildLowerFacadeWindow(x,stone,metal);
        Box("Villa lower exterior rear",new Vector3(0f,HouseElevation*.5f,42f),
            new Vector3(24f,HouseElevation,.30f),stone,true);
        // Turn the once-empty lower storey into a finished entrance lobby.
        // The new local surfaces keep the existing door and circulation clear.
        var lobbyStone=MakeMaterial("stair lobby limestone",new Color(.84f,.82f,.77f),.38f);
        ApplyGalleryStone(lobbyStone,new Vector2(11.8f,13.8f));
        var stuccoTemplate=Resources.Load<Material>("VillaPremiumAssets/VillaFacadeStucco");
        var lobbyPlaster=stuccoTemplate!=null ? new Material(stuccoTemplate) { name="Villa stair lobby stucco" }
            : MakeMaterial("stair lobby warm plaster",new Color(.91f,.89f,.84f),.18f);
        if(stuccoTemplate!=null)
        {
            generatedMaterials.Add(lobbyPlaster);
            lobbyPlaster.color=new Color(.91f,.89f,.84f);
            lobbyPlaster.mainTextureScale=new Vector2(5f,2f);
            if(lobbyPlaster.HasProperty("_BumpMap"))lobbyPlaster.SetTextureScale("_BumpMap",new Vector2(5f,2f));
        }
        var stairWood=MakeMaterial("stair walnut",new Color(.56f,.38f,.24f),.30f);
        ApplyWoodTexture(stairWood);
        var treadStone=MakeMaterial("stair honed stone",new Color(.85f,.82f,.76f),.33f);
        ApplyGalleryStone(treadStone,Vector2.one);
        Box("Villa lower interior floor",new Vector3(0f,.015f,28f),
            new Vector3(23.7f,.03f,27.7f),lobbyStone,true);
        // A return wall defines the lobby; the passage is offset away from
        // the flights, so the stair no longer crosses in front of the door.
        Box("Stair lobby rear wall",new Vector3(0f,HouseElevation*.5f,26.45f),
            new Vector3(23.7f,HouseElevation,.20f),lobbyPlaster,true);
        // Join the lower wall to the upper storey; the previous unfilled band
        // exposed sky through the interior above the garage entrance.
        Box("Stair lobby upper wall transom",new Vector3(0f,6.39f,14f),
            new Vector3(24f,1.78f,.30f),lobbyPlaster,true);
        Box("Stair lobby side walnut feature",new Vector3(-11.82f,2.05f,19.2f),
            new Vector3(.04f,3.7f,7.6f),stairWood,false);
        foreach(float z in new[]{15.5f,17f,18.5f,20f,21.5f,23f})
            Box("Stair lobby side feature trim",new Vector3(-11.78f,2.05f,z),
                new Vector3(.035f,3.65f,.035f),metal,false);
        // Render-only finish on the house-facing side of the relocated garage
        // divider: the automatic leaf and its swept collision area stay clear.
        Box("Stair lobby entrance plaster",new Vector3(-10.3f,2.7f,14.18f),
            new Vector3(3f,5.25f,.025f),lobbyPlaster,false);
        Box("Stair lobby entrance plaster",new Vector3(2.3f,2.7f,14.18f),
            new Vector3(19f,5.25f,.025f),lobbyPlaster,false);
        Box("Stair lobby entrance skirting",new Vector3(-10.3f,.12f,14.23f),
            new Vector3(3f,.18f,.055f),stairWood,false);
        Box("Stair lobby entrance skirting",new Vector3(2.3f,.12f,14.23f),
            new Vector3(19f,.18f,.055f),stairWood,false);
        foreach(float x in new[]{-10f,-6f,-3f,3f,6f,9f})
            Box("Stair lobby entrance timber batten",new Vector3(x,2.65f,14.23f),
                new Vector3(.075f,4.95f,.045f),stairWood,false);
        foreach(float x in new[]{-8.83f,-7.17f})
            Box("Stair lobby door frame",new Vector3(x,1.3f,14.23f),
                new Vector3(.09f,2.6f,.09f),stairWood,false);
        Box("Stair lobby door header",new Vector3(-8f,2.6f,14.23f),
            new Vector3(1.75f,.09f,.09f),stairWood,false);
        // A timber feature wall softens the end of the lobby while preserving
        // the real wall and all existing sightlines through the garage door.
        Box("Stair lobby rear walnut panel",new Vector3(5.7f,2.15f,26.32f),
            new Vector3(7.2f,3.9f,.045f),stairWood,false);
        foreach(float x in new[]{2.2f,3.35f,4.5f,5.65f,6.8f,7.95f,9.1f})
            Box("Stair lobby rear trim",new Vector3(x,2.15f,26.28f),
                new Vector3(.025f,3.8f,.025f),metal,false);
        PointLight(new Vector3(-7.5f,4.3f,18f),new Color(1f,.88f,.75f),5f,11f);
        PointLight(new Vector3(1f,4.7f,19.4f),new Color(1f,.88f,.75f),4f,11f);
        PointLight(new Vector3(7f,5.3f,20f),new Color(1f,.88f,.75f),4f,10f);
        PlaceLobbyModel("SaCalaRoomDetails/potted_plant_02/potted_plant_02_1k", "Lobby plant",
            new Vector3(-10.65f,.06f,25f),new Vector3(.85f,1.7f,.85f),Quaternion.identity,false);
        PlaceLobbyModel("SaCalaRoomDetails/potted_plant_02/potted_plant_02_1k", "Lobby plant",
            new Vector3(10.7f,.06f,15.8f),new Vector3(.85f,1.7f,.85f),Quaternion.identity,false);
        // Editable furnishing prefab is authoritative. Only use the former
        // procedural placement if the resource is unavailable.
        var authoredDetails=Resources.Load<GameObject>("VillaFirstStair/LobbyDetails");
        if(authoredDetails!=null)
        {
            var details=Instantiate(authoredDetails,transform,false);
            details.name="First villa authored living details";
        }
        else
        {
            // A furnished, scaled seating niche sits beyond the unobstructed
            // garage-to-stair circulation route. All models retain local colliders.
            foreach(float x in new[]{-8.1f,-5.6f})
                PlaceLobbyModel("SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k", "Lobby armchair",
                    new Vector3(x,.06f,24.8f),new Vector3(1.05f,1.05f,1.05f),Quaternion.Euler(0f,180f,0f),true);
            PlaceLobbyModel("SaCalaFurniture/side_table_01/side_table_01_1k", "Lobby side table",
                new Vector3(-6.85f,.06f,24.35f),new Vector3(.6f,.65f,.6f),Quaternion.identity,true);
            var rug=MakeMaterial("lobby woven textile",new Color(.72f,.69f,.63f),.13f);
            var textile=Resources.Load<Texture2D>("SaCalaFurniture/modern_arm_chair_01/textures/modern_arm_chair_01_pillow_diff_1k");
            if(textile!=null){rug.mainTexture=textile;rug.mainTextureScale=new Vector2(3f,2f);}
            Box("Lobby seating woven rug",new Vector3(-6.85f,.038f,24.65f),new Vector3(5.3f,.012f,2.7f),rug,false);
            Box("Lobby seating feature wall",new Vector3(-6.85f,2.55f,26.32f),new Vector3(6.4f,4.45f,.045f),stairWood,false);
            foreach(float x in new[]{-9.8f,-8.8f,-7.8f,-6.8f,-5.8f,-4.8f,-3.8f})
                Box("Lobby seating brass inset",new Vector3(x,2.55f,26.28f),new Vector3(.025f,4.30f,.025f),metal,false);
            foreach(float x in new[]{-7f,-1f,5f})
            {
                PlaceLobbyModel("SaCalaRoomDetails/modern_ceiling_lamp_01/modern_ceiling_lamp_01_1k", "Lobby pendant fixture",
                    new Vector3(x,6.1f,20.6f),new Vector3(.72f,.40f,.72f),Quaternion.identity,false);
                Box("Lobby pendant suspension",new Vector3(x,6.75f,20.6f),new Vector3(.025f,.75f,.025f),metal,false);
                PointLight(new Vector3(x,5.9f,20.6f),new Color(1f,.87f,.72f),2f,8f);
            }
            PlaceLobbyModel("SaCalaRoomDetails/ceramic_vase_01/ceramic_vase_01_1k", "Lobby table ceramic",
                new Vector3(-6.85f,.68f,24.35f),new Vector3(.22f,.32f,.22f),Quaternion.identity,false);
        }
        BuildFacadeWindow(-12f,2.1f,-10.9f,-2.5f,stone,metal);
        // Preserve the facade glazing either side of a proper upper exit.
        BuildFacadeWindow(4.2f,7f,5.2f,6.85f,stone,metal);
        BuildFacadeWindow(8.9f,12f,9.05f,10.9f,stone,metal);
        Box("Villa upper stair exit lintel",new Vector3(7.95f,HouseElevation+4.25f,14f),
            new Vector3(1.9f,2.5f,.30f),stone,true);
        Box("Villa upper bridge lintel",new Vector3(3.15f,HouseElevation+4.25f,14f),
            new Vector3(2.1f,2.5f,.30f),stone,true);
        Box("Villa residential roof overhang",new Vector3(0f,HouseElevation+5.68f,23f),
            new Vector3(24.8f,.16f,19.1f),stone,false);
        Box("Villa balcony canopy",new Vector3(13.85f,HouseElevation+5.48f,26f),
            new Vector3(3.8f,.16f,12f),stone,false);
        Box("Villa balcony canopy edge",new Vector3(15.73f,HouseElevation+5.41f,26f),
            new Vector3(.08f,.22f,12.05f),metal,false);
        foreach(float z in new[] {20.02f,31.98f})
            Box("Villa balcony canopy end trim",new Vector3(13.85f,HouseElevation+5.41f,z),
                new Vector3(3.8f,.22f,.08f),metal,false);
        foreach(float z in new[] {20.2f,31.8f})
            Box("Villa balcony support beam",new Vector3(18f,HouseElevation-.28f,z),
                new Vector3(12f,.38f,.24f),stone,false);
        foreach(float z in new[] {20.35f,31.65f})
            Box("Villa balcony support pier",new Vector3(23.65f,HouseElevation*.5f,z),
                new Vector3(.62f,HouseElevation,.62f),stone,true);
        var roofFinish=MakeMaterial("garage roof pale stone",new Color(.74f,.73f,.69f),.15f);
        ApplyGalleryStone(roofFinish,new Vector2(16f,14f));
        Box("Villa garage exterior roof finish",new Vector3(0f,5.64f,0f),new Vector3(32f,.015f,28f),roofFinish,false);
        // Structural corner piers carry the raised residential wing.
        foreach(float x in new[] {-11.65f,11.65f})
            foreach(float z in new[] {14.4f,31.7f,41.7f})
                Box("Villa residential support",new Vector3(x,HouseElevation*.5f,z),
                    new Vector3(.35f,HouseElevation,.35f),stone,true);
        // The authored prefab is authoritative and remains editable in Unity.
        // The procedural layout is only a fallback if the resource is absent.
        var authoredStair = Resources.Load<GameObject>("VillaFirstStair/Staircase");
        if (authoredStair != null)
        {
            var stair = Instantiate(authoredStair, transform, false);
            stair.name = "First villa staircase (authored)";
        }
        else
        {
            const int count = 22; const float run = .28f;
            float rise = HouseElevation / (count * 2f);
            for (int i=0; i<count; i++)
            {
                float low = (i+1)*rise;
                Box("Villa stair lower tread", new Vector3(4.8f,low-(rise+.006f)*.5f,17.72f+(i+.5f)*run), new Vector3(1.5f,rise+.006f,run+.012f), treadStone, true);
                float high = HouseElevation*.5f+(i+1)*rise;
                Box("Villa stair upper tread", new Vector3(7.95f,high-(rise+.006f)*.5f,23.88f-(i+.5f)*run), new Vector3(1.7f,rise+.006f,run+.012f), treadStone, true);
            }
            Box("Villa stair turn landing", new Vector3(6.35f,HouseElevation*.5f-.08f,24.33f), new Vector3(4.8f,.16f,1.2f), stone, true);
            Box("Villa stair upper landing", new Vector3(5.45f,HouseElevation-.08f,16.9f), new Vector3(7.2f,.16f,1.8f), stone, true);
            // Continuous supported flights and handrails replace the exposed,
            // floating block appearance. They are visual; the tested tread
            // colliders and generous approaches remain the physical authority.
            float stairAngle=Mathf.Atan2(rise,run)*Mathf.Rad2Deg;
            float stairLength=Mathf.Sqrt((count*run)*(count*run)+(HouseElevation*.5f)*(HouseElevation*.5f));
            var lowerSupport=Box("Stair lower continuous walnut support",new Vector3(4.8f,HouseElevation*.25f-.20f,20.8f),
                new Vector3(1.48f,.22f,stairLength),stairWood,false);
            lowerSupport.transform.localRotation=Quaternion.Euler(-stairAngle,0f,0f);
            var upperSupport=Box("Stair upper continuous walnut support",new Vector3(7.95f,HouseElevation*.75f-.20f,20.8f),
                new Vector3(1.68f,.22f,stairLength),stairWood,false);
            upperSupport.transform.localRotation=Quaternion.Euler(stairAngle,0f,0f);
            foreach(float x in new[]{3.97f,5.63f})
            {
                var handrail=Box("Stair lower bronze handrail",new Vector3(x,HouseElevation*.25f+.96f,20.8f),
                    new Vector3(.065f,.065f,stairLength),metal,false);
                handrail.transform.localRotation=Quaternion.Euler(-stairAngle,0f,0f);
                for(int i=2;i<count;i+=5)
                    Box("Stair lower handrail post",new Vector3(x,(i+1)*rise+.46f,17.72f+(i+.5f)*run),
                        new Vector3(.045f,.92f,.045f),metal,false);
            }
            foreach(float x in new[]{7.02f,8.88f})
            {
                var handrail=Box("Stair upper bronze handrail",new Vector3(x,HouseElevation*.75f+.96f,20.8f),
                    new Vector3(.065f,.065f,stairLength),metal,false);
                handrail.transform.localRotation=Quaternion.Euler(stairAngle,0f,0f);
                for(int i=2;i<count;i+=5)
                    Box("Stair upper handrail post",new Vector3(x,HouseElevation*.5f+(i+1)*rise+.46f,23.88f-(i+.5f)*run),
                        new Vector3(.045f,.92f,.045f),metal,false);
            }
        }
        // Transparent guards preserve views while solid invisible colliders
        // protect the stair opening and roof bridge above head height.
        Material guardGlass=Resources.Load<Material>("NeonVillaOutlookGlass");
        foreach (float x in new[] {6.83f,9.05f})
        {
            InvisibleBarrier("Stair opening safety",new Vector3(x,HouseElevation+1.15f,20.825f),new Vector3(.08f,2.3f,6.05f));
            if(guardGlass!=null)Box("Stair opening clear glass",new Vector3(x,HouseElevation+.55f,20.825f),new Vector3(.025f,1.1f,6.05f),guardGlass,false);
            Box("Stair opening slim cap",new Vector3(x,HouseElevation+1.12f,20.825f),new Vector3(.055f,.055f,6.05f),metal,false);
        }
        InvisibleBarrier("Stair opening rear safety",new Vector3(7.95f,HouseElevation+1.15f,24.3f),new Vector3(2.3f,2.3f,.08f));
        // 13.12.2026: the half-turn landing was open towards the well between the two flights and at both
        // outer ends; walking round the turn from the garage the player dropped 3.6 m to the lobby floor.
        float landingTop=HouseElevation*.5f;
        InvisibleBarrier("Stair landing well safety",new Vector3(6.33f,landingTop+1.15f,23.77f),new Vector3(1.48f,2.3f,.08f));
        if(guardGlass!=null)Box("Stair landing well glass",new Vector3(6.33f,landingTop+.55f,23.77f),new Vector3(1.36f,1.1f,.025f),guardGlass,false);
        Box("Stair landing well cap",new Vector3(6.33f,landingTop+1.12f,23.77f),new Vector3(1.36f,.055f,.055f),metal,false);
        foreach(float x in new[] {3.97f,8.88f})
        {
            InvisibleBarrier("Stair landing side safety",new Vector3(x,landingTop+1.15f,24.3f),new Vector3(.08f,2.3f,1.4f));
            if(guardGlass!=null)Box("Stair landing side glass",new Vector3(x,landingTop+.55f,24.36f),new Vector3(.025f,1.1f,1.2f),guardGlass,false);
            Box("Stair landing side cap",new Vector3(x,landingTop+1.12f,24.36f),new Vector3(.055f,.055f,1.2f),metal,false);
        }
        Box("Villa roof bridge deck", new Vector3(3.15f,HouseElevation-.08f,6f), new Vector3(2.05f,.16f,16f), stone, true);
        // The stair terminates on a real level landing and continues straight
        // through the new opening. A guarded cross-deck joins the existing roof
        // bridge; the gap in its east guard is the actual connection.
        Box("Villa upper stair exit deck",new Vector3(7.95f,HouseElevation-.08f,12.75f),
            new Vector3(1.9f,.16f,2.55f),stone,true);
        // The longer connector joins the relocated landing to the existing
        // roof bridge without forcing the stair back against the garage.
        Box("Villa relocated stair connector",new Vector3(7.95f,HouseElevation-.08f,15f),
            new Vector3(1.9f,.16f,2.05f),stone,true);
        BuildBridgeGuard(7f,14f,16f,guardGlass,metal);
        BuildBridgeGuard(8.9f,14f,17.8f,guardGlass,metal);
        Box("Villa upper stair cross deck",new Vector3(5.55f,HouseElevation-.08f,12f),
            new Vector3(5.9f,.16f,2f),stone,true);
        BuildBridgeGuard(2.10f,-2f,14f,guardGlass,metal);
        BuildBridgeGuard(4.20f,-2f,11f,guardGlass,metal);
        BuildBridgeGuard(4.20f,13f,14f,guardGlass,metal);
        // The north guard stops at x=7 so the straight-ahead spur stays open.
        BuildCrossDeckGuard(11f,4.2f,8.9f,guardGlass,metal);
        BuildCrossDeckGuard(13f,4.2f,7f,guardGlass,metal);
        BuildBridgeGuard(7f,13f,14f,guardGlass,metal);
        InvisibleBarrier("Stair exit outside edge safety",new Vector3(8.9f,HouseElevation+1.15f,12.75f),new Vector3(.08f,2.3f,2.55f));
        if(guardGlass!=null)Box("Stair exit outside edge glass",new Vector3(8.9f,HouseElevation+.55f,12.75f),new Vector3(.025f,1.1f,2.55f),guardGlass,false);
        Box("Stair exit outside edge cap",new Vector3(8.9f,HouseElevation+1.12f,12.75f),new Vector3(.055f,.055f,2.55f),metal,false);
        foreach(float z in new[] {0f,6f,12f})
            Box("Villa bridge support", new Vector3(3.15f,6.42f,z), new Vector3(2.0f,1.65f,.12f), stone, false);
        // Exterior entrance stair descends from the upper front vestibule.
        Box("Villa entrance upper landing",new Vector3(-13.2f,HouseElevation-.08f,18.8f),
            new Vector3(2.5f,.16f,2.1f),stone,true);
        foreach (float z in new[] {17.68f,19.92f})
        {
            var guard=Box("Villa entrance stair guard",new Vector3(-23.9f,HouseElevation*.5f+.65f,z),
                          new Vector3(20.6f,1.30f,.06f),metal,true);
            guard.transform.localRotation=Quaternion.Euler(0f,0f,20.8f);
        }
        var stringer=Box("Villa entrance stair stringer",new Vector3(-23.9f,3.3f,18.8f),new Vector3(20.5f,.34f,2.2f),stone,false);
        stringer.transform.localRotation=Quaternion.Euler(0f,0f,20.8f);
        const int outdoorCount=48; float stepRise=HouseElevation/outdoorCount;
        for(int i=0;i<outdoorCount;i++)
        {
            float top=HouseElevation-(i+1)*stepRise;
            Box("Villa exterior stair tread",new Vector3(-14.3f-(i+.5f)*.4f,top-.075f,18.8f),new Vector3(.412f,.15f,2.1f),stone,true);
        }
    }

    private void BuildBridgeGuard(float x,float z0,float z1,Material glass,Material metal)
    {
        float center=(z0+z1)*.5f,length=z1-z0;
        InvisibleBarrier("Villa roof bridge safety",new Vector3(x,HouseElevation+1.15f,center),new Vector3(.08f,2.3f,length));
        if(glass!=null)Box("Villa roof bridge glass",new Vector3(x,HouseElevation+.55f,center),new Vector3(.025f,1.1f,length),glass,false);
        Box("Villa roof bridge slim cap",new Vector3(x,HouseElevation+1.12f,center),new Vector3(.055f,.055f,length),metal,false);
    }

    private void BuildCrossDeckGuard(float z,float x0,float x1,Material glass,Material metal)
    {
        float center=(x0+x1)*.5f,length=x1-x0;
        InvisibleBarrier("Stair exit cross deck safety",new Vector3(center,HouseElevation+1.15f,z),new Vector3(length,2.3f,.08f));
        if(glass!=null)Box("Stair exit cross deck glass",new Vector3(center,HouseElevation+.55f,z),new Vector3(length,1.1f,.025f),glass,false);
        Box("Stair exit cross deck cap",new Vector3(center,HouseElevation+1.12f,z),new Vector3(length,.055f,.055f),metal,false);
    }

    private void PlaceLobbyModel(string resource,string label,Vector3 localPosition,Vector3 size,Quaternion rotation,bool solid)
    {
        var source=Resources.Load<GameObject>(resource); if(source==null)return;
        var model=Instantiate(source,transform); model.name="Villa stair " + label;
        model.transform.localPosition=Vector3.zero; model.transform.localRotation=rotation;
        foreach(var collider in model.GetComponentsInChildren<Collider>(true))collider.enabled=false;
        var renderers=model.GetComponentsInChildren<Renderer>(true);
        if(renderers.Length==0) { Destroy(model); return; }
        Bounds bounds=renderers[0].bounds;
        foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        if(bounds.size.y<.001f || bounds.size.x<.001f || bounds.size.z<.001f) { Destroy(model); return; }
        bool swapped=Mathf.Abs(Vector3.Dot(transform.right,Vector3.forward))>.7f;
        float factor=Mathf.Min(size.y/bounds.size.y,Mathf.Min((swapped?size.z:size.x)/bounds.size.x,(swapped?size.x:size.z)/bounds.size.z));
        if(float.IsNaN(factor) || float.IsInfinity(factor) || factor<=0f) { Destroy(model); return; }
        model.transform.localScale*=factor;
        bounds=renderers[0].bounds; foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        Vector3 target=transform.TransformPoint(localPosition);
        model.transform.position+=new Vector3(target.x-bounds.center.x,target.y-bounds.min.y,target.z-bounds.center.z);
        if(solid)
        {
            var guard=new GameObject("Villa stair " + label + " collision"); guard.transform.SetParent(transform,false);
            guard.transform.localPosition=localPosition+Vector3.up*(size.y*.5f); guard.AddComponent<BoxCollider>().size=size*.88f;
        }
    }

    // Each opening is glazed with a real collider and has separate solid wall
    // pieces. It is part of the playable building, not an exterior picture.
    private void BuildFacadeWindow(float left,float right,float openingLeft,float openingRight,Material wall,Material frame)
    {
        float middle=(left+right)*.5f, width=right-left;
        Box("Villa facade window sill wall",new Vector3(middle,HouseElevation+.42f,14f),new Vector3(width,.84f,.30f),wall,true);
        Box("Villa facade window upper wall",new Vector3(middle,HouseElevation+4.88f,14f),new Vector3(width,1.24f,.30f),wall,true);
        Box("Villa facade window pier",new Vector3((left+openingLeft)*.5f,HouseElevation+2.55f,14f),new Vector3(openingLeft-left,3.42f,.30f),wall,true);
        Box("Villa facade window pier",new Vector3((openingRight+right)*.5f,HouseElevation+2.55f,14f),new Vector3(right-openingRight,3.42f,.30f),wall,true);
        var glass=Resources.Load<Material>("NeonVillaOutlookGlass");
        if(glass!=null)Box("Villa facade real window",new Vector3((openingLeft+openingRight)*.5f,HouseElevation+2.55f,14f),new Vector3(openingRight-openingLeft,3.4f,.045f),glass,true);
        else InvisibleBarrier("Villa facade window safety",new Vector3((openingLeft+openingRight)*.5f,HouseElevation+2.55f,14f),new Vector3(openingRight-openingLeft,3.4f,.08f));
        foreach(float y in new[]{HouseElevation+.86f,HouseElevation+4.24f})
            Box("Villa facade window horizontal frame",new Vector3((openingLeft+openingRight)*.5f,y,13.81f),new Vector3(openingRight-openingLeft+.12f,.07f,.07f),frame,false);
        for(int i=0;i<=4;i++)
        {
            float x=Mathf.Lerp(openingLeft,openingRight,i/4f);
            Box("Villa facade window mullion",new Vector3(x,HouseElevation+2.55f,13.81f),new Vector3(.065f,3.4f,.07f),frame,false);
        }
    }

    private void BuildLowerFacadeWindow(float x,Material wall,Material frame)
    {
        const float start=24.5f,end=36.5f;
        Box("Villa lower exterior side",new Vector3(x,HouseElevation*.5f,(14f+start)*.5f),new Vector3(.30f,HouseElevation,start-14f),wall,true);
        Box("Villa lower exterior side",new Vector3(x,HouseElevation*.5f,(end+42f)*.5f),new Vector3(.30f,HouseElevation,42f-end),wall,true);
        Box("Villa lower exterior side",new Vector3(x,.55f,(start+end)*.5f),new Vector3(.30f,1.1f,end-start),wall,true);
        Box("Villa lower exterior side",new Vector3(x,(5.05f+HouseElevation)*.5f,(start+end)*.5f),new Vector3(.30f,HouseElevation-5.05f,end-start),wall,true);
        var glass=Resources.Load<Material>("NeonVillaOutlookGlass");
        if(glass!=null)Box("Villa lower real window",new Vector3(x,3.075f,(start+end)*.5f),new Vector3(.045f,3.95f,end-start),glass,true);
        else InvisibleBarrier("Villa lower window safety",new Vector3(x,3.075f,(start+end)*.5f),new Vector3(.08f,3.95f,end-start));
        float outward=x<0f?-.19f:.19f;
        foreach(float y in new[]{1.12f,5.02f})
            Box("Villa lower window horizontal frame",new Vector3(x+outward,y,(start+end)*.5f),new Vector3(.07f,.07f,end-start+.12f),frame,false);
        for(int i=0;i<=6;i++)
            Box("Villa lower window mullion",new Vector3(x+outward,3.075f,Mathf.Lerp(start,end,i/6f)),new Vector3(.07f,3.95f,.07f),frame,false);
    }

    private void InvisibleBarrier(string name, Vector3 position, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = position;
        go.AddComponent<BoxCollider>().size = size;
    }
    // A lightweight static vista for the separated interior. The colours are
    // procedural; it is deliberately not presented as live world geometry.
    private Texture2D CreateIbizaPanorama()
    {
        const int width = 1024, height = 256;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
        texture.name = "Ibiza sea and sky vista";
        texture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                Color color;
                if (v >= .43f)
                {
                    float sky = Mathf.InverseLerp(.43f, 1f, v);
                    color = Color.Lerp(new Color(.78f,.86f,.88f), new Color(.31f,.55f,.72f), sky);
                    float cloud = Mathf.PerlinNoise(u * 9f, v * 14f);
                    float veil = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.60f, .78f, cloud)) * .18f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, .7f, v));
                    color = Color.Lerp(color, Color.white, veil);
                }
                else
                {
                    float depth = Mathf.InverseLerp(.43f, 0f, v);
                    color = Color.Lerp(new Color(.39f,.64f,.68f), new Color(.09f,.32f,.40f), depth);
                    float ripple = Mathf.PerlinNoise(u * 130f, v * 160f);
                    color += new Color(.05f,.055f,.055f) * Mathf.Pow(ripple, 5f);
                    // A low distant coastline is kept above the ocean horizon.
                    float island = .414f + .014f * Mathf.PerlinNoise(u * 5f, 1.3f);
                    if (u > .61f && u < .93f && v > island && v < .435f)
                        color = new Color(.31f,.42f,.39f);
                }
                pixels[y * width + x] = color;
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(true, false);
        generatedTextures.Add(texture);
        return texture;
    }

    private GameObject Box(string name, Vector3 position, Vector3 size, Material material, bool collider)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name; obj.transform.SetParent(transform, false);
        obj.transform.localPosition = position; obj.transform.localScale = size;
        obj.GetComponent<Renderer>().sharedMaterial = material;
        if (!collider) Destroy(obj.GetComponent<Collider>());
        else {NeonInteriorVehicleVisibility.RegisterOpaqueBox(obj);NeonRoofShadowGuard.RegisterRoof(obj);}
        return obj;
    }
    private GameObject PointLight(Vector3 position, Color color, float intensity, float range, bool castShadows = false)
    {
        var go = new GameObject("Villa interior light"); go.transform.SetParent(transform, false); go.transform.localPosition = position;
        var light = go.AddComponent<Light>(); light.type = LightType.Point; light.color = color; light.intensity = intensity; light.range = range;
        light.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
        return go;
    }

    private void GarageDownlight(Vector3 position)
    {
        var go = new GameObject("Villa vehicle downlight");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var light = go.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color(1f, .91f, .80f);
        light.intensity = 18f;
        light.range = 9f;
        light.spotAngle = 100f;
        light.shadows = LightShadows.None;
    }

    private void SpotFill(Vector3 position, Vector3 target)
    {
        var go = new GameObject("Vehicle bay soft fill");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.LookRotation(target - position, Vector3.up);
        var light = go.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color(1f, .94f, .85f);
        light.intensity = 6f;
        light.range = 6.5f;
        light.spotAngle = 100f;
        light.shadows = LightShadows.None;
    }

    private void CreateGarageReflectionProbe()
    {
        var go = new GameObject("Garage showroom reflection");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 2.8f, 0f);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        // The city probe has importance 10. Prefer the bounded garage probe
        // inside the gallery so parked cars do not reflect the outdoor city.
        probe.importance = 11;
        // The 32 m gallery must include both outer vehicle bays.
        probe.size = new Vector3(32f, 7f, 28f);
        probe.boxProjection = true;
        probe.resolution = 128;
        probe.nearClipPlane = .15f;
        probe.farClipPlane = 35f;
        probe.hdr = true;
        // Render once after the interior is constructed, then reuse the cube;
        // it is spatially bounded to the elevated garage and doesn't alter the city.
        StartCoroutine(CaptureGarageReflection(probe));
    }

    private IEnumerator CaptureGarageReflection(ReflectionProbe probe)
    {
        yield return null;
        if (probe != null && SystemInfo.supportsRenderTextures) probe.RenderProbe();
    }
    private void Text(string label, Vector3 position, Quaternion rotation, float size, Color color)
    {
        var go = new GameObject("Villa interior " + label); go.transform.SetParent(transform, false); go.transform.localPosition=position; go.transform.localRotation=rotation;
        var text = go.AddComponent<TextMesh>(); text.text = label; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center; text.fontSize = 48; text.characterSize = size; text.color=color;
    }
    private void OnDestroy()
    {
        foreach (var material in generatedMaterials) if (material != null) Destroy(material);
        foreach (var texture in generatedTextures) if (texture != null) Destroy(texture);
        foreach (var mesh in generatedMeshes) if (mesh != null) Destroy(mesh);
    }
}
