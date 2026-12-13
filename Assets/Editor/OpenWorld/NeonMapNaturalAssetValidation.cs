#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonMapNaturalAssetValidation
{
    [Serializable] sealed class Pin{public string path,sha256;public long bytes;}
    [Serializable] sealed class Inputs{public int format=1;public string mapSha256,terrainGeometrySha256,profileHash,buildingSha256,parcelGeometrySha256,urbanProducerPinsSha256;public int poiRevision;public List<Pin> files=new List<Pin>();}
    const string InputsPath="Assets/Resources/NeonMapNaturalAssets/SourceInputs.json";
    public static void BindInputs(NeonMapNaturalAssetBank bank)
    {
        var layout=NeonMapUrbanLayout.Shared;
        bank.terrainGeometrySha256=NeonExactMapTerrain.SourceGeometryHash;bank.profileHash=NeonExactRoadProfiles.CurrentProfileHash;
        bank.buildingSha256=layout.BuildingSha256;bank.parcelGeometrySha256=layout.GeometrySha256;
        bank.urbanProducerPinsSha256=NeonMapParcelFrontageBank.CurrentProducerPins(out _);bank.poiRevision=NeonExactPoiLayout.Revision;
        var inputs=new Inputs{mapSha256=bank.mapSha256,terrainGeometrySha256=bank.terrainGeometrySha256,profileHash=bank.profileHash,buildingSha256=bank.buildingSha256,parcelGeometrySha256=bank.parcelGeometrySha256,urbanProducerPinsSha256=bank.urbanProducerPinsSha256,poiRevision=bank.poiRevision};
        foreach(string path in CurrentFiles())inputs.files.Add(new Pin{path=path,sha256=FileHash(path),bytes=new FileInfo(path).Length});
        Directory.CreateDirectory(Path.GetDirectoryName(InputsPath));File.WriteAllText(InputsPath,JsonUtility.ToJson(inputs,true),new UTF8Encoding(false));AssetDatabase.ImportAsset(InputsPath,ImportAssetOptions.ForceSynchronousImport);
        bank.sourceManifestSha256=FileHash(InputsPath);
    }
    static List<string> CurrentFiles()
    {
        var set=new HashSet<string>(StringComparer.Ordinal);
        void Add(string path){if(File.Exists(path))set.Add(path.Replace('\\','/'));else throw new InvalidOperationException("Current nature input missing: "+path);}
        foreach(string path in Directory.GetFiles("Assets/Art/NeonMapCityAssets20261112B/Nature/Models","*.glb"))Add(path);
        Add("Assets/Art/NeonMapCityAssets20261112B/Nature/Runtime-Models.json");
        foreach(string path in Directory.GetFiles("Assets/Scripts/OpenWorld","NeonMapNatural*.cs"))Add(path);
        foreach(string path in new[]{"Assets/Scripts/OpenWorld/NeonMapVegetation.cs","Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs","Assets/Scripts/OpenWorld/NeonExactPoiLayout.cs","Assets/Editor/OpenWorld/NeonMapNaturalAssetBake.cs","Assets/Editor/OpenWorld/NeonMapNaturalAssetValidation.cs","Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonMap/ExactRoadBindings.json","Assets/Resources/NeonMap/UrbanLayout.json","Packages/manifest.json","Packages/packages-lock.json"})Add(path);
        var forest=Resources.Load<NeonForestBank>("NeonForest/Bank");if(forest==null)throw new InvalidOperationException("Actual native forest source bank missing");
        foreach(string source in new[]{AssetDatabase.GetAssetPath(forest),"Assets/Resources/NeonNature/Plant5.asset","Assets/Resources/NeonNature/Plant5.mat","Assets/Resources/NeonCityGreen/Bank.asset"})
            foreach(string path in AssetDatabase.GetDependencies(source,true))if(path.StartsWith("Assets/",StringComparison.Ordinal)&&File.Exists(path))Add(path);
        Add("Assets/Editor/OpenWorld/NeonCityGreenBuild.cs");Add("Assets/Editor/OpenWorld/NeonNatureAssets.cs");Add("Assets/NeonNatureSources/LICENSE.txt");
        foreach(string source in Directory.GetFiles("Assets/NeonNatureSources/tree_small_02","*",SearchOption.TopDirectoryOnly))if(!source.EndsWith(".meta",StringComparison.Ordinal))Add(source);
        // The explicit native UV-only producer and its verified receipt/input
        // inventory must precede fresh nature publication; no blind hash patch.
        Add(NeonForestSourceUvRepair.SourcePath);
        foreach(string path in NeonForestSourceUvRepair.RequiredFiles())Add(path);
        string variants="Assets/Resources/NeonMapBuildingVariants/Bank.asset";
        if(File.Exists(variants))foreach(string path in AssetDatabase.GetDependencies(variants,true))if(path.StartsWith("Assets/",StringComparison.Ordinal)&&File.Exists(path))Add(path);
        var result=set.ToList();result.Sort(StringComparer.Ordinal);return result;
    }
    // Full appearance identity. MaterialHash remains unchanged; this
    // additional binding includes exact shader/texture localFileIDs, pass
    // states and effective tags, including every texture's UV transform.
    public static string MaterialAppearanceHash(Material material)
    {
        if(material==null||material.shader==null)throw new InvalidOperationException("Actual source appearance material/shader missing");
        string Key(UnityEngine.Object value)
        {
            if(value==null)return "null";
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id))throw new InvalidOperationException("Appearance shader/texture has no persistent GUID/localFileID: "+value.name);
            return guid+"/"+id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        using(var bytes=new MemoryStream())using(var w=new BinaryWriter(bytes))
        {
            w.Write(NeonMapUrbanGeometryCacheBake.MaterialHash(material));w.Write(Key(material.shader));
            var shader=material.shader;int textureCount=0;for(int p=0;p<shader.GetPropertyCount();p++)if(shader.GetPropertyType(p)==UnityEngine.Rendering.ShaderPropertyType.Texture)textureCount++;w.Write(textureCount);
            for(int p=0;p<shader.GetPropertyCount();p++)if(shader.GetPropertyType(p)==UnityEngine.Rendering.ShaderPropertyType.Texture)
            {
                string name=shader.GetPropertyName(p);w.Write(name);w.Write(Key(material.GetTexture(name)));var scale=material.GetTextureScale(name);var offset=material.GetTextureOffset(name);w.Write(scale.x);w.Write(scale.y);w.Write(offset.x);w.Write(offset.y);
            }
            w.Write(material.passCount);for(int p=0;p<material.passCount;p++){string name=material.GetPassName(p);w.Write(name);w.Write(material.GetShaderPassEnabled(name));}
            foreach(string tag in new[]{"RenderPipeline","RenderType","DisableBatching","Queue","IgnoreProjector"}){w.Write(tag);w.Write(material.GetTag(tag,false,""));w.Write(material.GetTag(tag,true,""));}
            w.Flush();return Hash(bytes.ToArray());
        }
    }
    public static string GeometryHash(NeonMapNaturalAssetBank bank)
    {
        using(var bytes=new MemoryStream())using(var w=new BinaryWriter(bytes))
        {
            w.Write(bank.format);w.Write(bank.mapSha256??"");w.Write(bank.sourceManifestSha256??"");w.Write(bank.terrainGeometrySha256??"");w.Write(bank.profileHash??"");w.Write(bank.buildingSha256??"");w.Write(bank.parcelGeometrySha256??"");w.Write(bank.urbanProducerPinsSha256??"");w.Write(bank.poiRevision);w.Write(bank.species.Length);
            foreach(var s in bank.species)
            {
                w.Write(s.id);w.Write(s.source);w.Write(s.license);w.Write(s.tree);w.Write(s.actualVertexRadius);
                w.Write(s.bounds.center.x);w.Write(s.bounds.center.y);w.Write(s.bounds.center.z);w.Write(s.bounds.size.x);w.Write(s.bounds.size.y);w.Write(s.bounds.size.z);
                var root=new GameObject(s.id+" current native source geometry digest");
                try
                {
                    for(int lod=0;lod<3;lod++)
                    {
                        w.Write(s.triangles[lod]);var parts=lod==0?s.near:lod==1?s.middle:s.far;
                        for(int i=0;i<parts.Length;i++){var go=new GameObject("LOD"+lod+"Part"+i);go.transform.SetParent(root.transform,false);go.AddComponent<MeshFilter>().sharedMesh=parts[i].mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterials=parts[i].materials;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;}
                    }
                    if(s.trunk!=null){var go=new GameObject("Actual source wood collider geometry");go.transform.SetParent(root.transform,false);go.AddComponent<MeshFilter>().sharedMesh=s.trunk;}
                    w.Write(NeonMapUrbanGeometryCacheBake.GeometryHash(root.transform));
                    // Keep every prior geometry field and strengthen each
                    // material's exact shader/pass/texture-subasset identity.
                    for(int lod=0;lod<3;lod++)
                    {
                        var parts=lod==0?s.near:lod==1?s.middle:s.far;w.Write(parts.Length);
                        foreach(var part in parts){w.Write(part.materials.Length);foreach(var material in part.materials)w.Write(MaterialAppearanceHash(material));}
                    }
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
            w.Write(bank.placements.Length);
            foreach(var p in bank.placements){w.Write(p.id);w.Write(p.mapFillId);w.Write(p.district);w.Write(p.species);w.Write(p.chunkX);w.Write(p.chunkZ);w.Write(p.position.x);w.Write(p.position.y);w.Write(p.position.z);w.Write(p.yaw);w.Write(p.scale);}
            w.Flush();return Hash(bytes.ToArray());
        }
    }
    public static void ValidateForBuild()
    {
        if(!NeonMapRebuildMode.Enabled)return;
        ValidatePublishedBank();
        var inputs=JsonUtility.FromJson<Inputs>(File.ReadAllText(InputsPath));var current=CurrentFiles();
        if(inputs.files.Count!=current.Count)throw new BuildFailedException("Native nature source inventory changed");
        for(int i=0;i<current.Count;i++)if(inputs.files[i].path!=current[i]||inputs.files[i].sha256!=FileHash(current[i]))throw new BuildFailedException("Native nature input differs: "+current[i]);
    }
    internal static void ValidatePublishedBank()
    {
        if (!NeonMapRebuildMode.Enabled) return;
        var bank=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
        if(bank==null||!bank.geometryReviewed||bank.format!=1||!File.Exists(InputsPath)||bank.sourceManifestSha256!=FileHash(InputsPath)||bank.geometrySha256!=GeometryHash(bank))throw new BuildFailedException("Current actual map-park/model placement bank is missing, unreviewed or changed");
        var layout=NeonMapUrbanLayout.Shared;
        if(bank.mapSha256!=NeonExactRoadLayout.Shared.SourceMapSha256||bank.terrainGeometrySha256!=NeonExactMapTerrain.SourceGeometryHash||bank.profileHash!=NeonExactRoadProfiles.CurrentProfileHash||bank.buildingSha256!=layout.BuildingSha256||bank.parcelGeometrySha256!=layout.GeometrySha256||bank.urbanProducerPinsSha256!=NeonMapParcelFrontageBank.CurrentProducerPins(out _)||bank.poiRevision!=NeonExactPoiLayout.Revision)throw new BuildFailedException("Native nature map/terrain/profile/POI/urban recipe differs");
    }
    static string FileHash(string path)=>Hash(File.ReadAllBytes(path));
    static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
}
public sealed class NeonMapNaturalAssetBuildGuard:IPreprocessBuildWithReport
{
    public int callbackOrder=>-10450;
    public void OnPreprocessBuild(BuildReport report)=>NeonMapNaturalAssetValidation.ValidatePublishedBank();
}
#endif
