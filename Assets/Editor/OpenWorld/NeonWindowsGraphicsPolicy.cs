#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

// The Windows platform profile and any active custom profile share this policy.
public sealed class NeonWindowsGraphicsPolicy : IPreprocessBuildWithReport
{
    public int callbackOrder => int.MinValue;

    [InitializeOnLoadMethod]
    static void Initialize() => EditorApplication.delayCall += Configure;

    static GraphicsDeviceType[] RequiredApis()=>NeonReferenceWorldRevision.Enabled?
        new[]{GraphicsDeviceType.Direct3D11,GraphicsDeviceType.Direct3D12}:
        new[]{GraphicsDeviceType.Direct3D12,GraphicsDeviceType.Direct3D11};

    public static void Configure()
    {
        // InitializeOnLoad is invoked again while entering Play Mode. A delayed
        // settings mutation there invalidates import dependencies and can block
        // native clone controls/normal gameplay behind an unrelated full refresh.
        // Build preflight runs in Edit Mode and still enforces this exact policy.
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        const BuildTarget target = BuildTarget.StandaloneWindows64;
        // Release-player frame timings are required for repeatable native
        // CPU/GPU comparisons, including subsequent scripts-only exports.
        if(!PlayerSettings.enableFrameTimingStats)PlayerSettings.enableFrameTimingStats = true;
        if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneWindows64 ||
            EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneWindows)
            if(PlayerSettings.graphicsJobMode!=GraphicsJobMode.Split)
            PlayerSettings.graphicsJobMode = GraphicsJobMode.Split;
        var required = RequiredApis();
        if (PlayerSettings.GetUseDefaultGraphicsAPIs(target) ||
            !PlayerSettings.GetGraphicsAPIs(target).SequenceEqual(required))
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
            PlayerSettings.SetGraphicsAPIs(target, required);
        }
    }

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows64 &&
            report.summary.platform != BuildTarget.StandaloneWindows) return;
        Configure();
        if (PlayerSettings.GetUseDefaultGraphicsAPIs(report.summary.platform) ||
            PlayerSettings.GetGraphicsAPIs(report.summary.platform).FirstOrDefault() != RequiredApis()[0])
            throw new BuildFailedException("Neon District Windows requires its current source-defined first graphics API: "+RequiredApis()[0]);
        Debug.Log("NEON WINDOWS GRAPHICS POLICY automatic=False; APIs="+string.Join(", ",RequiredApis())+"; graphicsJobs=Split; customBuildProfiles=" +
            AssetDatabase.FindAssets("t:BuildProfile", new[] { "Assets" }).Length);
    }
}
#endif
