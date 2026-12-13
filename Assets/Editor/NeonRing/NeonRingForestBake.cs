#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>Explicit GPU photographs of the existing CC0 tree specimens, never replacement art.
/// Creates only its owned Resources/NeonRingForest cache. Preview objects and meshes are temporary.</summary>
public static class NeonRingForestBake
{
    private const int Version=1, Resolution=512;
    private const string DirectoryPath="Assets/Resources/NeonRingForest";
    private const string ManifestPath=DirectoryPath+"/Manifest.json";
    private const string SourcePath="Assets/Editor/NeonRing/NeonRingForestBake.cs";
    private static readonly string[] Sources={
        "Assets/Resources/NeonRidgeNature/pine_sapling_small/pine_sapling_small_LOD1.gltf",
        "Assets/Resources/NeonRidgeNature/fir_sapling_medium/fir_sapling_medium_LOD1.gltf",
        "Assets/Resources/NeonRidgeNature/tree_small_02/tree_small_02_LOD1.gltf"};
    private static readonly string[] Specimens={"pine_sapling_small_a","fir_sapling_medium_a_LOD0","tree_small_02_LOD0"};
    [Serializable] public sealed class Manifest
    {
        public int version,resolution;
        public string sourceHash,graphicsDevice;
        public string[] sources,specimens,imageHashes;
        public float[] aspectRatios,heightFractions,baseFractions,alphaCoverage;
        public string viewConvention="0:negativeZ,1:positiveX,2:positiveZ,3:negativeX";
    }
    [MenuItem("Neon District/Neon Ring/Bake original tree billboards")]
    public static void BakeMenu(){BakeCore();}
    public static void Bake()
    {
        try{BakeCore();EditorApplication.Exit(0);}
        catch(Exception error){Debug.LogError("NEON RING FOREST BAKE FAIL "+error);EditorApplication.Exit(1);}
    }
    public static void Validate()
    {
        try{ValidateCore();EditorApplication.Exit(0);}
        catch(Exception error){Debug.LogError("NEON RING FOREST CACHE FAIL "+error);EditorApplication.Exit(1);}
    }
    private static Manifest ReadManifest()
    {return File.Exists(ManifestPath)?JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath)):null;}
    private static string ImagePath(int species,int view)=>DirectoryPath+"/Tree"+species+"_"+view+".png";
    private static void BakeCore()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode before baking tree images.");
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Tree baking needs real GPU rendering; run without -nographics.");
        Manifest previous=ReadManifest();
        // Review all existing owned images before any mutation. Edited/unregistered images are not overwritten.
        for(int species=0;species<3;species++)for(int view=0;view<4;view++)
        {
            string path=ImagePath(species,view);
            if(File.Exists(path) && (previous==null || previous.imageHashes==null || previous.imageHashes.Length!=12 || previous.imageHashes[species*4+view]!=Hash(File.ReadAllBytes(path))))
                throw new InvalidOperationException("Refusing to overwrite an edited or unregistered tree photograph: "+path);
        }
        var data=new Manifest{version=Version,resolution=Resolution,sourceHash=SourceHash(),graphicsDevice=SystemInfo.graphicsDeviceType+" / "+SystemInfo.graphicsDeviceName,
            sources=(string[])Sources.Clone(),specimens=(string[])Specimens.Clone(),imageHashes=new string[12],aspectRatios=new float[3],heightFractions=new float[3],baseFractions=new float[3],alphaCoverage=new float[12]};
        // Stage in memory: a failed render never leaves a partially written cache.
        var encoded=new byte[12][];
        for(int species=0;species<3;species++)BakeSpecies(species,data,encoded);
        if(!AssetDatabase.IsValidFolder(DirectoryPath))AssetDatabase.CreateFolder("Assets/Resources","NeonRingForest");
        for(int species=0;species<3;species++)for(int view=0;view<4;view++)
        {
            string path=ImagePath(species,view);File.WriteAllBytes(path,encoded[species*4+view]);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Default;importer.sRGBTexture=true;
            importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=true;
            importer.mipmapEnabled=true;importer.mipMapsPreserveCoverage=true;importer.alphaTestReferenceValue=.35f;
            importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=2;
            importer.maxTextureSize=Resolution;importer.isReadable=false;importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        File.WriteAllText(ManifestPath,JsonUtility.ToJson(data,true)+"\n");AssetDatabase.ImportAsset(ManifestPath,ImportAssetOptions.ForceSynchronousImport);
        ValidateCore();
    }
    private static void BakeSpecies(int species,Manifest data,byte[][] encoded)
    {
        var preview=new PreviewRenderUtility();var temporaryMeshes=new List<Mesh>();
        Texture2D pixels=null;RenderTexture previous=RenderTexture.active;
        try
        {
            GameObject asset=AssetDatabase.LoadAssetAtPath<GameObject>(Sources[species]);
            if(asset==null)throw new InvalidOperationException("Missing tree source "+Sources[species]);
            GameObject model=MakeSpecimen(asset,Specimens[species],temporaryMeshes,out Bounds bounds);
            preview.AddSingleGO(model);
            float frameHeight=1.04f,frameWidth=Mathf.Max(bounds.size.x,bounds.size.z)*1.04f;
            data.aspectRatios[species]=frameWidth/frameHeight;data.heightFractions[species]=1f/frameHeight;data.baseFractions[species]=.02f/frameHeight;
            preview.ambientColor=new Color(.36f,.36f,.36f,1f);
            Camera camera=preview.camera;camera.orthographic=true;camera.orthographicSize=frameHeight*.5f;
            camera.aspect=frameWidth/frameHeight;camera.nearClipPlane=.01f;camera.farClipPlane=20f;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.allowHDR=false;camera.allowMSAA=false;
            var additional=camera.GetUniversalAdditionalCameraData();additional.renderPostProcessing=false;additional.renderShadows=false;additional.allowXRRendering=false;
            Light[] lights=preview.lights;
            lights[0].color=Color.white;lights[0].intensity=1.05f;lights[0].shadows=LightShadows.None;
            lights[1].color=Color.white;lights[1].intensity=.35f;lights[1].shadows=LightShadows.None;
            pixels=new Texture2D(Resolution,Resolution,TextureFormat.RGBA32,false,false);
            for(int view=0;view<4;view++)
            {
                Vector3 direction=Quaternion.Euler(0,-90f*view,0)*Vector3.back;
                Vector3 target=new Vector3(0,.5f,0);camera.transform.SetPositionAndRotation(target+direction*4f,Quaternion.LookRotation(-direction,Vector3.up));
                lights[0].transform.rotation=camera.transform.rotation*Quaternion.Euler(25f,-30f,0f);
                lights[1].transform.rotation=camera.transform.rotation*Quaternion.Euler(-20f,145f,0f);
                bool opened=false;
                try
                {
                    preview.BeginPreview(new Rect(0,0,Resolution,Resolution),GUIStyle.none);opened=true;
                    // Explicit aspect survives the square output; runtime restores the recorded physical width/height.
                    camera.aspect=data.aspectRatios[species];preview.Render(true,false);
                    Texture rendered=preview.EndPreview();opened=false;
                    RenderTexture.active=(RenderTexture)rendered;
                    if(rendered.width!=Resolution || rendered.height!=Resolution)throw new InvalidOperationException("Unexpected preview pixel scale; expected 512x512, got "+rendered.width+"x"+rendered.height);
                    pixels.ReadPixels(new Rect(0,0,Resolution,Resolution),0,0,false);pixels.Apply(false,false);
                    int index=species*4+view;data.alphaCoverage[index]=CheckPixels(pixels.GetPixels32(),ImagePath(species,view));
                    encoded[index]=pixels.EncodeToPNG();data.imageHashes[index]=Hash(encoded[index]);
                    Debug.Log("NEON RING FOREST VIEW species="+species+" view="+view+" alphaCoverage="+data.alphaCoverage[index].ToString("F4")+" aspect="+data.aspectRatios[species].ToString("F4"));
                }
                finally{if(opened)preview.EndPreview();RenderTexture.active=previous;}
            }
        }
        finally
        {
            RenderTexture.active=previous;if(pixels!=null)Object.DestroyImmediate(pixels);
            preview.Cleanup();foreach(Mesh mesh in temporaryMeshes)Object.DestroyImmediate(mesh);
        }
    }
    private static GameObject MakeSpecimen(GameObject asset,string nodeName,List<Mesh> owned,out Bounds normalizedBounds)
    {
        Transform selected=null;
        if(nodeName=="tree_small_02_LOD0")selected=asset.transform;
        else foreach(Transform node in asset.GetComponentsInChildren<Transform>(true))if(node.name==nodeName){selected=node;break;}
        if(selected==null)throw new InvalidOperationException("Missing tree specimen "+nodeName);
        MeshFilter[] filters=selected.GetComponentsInChildren<MeshFilter>(true);Matrix4x4 root=asset.transform.worldToLocalMatrix;
        Vector3 offset=selected==asset.transform?Vector3.zero:root.MultiplyPoint3x4(selected.position);
        Bounds bounds=new Bounds();bool first=true;
        foreach(MeshFilter filter in filters)
        {
            if(filter.sharedMesh==null)continue;
            Matrix4x4 matrix=Matrix4x4.Translate(-offset)*root*filter.transform.localToWorldMatrix;Bounds b=filter.sharedMesh.bounds;
            for(int i=0;i<8;i++)
            {
                Vector3 p=matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);
            }
        }
        if(first || bounds.size.y<.01f)throw new InvalidOperationException("Empty tree specimen "+nodeName);
        Matrix4x4 normalization=Matrix4x4.Scale(Vector3.one/bounds.size.y)*Matrix4x4.Translate(new Vector3(-bounds.center.x,-bounds.min.y,-bounds.center.z));
        var batches=new Dictionary<Material,List<CombineInstance>>();
        foreach(MeshFilter filter in filters)
        {
            var renderer=filter.GetComponent<Renderer>();if(renderer==null || filter.sharedMesh==null)continue;
            Material[] source=renderer.sharedMaterials;Matrix4x4 matrix=normalization*Matrix4x4.Translate(-offset)*root*filter.transform.localToWorldMatrix;
            for(int sub=0;sub<filter.sharedMesh.subMeshCount && sub<source.Length;sub++)
            {
                if(source[sub]==null)continue;
                if(!batches.TryGetValue(source[sub],out var list)){list=new List<CombineInstance>();batches.Add(source[sub],list);}
                list.Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=sub,transform=matrix});
            }
        }
        var model=new GameObject("Original tree photograph "+nodeName){hideFlags=HideFlags.HideAndDontSave};
        normalizedBounds=new Bounds(new Vector3(0,.5f,0),bounds.size/bounds.size.y);
        foreach(var pair in batches)
        {
            var mesh=new Mesh{name="Temporary forest bake specimen",indexFormat=IndexFormat.UInt32};owned.Add(mesh);
            mesh.CombineMeshes(pair.Value.ToArray(),true,true,false);mesh.RecalculateBounds();
            var child=new GameObject(pair.Key.name){hideFlags=HideFlags.HideAndDontSave};child.transform.SetParent(model.transform,false);
            child.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterial=pair.Key;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }
        return model;
    }
    private static float CheckPixels(Color32[] pixels,string label)
    {
        int visible=0,clear=0,colourful=0,border=0;
        for(int i=0;i<pixels.Length;i++)
        {
            Color32 p=pixels[i];if(p.a<8)clear++;
            if(p.a>100)
            {
                visible++;if(Math.Max(p.r,Math.Max(p.g,p.b))-Math.Min(p.r,Math.Min(p.g,p.b))>5)colourful++;
                int x=i%Resolution,y=i/Resolution;if(x==0||y==0||x==Resolution-1||y==Resolution-1)border++;
            }
        }
        float coverage=visible/(float)pixels.Length;
        if(coverage<.04f || coverage>.85f || clear<pixels.Length*.12f || colourful<visible*.10f || border>4)
            throw new InvalidOperationException("Invalid tree photograph "+label+": coverage="+coverage+", clear="+clear+", coloured="+colourful+", edgePixels="+border);
        return coverage;
    }
    private static void ValidateCore()
    {
        Manifest data=ReadManifest();
        if(data==null || data.version!=Version || data.resolution!=Resolution || data.sourceHash!=SourceHash())throw new InvalidOperationException("Forest photographs missing or source changed; explicitly run NeonRingForestBake.Bake.");
        if(data.aspectRatios==null||data.aspectRatios.Length!=3||data.heightFractions==null||data.heightFractions.Length!=3||data.baseFractions==null||data.baseFractions.Length!=3||data.imageHashes==null||data.imageHashes.Length!=12)throw new InvalidOperationException("Incomplete forest photograph manifest.");
        long bytes=0;
        for(int species=0;species<3;species++)
        {
            if(data.aspectRatios[species]<=0f || data.aspectRatios[species]>4f || data.heightFractions[species]<.9f || data.heightFractions[species]>1f || data.baseFractions[species]<0f || data.baseFractions[species]>.05f)throw new InvalidOperationException("Invalid tree image framing.");
            for(int view=0;view<4;view++)
            {
                string path=ImagePath(species,view);byte[] png=File.ReadAllBytes(path);bytes+=png.Length;
                if(Hash(png)!=data.imageHashes[species*4+view])throw new InvalidOperationException("Tree photograph changed: "+path);
                var image=new Texture2D(2,2,TextureFormat.RGBA32,false,false);
                try
                {
                    if(!image.LoadImage(png,false)||image.width!=Resolution||image.height!=Resolution)throw new InvalidOperationException("Invalid PNG dimensions: "+path);
                    CheckPixels(image.GetPixels32(),path);
                }
                finally{Object.DestroyImmediate(image);}
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                if(importer==null || !importer.alphaIsTransparency || !importer.mipmapEnabled || !importer.mipMapsPreserveCoverage || importer.wrapMode!=TextureWrapMode.Clamp)throw new InvalidOperationException("Incorrect billboard texture import: "+path);
            }
        }
        Debug.Log("NEON RING FOREST BAKE PASS images=12 resolution="+Resolution+" bytes="+bytes+" source="+data.sourceHash+" real source-root-transformed specimens; nontrivial alpha and unclipped edges validated");
    }
    private static string SourceHash()
    {
        var text=new StringBuilder();text.Append("Neon Ring Forest ").Append(Version).Append('\n');
        foreach(string source in Sources)text.Append(source).Append(':').Append(AssetDatabase.GetAssetDependencyHash(source)).Append('\n');
        text.Append(File.ReadAllText(SourcePath).Replace("\r\n","\n"));return Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }
    private static string Hash(byte[] bytes)
    {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
}
#endif
