#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

/// <summary>Unity wrappers around unchanged, downloaded original glTF models and PBR materials.</summary>
public static class NeonWorldLifeAssets
{
    public const string DownloadFolder="Assets/Art/WorldLife/Downloaded";
    public const string PrefabFolder="Assets/Resources/NeonWorldLife/Prefabs";
    const string SourcesPath="Assets/Art/WorldLife/Sources.json";
    static readonly string[] DataSlots={"normalTexture","metallicRoughnessTexture","occlusionTexture","clearcoatNormalTexture","clearcoatRoughnessTexture"};
    static readonly string[] ColorSlots={"baseColorTexture","emissiveTexture"};
    public static readonly string[] Ids={
        "outdoor_table_chair_set_01","wooden_picnic_table","painted_wooden_bench","metal_trash_can",
        "plastic_crate_02","hand_truck","CoffeeCart_01","planter_box_02","portable_generator","wooden_crate_01","old_tyre",
        "korean_fire_extinguisher_01","tool_cart"
    };
    [Serializable] sealed class Sources { public string downloadedAt,modelCreation,licenseUrl; public SourceAsset[] assets; }
    [Serializable] sealed class SourceAsset { public string id,name,source,license,licenseUrl,modelPath,format; public SourceFile[] files; }
    [Serializable] sealed class SourceFile { public string path,url,md5,sha256; public long bytes; }
    [Serializable] public sealed class AssetResult
    {
        public string id,source,license,model,prefab;
        public Vector3 size,originalMinimum,originalMaximum;
        public float bottom;
        public int triangles,meshes,materialSlots,textureReferences,colliders,verifiedSourceFiles,linearDataSlots,srgbColorSlots;
        public bool originalMeshReferences,originalMaterialReferences,originalTextureReferences,hasUvs,colorSpacesVerified;
    }
    [Serializable] sealed class Report
    {
        public bool passed,internetOriginalsOnly,suzukaOnly;
        public string unity,generatedAt,scope="Suzuka circuit only",modelCreation="None. Original glTF meshes and PBR materials are directly referenced; only placement/pivot wrapper transforms and collision components are added.";
        public int placedOriginalInstances;
        public List<string> suzukaGroups=new List<string>();
        public List<AssetResult> assets=new List<AssetResult>();
    }

    public static void Prepare()
    {
        Directory.CreateDirectory(PrefabFolder);Directory.CreateDirectory("Projektmaterial/WorldLife");
        Sources sources=ReadSources();VerifyFiles(sources);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach(string id in Ids)PrepareExternalTextureMetadata(Source(sources,id));
        foreach(string id in Ids)Import(Source(sources,id));
        AssetDatabase.SaveAssets();Validate();
    }

