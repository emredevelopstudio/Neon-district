#if UNITY_EDITOR
using UnityEditor;

// Normal maps used by the runtime PBR finishes must not be imported as sRGB.
public sealed class NeonVillaPremiumAssetImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/VillaPremiumAssets/") || !assetPath.Contains("_nor_gl_")) return;
        var importer=(TextureImporter)assetImporter;
        importer.textureType=TextureImporterType.NormalMap;
        importer.sRGBTexture=false;
        importer.maxTextureSize=1024;
    }
}
#endif
