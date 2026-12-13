#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Run in batch mode with -executeMethod PrototypeSceneBuilder.CreateScene.
// Creates a small playable test scene; it is not a port of the old world.
public static class PrototypeSceneBuilder
{
    private const string RootFolder = "Assets/NeonDistrictPrototype";
    private const string ScenePath = RootFolder + "/TestDriveV4.unity";

    public static void CreateScene()
    {
        // Refresh glTF materials after changing the project's render pipeline.
        AssetDatabase.ImportAsset("Assets/ImportedModels/bmw.glb", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        if (!AssetDatabase.IsValidFolder(RootFolder))
            AssetDatabase.CreateFolder("Assets", "NeonDistrictPrototype");
        string materialFolder = RootFolder + "/Materials";
        if (!AssetDatabase.IsValidFolder(materialFolder))
            AssetDatabase.CreateFolder(RootFolder, "Materials");

        Material asphalt = MaterialAsset(materialFolder, "Asphalt", new Color(0.19f, 0.21f, 0.23f), 0f, 0.12f);
        Material grass = MaterialAsset(materialFolder, "Ground", new Color(0.25f, 0.32f, 0.23f), 0f, 0.08f);
        Material paint = MaterialAsset(materialFolder, "BluePaint", new Color(0.035f, 0.16f, 0.35f), 0.5f, 0.75f);
        Material glass = MaterialAsset(materialFolder, "Glass", new Color(0.12f, 0.18f, 0.22f), 0.2f, 0.65f);
        Material rubber = MaterialAsset(materialFolder, "Rubber", new Color(0.035f, 0.035f, 0.038f), 0f, 0.15f);
        Material metal = MaterialAsset(materialFolder, "Metal", new Color(0.6f, 0.63f, 0.65f), 0.65f, 0.5f);
        Material concrete = MaterialAsset(materialFolder, "Concrete", new Color(0.56f, 0.55f, 0.5f), 0f, 0.1f);
        Material white = MaterialAsset(materialFolder, "White", new Color(0.9f, 0.9f, 0.84f), 0f, 0.2f);
        Material red = MaterialAsset(materialFolder, "Red", new Color(0.65f, 0.035f, 0.025f), 0f, 0.4f);

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = 0.85f;
        RenderSettings.reflectionIntensity = 0.9f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.69f, 0.75f, 0.79f);
        RenderSettings.fogStartDistance = 75f;
        RenderSettings.fogEndDistance = 160f;

        GameObject sun = new GameObject("Sun");
        Light light = sun.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.94f, 0.83f);
        light.intensity = 1.35f;
        light.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        RenderSettings.sun = light;

        PrototypeEnvironmentBuilder.Populate();
        PrototypeSurfaceSetup.Apply();
        PrototypeVegetationSetup.Apply();

        GameObject car = new GameObject("Prototype Car");
        car.transform.position = new Vector3(0f, 0.8f, 0f);
        Rigidbody body = car.AddComponent<Rigidbody>();
        body.mass = 1350f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        BoxCollider bodyCollider = car.AddComponent<BoxCollider>();
        bodyCollider.center = new Vector3(0f, 0.17f, 0f);
        bodyCollider.size = new Vector3(1.75f, 0.5f, 3.9f);
        bool importedCar = TryAddImportedBmw(car.transform);
        if (!importedCar)
        {
            Box("Body", car.transform, new Vector3(0f, 0.17f, 0f), new Vector3(1.75f, 0.5f, 3.9f), paint, false);
            Box("Cabin", car.transform, new Vector3(0f, 0.65f, -0.15f), new Vector3(1.55f, 0.55f, 1.9f), glass, false);
            Box("Front lamps", car.transform, new Vector3(0f, 0.18f, 1.96f), new Vector3(1.35f, 0.15f, 0.04f), white, false);
            Box("Rear lamps", car.transform, new Vector3(0f, 0.18f, -1.96f), new Vector3(1.35f, 0.15f, 0.04f), red, false);
        }

