using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Opt-in screenshots from the running Windows player; teleports are for framing only.
public sealed class NeonCityVisualCheck : MonoBehaviour
{
    private string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,"-neon-city-visual-check");
        if (i<0 || i+1>=args.Length) return;
        new GameObject("Temporary city visual check").AddComponent<NeonCityVisualCheck>().output=args[i+1];
    }
    private IEnumerator Start()
    {
        var car=FindFirstObjectByType<PrototypeCarController>(); var camera=Camera.main;
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();
        if(car==null || camera==null || follow==null || string.IsNullOrWhiteSpace(output)) { Debug.LogError("CITY VISUAL: missing camera, player or output"); Application.Quit(1); yield break; }
        Application.runInBackground = true;
        Directory.CreateDirectory(output);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-street-assets") >= 0)
        {
            yield return StreetAssets(car, camera, follow);
            yield break;
        }
        // Third-person view for comparable stills; does not persist a player preference.
        typeof(PrototypeFollowCamera).GetField("firstPerson",BindingFlags.Instance|BindingFlags.NonPublic)?.SetValue(follow,false);
        yield return new WaitForSecondsRealtime(4f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"01-werkstatt.png")); yield return new WaitForSecondsRealtime(1f);
        Place(car,camera,new Vector3(250,.8f,250),Quaternion.identity); yield return new WaitForSecondsRealtime(4f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"02-kreuzung.png")); yield return new WaitForSecondsRealtime(1f);
        Place(car,camera,new Vector3(-250,.8f,-500),Quaternion.identity); yield return new WaitForSecondsRealtime(4f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"03-nebenstrasse.png")); yield return new WaitForSecondsRealtime(1f);
        Place(car,camera,new Vector3(500,.8f,500),Quaternion.Euler(0,90,0)); yield return new WaitForSecondsRealtime(4f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"04-innenstadt.png")); yield return new WaitForSecondsRealtime(1f);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-district-angles") >= 0)
            yield return DistrictAngles(car, camera, follow);
        Place(car,camera,new Vector3(0,.8f,0),Quaternion.identity); yield return new WaitForSecondsRealtime(4f);
        follow.enabled=false; var hud=car.GetComponent<PrototypeDrivingHUD>(); if(hud!=null) hud.enabled=false;
        var trial=car.GetComponent<PrototypeTimeTrial>(); if(trial!=null) trial.enabled=false;
        RenderSettings.fog=false; camera.orthographic=true; camera.orthographicSize=1200; camera.farClipPlane=5000; camera.transform.SetPositionAndRotation(new Vector3(0,2000,0),Quaternion.Euler(90,0,0));
        yield return new WaitForSecondsRealtime(2f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"05-stadtuebersicht.png")); yield return new WaitForSecondsRealtime(2f);
        Debug.Log("CITY VISUAL: player screenshots completed (teleports used for framing): "+output); Application.Quit(0);
    }

    private IEnumerator StreetAssets(PrototypeCarController car, Camera camera, PrototypeFollowCamera follow)
    {
        yield return new WaitForSecondsRealtime(3f);
        yield return NeonWorldLoading.PrepareCurrentArea();
        if (!NeonWorldLoading.Succeeded)
        {
            Debug.LogError("STREET ASSETS: loading failed: " + NeonWorldLoading.Error);
            Application.Quit(1);
            yield break;
        }
        var body = car.GetComponent<Rigidbody>();
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.None;
        car.enabled = false;
        follow.enabled = false;
        var hud = car.GetComponent<PrototypeDrivingHUD>();
        if (hud != null) hud.enabled = false;
        var trial = car.GetComponent<PrototypeTimeTrial>();
        if (trial != null) trial.enabled = false;

        Material brick = NeonCityStreetAssets.Brick;
        bool brickUsed = false;
        foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (brick != null && renderer.enabled && renderer.sharedMaterial == brick) { brickUsed = true; break; }
        if (!brickUsed || brick.GetTexture("_BaseMap")?.width != 2048 || brick.GetTexture("_BumpMap") == null ||
            brick.GetTexture("_MetallicGlossMap") == null)
        {
            Debug.LogError("STREET ASSETS: Bricks029 material or PBR maps missing from rendered facades");
            Application.Quit(1);
            yield break;
        }

        var groups = FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
        string[] names = { "StreetBench", "MetalBin", "GatedFence", "FireEscape", "Maple", "Maple" };
        float[] distances = { 3.4f, 2.45f, 7.2f, 11f, 10f, 34f };
        float[] heights = { .5f, .52f, 1.12f, 3.5f, 3f, 3f };
        for (int i = 0; i < names.Length; i++)
        {
            LODGroup target = null;
            int count = 0;
            foreach (var group in groups)
            {
                if (group.name != "Street asset " + names[i]) continue;
                count++;
                if (target == null || group.transform.position.sqrMagnitude < target.transform.position.sqrMagnitude)
                    target = group;
            }
            if (target == null || (names[i] == "Maple" && target.lodCount != 2))
            {
                Debug.LogError("STREET ASSETS: placement or LOD missing for " + names[i]);
                Application.Quit(1);
                yield break;
            }
            var root = target.transform;
            Vector3 aim = root.position + Vector3.up * heights[i];
            Vector3 view = aim + root.forward * distances[i] + root.right * (i >= 2 ? 2.2f : .8f)
                + Vector3.up * (i < 2 ? .85f : 1.3f);
            body.position = view + root.forward * 9f;
            camera.transform.SetPositionAndRotation(view, Quaternion.LookRotation(aim - view));
            Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, $"Asset-{i + 1:00}-{names[i]}.png"));
            yield return new WaitForSecondsRealtime(.45f);
            Debug.Log($"STREET ASSETS: {names[i]}; placements={count}; LODs={target.lodCount}; distance={distances[i]}");
        }
        Debug.Log("STREET ASSETS PASS: approved facade material and all five model types in the main world");
        Application.Quit(0);
    }

    private IEnumerator DistrictAngles(PrototypeCarController car, Camera camera, PrototypeFollowCamera follow)
    {
        var body = car.GetComponent<Rigidbody>();
        var hud = car.GetComponent<PrototypeDrivingHUD>();
        follow.enabled = false;
        car.enabled = false;
        if (hud != null) hud.enabled = false;
        Vector2Int[] chunks = { new Vector2Int(4, 4), new Vector2Int(4, 5), new Vector2Int(5, 4), new Vector2Int(5, 5) };
        string[] names = { "06-suedwest", "07-nordwest", "08-suedost", "09-nordost" };
        for (int i = 0; i < chunks.Length; i++)
        {
            foreach (var lot in NeonCityBuildings.GetSites(chunks[i].x, chunks[i].y))
            {
                if (!lot.districtFrontage || lot.height > 35f) continue;
                bool frontOnX = Mathf.Abs(lot.front.x) > .5f;
                float depth = frontOnX ? lot.width : lot.depth;
                Vector2 side = new Vector2(-lot.front.y, lot.front.x);
                Vector2 eye = lot.center + lot.front * (depth * .5f + 24f) + side * 10f;
                float ground = OpenWorldLandscape.GroundSurfaceHeight(eye.x, eye.y);
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = new Vector3(eye.x, ground + .9f, eye.y);
                Vector3 from = body.position + Vector3.up * 2.55f;
                Vector3 target = new Vector3(lot.center.x, ground + 3.2f, lot.center.y);
                camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
                Physics.SyncTransforms();
                yield return new WaitForSecondsRealtime(3f);
                ScreenCapture.CaptureScreenshot(Path.Combine(output, names[i] + ".png"));
                yield return new WaitForSecondsRealtime(.6f);
                break;
            }
        }
        car.enabled = true;
    }
    private static void Place(PrototypeCarController car, Camera camera, Vector3 position, Quaternion rotation)
    {
        var b=car.GetComponent<Rigidbody>(); b.linearVelocity=Vector3.zero; b.angularVelocity=Vector3.zero; b.position=position; b.rotation=rotation;
        camera.transform.SetPositionAndRotation(position+rotation*new Vector3(0,3,-7),rotation); Physics.SyncTransforms();
    }
}
