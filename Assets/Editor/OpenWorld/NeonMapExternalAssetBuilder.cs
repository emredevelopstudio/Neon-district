#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One explicit offline bake of legally obtained real buildings.
/// Never starts a player, touches vehicles, or installs a street mesh.</summary>
public static partial class NeonMapExternalAssetBuilder
{
    const string Source="Assets/Art/NeonMapExternal20261111",Output=Source+"/Generated",Resource="Assets/Resources/NeonMapExternal";
    const int Version=2;
    static readonly string[] Names={"Building_Small_1","Building_Medium_2_001","Building_Large_2"};
    static readonly Vector3[] Expected={new Vector3(12.460001f,17.02597f,14.536009f),new Vector3(15.055684f,25.00866f,13.055682f),new Vector3(20.64411f,28.000038f,16.644596f)};
    [Serializable] sealed class Definition
    {
        public string id,name,provider,baseColorImage,metallicRoughnessImage,normalImage,occlusionImage,emissiveImage,alphaMode;
        public float[] baseColorFactor,emissiveFactor;
        public float metallicFactor=1,roughnessFactor=1,normalScale=1,occlusionStrength=1,alphaCutoff=.5f;
        public bool doubleSided;
    }
    [Serializable] sealed class Definitions {public Definition[] materialDefinitions;}
    [Serializable] sealed class FileRecord {public string path,sha256;public long bytes;}
    [Serializable] sealed class FileManifest {public FileRecord[] files;}
    [Serializable] sealed class EntryReport
    {
        public string id,sourceSha256,license="CC0-1.0";public Vector3 size,front;
        public int[] lodTriangles,materialSlots;
        public bool sourceLOD0Preserved,pivotGrounded,oneBoxCollider,trueLODGeometry;
        public NeonMapExternalPlanarLod.Review middleReview;public NeonMapExternalEnvelopeLod.Review farReview;public float[] middleSilhouetteIoU,farSilhouetteIoU;
    }
    [Serializable] sealed class Report
    {
        public int format=2,version=Version;public bool passed,isProductionReady=false;
        public string sourceManifestHash,bakeHash;public List<EntryReport> buildings=new List<EntryReport>();
    }
    sealed class MeshBuilder
    {
        public readonly List<Vector3> V=new List<Vector3>(),N=new List<Vector3>();public readonly List<Vector4> T=new List<Vector4>();
        public readonly List<Vector2> UV=new List<Vector2>();public readonly List<Color32> C=new List<Color32>();
        public readonly List<Material> Materials=new List<Material>();public readonly List<List<int>> Indices=new List<List<int>>();
        public int Group(Material material){int at=Materials.IndexOf(material);if(at>=0)return at;Materials.Add(material);Indices.Add(new List<int>());return Materials.Count-1;}
        public Mesh Finish(string name)
        {
            var mesh=new Mesh{name=name,indexFormat=V.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16};mesh.SetVertices(V);mesh.SetNormals(N);mesh.SetTangents(T);mesh.SetUVs(0,UV);mesh.SetColors(C);mesh.subMeshCount=Indices.Count;
            for(int i=0;i<Indices.Count;i++)mesh.SetTriangles(Indices[i],i);mesh.RecalculateBounds();return mesh;
        }
    }
    static readonly Dictionary<string,Definition> definitions=new Dictionary<string,Definition>(StringComparer.Ordinal);
    static readonly Dictionary<string,Material> materialCache=new Dictionary<string,Material>(StringComparer.Ordinal);
    public static void Run()
    {try{PrepareAndValidate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    [MenuItem("Neon District/Map Rebuild/Bake licensed external building LOD bank")]
    public static void PrepareAndValidate()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Asset-bank bake requires Edit Mode.");
        if(!File.Exists(Source+"/Licenses/Quaternius-License_Standard-original.txt")||!File.ReadAllText(Source+"/Licenses/Quaternius-License_Standard-original.txt").Contains("CC0 1.0"))throw new InvalidOperationException("Original free-tier CC0 license missing.");
        var manifest=JsonUtility.FromJson<FileManifest>(File.ReadAllText(Source+"/Provenance/import-ready-files.json"));
        foreach(string name in Names)
        {
            FileRecord expected=null;foreach(var file in manifest.files)if(file.path.EndsWith("/"+name+".fbx",StringComparison.Ordinal))expected=file;
            string path=Source+"/Quaternius/Models/"+name+".fbx";
            if(expected==null||new FileInfo(path).Length!=expected.bytes||Hash(File.ReadAllBytes(path))!=expected.sha256)throw new InvalidOperationException("Official source model integrity differs: "+name);
        }
        Directory.CreateDirectory(Output+"/Atlases");Directory.CreateDirectory(Output+"/Meshes");Directory.CreateDirectory(Output+"/Materials");Directory.CreateDirectory(Output+"/Masks");Directory.CreateDirectory(Output+"/Prefabs");Directory.CreateDirectory(Resource);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);definitions.Clear();materialCache.Clear();
        var data=JsonUtility.FromJson<Definitions>(File.ReadAllText(Source+"/Provenance/material-bindings.json"));
        foreach(var definition in data.materialDefinitions)if(definition.provider=="Quaternius")definitions.Add(definition.name,definition);
        foreach(string path in Directory.GetFiles(Source+"/Quaternius/Textures","*.png"))
        {
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);bool normal=path.Contains("_Normal"),linear=normal||path.Contains("_ORM")||path.Contains("Noise")||path.Contains("Damage");
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=!linear;importer.mipmapEnabled=true;importer.isReadable=false;importer.maxTextureSize=1024;importer.anisoLevel=4;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
        }
        foreach(string name in Names)
        {
            var importer=(ModelImporter)AssetImporter.GetAtPath(Source+"/Quaternius/Models/"+name+".fbx");
            importer.importCameras=false;importer.importLights=false;importer.importAnimation=false;importer.addCollider=false;importer.isReadable=true;importer.globalScale=1;
            importer.meshCompression=ModelImporterMeshCompression.Off;importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
            importer.generateMeshLods=true;importer.maximumMeshLod=6;importer.SaveAndReimport();
        }
        var source0=AssetDatabase.LoadAssetAtPath<GameObject>(Source+"/Quaternius/Models/"+Names[0]+".fbx");
        Quaternion orientation=SourceFrontRotation(source0);var report=new Report{sourceManifestHash=Hash(File.ReadAllBytes(Source+"/Provenance/quaternius-download-manifest.json"))};
        var entries=new List<NeonMapExternalBuildingBank.Entry>();var digest=new StringBuilder("external-buildings-v"+Version).Append('|').Append(report.sourceManifestHash).Append('|').Append(Hash(File.ReadAllBytes(Source+"/Provenance/material-bindings.json")));
        for(int model=0;model<Names.Length;model++)
        {
            string name=Names[model],path=Source+"/Quaternius/Models/"+name+".fbx";var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(asset==null)throw new InvalidOperationException("FBX source did not import: "+name);
            // Native simplification levels 1/2/4 were rejected by actual
            // facade-coverage inspection. Read only intact original indices.
            var nearBuilder=BakeMesh(asset,orientation,0,false);var near=nearBuilder.Finish(name+" LOD0");
            // Use the exact grounded source coordinates inspected by the
            // independent candidate pass. Slicing before the identical pivot
            // translation can hit microscopic seams between separate source
            // facade panels at a different float height and create notches.
            // The LOD0 vertices and published footprint remain bit-identical.
            var originalBounds=near.bounds;Vector3 originalSize=originalBounds.size;
            var originShift=new Vector3(-originalBounds.center.x,-originalBounds.min.y,-originalBounds.center.z);var originalVertices=near.vertices;
            for(int i=0;i<originalVertices.Length;i++)originalVertices[i]+=originShift;near.vertices=originalVertices;near.RecalculateBounds();
            var middle=NeonMapExternalPlanarLod.Build(near,out var middleReview);
            var far=NeonMapExternalEnvelopeLod.Build(near,nearBuilder.Materials.ToArray());
            var middleIoU=NeonMapExternalLodCandidateReview.CompareSilhouette(near,middle);var farIoU=NeonMapExternalLodCandidateReview.CompareSilhouette(near,far.Mesh);
            foreach(float value in middleIoU)if(value<.999f)throw new InvalidOperationException("Conservative middle LOD changes source silhouette: "+name);
            foreach(int count in NeonMapExternalLodCandidateReview.CoverageDifferencesBeyondOnePixel(near,middle))if(count!=0)throw new InvalidOperationException("Conservative middle LOD has an actual coverage hole: "+name);
            foreach(float value in farIoU)if(value<.97f)throw new InvalidOperationException("Closed far LOD changes source silhouette: "+name);
            var meshes=new[]{near,middle,far.Mesh};var materials=new[]{nearBuilder.Materials,nearBuilder.Materials,new List<Material>{EnvelopeMaterial(name,far)}};
            var priorNear=AssetDatabase.LoadAssetAtPath<Mesh>(Output+"/Meshes/"+name+"_LOD0.asset");string priorNearHash=priorNear==null?null:MeshHash(priorNear,new List<Material>());
            AssetDatabase.SaveAssets();
            Vector3 size=originalSize;
            for(int axis=0;axis<3;axis++)if(Mathf.Abs(size[axis]-Expected[model][axis])/Expected[model][axis]>.025f)throw new InvalidOperationException("Imported metre dimensions differ from official glTF: "+name+" actual="+size+" expected="+Expected[model]);
            var root=new GameObject(name);var lods=new LOD[3];var counts=new int[3];var slots=new int[3];var meshHashes=new string[3];
            try
            {
                for(int lod=0;lod<3;lod++)
                {
                    // All three meshes already use the same grounded pivot.
                    var vertices=meshes[lod].vertices;
                    for(int sub=0;sub<meshes[lod].subMeshCount;sub++)counts[lod]+=(int)meshes[lod].GetIndexCount(sub)/3;slots[lod]=materials[lod].Count;
                    if(lod==0&&priorNearHash!=null&&MeshHash(meshes[lod],new List<Material>())!=priorNearHash)throw new InvalidOperationException("LOD0 raw positions/normals/tangents/UVs/indices changed during LOD repair: "+name);
                    var stored=Store(meshes[lod],Output+"/Meshes/"+name+"_LOD"+lod+".asset");
                    meshHashes[lod]=MeshHash(stored,materials[lod]);
                    var child=new GameObject("Real geometry LOD"+lod);child.transform.SetParent(root.transform,false);child.AddComponent<MeshFilter>().sharedMesh=stored;var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterials=materials[lod].ToArray();renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
                    lods[lod]=new LOD(lod==0?.28f:lod==1?.10f:.025f,new Renderer[]{renderer});
                    digest.Append('|').Append(name).Append('|').Append(lod).Append('|').Append(counts[lod]).Append('|').Append(slots[lod]);foreach(var v in vertices){Bits(digest,v.x);Bits(digest,v.y);Bits(digest,v.z);}for(int sub=0;sub<stored.subMeshCount;sub++)foreach(int index in stored.GetIndices(sub))digest.Append(',').Append(index);
                }
                if(counts[0]<=0||counts[1]>=counts[0]||counts[2]>=counts[1]||counts[2]>counts[0]*.55f)throw new InvalidOperationException("Source-derived geometric LOD reduction missing: "+name+" "+string.Join(",",counts));
                var group=root.AddComponent<LODGroup>();group.SetLODs(lods);group.fadeMode=LODFadeMode.None;group.localReferencePoint=new Vector3(0,size.y*.5f,0);group.size=Mathf.Max(size.x,Mathf.Max(size.y,size.z));
                var collision=root.AddComponent<BoxCollider>();collision.center=new Vector3(0,size.y*.5f,0);collision.size=size;
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,Output+"/Prefabs/"+name+".prefab");string sourceHash=Hash(File.ReadAllBytes(path));
                var geometry=new StringBuilder(sourceHash).Append('|').Append(string.Join("|",meshHashes));Bits(geometry,size.x);Bits(geometry,size.y);Bits(geometry,size.z);Bits(geometry,collision.center.x);Bits(geometry,collision.center.y);Bits(geometry,collision.center.z);string geometryHash=Hash(Encoding.UTF8.GetBytes(geometry.ToString()));digest.Append('|').Append(geometryHash);
                entries.Add(new NeonMapExternalBuildingBank.Entry{Id="quaternius:downtown-standard:"+name,Prefab=prefab,Size=size,BoundsCenter=collision.center,Front=Vector3.forward,LodTriangles=counts,LodMeshHashes=meshHashes,GeometrySha256=geometryHash,MaterialCount=slots[0],SourceSha256=sourceHash,License="CC0-1.0"});
                report.buildings.Add(new EntryReport{id=name,size=size,front=Vector3.forward,lodTriangles=counts,materialSlots=slots,sourceSha256=sourceHash,sourceLOD0Preserved=true,pivotGrounded=true,oneBoxCollider=true,trueLODGeometry=true,middleReview=middleReview,farReview=far.Evidence,middleSilhouetteIoU=middleIoU,farSilhouetteIoU=farIoU});
                Debug.Log("EXTERNAL BUILDING BAKED "+name+" size="+size+" geometricLODTris="+string.Join(",",counts)+" slots="+string.Join(",",slots));
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        var bank=ScriptableObject.CreateInstance<NeonMapExternalBuildingBank>();bank.Format=2;bank.SourceManifestHash=report.sourceManifestHash;bank.BakeHash=Hash(Encoding.UTF8.GetBytes(digest.ToString()));bank.Entries=entries.ToArray();bank=Store(bank,Resource+"/Buildings.asset");report.bakeHash=bank.BakeHash;report.passed=true;
        AssetDatabase.SaveAssets();ValidateBank();Directory.CreateDirectory("Projektmaterial/Strassenausbau/AssetImport20261111");File.WriteAllText("Projektmaterial/Strassenausbau/AssetImport20261111/Unity-Assetbank-Pruefung.json",JsonUtility.ToJson(report,true),new UTF8Encoding(false));
        Debug.Log("EXTERNAL BUILDING BANK PASS entries="+entries.Count+" hash="+report.bakeHash+"; real CC0 geometry,3actualLODs,centred grounded pivots,1BoxCollider,URPmaterials; no roads imported.");
    }
    static Material EnvelopeMaterial(string name,NeonMapExternalEnvelopeLod.Result result)
    {
        string colorPath=Output+"/Atlases/"+name+"_FacadeAlbedo_v2.png",maskPath=Output+"/Atlases/"+name+"_FacadeMask_v2.png";
        File.WriteAllBytes(colorPath,result.AlbedoPng);File.WriteAllBytes(maskPath,result.MaskPng);
        foreach(string path in new[]{colorPath,maskPath})
        {
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Default;importer.sRGBTexture=path==colorPath;importer.mipmapEnabled=true;importer.isReadable=false;importer.maxTextureSize=2048;importer.anisoLevel=4;importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
        }
        var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name+" Source-derived facade atlas v2",enableInstancing=true};material.SetColor("_BaseColor",Color.white);material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath));var mask=AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);material.SetTexture("_MetallicGlossMap",mask);material.SetTexture("_OcclusionMap",mask);material.SetFloat("_Metallic",1);material.SetFloat("_Smoothness",1);material.SetFloat("_OcclusionStrength",1);material.EnableKeyword("_METALLICSPECGLOSSMAP");material.EnableKeyword("_OCCLUSIONMAP");material.SetFloat("_Cull",2);BaseShaderGUI.SetMaterialKeywords(material,UnityEditor.Rendering.Universal.ShaderGUI.LitGUI.SetMaterialKeywords);return Store(material,Output+"/Materials/"+name+"_SourceEnvelope_v2.mat");
    }
    static Quaternion SourceFrontRotation(GameObject asset)
    {
        var bounds=SourceBounds(asset);var step=new Bounds();bool found=false;
        foreach(var filter in asset.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer=filter.GetComponent<Renderer>();var mesh=filter.sharedMesh;if(renderer==null||mesh==null)continue;var v=mesh.vertices;
            for(int sub=0;sub<mesh.subMeshCount;sub++)if(CleanName(renderer.sharedMaterials[sub].name)=="MI_Concrete")foreach(int index in mesh.GetIndices(sub,0,true))
            {var p=filter.transform.TransformPoint(v[index]);if(found)step.Encapsulate(p);else{step=new Bounds(p,Vector3.zero);found=true;}}
        }
        if(!found)throw new InvalidOperationException("Official Small-building entrance-step front marker missing");Vector3 d=step.center-bounds.center;d.y=0;
        var axis=Mathf.Abs(d.x)>Mathf.Abs(d.z)?Vector3.right*Mathf.Sign(d.x):Vector3.forward*Mathf.Sign(d.z);return Quaternion.Euler(0,-Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,0);
    }
    static Bounds SourceBounds(GameObject asset)
    {
        Bounds bounds=default;bool found=false;foreach(var filter in asset.GetComponentsInChildren<MeshFilter>(true))foreach(var p in filter.sharedMesh.vertices)
        {var v=filter.transform.TransformPoint(p);if(found)bounds.Encapsulate(v);else{bounds=new Bounds(v,Vector3.zero);found=true;}}if(!found)throw new InvalidOperationException("Empty source model");return bounds;
    }
    static MeshBuilder BakeMesh(GameObject asset,Quaternion orientation,int requestedLOD,bool far)
    {
        var result=new MeshBuilder();var rotation=Matrix4x4.Rotate(orientation);
        foreach(var filter in asset.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh=filter.sharedMesh;var renderer=filter.GetComponent<Renderer>();if(mesh==null||renderer==null)continue;
            var matrix=rotation*filter.transform.localToWorldMatrix;var normalMatrix=matrix.inverse.transpose;var positions=mesh.vertices;var normals=mesh.normals;var tangents=mesh.tangents;var uv=mesh.uv;var colors=mesh.colors32;var remap=new Dictionary<int,int>();
            int Vertex(int source)
            {
                if(remap.TryGetValue(source,out int value))return value;value=result.V.Count;remap.Add(source,value);result.V.Add(matrix.MultiplyPoint3x4(positions[source]));result.N.Add(normals.Length==positions.Length?normalMatrix.MultiplyVector(normals[source]).normalized:Vector3.up);
                var tangent=tangents.Length==positions.Length?tangents[source]:new Vector4(1,0,0,1);var t=matrix.MultiplyVector(new Vector3(tangent.x,tangent.y,tangent.z)).normalized;result.T.Add(new Vector4(t.x,t.y,t.z,tangent.w*Mathf.Sign(matrix.determinant)));result.UV.Add(uv.Length==positions.Length?uv[source]:Vector2.zero);result.C.Add(colors.Length==positions.Length?colors[source]:new Color32(255,255,255,255));return value;
            }
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                string name=CleanName(renderer.sharedMaterials[sub].name);if(!definitions.TryGetValue(name,out var definition))throw new InvalidOperationException("Unmapped original FBX material "+name+" in "+asset.name);
                var ranges=new List<MeshLodRange>();mesh.GetLods(ranges,sub);int level=Math.Min(requestedLOD,Math.Max(0,ranges.Count-1));var indices=mesh.GetIndices(sub,level,true);int group=result.Group(MaterialFor(definition,far));
                for(int i=0;i+2<indices.Length;i+=3){int a=Vertex(indices[i]),b=Vertex(indices[i+1]),c=Vertex(indices[i+2]);if(matrix.determinant<0){int swap=b;b=c;c=swap;}result.Indices[group].Add(a);result.Indices[group].Add(b);result.Indices[group].Add(c);}
            }
        }
        return result;
    }
    static string CleanName(string name)=>name.Replace(" (Instance)","").Replace(" (Clone)","");
    static Material MaterialFor(Definition original,bool far)
    {
        var definition=original;string family=null;
        if(far)
        {
            if(original.name.Contains("FakeInterior")||original.name=="MI_Glass"||original.name=="MI_InteriorFloor")family="Window";
            else if(original.name=="MI_Asphalt")family="Roof";
            else if(original.name.Contains("Brick")||original.name=="MI_InteriorWall")family="Brick";else family="Trim";
            definition=definitions[family=="Roof"?"MI_Asphalt":family=="Brick"?"MI_RedBrick":family=="Trim"?"MI_Trim":"MI_FakeInterior_4"];
        }
        string name=definition.name,provider=definition.provider,id=definition.id;definition.name=null;definition.provider=null;definition.id=null;string semantic=JsonUtility.ToJson(definition);definition.name=name;definition.provider=provider;definition.id=id;
        string key=Hash(Encoding.UTF8.GetBytes((far?"far-"+family:"")+semantic));if(materialCache.TryGetValue(key,out var stored))return stored;
        var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="External "+(family??name),enableInstancing=true};var color=definition.baseColorFactor??new[]{1f,1f,1f,1f};material.SetColor("_BaseColor",new Color(color[0],color[1],color[2],color[3]).gamma);
        Texture2D Texture(string file)=>string.IsNullOrEmpty(file)?null:AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"/Quaternius/Textures/"+Path.GetFileName(file));
        material.SetTexture("_BaseMap",Texture(definition.baseColorImage));material.SetFloat("_Cull",definition.doubleSided?0:2);
        var normal=Texture(definition.normalImage);if(normal!=null){material.SetTexture("_BumpMap",normal);material.SetFloat("_BumpScale",definition.normalScale);material.EnableKeyword("_NORMALMAP");}
        if(!string.IsNullOrEmpty(definition.metallicRoughnessImage))
        {
            var mask=Mask(definition);material.SetTexture("_MetallicGlossMap",mask);material.SetFloat("_Metallic",1);material.SetFloat("_Smoothness",1);material.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        else{material.SetFloat("_Metallic",definition.metallicFactor);material.SetFloat("_Smoothness",1-definition.roughnessFactor);}
        if(definition.alphaMode=="BLEND"&&!far)
        {material.SetFloat("_Surface",1);material.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);material.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);material.SetFloat("_ZWrite",0);material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.renderQueue=3000;material.SetOverrideTag("RenderType","Transparent");}
        stored=Store(material,Output+"/Materials/"+key+".mat");materialCache.Add(key,stored);return stored;
    }
    static Texture2D Mask(Definition definition)
    {
        string key=Hash(Encoding.UTF8.GetBytes(definition.metallicRoughnessImage+"|"+definition.metallicFactor.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+definition.roughnessFactor.ToString("R",System.Globalization.CultureInfo.InvariantCulture))),path=Output+"/Masks/"+key+".png";
        if(!File.Exists(path))
        {
            var source=new Texture2D(2,2,TextureFormat.RGBA32,false,true);source.LoadImage(File.ReadAllBytes(Source+"/Quaternius/Textures/"+Path.GetFileName(definition.metallicRoughnessImage)));var raw=source.GetPixels32();const int size=1024;var target=new Texture2D(size,size,TextureFormat.RGBA32,false,true);var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){var pixel=raw[(y*source.height/size)*source.width+x*source.width/size];pixels[y*size+x]=new Color32((byte)Mathf.RoundToInt(pixel.b*definition.metallicFactor),255,0,(byte)Mathf.RoundToInt(255-pixel.g*definition.roughnessFactor));}
            target.SetPixels32(pixels);target.Apply(false);File.WriteAllBytes(path,target.EncodeToPNG());UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(source);AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        }
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);if(importer.sRGBTexture||!importer.mipmapEnabled||importer.maxTextureSize!=1024){importer.sRGBTexture=false;importer.mipmapEnabled=true;importer.maxTextureSize=1024;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();}return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    public static void ValidateBank()
    {
        var bank=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Resource+"/Buildings.asset");if(bank==null||bank.Format!=2||bank.Entries.Length<3)throw new InvalidOperationException("Baked real-building bank missing.");
        foreach(var entry in bank.Entries)
        {
            if(entry.License!="CC0-1.0"||entry.Prefab==null||entry.Front!=Vector3.forward||entry.LodTriangles.Length!=3)throw new InvalidOperationException("Invalid licensed building metadata");
            var colliders=entry.Prefab.GetComponentsInChildren<Collider>(true);if(colliders.Length!=1||!(colliders[0] is BoxCollider))throw new InvalidOperationException("Exactly one simple building collider required.");
            var group=entry.Prefab.GetComponent<LODGroup>();if(group==null||group.GetLODs().Length!=3)throw new InvalidOperationException("Three real LOD renderer groups required.");
            var lods=group.GetLODs();for(int lod=0;lod<3;lod++)
            {
                int tris=0;foreach(var renderer in lods[lod].renderers)
                {
                    if(renderer.transform.localScale!=Vector3.one)throw new InvalidOperationException("LOD uses scale instead of actual geometric reduction");
                    var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;for(int sub=0;sub<mesh.subMeshCount;sub++)tris+=(int)mesh.GetIndexCount(sub)/3;
                    foreach(var material in renderer.sharedMaterials)if(material==null||!material.shader.name.Contains("Universal Render Pipeline"))throw new InvalidOperationException("Non-URP building material");
                    if(MeshHash(mesh,new List<Material>(renderer.sharedMaterials))!=entry.LodMeshHashes[lod])throw new InvalidOperationException("Real vertex/index/bounds/material hash changed for "+entry.Id+" LOD"+lod);
                    if(lod==0&&(Vector3.Distance(mesh.bounds.size,entry.Size)>.002f||Mathf.Abs(mesh.bounds.min.y)>.002f||Mathf.Abs(mesh.bounds.center.x)>.002f||Mathf.Abs(mesh.bounds.center.z)>.002f))throw new InvalidOperationException("Actual building size/grounded centred pivot differs");
                }
                if(tris!=entry.LodTriangles[lod])throw new InvalidOperationException("Bank LOD geometry count differs");
            }
        }
    }
    static string MeshHash(Mesh mesh,List<Material> materials)
    {
        var text=new StringBuilder("real-lod-v2");foreach(var v in mesh.vertices){Bits(text,v.x);Bits(text,v.y);Bits(text,v.z);}foreach(var n in mesh.normals){Bits(text,n.x);Bits(text,n.y);Bits(text,n.z);}foreach(var t in mesh.tangents){Bits(text,t.x);Bits(text,t.y);Bits(text,t.z);Bits(text,t.w);}foreach(var uv in mesh.uv){Bits(text,uv.x);Bits(text,uv.y);}foreach(var c in mesh.colors32)text.Append('|').Append(c.r).Append(',').Append(c.g).Append(',').Append(c.b).Append(',').Append(c.a);
        for(int sub=0;sub<mesh.subMeshCount;sub++)foreach(int index in mesh.GetIndices(sub))text.Append(',').Append(index);var bounds=mesh.bounds;Bits(text,bounds.center.x);Bits(text,bounds.center.y);Bits(text,bounds.center.z);Bits(text,bounds.size.x);Bits(text,bounds.size.y);Bits(text,bounds.size.z);
        foreach(var material in materials)text.Append('|').Append(AssetDatabase.GetAssetPath(material)).Append('|').Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(material)));
        return Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }
    static T Store<T>(T value,string path)where T:UnityEngine.Object
    {var old=AssetDatabase.LoadAssetAtPath<T>(path);if(old!=null){EditorUtility.CopySerialized(value,old);UnityEngine.Object.DestroyImmediate(value);EditorUtility.SetDirty(old);return old;}AssetDatabase.CreateAsset(value,path);return value;}
    static void Bits(StringBuilder text,float value)=>text.Append('|').Append(BitConverter.ToInt32(BitConverter.GetBytes(value),0));
    static string Hash(byte[] bytes){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
}
#endif
