#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Environment for the first Unity driving test, inspired by the home workshop
// in the browser game. Call Populate() once in a new, empty scene after the sun
// is created. It deliberately uses shared materials and a single local light.
public static class PrototypeEnvironmentBuilder
{
    private const string RootName = "Neon District Environment";
    private const string MaterialFolder = "Assets/NeonDistrictPrototype/Materials";

    public static void Populate()
    {
        if (GameObject.Find(RootName) != null)
            throw new InvalidOperationException("The prototype environment already exists in this scene.");
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            throw new InvalidOperationException("Create the prototype material folder before building the environment.");

        var pavement = Material("EnvAsphalt", new Color(0.20f, 0.22f, 0.23f), 0f, 0.12f);
        var concrete = Material("EnvConcrete", new Color(0.53f, 0.55f, 0.53f), 0f, 0.16f);
        var floor = Material("EnvWorkshopFloor", new Color(0.34f, 0.37f, 0.36f), 0f, 0.26f);
        var grass = Material("EnvGround", new Color(0.28f, 0.36f, 0.25f), 0f, 0.06f);
        var wall = Material("EnvPlaster", new Color(0.70f, 0.71f, 0.68f), 0f, 0.10f);
        var dark = Material("EnvCharcoal", new Color(0.12f, 0.15f, 0.16f), 0.1f, 0.25f);
        var metal = Material("EnvSteel", new Color(0.40f, 0.44f, 0.44f), 0.55f, 0.43f);
        var glass = Material("EnvWindow", new Color(0.17f, 0.27f, 0.30f), 0.12f, 0.72f);
        var lightFrame = Material("EnvWindowFrame", new Color(0.27f, 0.29f, 0.28f), 0.2f, 0.42f);
        var seam = Material("EnvPavementJoint", new Color(0.28f, 0.30f, 0.29f), 0f, 0.08f);
        var bark = Material("EnvTreeBark", new Color(0.26f, 0.22f, 0.18f), 0f, 0.08f);
        var foliageLight = Material("EnvFoliageLight", new Color(0.29f, 0.37f, 0.22f), 0f, 0.08f);
        var foliageDark = Material("EnvFoliageDark", new Color(0.17f, 0.26f, 0.16f), 0f, 0.08f);
        var earth = Material("EnvSoil", new Color(0.22f, 0.20f, 0.16f), 0f, 0.06f);
        var white = Material("EnvRoadWhite", new Color(0.86f, 0.85f, 0.77f), 0f, 0.12f);
        var yellow = Material("EnvSafetyYellow", new Color(0.86f, 0.65f, 0.10f), 0f, 0.24f);
        var red = Material("EnvToolRed", new Color(0.62f, 0.12f, 0.10f), 0.1f, 0.36f);
        var rubber = Material("EnvRubber", new Color(0.06f, 0.07f, 0.07f), 0f, 0.08f);
        var wood = Material("EnvTimber", new Color(0.38f, 0.25f, 0.16f), 0f, 0.22f);
        var foliage = Material("EnvFoliage", new Color(0.26f, 0.38f, 0.22f), 0f, 0.08f);
        var lamp = Material("EnvLamp", new Color(0.92f, 0.92f, 0.83f), 0f, 0.3f, new Color(0.8f, 0.78f, 0.67f));
        var accent = Material("EnvAccent", new Color(0.61f, 0.78f, 0.18f), 0f, 0.4f, new Color(0.18f, 0.25f, 0.03f));

        Transform root = new GameObject(RootName).transform;

        // The drivable street runs along Z; its surface is above the ground.
        Box(root, "Ground", new Vector3(0f, -0.27f, 0f), new Vector3(200f, 0.4f, 200f), grass, true);
        Box(root, "Road", new Vector3(0f, -0.025f, 5f), new Vector3(16f, 0.1f, 130f), pavement, true);
        Box(root, "Right sidewalk", new Vector3(9f, 0.025f, 5f), new Vector3(2f, 0.1f, 130f), concrete, true);
        // Leave a shallow entrance in the left sidewalk for the garage driveway.
        Box(root, "Left sidewalk south", new Vector3(-9f, 0.025f, -39f), new Vector3(2f, 0.1f, 60f), concrete, true);
        Box(root, "Left sidewalk north", new Vector3(-9f, 0.025f, 42f), new Vector3(2f, 0.1f, 56f), concrete, true);
        for (int i = -6; i <= 7; i++)
            Box(root, "Center line", new Vector3(0f, 0.029f, i * 8f), new Vector3(0.16f, 0.008f, 3f), white);
        foreach (float x in new[] { -7.55f, 7.55f })
            Box(root, "Road edge", new Vector3(x, 0.029f, 5f), new Vector3(0.10f, 0.008f, 128f), white);

        // Raised edges, joints and gutters make the road and pavements read as
        // separate surfaces without putting new collision obstacles in traffic.
        Box(root, "Right curb", new Vector3(7.96f, 0.055f, 5f), new Vector3(0.16f, 0.10f, 130f), concrete);
        Box(root, "Left curb south", new Vector3(-7.96f, 0.055f, -39f), new Vector3(0.16f, 0.10f, 60f), concrete);
        Box(root, "Left curb north", new Vector3(-7.96f, 0.055f, 42f), new Vector3(0.16f, 0.10f, 56f), concrete);
        for (float z = -60f; z <= 68f; z += 4f)
        {
            Box(root, "Pavement joint right", new Vector3(9f, 0.078f, z), new Vector3(1.96f, 0.006f, 0.025f), seam);
            if (z < -10f || z > 14f)
                Box(root, "Pavement joint left", new Vector3(-9f, 0.078f, z), new Vector3(1.96f, 0.006f, 0.025f), seam);
        }
        foreach (float z in new[] { -25f, 2f, 28f, 54f })
        {
            Box(root, "Drain surround", new Vector3(7.35f, 0.03f, z), new Vector3(0.35f, 0.008f, 0.9f), dark);
            for (int slot = -2; slot <= 2; slot++)
                Box(root, "Drain slot", new Vector3(7.35f, 0.036f, z + slot * 0.14f), new Vector3(0.31f, 0.006f, 0.025f), metal);
        }
        for (int stripe = -3; stripe <= 3; stripe++)
            Box(root, "Crosswalk", new Vector3(stripe * 1.9f, 0.031f, -14f), new Vector3(0.9f, 0.006f, 2.0f), white);

        // Open-front workshop: front faces the road (+X), parking area remains accessible.
        Box(root, "Garage floor", new Vector3(-17.75f, -0.015f, 2f), new Vector3(13.5f, 0.1f, 18f), floor, true);
        Box(root, "Garage driveway", new Vector3(-9.5f, -0.015f, 2f), new Vector3(3.5f, 0.09f, 12f), concrete, true);
        Box(root, "Workshop back wall", new Vector3(-24.5f, 2.6f, 2f), new Vector3(0.35f, 5.2f, 18f), wall, true);
        Box(root, "Workshop north wall", new Vector3(-17.7f, 2.6f, 11f), new Vector3(14f, 5.2f, 0.35f), wall, true);
        Box(root, "Workshop south wall", new Vector3(-17.7f, 2.6f, -7f), new Vector3(14f, 5.2f, 0.35f), wall, true);
        Box(root, "Garage roof", new Vector3(-17.75f, 5.25f, 2f), new Vector3(14.1f, 0.30f, 18.4f), dark, true);
        Box(root, "Garage front beam", new Vector3(-10.85f, 4.7f, 2f), new Vector3(0.4f, 1.1f, 18.3f), dark, true);
        foreach (float z in new[] { -6.8f, 10.8f })
            Box(root, "Garage corner", new Vector3(-10.85f, 2.45f, z), new Vector3(0.4f, 4.9f, 0.4f), dark, true);
        Box(root, "Front sign panel", new Vector3(-10.61f, 4.75f, 2f), new Vector3(0.09f, 0.68f, 8.5f), dark);
        Box(root, "Front sign accent", new Vector3(-10.55f, 4.35f, 2f), new Vector3(0.08f, 0.06f, 8.5f), accent);
        Label(root, "NEON DISTRICT", new Vector3(-10.53f, 4.75f, 2f), Quaternion.Euler(0f, -90f, 0f));

        // Large back-wall panels evoke the original workshop's steel cabinetry.
        for (int i = 0; i < 5; i++)
        {
            float z = -5.5f + i * 2.5f;
            Box(root, "Cabinet", new Vector3(-23.85f, 1.25f, z), new Vector3(0.9f, 2.25f, 2.25f), dark, true);
            Box(root, "Cabinet door", new Vector3(-23.37f, 1.25f, z), new Vector3(0.04f, 2.0f, 2.0f), metal);
            Box(root, "Cabinet handle", new Vector3(-23.33f, 1.25f, z + 0.67f), new Vector3(0.04f, 0.35f, 0.04f), dark);
        }
        // A lift, tool cart and tyre stack provide cues without imported art.
        foreach (float z in new[] { -1.5f, 5.5f })
        {
            Box(root, "Lift post", new Vector3(-18f, 1.65f, z), new Vector3(0.34f, 3.3f, 0.34f), dark, true);
            Box(root, "Lift pad", new Vector3(-17.3f, 0.14f, z), new Vector3(1.6f, 0.15f, 0.16f), yellow);
        }
        Box(root, "Tool cabinet", new Vector3(-22.6f, 0.55f, 8.7f), new Vector3(1.1f, 1.05f, 1.8f), red, true);
        for (int i = 0; i < 3; i++)
            Box(root, "Tool drawer", new Vector3(-22.02f, 0.25f + i * 0.28f, 8.7f), new Vector3(0.035f, 0.18f, 1.55f), dark);
        for (int i = 0; i < 3; i++)
            Cylinder(root, "Tyre stack", new Vector3(-21.8f, 0.17f + i * 0.31f, -5.5f), new Vector3(0.75f, 0.15f, 0.75f), rubber);
        foreach (float z in new[] { -2.7f, 6.7f })
            Box(root, "Bay floor line", new Vector3(-17.4f, 0.039f, z), new Vector3(9f, 0.01f, 0.08f), yellow);

        // Emissive fixtures + one unshadowed point light to keep mobile cost low.
        foreach (float z in new[] { -3f, 2f, 7f })
            Box(root, "Ceiling strip", new Vector3(-18f, 5.03f, z), new Vector3(4.5f, 0.035f, 0.16f), lamp);
        var garageLight = new GameObject("Garage fill light");
        garageLight.transform.SetParent(root, false);
        garageLight.transform.localPosition = new Vector3(-17.4f, 4.3f, 2f);
        var localLight = garageLight.AddComponent<Light>();
        localLight.type = LightType.Point;
        localLight.color = new Color(1f, 0.94f, 0.8f);
        localLight.intensity = 22f;
        localLight.range = 15f;
        localLight.shadows = LightShadows.None;

        // Repeated roadside details. Large geometry has colliders; small trim does not.
        for (int i = 0; i < 3; i++)
        {
            float z = 21f + i * 20f;
            Box(root, "Street building", new Vector3(17f, 4f, z), new Vector3(12f, 8f, 15f), wall, true);
            Box(root, "Building roof", new Vector3(17f, 8.1f, z), new Vector3(12.3f, 0.2f, 15.3f), dark);
            Box(root, "Building lower facade", new Vector3(10.96f, 1.7f, z), new Vector3(0.08f, 3.0f, 13.5f), dark);
            for (int j = -1; j <= 1; j++)
            {
                float windowZ = z + j * 4.2f;
                Box(root, "Storefront window", new Vector3(10.90f, 1.75f, windowZ), new Vector3(0.04f, 2.35f, 3.6f), glass);
                Box(root, "Storefront mullion", new Vector3(10.85f, 1.75f, windowZ), new Vector3(0.05f, 2.35f, 0.07f), lightFrame);
                Box(root, "Storefront sill", new Vector3(10.83f, 0.55f, windowZ), new Vector3(0.16f, 0.08f, 3.72f), lightFrame);
                Box(root, "Storefront top frame", new Vector3(10.83f, 2.96f, windowZ), new Vector3(0.16f, 0.08f, 3.72f), lightFrame);
            }
            for (int j = -1; j <= 1; j++)
            {
                float windowZ = z + j * 4.2f;
                Box(root, "Upper window", new Vector3(10.90f, 5.4f, windowZ), new Vector3(0.04f, 1.8f, 2.5f), glass);
                Box(root, "Upper window sill", new Vector3(10.79f, 4.47f, windowZ), new Vector3(0.26f, 0.10f, 2.7f), concrete);
                Box(root, "Upper window lintel", new Vector3(10.84f, 6.34f, windowZ), new Vector3(0.16f, 0.08f, 2.65f), lightFrame);
                foreach (float side in new[] { -1f, 1f })
                    Box(root, "Upper window jamb", new Vector3(10.84f, 5.4f, windowZ + side * 1.28f), new Vector3(0.16f, 1.9f, 0.08f), lightFrame);
                Box(root, "Upper window divider", new Vector3(10.84f, 5.4f, windowZ), new Vector3(0.12f, 1.8f, 0.06f), lightFrame);
            }
            Box(root, "Facade accent", new Vector3(10.88f, 3.55f, z), new Vector3(0.08f, 0.08f, 13f), i == 1 ? accent : wood);
            Box(root, "Shop canopy", new Vector3(10.48f, 3.38f, z), new Vector3(1.0f, 0.16f, 12.9f), dark);
            Box(root, "Facade base", new Vector3(10.86f, 0.30f, z), new Vector3(0.16f, 0.50f, 13.5f), concrete);
            Box(root, "Facade cornice", new Vector3(10.80f, 7.72f, z), new Vector3(0.28f, 0.18f, 14.7f), concrete);
        }
        for (int i = 0; i < 5; i++)
        {
            float z = -35f + i * 20f;
            Box(root, "Streetlight pole", new Vector3(9.65f, 2.55f, z), new Vector3(0.13f, 5.1f, 0.13f), metal);
            Box(root, "Streetlight arm", new Vector3(9.05f, 5.05f, z), new Vector3(1.3f, 0.12f, 0.12f), metal);
            Box(root, "Streetlight lamp", new Vector3(8.45f, 4.98f, z), new Vector3(0.4f, 0.08f, 0.3f), lamp);
        }
        foreach (float z in new[] { -20f, 20f, 33f, 47f })
        {
            Box(root, "Planter", new Vector3(-11f, 0.28f, z), new Vector3(1.6f, 0.55f, 2.2f), concrete, true);
            Box(root, "Planter shrub", new Vector3(-11f, 0.72f, z), new Vector3(1.35f, 0.55f, 1.95f), foliage);
        }
        // Trees are set back from the drivable road and workshop entrance.
        // A few irregular low-poly crowns suggest foliage without dense meshes.
        Tree(root, new Vector3(-14f, 0f, -32f), bark, foliage, foliageLight, foliageDark, earth);
        Tree(root, new Vector3(-15f, 0f, 19f), bark, foliage, foliageLight, foliageDark, earth);
        Tree(root, new Vector3(-15f, 0f, 39f), bark, foliage, foliageLight, foliageDark, earth);
        Tree(root, new Vector3(-14f, 0f, 60f), bark, foliage, foliageLight, foliageDark, earth);
        AssetDatabase.SaveAssets();
    }

