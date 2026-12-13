#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

public static partial class NeonNightLookValidation
{
    static readonly string ComparisonFolder = GetComparisonFolder();
    static Rigidbody comparisonCar;
    static GameObject skyline;
    static int sample, lastFrame;
    const int SettleFrames = 45;
    static int DriveFrames => PartThree ? 360 : 180;
    static readonly double[] times = new double[DriveFrames];
    static readonly int[] programs = new int[DriveFrames];
    static readonly long[] frameTriangles = new long[DriveFrames], frameDraws = new long[DriveFrames];
    static ProfilerRecorder trianglesRecorder, drawsRecorder;
    static Recorder uploads;
    static double previous;

    static string GetComparisonFolder()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-night-comparison");
        return index >= 0 ? Path.GetFullPath(args[index+1]) : null;
    }

    static void PrepareComparison(PrototypeCarController car)
    {
        if (ComparisonFolder == null) return;
        Directory.CreateDirectory(ComparisonFolder);
        comparisonCar = car.GetComponent<Rigidbody>();
        if (skyline) UnityEngine.Object.Destroy(skyline);
        if ((carPosition-NeonDestinations.Meeting.Origin).sqrMagnitude < 150*150)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/NikosR34/NikosR34.prefab");
            Require(prefab != null, "Nikos original R34");
            skyline = UnityEngine.Object.Instantiate(prefab);
            skyline.transform.SetPositionAndRotation(carPosition + heading * new Vector3(-2.2f,-.03f,6.4f), heading * Quaternion.Euler(0, 34, 0));
            if (CheckEmitters) capturedBluePaint=skyline.GetComponentsInChildren<Renderer>().SelectMany(r=>r.sharedMaterials)
                .First(m=>m && m.name.StartsWith("MidnightBlue",StringComparison.Ordinal));
        }
        sample = -SettleFrames;
        uploads = Recorder.Get("Shader.CreateGPUProgram");
        if (uploads.isValid) uploads.enabled = true;
        if (PartThree && !trianglesRecorder.Valid)
            trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        if (PartThree && !drawsRecorder.Valid)
            drawsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
    }

    static bool SampleApproach(string site)
    {
        if (ComparisonFolder == null) return true;
        if (lastFrame == Time.frameCount) return false;
        lastFrame = Time.frameCount;
        if (sample <= DriveFrames && File.Exists(Path.Combine(ComparisonFolder,"Parallelbetrieb.tmp")))
        {
            if (sample >= 0) Debug.Log("NIGHT DRIVE RETRY " + site);
            sample = -SettleFrames;
            deadline = EditorApplication.timeSinceStartup + 120;
            return false;
        }
        if (sample > DriveFrames)
        {
            if (sample == DriveFrames+1 && CheckEmitters && !CheckProbe(site,false)) return false;
            sample = DriveFrames+2;
            return SamplePairedCost(site);
        }
        double now = Time.realtimeSinceStartupAsDouble;
        if (ForecourtRoute) FrameTimingManager.CaptureFrameTimings();
        if (sample > 0)
        {
            times[sample-1] = (now-previous)*1000;
            programs[sample-1] = uploads.isValid ? uploads.sampleBlockCount : -1;
            if (PartThree)
            {
                frameTriangles[sample-1] = trianglesRecorder.Valid && trianglesRecorder.Count > 0 ? trianglesRecorder.LastValue : -1;
                frameDraws[sample-1] = drawsRecorder.Valid && drawsRecorder.Count > 0 ? drawsRecorder.LastValue : -1;
            }
            if (ForecourtRoute)
            {
                gpuTimes[sample-1] = -1;
                if (FrameTimingManager.GetLatestTimings(1,timing) > 0 && timing[0].frameStartTimestamp != lastTiming)
                {
                    gpuTimes[sample-1] = timing[0].gpuFrameTime;
                    lastTiming = timing[0].frameStartTimestamp;
                }
            }
        }
        if (sample == DriveFrames)
        {
            Debug.Log("NIGHT DRIVE END " + site);
            File.WriteAllLines(Path.Combine(ComparisonFolder,site+"-Frames.csv"),
                new[]{"frame;wall_ms;shader_create_gpu_program"+(ForecourtRoute ? ";gpu_ms" : "")+(PartThree ? ";triangles;draw_calls" : "")}.Concat(times.Select((t,i)=>
                    (i+1)+";"+t.ToString("F4",CultureInfo.InvariantCulture)+";"+programs[i]+
                    (ForecourtRoute ? ";"+gpuTimes[i].ToString("F4",CultureInfo.InvariantCulture) : "")+
                    (PartThree ? ";"+frameTriangles[i]+";"+frameDraws[i] : ""))));
            if (!PartThree) SaveProbe(site);
            ++sample;
            return false;
        }
        if (sample == 0)
        {
            Debug.Log("NIGHT DRIVE BEGIN " + site + " " + SystemInfo.graphicsDeviceName + " " + Screen.width + "x" + Screen.height);
        }
        PositionForFrame(sample);
        previous = now;
        ++sample;
        return false;
    }

    static void PositionForFrame(int index)
    {
        float fraction = Mathf.Clamp01((index+1f)/DriveFrames);
        Vector3 position = carPosition - heading * Vector3.forward * (1-fraction)*14;
        comparisonCar.position = position;
        comparisonCar.transform.position = position;
        Camera.main.transform.SetPositionAndRotation(position-heading*Vector3.forward*5.6f+Vector3.up*1.65f,heading*Quaternion.Euler(4,0,0));
    }

    static void SaveProbe(string site)
    {
        var cube = Shader.GetGlobalTexture("_NeonWeatherReflection") as RenderTexture;
        Require(cube && cube.dimension == UnityEngine.Rendering.TextureDimension.Cube, site+" wet cube");
        var active = RenderTexture.active;
        var image = new Texture2D(6*cube.width,cube.height,TextureFormat.RGB24,false);
        try
        {
            for (int i=0;i<6;i++)
            {
                Graphics.SetRenderTarget(cube,0,(CubemapFace)i);
                image.ReadPixels(new Rect(0,0,cube.width,cube.height),i*cube.width,0,false);
            }
            File.WriteAllBytes(Path.Combine(ComparisonFolder,site+"-Probe.png"), image.EncodeToPNG());
        }
        finally { RenderTexture.active = active; UnityEngine.Object.DestroyImmediate(image); }
    }
}
#endif
