using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal static class NeonStoryModelChecks
{
    internal static IEnumerator Exercise()
    {
        const int width = 512, height = 640, layer = 29;
        string[] names = { "Niko", "Mira", "Leyla", "Martin" };
        string[] cars = { CityTrafficVehicleCatalog.NikoSkyline, "traffic_vw_polo", "traffic_bmw_e46", "traffic_fox" };
        string[] features = { "Nikos Strickmuetze", "ponytail01", "ponytail01", "afro01" };
        var stage = new GameObject("Isolated story model check");
        var camera = new GameObject("Portrait camera").AddComponent<Camera>();
        camera.transform.SetParent(stage.transform);
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.15f, .19f, .22f);
        camera.orthographic = true;
        camera.orthographicSize = .41f;
        camera.nearClipPlane = .08f;
        camera.farClipPlane = 6;
        camera.cullingMask = 1 << layer;
        var key = new GameObject("Portrait key").AddComponent<Light>();
        key.transform.SetParent(stage.transform);
        key.type = LightType.Directional;
        key.intensity = .85f;
        key.cullingMask = 1 << layer;
        var fill = new GameObject("Portrait fill").AddComponent<Light>();
        fill.transform.SetParent(stage.transform);
        fill.type = LightType.Directional;
        fill.intensity = .22f;
        fill.cullingMask = 1 << layer;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.48f, .48f, .48f);
        RenderSettings.reflectionIntensity = .25f;
        var film = new Texture2D(names.Length * width, height, TextureFormat.RGB24, false);
        var target = new RenderTexture(width, height, 24) { antiAliasing = 4 };
        var previous = RenderTexture.active;
        bool previousCompilation = ShaderUtil.allowAsyncCompilation;
        var bodies = new HashSet<Mesh>();
        try
        {
            ShaderUtil.allowAsyncCompilation = false;
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                var actor = new NeonStoryMotorist(stage.transform, name, cars[i]);
                try
                {
                    double deadline = Time.realtimeSinceStartupAsDouble + 40;
                    do
                    {
                        actor.Show(Vector3.zero, Quaternion.identity, true, 0, false);
                        if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException(name);
                        yield return null;
                    } while (!actor.Standing);
                    var person = actor.Car.Find(name);
                    var parts = person.GetComponentsInChildren<SkinnedMeshRenderer>();
                    var face = parts.Single(r => r.sharedMaterials.Any(m => m.name.EndsWith(".body", StringComparison.Ordinal)));
                    var texture = face.sharedMaterial;
                    bool textured = texture.GetTexturePropertyNameIDs().Any(id => texture.GetTexture(id) != null);
                    var anim = person.GetComponentInChildren<Animation>();
                    if (!bodies.Add(face.sharedMesh) || !textured || face.bones.Length < 20 ||
                        !parts.Any(r => r.sharedMesh.name.Contains(features[i]) || r.name.Contains(features[i])) ||
                        !anim.IsPlaying("Idle_Standing")) throw new Exception("Figurenmodell oder Standpose: " + name);
                    foreach (Transform item in person.GetComponentsInChildren<Transform>()) item.gameObject.layer = layer;
                    var head = person.GetComponentsInChildren<Transform>().Single(t => t.name == "head");
                    var gaze = Quaternion.AngleAxis(i == 1 ? -8 : 8, Vector3.up) * person.forward;
                    var focus = head.position - .13f * Vector3.up;
                    camera.transform.position = focus + gaze * 2.3f + .045f * Vector3.up;
                    camera.transform.LookAt(focus);
                    key.transform.rotation = Quaternion.LookRotation(-gaze + .75f * person.right - .7f * Vector3.up);
                    fill.transform.rotation = Quaternion.LookRotation(-gaze - .85f * person.right - .12f * Vector3.up);
                    camera.targetTexture = target;
                    camera.Render();
                    yield return null;
                    camera.Render();
                    RenderTexture.active = target;
                    film.ReadPixels(new Rect(0, 0, width, height), i * width, 0, false);
                    actor.Show(Vector3.zero, Quaternion.identity, false, 0, true);
                    var crown = head.Find("CabinCrown");
                    if (actor.Standing || !anim.IsPlaying("Sit_Stand") ||
                        !Mathf.Approximately(anim["Sit_Stand"].normalizedTime, .5f) || crown == null ||
                        crown.position.y > CityTrafficVehicleCatalog.Get(cars[i]).Size.y - .06f)
                        throw new Exception("Sitzpose: " + name);
                    Debug.Log("STORY MODEL PASS · " + name + " · eigenes Gesichtsmesh, Textur, sichtbares Merkmal, Stand- und Sitzpose");
                }
                finally { actor.Clear(); }
            }
            film.Apply();
            Directory.CreateDirectory("Logs");
            File.WriteAllBytes("Logs/Storyfiguren-Portraets.png", film.EncodeToPNG());
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = previousCompilation;
            RenderTexture.active = previous;
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target); Object.Destroy(film); Object.Destroy(stage);
        }
    }
}
