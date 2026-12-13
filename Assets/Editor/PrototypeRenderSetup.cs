#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Run with -executeMethod PrototypeRenderSetup.Configure. Existing assets are
// reused only when they are the expected pair; never overwrite asset files.
public static class PrototypeRenderSetup
{
    private const string PrototypeFolder = "Assets/NeonDistrictPrototype";
    private const string Folder = PrototypeFolder + "/Rendering";
    private const string RendererPath = Folder + "/PrototypeRenderer.asset";
    private const string PipelinePath = Folder + "/PrototypeURP.asset";

    public static void Configure()
    {
        EnsureFolder("Assets", "NeonDistrictPrototype");
        EnsureFolder(PrototypeFolder, "Rendering");

        bool rendererExists = File.Exists(RendererPath) || AssetDatabase.LoadMainAssetAtPath(RendererPath) != null;
        bool pipelineExists = File.Exists(PipelinePath) || AssetDatabase.LoadMainAssetAtPath(PipelinePath) != null;
        UniversalRenderPipelineAsset pipeline;

        if (rendererExists || pipelineExists)
        {
            // Do not repair or overwrite partial or unexpected files automatically.
            if (!rendererExists || !pipelineExists)
                throw new InvalidOperationException("Incomplete URP asset pair; existing files were left unchanged.");
            var existingRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (existingRenderer == null || pipeline == null || pipeline.rendererDataList.Length == 0 || pipeline.rendererDataList[0] != existingRenderer)
                throw new InvalidOperationException("Existing URP assets are not the expected renderer/pipeline pair; no asset was overwritten.");
        }
        else
        {
            var postProcess = AssetDatabase.LoadAssetAtPath<PostProcessData>(UniversalRenderPipelineAsset.packagePath + "/Runtime/Data/PostProcessData.asset");
            if (postProcess == null)
                throw new InvalidOperationException("Default URP post-processing data is unavailable; no URP assets were created.");

            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            renderer.postProcessData = postProcess;
            ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
            AssetDatabase.CreateAsset(renderer, RendererPath);
            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(pipeline, PipelinePath);
            AssetDatabase.SaveAssets();
        }

        // A per-quality override, if one is configured, takes precedence over
        // this project default. The current project's levels have no overrides.
        GraphicsSettings.defaultRenderPipeline = pipeline;
        AssetDatabase.SaveAssets();
        Debug.Log("Prototype URP configured: " + PipelinePath + ". Restart Unity before reimporting the GLB.");
    }

    private static void EnsureFolder(string parent, string name)
    {
        string path = parent + "/" + name;
        if (!AssetDatabase.IsValidFolder(path))
        {
            if (Directory.Exists(path))
                throw new InvalidOperationException("Directory exists but is not registered as a Unity folder: " + path);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, name)))
                throw new IOException("Could not create Unity folder: " + path);
        }
    }
}
#endif
