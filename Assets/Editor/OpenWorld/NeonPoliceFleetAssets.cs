using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NeonPoliceFleetAssets
{
    private const string Source = "Assets/Art/Police/Interceptors";
    private const string ResourcesFolder = "Assets/Resources/Police/Patrols";
    private const float ChassisHeight = .64f;
    private static readonly string[] Corners = { "FL", "FR", "RL", "RR" };

    [MenuItem("Neon District/Nacht-Heat/Polizeifahrzeug-Prefabs vorbereiten")]
    public static void Run()
    {
        Directory.CreateDirectory(ResourcesFolder);
        AssetDatabase.Refresh();
        Build("trinity_03", "Trinity '03 Cop Interceptor", "Trinity03", "WheelRace", 1600f);
        Build("gallo_99", "Gallo '99 Interceptor", "Gallo99", "WheelStock", 1470f);
        AssetDatabase.SaveAssets();
        Debug.Log("NEON POLICE FLEET ASSETS PASS");
    }

    private static void Build(string id, string label, string prefix, string wheelName, float mass)
    {
        string folder = Source + "/Prepared/" + id;
        Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
        var imported = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "/" + id + ".glb");
        if (imported == null) throw new InvalidOperationException("Missing interceptor model " + id);

        var root = new GameObject(id);
        try
        {
            var model = Object.Instantiate(imported, root.transform, false);
            model.name = "Model";
            Transform[] wheels = Corners.Select(corner => Part(model, prefix + "_" + wheelName + "_" + corner)).ToArray();
            Vector3[] centres = WheelCentres(wheels);
            Vector3 forward = (centres[0] + centres[1] - centres[2] - centres[3]) * .5f;
            model.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up))) *
                model.transform.rotation;
            centres = WheelCentres(wheels);
            Vector3 midpoint = centres.Aggregate(Vector3.zero, (sum, center) => sum + center) * .25f;
            float wheelGround = wheels.Min(wheel => BoundsOf(wheel).min.y);
            Vector3 shift = new(-midpoint.x, -ChassisHeight - wheelGround, -midpoint.z);
            model.transform.position += shift;

            string[] wheelPaths = new string[4];
            for (int i = 0; i < wheels.Length; i++)
            {
                centres[i] += shift;
                var pivot = new GameObject("Wheel_" + Corners[i]).transform;
                pivot.SetParent(root.transform, false);
                pivot.localPosition = centres[i];
                wheels[i].SetParent(pivot, true);
                wheelPaths[i] = pivot.name;
            }

            MakeLightbar(root, Part(model, prefix + "_Lightbar").GetComponentInChildren<MeshRenderer>(), folder);
            if (id == "trinity_03") SetTrinityWindowMaterial(model, prefix, folder);
            var lamps = new[]
            {
                MakeRoadLamp(root, Part(model, prefix + "_Headlights"), CityTrafficLampKind.Headlight, folder + "/Headlight.mat", .65f),
                MakeRoadLamp(root, Part(model, prefix + "_Brakelights"), CityTrafficLampKind.Tail, folder + "/Taillight.mat", .28f)
            };

            Bounds bounds = BoundsOf(root.transform);
            float radius = centres[0].y + ChassisHeight;
            float wheelbase = (centres[0].z + centres[1].z - centres[2].z - centres[3].z) * .5f;
            if (!(wheelbase > 2.2f && wheelbase < 3.2f && bounds.size.x is > 1.5f and < 2.4f &&
                bounds.size.z is > 3.8f and < 5.6f && radius is > .25f and < .40f &&
                centres[0].x < 0f && centres[1].x > 0f && centres[2].x < 0f && centres[3].x > 0f &&
                Mathf.Abs(bounds.min.y + ChassisHeight) < .025f))
                throw new InvalidOperationException($"{id} has invalid ground, front axle or model bounds: {bounds}");

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, folder + "/" + id + ".prefab");
            var spec = ScriptableObject.CreateInstance<CityTrafficVehicleSpec>();
            spec.Id = id;
            spec.DisplayName = label;
            spec.Prefab = prefab;
            spec.Size = bounds.size;
            spec.Mass = mass;
            spec.WheelRadius = radius;
            spec.Wheelbase = wheelbase;
            spec.WheelPositions = centres;
            spec.WheelPaths = wheelPaths;
            spec.Lamps = lamps;
            SaveAsset(spec, ResourcesFolder + "/" + id + ".asset");
            Debug.Log($"NEON POLICE FLEET {id}: dimensions {bounds.size}, wheelbase {wheelbase:F2}m, wheel radius {radius:F3}m");
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static Transform Part(GameObject model, string name) =>
        model.GetComponentsInChildren<Transform>(true).Single(part => part.name == name);

    private static Bounds BoundsOf(Transform transform)
    {
        var renderers = transform.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static Vector3[] WheelCentres(Transform[] wheels) => wheels.Select(wheel => BoundsOf(wheel).center).ToArray();

    private static void SetTrinityWindowMaterial(GameObject model, string prefix, string folder)
    {
        // The converted source atlas places door lettering across these UV islands.
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", new Color(.028f, .052f, .07f, .46f));
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", .82f);
        material.SetFloat("_Surface", 1f);
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetShaderPassEnabled("ShadowCaster", false);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material = SaveAsset(material, folder + "/WindowGlass.mat");

        foreach (string window in new[] { "Body_glass", "Windshield", "Glass_Rear", "Glass_Driver", "Glass_Passengers" })
            Part(model, prefix + "_" + window).GetComponentInChildren<MeshRenderer>().sharedMaterial = material;
    }

    private static CityTrafficLampBinding MakeRoadLamp(GameObject root, Transform part, CityTrafficLampKind kind, string path, float intensity)
    {
        var renderer = part.GetComponentInChildren<MeshRenderer>();
        Material original = renderer.sharedMaterial;
        var material = MakeLampMaterial(original);
        material.SetTexture("_EmissionMap", material.mainTexture);
        material.SetColor("_EmissionColor", Color.white * intensity);
        return new CityTrafficLampBinding
        {
            RendererPath = AnimationUtility.CalculateTransformPath(renderer.transform, root.transform),
            Kind = kind,
            OffMaterial = original,
            OnMaterial = SaveAsset(material, path)
        };
    }

    private static Material MakeLampMaterial(Material original)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var texture = Atlas(original);
        if (shader == null || texture == null)
            throw new InvalidOperationException("Missing URP lighting shader or source texture: " + original.name);
        var material = new Material(shader);
        material.mainTexture = texture;
        material.SetFloat("_Smoothness", .5f);
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return material;
    }

    private static void MakeLightbar(GameObject root, MeshRenderer bar, string folder)
    {
        var filter = bar.GetComponent<MeshFilter>();
        var mesh = filter.sharedMesh;
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var uv = mesh.uv;
        var frame = new List<int>();
        var sides = new[] { new List<int>(), new List<int>() };
        var texture = ReadAtlas(Atlas(bar.sharedMaterial));
        try
        {
            float middle = bar.bounds.center.x;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                Vector2 sample = (uv[a] + uv[b] + uv[c]) / 3f;
                Color texel = texture.GetPixelBilinear(sample.x, sample.y);
                bool isLens = texel.r > .10f && texel.r > texel.g * 1.18f && texel.r > texel.b * 1.30f;
                float x = bar.transform.TransformPoint((vertices[a] + vertices[b] + vertices[c]) / 3f).x;
                var destination = isLens ? sides[x < middle ? 0 : 1] : frame;
                destination.Add(a);
                destination.Add(b);
                destination.Add(c);
            }
        }
        finally { Object.DestroyImmediate(texture); }
        if (frame.Count < 12 || sides.Any(side => side.Count < 60))
            throw new InvalidOperationException("Could not separate the original lightbar lenses from the housing.");

        var housing = Object.Instantiate(mesh);
        housing.SetTriangles(frame, 0);
        filter.sharedMesh = SaveAsset(housing, folder + "/LightbarHousing.asset");
        var lenses = new MeshRenderer[2];
        var lights = new Light[2];
        for (int i = 0; i < 2; i++)
        {
            string name = i == 0 ? "Emergency_Red" : "Emergency_Blue";
            var piece = new GameObject(name);
            piece.transform.SetParent(bar.transform, false);
            var lens = Object.Instantiate(mesh);
            lens.SetTriangles(sides[i], 0);
            piece.AddComponent<MeshFilter>().sharedMesh = SaveAsset(lens, folder + "/" + name + ".asset");
            lenses[i] = piece.AddComponent<MeshRenderer>();

            Color color = i == 0 ? new Color(1f, .07f, .045f) : new Color(.075f, .38f, 1f);
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color * .4f);
            material.SetFloat("_Smoothness", .7f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            lenses[i].sharedMaterial = SaveAsset(material, folder + "/" + name + ".mat");

            var glow = new GameObject(name + "_Glow");
            glow.transform.SetParent(root.transform, false);
            Bounds lensBounds = new(bar.transform.TransformPoint(vertices[sides[i][0]]), Vector3.zero);
            foreach (int index in sides[i]) lensBounds.Encapsulate(bar.transform.TransformPoint(vertices[index]));
            glow.transform.position = lensBounds.center + Vector3.up * .06f;
            lights[i] = glow.AddComponent<Light>();
            lights[i].type = LightType.Point;
            lights[i].color = color;
            lights[i].range = 10f;
            lights[i].intensity = 3.4f;
            lights[i].shadows = LightShadows.None;
            lights[i].enabled = false;
        }
        root.AddComponent<NeonPoliceLightbar>().Bind(lenses, lights);
    }

    private static Texture Atlas(Material material)
    {
        foreach (string name in new[] { "baseColorTexture", "_BaseMap", "_MainTex" })
            if (material.HasProperty(name) && material.GetTexture(name) is Texture texture) return texture;
        Debug.LogError($"{material.name} ({material.shader.name}): " + string.Join(", ", material.GetTexturePropertyNames().Select(
            key => key + "=" + (material.GetTexture(key)?.name ?? "null"))));
        return null;
    }

    private static Texture2D ReadAtlas(Texture texture)
    {
        if (texture == null) throw new InvalidOperationException("Missing lightbar atlas.");
        RenderTexture scratch = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        try
        {
            Graphics.Blit(texture, scratch);
            RenderTexture.active = scratch;
            var readable = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            readable.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            return readable;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(scratch);
        }
    }

    private static T SaveAsset<T>(T value, string path) where T : Object
    {
        value.name = Path.GetFileNameWithoutExtension(path);
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(value, path);
            return value;
        }
        EditorUtility.CopySerialized(value, existing);
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(value);
        return existing;
    }
}
