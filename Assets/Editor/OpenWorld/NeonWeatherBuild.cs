#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonWeatherBuild
{
    public static bool IsBuildingWeather { get; private set; }
    public static void Run()
    {
        var target = BuildTarget.StandaloneWindows64;
        bool defaults = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
        var apis = PlayerSettings.GetGraphicsAPIs(target);
        try
        {
            Physics.simulationMode = SimulationMode.FixedUpdate;
            Check(Mathf.Approximately(NeonWeatherSystem.GripMultiplier(0),1), "Dry grip must remain identical");
            Check(NeonWeatherSystem.GripMultiplier(1) < .75f, "Wet tyres must lose grip");
            Check(NeonWeatherSystem.AdvanceWetness(1,0,1) > .99f, "Roads must dry gradually");
            Check(NeonWeatherSystem.AdvanceWetness(1,0,180) == 0, "Roads must finish drying");
            Check(NeonWeatherSystem.AdvanceWetness(0,1,24) == 1, "Rain must soak roads");
            foreach (string name in new[] { "WeatherParticle", "WetGlass", "GlassMask", "VehicleBeads" })
            {
                Shader shader = Resources.Load<Shader>("Weather/"+name);
                Check(shader != null, "Missing shader " + name);
                foreach (var message in ShaderUtil.GetShaderMessages(shader))
                    if (message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) throw new Exception(message.message);
            }
            foreach (string path in new[] { "Assets/Resources/NeonRoads/RoadAsphaltWorld.shader", "Assets/Resources/NeonLandscape/GroundWorld.shader" })
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                Check(shader != null, "Missing shader " + path);
                foreach (var message in ShaderUtil.GetShaderMessages(shader))
                    if (message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) throw new Exception(message.message);
            }
            Debug.Log("WEATHER VALIDATION PASS: shaders, wet grip and wetness transitions");
            NeonGarageMenuBuild.Run();
        }
        catch (Exception error)
        {
            IsBuildingWeather = false;
            PlayerSettings.SetGraphicsAPIs(target,apis);PlayerSettings.SetUseDefaultGraphicsAPIs(target,defaults);
            Debug.LogError("WEATHER WINDOWS BUILD FAIL " + error); EditorApplication.Exit(1);
        }
    }
    static void Check(bool value,string message) { if (!value) throw new Exception(message); }
}
#endif
