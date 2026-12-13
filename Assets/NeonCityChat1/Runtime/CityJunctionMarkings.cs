using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NeonDistrict.CityBuild
{
    // Baked meshes only: no geometry planning, physics, per-marking objects,
    // material copies, vegetation edits or chunk rebuilds while driving.
    public sealed class CityJunctionMarkings : MonoBehaviour
    {
        public const float VisibleDistance = 260;
        public static int DrawCalls { get; private set; }
        public static int SubmittedTriangles { get; private set; }
        static CityJunctionMarkings active;
        CityJunctionMarkingBank bank;
        NeonWorldStreamer streamer;
        Camera mainView;
        float nextBind;
        readonly Plane[] planes = new Plane[6];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState() { active = null; DrawCalls = SubmittedTriangles = 0; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Subscribe() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void First() => Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" || active != null || !NeonMapRebuildMode.Enabled) return;
            var source = Resources.Load<CityJunctionMarkingBank>(CityJunctionMarkingBank.ResourcePath);
            if (source == null) return;
            if (!source.ReadyForRuntime()) { Debug.LogError("City crosswalk bank is stale or has no native/visual release; no marking layer activated."); return; }
            var go = new GameObject("Chat1 exact-map city junction markings");
            SceneManager.MoveGameObjectToScene(go, scene);
            active = go.AddComponent<CityJunctionMarkings>(); active.bank = source;
        }
        void Start() { streamer = FindAnyObjectByType<NeonWorldStreamer>(); mainView = Camera.main; }
        void OnEnable() { RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw; }
        void OnDisable() { RenderPipelineManager.beginCameraRendering -= Draw; DrawCalls = SubmittedTriangles = 0; }
        void OnDestroy() { if (active == this) active = null; }
        void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (bank == null || !isActiveAndEnabled || camera == null || camera.cameraType != CameraType.Game ||
                NeonWorldLoading.SuppressCameraRendering(camera)) return;
            if(streamer==null)
            {
                if(Time.unscaledTime<nextBind)return;nextBind=Time.unscaledTime+.5f;
                streamer=FindAnyObjectByType<NeonWorldStreamer>();if(streamer==null)return;
            }
            if (mainView == null && camera.CompareTag("MainCamera")) mainView = camera;
            if (camera != mainView) return;
            DrawCalls = SubmittedTriangles = 0;
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            Vector3 eye = camera.transform.position;
            foreach (var chunk in bank.chunks)
            {
                if (!streamer.IsChunkLoaded(new Vector2Int(chunk.x, chunk.z)) || chunk.worldBounds.SqrDistance(eye) > VisibleDistance * VisibleDistance ||
                    !GeometryUtility.TestPlanesAABB(planes, chunk.worldBounds)) continue;
                Graphics.DrawMesh(chunk.mesh, Matrix4x4.Translate(chunk.origin), NeonRoadSurface.WhitePaint, 0, camera, 0, null, ShadowCastingMode.Off, false);
                DrawCalls++; SubmittedTriangles += chunk.triangles;
            }
        }
    }
}
