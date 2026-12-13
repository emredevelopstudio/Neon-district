#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class NeonLandscapeAssets : IPreprocessBuildWithReport
{
    public const string Root="Assets/Resources/NeonLandscape/";
    public int callbackOrder=>-950;
    public void OnPreprocessBuild(BuildReport report){Validate();}
    public static void PrepareAndExit()
    {
        try{Prepare();EditorApplication.Exit(0);}catch(Exception e){Debug.LogError(e);EditorApplication.Exit(1);}
    }
    [MenuItem("Neon District/Landscape/Prepare real PBR surfaces")]
    public static void Prepare()
    {
        AssetDatabase.Refresh();
        foreach(string path in AssetDatabase.FindAssets("t:Texture2D",new[]{Root.TrimEnd('/')} ).Select(AssetDatabase.GUIDToAssetPath))
        {
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            bool normal=path.Contains("nor_gl"),data=normal||path.Contains("rough")||path.Contains("Mask")||path.Contains("alpha")||path.Contains("AggregateDetail");
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=!data;importer.mipmapEnabled=true;importer.wrapMode=TextureWrapMode.Repeat;
            int size=path.Contains("4k")||path.Contains("4K")||path.Contains("AggregateDetail")?4096:2048;
            importer.anisoLevel=8;importer.maxTextureSize=size;importer.isReadable=false;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.alphaIsTransparency=path.EndsWith("GrassRGBA.png");
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings{name="Standalone",overridden=true,maxTextureSize=size,format=normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7,compressionQuality=80});
            importer.SaveAndReimport();
        }
        var groundShader=AssetDatabase.LoadAssetAtPath<Shader>(Root+"GroundWorld.shader");
        if(groundShader==null)throw new Exception("Ground shader absent");
        var meadow=Material("Meadow",groundShader);
        Maps(meadow,"leafy_grass");DryMaps(meadow,"sparse_grass");
        meadow.SetFloat("_MetresPerTile",2);meadow.SetFloat("_BumpScale",.65f);meadow.SetFloat("_Smoothness",.45f);
        meadow.SetFloat("_DryAmount",.55f);meadow.SetFloat("_VergeBlend",0);meadow.SetColor("_BaseColor",new Color(.63f,.70f,.55f));
        var verge=Material("Verge",groundShader);Maps(verge,"gravel_ground_01");DryMaps(verge,"leafy_grass");
        verge.SetFloat("_MetresPerTile",2);verge.SetFloat("_BumpScale",.7f);verge.SetFloat("_Smoothness",.45f);
        verge.SetFloat("_VergeBlend",1);verge.SetColor("_BaseColor",new Color(.63f,.70f,.55f));
        var paving=Material("Paving",groundShader);Maps(paving,"concrete_pavement_02");DryMaps(paving,"concrete_pavement_02");
        paving.SetFloat("_MetresPerTile",1.8f);paving.SetFloat("_BumpScale",.88f);paving.SetFloat("_Smoothness",.7f);
        paving.SetFloat("_DryAmount",0);paving.SetFloat("_VergeBlend",0);paving.SetColor("_BaseColor",new Color(.87f,.89f,.90f));
        var grass=Material("GrassTufts",AssetDatabase.LoadAssetAtPath<Shader>(Root+"GrassWind.shader"));
        grass.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"grass_medium_01/GrassRGBA.png"));
        grass.SetColor("_BaseColor",new Color(.72f,.83f,.61f));grass.SetFloat("_Cutoff",.38f);grass.SetFloat("_Wind",.045f);
        foreach(var material in new[]{meadow,verge,paving,grass}){material.enableInstancing=true;EditorUtility.SetDirty(material);}
        BuildGrassMeshes();
        PrepareMeadowReference();
        NeonRoadSurfaceAssets.ConfigureMaterial();
        AssetDatabase.SaveAssets();Validate();
    }
    static Material Material(string name,Shader shader)
    {
        if(shader==null)throw new Exception("Missing shader "+name);
        string path=Root+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(material==null){material=new Material(shader);AssetDatabase.CreateAsset(material,path);}else material.shader=shader;
        return material;
    }
    // Focused entry point for the meadow update. Does not regenerate roads,
    // authored scenes, terrain heights or the player's saved preferences.
    [MenuItem("Neon District/Landscape/Prepare reference meadow surfaces")]
    public static void PrepareMeadowReference()
    {
        const string source="Grass004";
        AssetDatabase.Refresh();
        foreach(string part in new[]{"Color","NormalGL","Roughness"})
        {
            string path=Root+source+"/"+source+"_2K-JPG_"+part+".jpg";
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(importer==null)throw new Exception("Original meadow map missing: "+path);
            bool normal=part=="NormalGL";
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=part=="Color";importer.mipmapEnabled=true;
            importer.wrapMode=TextureWrapMode.Repeat;importer.filterMode=FilterMode.Trilinear;
            importer.anisoLevel=16;importer.maxTextureSize=2048;importer.isReadable=part=="Roughness";
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings{name="Standalone",overridden=true,maxTextureSize=2048,format=normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7,compressionQuality=100});
            importer.SaveAndReimport();
        }
        var rough=Map(source,"Roughness.jpg");var pixels=rough.GetPixels32();
        // The original is roughness, while URP expects smoothness in alpha.
        for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(0,255,0,(byte)(255-pixels[i].r));
        var packed=new Texture2D(rough.width,rough.height,TextureFormat.RGBA32,false,true);
        packed.SetPixels32(pixels);packed.Apply(false,false);
        string maskPath=Root+source+"/UnityMask.png";
        try{File.WriteAllBytes(maskPath,packed.EncodeToPNG());}
        finally{UnityEngine.Object.DestroyImmediate(packed);}
        AssetDatabase.ImportAsset(maskPath,ImportAssetOptions.ForceSynchronousImport);
        var maskImporter=(TextureImporter)AssetImporter.GetAtPath(maskPath);
        maskImporter.sRGBTexture=false;maskImporter.mipmapEnabled=true;maskImporter.anisoLevel=16;
        maskImporter.wrapMode=TextureWrapMode.Repeat;maskImporter.filterMode=FilterMode.Trilinear;
        maskImporter.textureCompression=TextureImporterCompression.CompressedHQ;maskImporter.SaveAndReimport();
        var roughImporter=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(rough));
        roughImporter.isReadable=false;roughImporter.SaveAndReimport();

        var meadow=Material("Meadow",AssetDatabase.LoadAssetAtPath<Shader>(Root+"GroundWorld.shader"));
        Maps(meadow,source);DryMaps(meadow,"leafy_grass");
        meadow.SetFloat("_MeadowSurface",1);meadow.SetFloat("_MacroStrength",.36f);
        meadow.SetFloat("_MeadowPatchMetres",2.8f);meadow.SetFloat("_MeadowPatchBlend",.46f);
        // Linear averages measured from the two original photographs. Balance
        // the warmer groundcover to the living grass without flattening either
        // image or replacing its source normals/roughness with colour noise.
        meadow.SetVector("_MeadowCoverTint",new Vector4(.62f,.72f,.54f,1f));
        meadow.SetFloat("_MetresPerTile",1.4f);meadow.SetFloat("_BumpScale",.8f);
        meadow.SetFloat("_Smoothness",.36f);meadow.SetFloat("_DryAmount",.13f);
        meadow.SetFloat("_VergeBlend",0);meadow.SetColor("_BaseColor",new Color(.83f,.90f,.77f));
        meadow.SetTexture("_SlopeMap",Map("gravel_ground_01","diff_2k.jpg"));
        meadow.SetTexture("_SlopeNormal",Map("gravel_ground_01","nor_gl_2k.jpg"));
        meadow.SetTexture("_SlopeMask",Map("gravel_ground_01","UnityMask.png"));
        meadow.SetFloat("_SlopeMetresPerTile",2.4f);meadow.SetFloat("_SlopeStrength",1);
        meadow.enableInstancing=true;EditorUtility.SetDirty(meadow);
        var verge=AssetDatabase.LoadAssetAtPath<Material>(Root+"Verge.mat");
        if(verge!=null){DryMaps(verge,source);verge.SetFloat("_MeadowSurface",0);EditorUtility.SetDirty(verge);}
        NeonNatureAssets.PrepareReferenceTreeBank();
        var leaves=Resources.Load<Material>("NeonNature/Leaves");
        if(leaves!=null)
        {
            leaves.SetColor("_BaseColor",new Color(.66f,.76f,.45f));leaves.SetFloat("_Cutoff",.28f);
            leaves.SetFloat("_Freshness",.12f);leaves.SetFloat("_FoliageWrap",.18f);leaves.SetFloat("_NormalStrength",.5f);
            leaves.SetFloat("_SmoothnessScale",.28f);leaves.SetFloat("_Transmission",.035f);EditorUtility.SetDirty(leaves);
        }
        string leafAtlas="Assets/NeonNatureSources/tree_small_02/LeavesRGBA.png";
        var leafImporter=AssetImporter.GetAtPath(leafAtlas) as TextureImporter;
        if(leafImporter!=null){leafImporter.alphaIsTransparency=true;leafImporter.mipmapEnabled=true;leafImporter.mipMapsPreserveCoverage=true;leafImporter.alphaTestReferenceValue=.28f;leafImporter.filterMode=FilterMode.Trilinear;leafImporter.SaveAndReimport();}
        PrepareTreeDistanceFade();
        AssetDatabase.SaveAssets();Validate();
        Debug.Log("REFERENCE MEADOW SURFACES: original ambientCG Grass004 2K PBR at 1.4m plus original Poly Haven leafy_grass at rotated 2.8m; nearby earth/litter transitions, restrained meadow variation and original normals/roughness.");
    }
    static void PrepareTreeDistanceFade()
    {
        var shader=Shader.Find("NeonDistrict/Instanced Meadow Wind");
        if(shader==null)throw new Exception("Tree distance-fade shader missing");
        foreach(string part in new[]{"Bark","Branches"})
        {
            var material=Resources.Load<Material>("NeonNature/"+part);
            if(material==null)throw new Exception("Original tree material missing: "+part);
            var diffuse=material.GetTexture("_BaseMap");var normal=material.GetTexture("_BumpMap");
            if(diffuse==null||normal==null)throw new Exception("Original tree diffuse/normal missing: "+part);
            string source="Assets/Resources/NeonRidgeNature/tree_small_02/textures/tree_small_02"+(part=="Branches"?"_branch":"")+"_arm_1k.jpg";
            // ARM stores linear roughness in green, not sRGB albedo or alpha.
            var importer=AssetImporter.GetAtPath(source) as TextureImporter;
            if(importer==null)throw new Exception("Original tree ARM map missing: "+part);
            importer.sRGBTexture=false;importer.mipmapEnabled=true;importer.anisoLevel=8;importer.SaveAndReimport();
            material.shader=shader;material.shaderKeywords=Array.Empty<string>();
            material.SetOverrideTag("RenderType","TransparentCutout");material.renderQueue=-1;
            material.SetTexture("_BaseMap",diffuse);material.SetTexture("_BumpMap",normal);
            material.SetTexture("_RoughnessMap",AssetDatabase.LoadAssetAtPath<Texture2D>(source));
            material.SetVector("_RoughnessChannel",new Vector4(0,1,0,0));
            material.SetColor("_BaseColor",Color.white);material.SetFloat("_Wind",0);
            material.SetFloat("_Cutoff",.1f);material.SetFloat("_NormalStrength",.7f);material.SetFloat("_VolumeNormals",0);
            material.SetFloat("_Transmission",0);material.SetFloat("_SmoothnessScale",.28f);
            material.SetVector("_Fade",new Vector4(0,0,700,900));material.enableInstancing=true;
            EditorUtility.SetDirty(material);
        }
        Debug.Log("TREE FADE: original bark/branch diffuse and normals retained, original ARM green-channel roughness; rigid wood; complementary LOD and 700-900m distance dissolve.");
    }
    public static Texture2D Map(string asset,string part)
    {
        string file=Directory.GetFiles(Root+asset).FirstOrDefault(p=>p.EndsWith(part,StringComparison.Ordinal));
        if(file==null)throw new Exception("Map absent "+asset+" "+part);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(file.Replace('\\','/'));
    }
    static void Maps(Material m,string asset)
    {m.SetTexture("_BaseMap",Map(asset,asset=="Grass004"?"Color.jpg":"diff_2k.jpg"));m.SetTexture("_BumpMap",Map(asset,asset=="Grass004"?"NormalGL.jpg":"nor_gl_2k.jpg"));m.SetTexture("_MetallicGlossMap",Map(asset,"UnityMask.png"));}
    static void DryMaps(Material m,string asset)
    {m.SetTexture("_DryMap",Map(asset,asset=="Grass004"?"Color.jpg":"diff_2k.jpg"));m.SetTexture("_DryNormal",Map(asset,asset=="Grass004"?"NormalGL.jpg":"nor_gl_2k.jpg"));m.SetTexture("_DryMask",Map(asset,"UnityMask.png"));}
    public static void BuildGrassMeshes()
    {
        string path="Assets/NeonLandscapeSources/grass_medium_01/grass_medium_01.fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(path);importer.isReadable=true;importer.importCameras=false;importer.importLights=false;
        importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.SaveAndReimport();
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var filters=model.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.sharedMesh!=null).OrderBy(f=>f.sharedMesh.triangles.Length).ToArray();
        Directory.CreateDirectory(NeonLandscapeQa.Folder);
        File.WriteAllLines(NeonLandscapeQa.Folder+"/Grasmesh-Inventar.txt",filters.Select(f=>$"{f.name}: {f.sharedMesh.vertexCount} vertices, {f.sharedMesh.triangles.Length/3} triangles, bounds {f.sharedMesh.bounds}"));
        if(filters.Length==0)throw new Exception("Imported grass model contains no meshes");
        var usable=filters.Where(f=>f.sharedMesh.bounds.size.y>.01f).ToArray();if(usable.Length==0)usable=filters;
        Create(filters.First(f=>f.name=="grass_medium_01_small_b_LOD0"),"GrassNear");Create(filters.First(f=>f.name=="grass_medium_01_tall_a_LOD0"),"GrassFar");
        void Create(MeshFilter source,string name)
        {
            var mesh=UnityEngine.Object.Instantiate(source.sharedMesh);mesh.name=name;
            var vertices=mesh.vertices;var matrix=model.transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
            for(int i=0;i<vertices.Length;i++)vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
            mesh.vertices=vertices;mesh.RecalculateBounds();Bounds bounds=mesh.bounds;
            float height=bounds.size.y;
            if(height<.01f)throw new Exception("Grass model orientation has no height");
            for(int i=0;i<vertices.Length;i++)vertices[i]=(vertices[i]-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z))/height;
            float span=Mathf.Max(bounds.size.x,bounds.size.z)/height;float horizontal=Mathf.Min(1f,1.7f/span);
            for(int i=0;i<vertices.Length;i++){vertices[i].x*=horizontal;vertices[i].z*=horizontal;}
            mesh.vertices=vertices;mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            string destination=Root+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(destination);
            if(existing==null)AssetDatabase.CreateAsset(mesh,destination);else{EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(existing);}
        }
    }
    public static void Validate()
    {
        foreach(string name in new[]{"Meadow","Verge","Paving","GrassTufts"})
        {
            var m=AssetDatabase.LoadAssetAtPath<Material>(Root+name+".mat");
            if(m==null||m.shader==null||!m.enableInstancing)throw new Exception("Missing shared instanced material "+name);
            foreach(var message in ShaderUtil.GetShaderMessages(m.shader))if(message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)throw new Exception(name+": "+message.message);
        }
    }
}
#endif