    private static Material Material(string name, Color color, float metallic, float smoothness, Color emission = default)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        if (System.IO.File.Exists(path)) throw new InvalidOperationException("Unexpected existing asset at " + path);
        bool srp = GraphicsSettings.defaultRenderPipeline != null || QualitySettings.renderPipeline != null;
        Shader shader = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
        if (shader == null) throw new InvalidOperationException("Shader unavailable for environment material " + name);
        var material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
        if (emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 scale, Material material, bool collider = false)
    {
        GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cube);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = scale;
        Renderer renderer = item.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        if (!collider) renderer.shadowCastingMode = ShadowCastingMode.Off;
        if (!collider) UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
        return item;
    }

    private static void Cylinder(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = scale;
        Renderer renderer = item.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
    }

    private static void Tree(Transform parent, Vector3 position, Material bark, Material foliage, Material light, Material dark, Material earth)
    {
        Transform tree = new GameObject("Roadside tree").transform;
        tree.SetParent(parent, false);
        tree.localPosition = position;
        Box(tree, "Tree bed", new Vector3(0f, 0.005f, 0f), new Vector3(3.1f, 0.03f, 3.1f), earth);
        Cylinder(tree, "Trunk", new Vector3(0f, 1.55f, 0f), new Vector3(0.24f, 1.55f, 0.24f), bark);
        Crown(tree, new Vector3(0f, 4.5f, 0f), new Vector3(3.0f, 3.0f, 2.7f), foliage);
        Crown(tree, new Vector3(-0.9f, 3.9f, 0.3f), new Vector3(2.1f, 2.2f, 2.2f), dark);
        Crown(tree, new Vector3(0.9f, 4.05f, -0.3f), new Vector3(2.1f, 2.4f, 2.0f), light);
        Crown(tree, new Vector3(0.15f, 5.35f, 0.1f), new Vector3(2.3f, 2.0f, 2.0f), foliage);
    }

    private static void Crown(Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        GameObject item = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        item.name = "Tree crown";
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = scale;
        Renderer renderer = item.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
    }

    private static void Label(Transform parent, string text, Vector3 position, Quaternion rotation)
    {
        GameObject item = new GameObject("Workshop sign");
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localRotation = rotation;
        var label = item.AddComponent<TextMesh>();
        label.text = text;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.fontSize = 70;
        label.characterSize = 0.03f;
        label.color = new Color(0.86f, 0.91f, 0.78f);
    }
}
#endif