        PrototypeCarController controller = car.AddComponent<PrototypeCarController>();
        car.AddComponent<PrototypeDrivingHUD>();
        PrototypeTimeTrial trial = car.AddComponent<PrototypeTimeTrial>();
        trial.gateMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialFolder + "/EnvAccent.mat");
        controller.wheels = new PrototypeCarController.Wheel[4];
        Vector3[] wheelPositions = {
            new Vector3(-0.89f, -0.35f, 1.28f), new Vector3(0.89f, -0.35f, 1.28f),
            new Vector3(-0.89f, -0.35f, -1.28f), new Vector3(0.89f, -0.35f, -1.28f)
        };
        for (int i = 0; i < wheelPositions.Length; i++)
        {
            GameObject wheelObject = new GameObject("Wheel collider " + (i + 1));
            wheelObject.transform.SetParent(car.transform, false);
            wheelObject.transform.localPosition = wheelPositions[i];
            WheelCollider collider = wheelObject.AddComponent<WheelCollider>();
            collider.radius = 0.35f;
            collider.mass = 20f;
            collider.suspensionDistance = 0.2f;
            JointSpring spring = collider.suspensionSpring;
            spring.spring = 35000f;
            spring.damper = 4500f;
            spring.targetPosition = 0.5f;
            collider.suspensionSpring = spring;

            Transform visualPivot = null;
            if (!importedCar)
            {
                GameObject visual = new GameObject("Wheel visual " + (i + 1));
                visual.transform.SetParent(car.transform, false);
                visual.transform.localPosition = wheelPositions[i];
                visualPivot = visual.transform;
                GameObject tyre = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tyre.name = "Tyre";
                tyre.transform.SetParent(visualPivot, false);
                tyre.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                tyre.transform.localScale = new Vector3(0.7f, 0.12f, 0.7f);
                tyre.GetComponent<Renderer>().sharedMaterial = rubber;
                Object.DestroyImmediate(tyre.GetComponent<Collider>());
                GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                hub.name = "Hub";
                hub.transform.SetParent(visualPivot, false);
                hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                hub.transform.localScale = new Vector3(0.34f, 0.125f, 0.34f);
                hub.GetComponent<Renderer>().sharedMaterial = metal;
                Object.DestroyImmediate(hub.GetComponent<Collider>());
            }

            controller.wheels[i] = new PrototypeCarController.Wheel {
                collider = collider, visual = visualPivot, steering = i < 2, driven = i >= 2
            };
        }

        GameObject cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 57f;
        cameraObject.AddComponent<AudioListener>();
        cameraObject.transform.position = car.transform.position + new Vector3(0f, 3f, -7f);
        cameraObject.transform.LookAt(car.transform.position + Vector3.up);
        cameraObject.AddComponent<PrototypeFollowCamera>().target = car.transform;

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException("Could not save prototype scene at " + ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("Prototype scene saved: " + ScenePath);
    }

    private static bool TryAddImportedBmw(Transform parent)
    {
        const string path = "Assets/ImportedModels/bmw.glb";
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null)
        {
            Debug.LogWarning("BMW model unavailable at " + path + "; using the simple test car.");
            return false;
        }

        GameObject model = Object.Instantiate(asset, parent, false);
        model.name = "Imported BMW (visual)";
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            Debug.LogWarning("BMW has no renderers; using the simple test car.");
            Object.DestroyImmediate(model);
            return false;
        }
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        if (bounds.size.z < 0.01f || float.IsNaN(bounds.size.z) || float.IsInfinity(bounds.size.z))
        {
            Debug.LogWarning("BMW bounds are invalid; using the simple test car.");
            Object.DestroyImmediate(model);
            return false;
        }

        // glTF is expected to have its length on Z. This preserves its imported
        // orientation; the steering direction must be checked in the editor.
        model.transform.localScale *= 4.58f / bounds.size.z;
        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        Vector3 relativeCenter = parent.InverseTransformPoint(bounds.center);
        float relativeBottom = parent.InverseTransformPoint(bounds.min).y;
        model.transform.localPosition += new Vector3(-relativeCenter.x, -0.7f - relativeBottom, -relativeCenter.z);

        // Physics uses the simple parent collider and wheel colliders. The
        // imported wheels are visual only until their pivots are set up.
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(collider);
        Debug.Log("Using imported BMW; wheel pivots and orientation require visual verification.");
        return true;
    }

    private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material, bool collider = true)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        if (parent != null) box.transform.SetParent(parent, false);
        box.transform.localPosition = position;
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        if (!collider) Object.DestroyImmediate(box.GetComponent<Collider>());
        return box;
    }

    private static Material MaterialAsset(string folder, string name, Color color, float metallic, float smoothness)
    {
        string path = folder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool usesRenderPipeline = GraphicsSettings.currentRenderPipeline != null;
        Shader shader = Shader.Find(usesRenderPipeline ? "Universal Render Pipeline/Lit" : "Standard");
        if (shader == null) throw new System.InvalidOperationException("No shader for the active render pipeline was found.");
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader) material.shader = shader;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
        EditorUtility.SetDirty(material);
        return material;
    }
}
#endif