    static void Import(SourceAsset source)
    {
        // glTFast is the installed ScriptedImporter. Source geometry, UVs,
        // normals, materials and textures are never rewritten or converted.
        AssetDatabase.ImportAsset(source.modelPath,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(source.modelPath);
        Require(model!=null,"glTFast did not import the downloaded original "+source.modelPath);
        var root=new GameObject(source.id);
        try
        {
            var child=UnityEngine.Object.Instantiate(model,root.transform,false);child.name="Original Poly Haven model";
            foreach(var lod in child.GetComponentsInChildren<LODGroup>(true))UnityEngine.Object.DestroyImmediate(lod);
            var renderers=child.GetComponentsInChildren<MeshRenderer>(true);
            Require(renderers.Length>0,"Original contains no mesh renderers: "+source.id);
            Bounds sourceBounds=LocalBounds(root.transform,renderers);
            Require(sourceBounds.size.magnitude>.10f&&sourceBounds.size.magnitude<25f,"Unexpected original metre scale: "+source.id+" "+sourceBounds.size);
            // The original local axes/scale remain intact. A wrapper translation
            // makes a consistent ground pivot without modifying a single vertex.
            child.transform.localPosition-=new Vector3(sourceBounds.center.x,sourceBounds.min.y,sourceBounds.center.z);
            foreach(var renderer in renderers)
            {
                renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
                foreach(var material in renderer.sharedMaterials)
                {
                    Require(material!=null,"Missing original material in "+source.id);
                    material.enableInstancing=true;EditorUtility.SetDirty(material);
                }
            }
            Bounds bounds=LocalBounds(root.transform,renderers);
            float size=Mathf.Max(bounds.size.x,bounds.size.y,bounds.size.z);
            float far=size<1.5f?110f:size<3.2f?170f:240f;
            var group=root.AddComponent<LODGroup>();
            // One unchanged original mesh level. Culling is permitted; synthetic
            // simplified geometry would violate the requested original-only policy.
            group.SetLODs(new[]{new LOD(Mathf.Clamp(size/(far*1.1547f),.004f,.05f),renderers)});
            group.fadeMode=LODFadeMode.None;group.RecalculateBounds();
            AddColliders(root,source.id,renderers,bounds);
            PrefabUtility.SaveAsPrefabAsset(root,PrefabFolder+"/"+source.id+".prefab");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }

    public static void Validate()
    {
        Sources sources=ReadSources();VerifyFiles(sources);
        var report=new Report{unity=Application.unityVersion,generatedAt=DateTime.Now.ToString("s"),internetOriginalsOnly=true};
        foreach(string path in Directory.GetFiles(PrefabFolder,"*.prefab",SearchOption.AllDirectories))
            Require(Array.IndexOf(Ids,Path.GetFileNameWithoutExtension(path))>=0,"Unexpected/non-original prefab remains in active resource directory: "+path);
        foreach(string id in Ids)
        {
            SourceAsset source=Source(sources,id);string path=PrefabFolder+"/"+id+".prefab";
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);Require(prefab!=null,"Missing original prefab "+id);
            var lod=prefab.GetComponent<LODGroup>();Require(lod!=null&&lod.GetLODs().Length==1,"Expected one unchanged original mesh level "+id);
            var renderers=prefab.GetComponentsInChildren<MeshRenderer>(true);Require(renderers.Length>0,"Empty original prefab "+id);
            var row=new AssetResult{id=id,source=source.source,license=source.license,model=source.modelPath,prefab=path,
                originalMeshReferences=true,originalMaterialReferences=true,originalTextureReferences=true,hasUvs=true,verifiedSourceFiles=source.files.Length};
            ValidateColorSpaces(source,row);
            foreach(var renderer in renderers)
            {
                Mesh mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;
                Require(mesh!=null&&mesh.vertexCount>=3,"Missing imported mesh "+id);
                Require(AssetDatabase.GetAssetPath(mesh)==source.modelPath,"Derived/generated mesh is forbidden: "+id+" "+AssetDatabase.GetAssetPath(mesh));
                Require(mesh.isReadable,"Original mesh must retain readable vertices for ground support inspection: "+id);
                Require(mesh.uv.Length==mesh.vertexCount,"Original UV channel missing "+id+"/"+mesh.name);
                foreach(Vector3 vertex in mesh.vertices)Require(Finite(vertex.x)&&Finite(vertex.y)&&Finite(vertex.z),"Nonfinite original vertex "+id);
                row.meshes++;row.triangles+=mesh.triangles.Length/3;
                Require(renderer.sharedMaterials.Length==mesh.subMeshCount,"Original submesh/material mismatch "+id);
                foreach(var material in renderer.sharedMaterials)
                {
                    Require(material!=null&&material.shader!=null&&material.shader.name!="Hidden/InternalErrorShader","Broken original PBR shader "+id);
                    Require(AssetDatabase.GetAssetPath(material)==source.modelPath,"Replacement material is forbidden: "+id+" "+AssetDatabase.GetAssetPath(material));
                    row.materialSlots++;
                    foreach(string property in material.GetTexturePropertyNames())
                    {
                        Texture texture=material.GetTexture(property);if(texture==null)continue;
                        string texturePath=AssetDatabase.GetAssetPath(texture);
                        if(texturePath=="Resources/unity_builtin_extra"||texturePath=="Library/unity default resources")continue;
                        Require(texturePath==source.modelPath||texturePath.StartsWith(DownloadFolder+"/"+id+"/",StringComparison.Ordinal),"Non-original texture binding "+id+" "+property+" -> "+texturePath);
                        row.textureReferences++;
                    }
                }
            }
            Require(row.textureReferences>0,"Downloaded PBR textures are not bound "+id);
            Bounds bounds=LocalBounds(prefab.transform,renderers);row.size=bounds.size;row.bottom=bounds.min.y;
            Require(Mathf.Abs(bounds.min.y)<.002f,"Normalized original ground pivot is wrong "+id+" minY="+bounds.min.y);
            Require(Mathf.Abs(bounds.center.x)<.002f&&Mathf.Abs(bounds.center.z)<.002f,"Original horizontal wrapper pivot is wrong "+id);
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(source.modelPath);
            var copy=UnityEngine.Object.Instantiate(model);
            try{Bounds original=LocalBounds(copy.transform,copy.GetComponentsInChildren<MeshRenderer>(true));row.originalMinimum=original.min;row.originalMaximum=original.max;}
            finally{UnityEngine.Object.DestroyImmediate(copy);}
            row.colliders=prefab.GetComponentsInChildren<Collider>(true).Length;Require(row.colliders>0,"Missing collision representation "+id);
            foreach(var meshCollider in prefab.GetComponentsInChildren<MeshCollider>())Require(meshCollider.sharedMesh!=null&&AssetDatabase.GetAssetPath(meshCollider.sharedMesh)==source.modelPath,"Derived collision mesh forbidden "+id);
            report.assets.Add(row);
        }
        Require(NeonWorldLifeRuntime.Groups.Count>0,"No Suzuka scenery groups defined");
        var groupIds=new HashSet<string>();
        foreach(var group in NeonWorldLifeRuntime.Groups)
        {
            Require(group.Suzuka&&group.Id.StartsWith("suzuka_",StringComparison.Ordinal)&&groupIds.Add(group.Id),"Outside-Suzuka or duplicate scenery definition: "+group.Id);
            Require(NeonSuzukaSite.Contains(group.Center),"Scenery group center is outside Suzuka: "+group.Id);
            foreach(var placed in group.Placements)
            {
                Require(Array.IndexOf(Ids,placed.AssetId)>=0,"Runtime references non-original world-life asset "+placed.AssetId);
                Require(NeonSuzukaSite.Contains(placed.Position),"Authored scenery placement is outside Suzuka: "+group.Id+"/"+placed.AssetId);
                report.placedOriginalInstances++;
            }
            report.suzukaGroups.Add(group.Id);
        }
        report.suzukaOnly=true;
        report.passed=true;Directory.CreateDirectory("Projektmaterial/WorldLife");
        File.WriteAllText("Projektmaterial/WorldLife/Asset-Validation.json",JsonUtility.ToJson(report,true));
        Debug.Log("SUZUKA ORIGINAL ASSET VALIDATION PASS: "+report.assets.Count+" originals, "+report.suzukaGroups.Count+" circuit-only groups, "+report.placedOriginalInstances+" placements; direct glTF mesh/material/texture references, source hashes, UVs, correct raw linear data/sRGB color views, grounded wrapper pivots; no generated meshes or replacement materials.");
    }

    static void PrepareExternalTextureMetadata(SourceAsset source)
    {
        // glTFast's EditorDownloadProvider directly uses Unity's external image
        // imports. Its normal shader decodes raw RGB (packed.xy * 2 - 1), so
        // Unity's NormalMap channel swizzle is inappropriate here. Keep Default
        // texture type and make normal/ARM images linear through .meta only.
        var roles=new Dictionary<string,bool>();
        var materials=AssetDatabase.LoadAllAssetsAtPath(source.modelPath).OfType<Material>().ToArray();
        Require(materials.Length>0,"Original materials unavailable for texture-role import "+source.id);
        foreach(Material material in materials)
        {
            RecordTextureRoles(material,DataSlots,false,source,roles);
            RecordTextureRoles(material,ColorSlots,true,source,roles);
        }
        foreach(var role in roles)
        {
            var importer=AssetImporter.GetAtPath(role.Key) as TextureImporter;
            Require(importer!=null,"Original external glTF image has no TextureImporter "+role.Key);
            if(importer.textureType==TextureImporterType.Default&&importer.sRGBTexture==role.Value)continue;
            importer.textureType=TextureImporterType.Default;
            importer.sRGBTexture=role.Value;
            importer.SaveAndReimport();
        }
    }
    static void RecordTextureRoles(Material material,string[] slots,bool color,SourceAsset source,Dictionary<string,bool> roles)
    {
        foreach(string slot in slots)
        {
            if(!material.HasProperty(slot))continue;Texture texture=material.GetTexture(slot);if(texture==null)continue;
            string path=AssetDatabase.GetAssetPath(texture);
            if(path=="Resources/unity_builtin_extra"||path=="Library/unity default resources")continue;
            Require(path.StartsWith(DownloadFolder+"/"+source.id+"/",StringComparison.Ordinal),"Texture role must refer to this original download: "+source.id+"/"+slot+" -> "+path);
            if(roles.TryGetValue(path,out bool prior))Require(prior==color,"Original image is ambiguously used as color and data: "+path);
            else roles.Add(path,color);
        }
    }
    static void ValidateColorSpaces(SourceAsset source,AssetResult row)
    {
        foreach(var material in AssetDatabase.LoadAllAssetsAtPath(source.modelPath).OfType<Material>())
        {
            foreach(string slot in DataSlots)
                if(ValidateTextureView(material,slot,false,source))row.linearDataSlots++;
            foreach(string slot in ColorSlots)
                if(ValidateTextureView(material,slot,true,source))row.srgbColorSlots++;
        }
        Require(row.linearDataSlots>0&&row.srgbColorSlots>0,"Original PBR data/color bindings absent "+source.id);
        row.colorSpacesVerified=true;
    }
    static bool ValidateTextureView(Material material,string slot,bool color,SourceAsset source)
    {
        if(!material.HasProperty(slot))return false;Texture texture=material.GetTexture(slot);if(texture==null)return false;
        string path=AssetDatabase.GetAssetPath(texture);
        if(path=="Resources/unity_builtin_extra"||path=="Library/unity default resources")return false;
        var importer=AssetImporter.GetAtPath(path) as TextureImporter;
        Require(importer!=null&&importer.textureType==TextureImporterType.Default&&importer.sRGBTexture==color,
            "Original glTF raw data/color import mismatch "+source.id+"/"+slot+" -> "+path);
        if(QualitySettings.activeColorSpace==ColorSpace.Linear)
            Require(GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat)==color,
                "Stale original glTF texture view "+source.id+"/"+slot+" format="+texture.graphicsFormat);
        return true;
    }

