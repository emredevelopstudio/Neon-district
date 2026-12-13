#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class NeonDx12PresentationBuild
{
    public static void Run() => Build(true);

    public static void RunBaseline() => Build(false);

    static void Build(bool enhanced)
    {
        NeonWindowsGraphicsPolicy.Configure();
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(
            "Assets/NeonDistrictPrototype/Rendering/PrototypeRenderer.asset");
        // Forward rendering and the project's shaders use depth without stencil.
        // Retain 32-bit floating-point depth while reducing the attachment size.
        renderer.depthAttachmentFormat = enhanced ? DepthFormat.Depth_32 : DepthFormat.Default;
        EditorUtility.SetDirty(renderer);
        PlayerSettings.graphicsJobMode = GraphicsJobMode.Split;
        AssetDatabase.SaveAssets();
        Debug.Log("NEON DX12 PRESENTATION depthAttachment=" + renderer.depthAttachmentFormat +
            "; graphicsJobs=" + PlayerSettings.graphicsJobMode);
        NeonOpenWorldEditor.BuildWindowsLz4Profiled();
    }
}
#endif
