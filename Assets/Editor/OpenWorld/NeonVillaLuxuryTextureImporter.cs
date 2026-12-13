#if UNITY_EDITOR
using UnityEditor;

// External glTF images are imported separately by Unity. Data maps must stay
// linear; glTFast's embedded-image color-space repair cannot fix these files.
public sealed class NeonVillaLuxuryTextureImporter : AssetPostprocessor
{
    public override uint GetVersion()=>1;
    private void OnPreprocessTexture()
    {
        if(!assetPath.StartsWith("Assets/Resources/VillaLuxury/"))return;
        var importer=(TextureImporter)assetImporter;importer.maxTextureSize=2048;importer.anisoLevel=8;
        if(assetPath.Contains("_nor_gl_") || assetPath.Contains("_arm_") || assetPath.Contains("_rough_") || assetPath.EndsWith(" smoothness.png"))importer.sRGBTexture=false;
        if(assetPath.Contains("/textures/") && assetPath.Contains("_nor_gl_"))importer.textureType=TextureImporterType.Default;
    }
}
#endif