    static void AddColliders(GameObject root,string id,MeshRenderer[] renderers,Bounds bounds)
    {
        // Open furniture retains the openings of the downloaded original; static
        // collision directly references the same imported mesh, never a new mesh.
        bool open=id=="outdoor_table_chair_set_01"||id=="wooden_picnic_table"||id=="painted_wooden_bench"||id=="CoffeeCart_01"||id=="hand_truck";
        if(open)
        {
            foreach(var renderer in renderers)
            {
                var collider=renderer.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh=renderer.GetComponent<MeshFilter>().sharedMesh;collider.convex=false;
            }
        }
        else
        {
            var collider=root.AddComponent<BoxCollider>();collider.center=bounds.center;collider.size=bounds.size;
        }
    }
    static Bounds LocalBounds(Transform root,IEnumerable<Renderer> renderers)
    {
        Bounds bounds=default;bool any=false;
        foreach(var renderer in renderers)
        {
            var filter=renderer.GetComponent<MeshFilter>();Require(filter!=null&&filter.sharedMesh!=null,"Original renderer has no mesh");
            Matrix4x4 matrix=root.worldToLocalMatrix*renderer.transform.localToWorldMatrix;
            foreach(Vector3 vertex in filter.sharedMesh.vertices)
            {
                Vector3 p=matrix.MultiplyPoint3x4(vertex);
                if(!any){bounds=new Bounds(p,Vector3.zero);any=true;}else bounds.Encapsulate(p);
            }
        }
        Require(any,"No original bounds vertices");return bounds;
    }
    static Sources ReadSources()
    {
        Require(File.Exists(SourcesPath),"Original download provenance missing");
        var sources=JsonUtility.FromJson<Sources>(File.ReadAllText(SourcesPath));
        Require(sources?.assets!=null&&sources.assets.Length==Ids.Length,"Expected "+Ids.Length+" original downloads");
        foreach(string id in Ids)
        {
            SourceAsset source=Source(sources,id);
            Require(source.license=="CC0-1.0"&&source.source=="https://polyhaven.com/a/"+id,"Unexpected original asset provenance "+id);
            Require(source.modelPath==DownloadFolder+"/"+id+"/"+id+"_1k.gltf","Unexpected original model location "+id);
        }
        return sources;
    }
    static SourceAsset Source(Sources sources,string id)
    {var result=Array.Find(sources.assets,a=>a.id==id);Require(result!=null,"Original download manifest omitted "+id);return result;}
    static void VerifyFiles(Sources sources)
    {
        foreach(var source in sources.assets)
        {
            Require(source.files!=null&&source.files.Length>=3,"Original model dependencies absent "+source.id);
            foreach(var file in source.files)
            {
                Require(file.path.StartsWith(DownloadFolder+"/"+source.id+"/",StringComparison.Ordinal)&&File.Exists(file.path),"Missing/outside original download file "+file.path);
                Require(new FileInfo(file.path).Length==file.bytes,"Original file byte count changed "+file.path);
                using(var algorithm=SHA256.Create())using(var stream=File.OpenRead(file.path))
                {
                    string actual=BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
                    Require(actual==file.sha256,"Original downloaded bytes changed: "+file.path);
                }
            }
        }
    }
    static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
}
#endif
