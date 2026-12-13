using UnityEngine;
using UnityEngine.Rendering;

/// <summary>An isolated, temporary render of the actual garage model. No save data is changed.</summary>
public sealed class NeonRidgeVehiclePreview
{
    private const int PreviewLayer = 31;
    private static readonly Vector3 Stage = new Vector3(20000f, 2400f, 20000f);
    private GameObject root, model;
    private Camera camera;
    private RenderTexture texture;
    private float nextRender;
    public Texture Texture => texture;

    public bool SetVehicle(string id)
    {
        if (!SystemInfo.supportsRenderTextures || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return false;
        string resource = "GarageVehicles/" + (id == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : id);
        GameObject asset = Resources.Load<GameObject>(resource);
        if (asset == null) return false;
        if (root == null) CreateStage();
        if (model != null) { model.SetActive(false); Object.Destroy(model); model = null; }
        model = Object.Instantiate(asset, root.transform, false);
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = PreviewLayer;
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) { c.enabled = false; Object.Destroy(c); }
        foreach (MonoBehaviour behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) { behaviour.enabled = false; Object.Destroy(behaviour); }
        foreach (Animator animator in model.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { Object.Destroy(model); model = null; return false; }
        Bounds bounds = BoundsOf(renderers);
        if (id == "lamborghini_svj") model.transform.localRotation = Quaternion.identity;
        else if (bounds.size.x > bounds.size.z) model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        bounds = BoundsOf(renderers);
        if (bounds.size.z < .01f || float.IsNaN(bounds.size.z) || float.IsInfinity(bounds.size.z))
        { Object.Destroy(model); model = null; return false; }
        model.transform.localScale *= (id == "bugatti_chiron" ? 4.544f : id == "lamborghini_svj" ? 4.94f : id == "porsche_911_turbo_s" ? 4.535f : 4.58f) / bounds.size.z;
        bounds = BoundsOf(renderers);
        model.transform.position += Stage - bounds.center + Vector3.up * bounds.extents.y;
        nextRender = 0f;
        return true;
    }

    private void CreateStage()
    {
        root = new GameObject("Neon Ridge vehicle preview (temporary)");
        root.transform.position = Stage;
        var view = new GameObject("Preview camera"); view.transform.SetParent(root.transform, false);
        view.transform.localPosition = new Vector3(6.2f, 3.2f, 6.5f);
        view.transform.LookAt(Stage + Vector3.up * .8f);
        camera = view.AddComponent<Camera>(); camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.035f, .055f, .085f);
        camera.cullingMask = 1 << PreviewLayer; camera.nearClipPlane = .1f; camera.farClipPlane = 30f;
        camera.fieldOfView = 26f; camera.allowHDR = false;
        texture = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32);
        texture.name = "Neon Ridge vehicle preview"; texture.Create(); camera.targetTexture = texture;
        AddLight("Preview key", Quaternion.Euler(42f, -35f, 0f), 1.6f);
        AddLight("Preview fill", Quaternion.Euler(30f, 145f, 0f), 1f);
    }

    private void AddLight(string name, Quaternion rotation, float intensity)
    {
        var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.rotation = rotation;
        var light = go.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = intensity;
        light.cullingMask = 1 << PreviewLayer; light.shadows = LightShadows.None;
    }

    private static Bounds BoundsOf(Renderer[] renderers)
    {
        Bounds result = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) result.Encapsulate(renderers[i].bounds);
        return result;
    }

    public void Update()
    {
        if (camera == null || model == null || Time.unscaledTime < nextRender) return;
        nextRender = Time.unscaledTime + .25f;
        camera.Render();
    }

    public void Dispose()
    {
        if (camera != null) camera.targetTexture = null;
        if (root != null) Object.Destroy(root);
        if (texture != null) { texture.Release(); Object.Destroy(texture); }
        root = model = null; camera = null; texture = null;
    }
}
