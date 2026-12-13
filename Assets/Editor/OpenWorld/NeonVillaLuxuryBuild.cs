#if UNITY_EDITOR
// Explicit authoring/build entry point; never runs on scene load.
public static class NeonVillaLuxuryBuild
{
    public static void Run()
    {
        NeonVillaLuxuryAuthoring.Run();
        NeonGltfColorSpaceGuard.Validate();
        NeonVillaSevenBayBuild.Run();
    }
}
#endif
