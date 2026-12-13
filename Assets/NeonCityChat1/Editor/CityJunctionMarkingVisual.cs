#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace NeonDistrict.CityBuild.Editor
{
    public static class CityJunctionMarkingVisual
    {
        [Serializable] sealed class View { public string district, before, after, beforeSha256, afterSha256; public Vector2 center; public int changedPixels; }
        [Serializable] sealed class Proof
        {
            public string utc, error, bankSha256; public bool passed, actualEditorGpuRender, windowsBuild = false, fpsMeasured = false, fullWorldVisualAccepted = false;
            public string scope = "Actual canonical asphalt/sidewalk meshes and new serialized paint meshes in a native URP preview scene. Buildings/vegetation are deliberately not part of this isolated road-marking comparison; no whole-world visual claim.";
            public List<View> views = new List<View>();
        }
        static string Arg(string name) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        static GameObject DrawMesh(string name, Mesh mesh, Material material, Vector3 origin, UnityEngine.SceneManagement.Scene scene)
        {
            var go = new GameObject(name); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene); go.transform.position = origin;
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material; return go;
        }
        static Mesh Surface(NeonExactRoadWorld.SurfaceData data, string name)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; mesh.vertices = data.Vertices; mesh.triangles = data.Triangles;
            mesh.uv = data.UV; mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        public static void Run()
        {
            var proof = new Proof { utc = DateTime.UtcNow.ToString("o") }; int exit = 1; string output = Arg("-neon-city-marking-visual-output");
            var oldAmbient = RenderSettings.ambientMode; var oldColor = RenderSettings.ambientLight;
            try
            {
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                Need(output != null && Path.GetFullPath(output).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Private worktree visual output required");
                Need(!Directory.Exists(output), "Fresh visual evidence directory required"); Directory.CreateDirectory(output);
                var source = AssetDatabase.LoadAssetAtPath<CityJunctionMarkingBank>(CityJunctionMarkingBank.CandidatePath); Need(source != null && source.MatchesCurrentMap(), "Actual native-passed serialized paint candidate required");
                using (var hash = SHA256.Create()) proof.bankSha256 = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(CityJunctionMarkingBank.CandidatePath))).Replace("-", "").ToLowerInvariant();
                var native = JsonUtility.FromJson<CityJunctionMarkingBake.Report>(File.ReadAllText(Arg("-neon-city-marking-native-proof")));
                Need(native.passed && native.geometrySha256 == source.geometrySha256, "Actual native proof does not bind bank geometry");
                var choices = native.attempts.Where(a => a.accepted && a.kind == "crosswalk" &&
                    Mathf.Repeat(a.center.x + 5000, 1000) > 70 && Mathf.Repeat(a.center.x + 5000, 1000) < 930 &&
                    Mathf.Repeat(a.center.y + 5000, 1000) > 70 && Mathf.Repeat(a.center.y + 5000, 1000) < 930)
                    .GroupBy(a => a.district).Select(g => g.First()).Take(4).ToArray();
                Need(choices.Length > 0, "No actual accepted crossing view available");
                foreach (var choice in choices)
                {
                    var scene = EditorSceneManager.NewPreviewScene(); var temp = new List<Mesh>(); RenderTexture rt = null; Texture2D read = null;
                    try
                    {
                        var cell = NeonWorldStreamer.Cell(new Vector3(choice.center.x, 0, choice.center.y)); var data = NeonExactRoadWorld.CreateMeshData(cell.x, cell.y);
                        var asphalt = Surface(data.Asphalt, "Actual canonical asphalt"); var walks = Surface(data.Sidewalks, "Actual canonical sidewalks"); var oldPaint = Surface(data.Markings, "Existing centerlines"); temp.Add(asphalt); temp.Add(walks); temp.Add(oldPaint);
                        DrawMesh(asphalt.name, asphalt, NeonRoadSurface.Shared, data.Origin, scene); DrawMesh(walks.name, walks, NeonLandscapeSurface.Paving, data.Origin, scene); DrawMesh(oldPaint.name, oldPaint, NeonRoadSurface.WhitePaint, data.Origin, scene);
                        var overlay = source.chunks.First(c => c.x == cell.x && c.z == cell.y); var markings = DrawMesh("New actual native crossing bank", overlay.mesh, NeonRoadSurface.WhitePaint, overlay.origin, scene);
                        var lightGo = new GameObject("Preview daylight"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo, scene); var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f; lightGo.transform.rotation = Quaternion.Euler(55, -30, 0);
                        var cameraGo = new GameObject("Actual city marking inspection camera"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraGo, scene); var camera = cameraGo.AddComponent<Camera>();
                        camera.scene = scene; camera.overrideSceneCullingMask = EditorSceneManager.GetSceneCullingMask(scene); camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.10f, .13f, .15f);
                        camera.fieldOfView = 52; camera.nearClipPlane = .1f; camera.farClipPlane = 250; camera.allowHDR = false; cameraGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
                        Vector3 target = new Vector3(choice.center.x, NeonExactRoadWorld.Height(choice.center), choice.center.y); cameraGo.transform.position = target + new Vector3(26, 32, -34); cameraGo.transform.LookAt(target);
                        rt = new RenderTexture(1024, 640, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; camera.targetTexture = rt; camera.aspect = 1.6f;
                        read = new Texture2D(1024, 640, TextureFormat.RGBA32, false, false); var view = new View { district = choice.district, center = choice.center };
                        Color32[] before = null;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            markings.SetActive(pass == 1);
                            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                            Need(RenderPipeline.SupportsRenderRequest(camera, request), "Native URP render requests required");
                            RenderPipeline.SubmitRenderRequest(camera, request);
                            RenderPipeline.SubmitRenderRequest(camera, request);
                            var previous = RenderTexture.active;
                            try { RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, 1024, 640), 0, 0); read.Apply(); } finally { RenderTexture.active = previous; }
                            string path = Path.Combine(output, "View-" + proof.views.Count + (pass == 0 ? "-Before.png" : "-After.png")); File.WriteAllBytes(path, read.EncodeToPNG());
                            if (pass == 0) { before = read.GetPixels32(); view.before = path; }
                            else { var after = read.GetPixels32(); for (int i = 0; i < before.Length; i++) if (Math.Abs(before[i].r - after[i].r) + Math.Abs(before[i].g - after[i].g) + Math.Abs(before[i].b - after[i].b) > 12) view.changedPixels++; view.after = path; }
                        }
                        using(var hash=SHA256.Create())
                        {
                            view.beforeSha256=BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(view.before))).Replace("-","").ToLowerInvariant();
                            view.afterSha256=BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(view.after))).Replace("-","").ToLowerInvariant();
                        }
                        Need(view.changedPixels > 200, "No visible actual paint in native URP comparison"); proof.views.Add(view);
                    }
                    finally { EditorSceneManager.ClosePreviewScene(scene); foreach (var mesh in temp) Object.DestroyImmediate(mesh); if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); } if (read != null) Object.DestroyImmediate(read); }
                }
                proof.passed = proof.actualEditorGpuRender = true; exit = 0;
            }
            catch (Exception e) { proof.error = e.ToString(); Debug.LogException(e); }
            finally
            {
                RenderSettings.ambientMode = oldAmbient; RenderSettings.ambientLight = oldColor;
                if (output != null) { Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "Visual-Proof.json"), JsonUtility.ToJson(proof, true)); }
                if (Application.isBatchMode) EditorApplication.Exit(exit);
            }
        }
    }
}
#endif
