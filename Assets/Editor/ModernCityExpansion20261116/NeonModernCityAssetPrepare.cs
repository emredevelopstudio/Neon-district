#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// New source assets only. Never changes a published world bank or places a
// building. The combined palette/world's independent native review is required.
public static class NeonModernCityAssetPrepare
{
    public const string Root="Assets/Art/NeonModernCity20261116/Candidate02";
    public const string BankPath=Root+"/ModernCity.Staging.UNAPPROVED.asset";
    public const string Input="Tools/ModernCityExpansion20261116/Candidate02/Modern-Families.UNREVIEWED.json";
    public const string Output="Tools/ModernCityExpansion20261116/Candidate02/Actual-Unity-Source-Preparation.json";
    [Serializable] public sealed class Model
    {
        public string id,meshPath,meshSha256,recipeSha256,license,licenseURL,sourceUrl,originalSha256;
        public string[] profiles;public int maxInstances;public float minimumSameTypeDistance;
        public int[] lodTriangles;public bool geometryReviewed,productionApproval;
    }
    [Serializable] sealed class MaterialInput{public string key,albedo,normal,mask;public bool glass,transparent,alphaClip;public float[] color;public float metallic,smoothness,normalScale,cutoff;}
    [Serializable] sealed class TexturePin{public string original,originalSha256,staged,stagedSha256;}
    [Serializable] sealed class SourcePin{public string path,sha256,sourceUrl,license;}
    [Serializable] sealed class InputDocument
    {
        public int format;public string generatorPath,generatorSha256,license,licenseURL,sourceKind;
        public bool sourceFilesChanged,currentWorldChanged,geometryReviewed,productionApproval;
        public Model[] models;public MaterialInput[] materials;public TexturePin[] texturePins;public SourcePin[] sourceModels;
    }
    [Serializable] public sealed class ModelMeasurement
    {
        public string id,prefabPath,geometrySha256,meshInputSha256,recipeSha256;
        public Vector3 size,boundsCenter;public int[] lodTriangles;public string[] lodMeshHashes;
        public int materials,rootSolidColliders;public bool allFourLodsWithinRootCollider,grounded,centered;
    }
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class Report
    {
        public string utc,error,inputSha256,bankPath,bankSha256,sourceManifestHash;
        public bool completed,passed,sourceFilesUnchanged,allFourLodsMeasured;
        public bool worldPlaced=false,worldGeometryReviewed=false,productionApproval=false,WindowsTested=false,FPSMeasured=false;
        public string scope="Candidate02: ten modern architectural forms with genuine CC0 original FBX wall apertures/loading-door geometry only where usage is recorded; engineered massing, aluminium frames, curtain walls, balconies, canopies, parapets, HVAC and solar, plus photographed clean white stucco/dark concrete/bitumen. Four native LODs, exact solid root collider. No world placement or player/FPS acceptance.";
        public List<ModelMeasurement> models=new List<ModelMeasurement>();public List<Pin> pins=new List<Pin>();
    }
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    public static string FileHash(string path)=>Hash(File.ReadAllBytes(path));
    static string TextHash(string text)=>Hash(Encoding.UTF8.GetBytes(text));
    public static void Run(){try{Prepare();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static NeonMapExternalBuildingBank Prepare()
    {
        Need(!Application.isPlaying,"Explicit Editor source preparation only");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),inputSha256=FileHash(Input),bankPath=BankPath};
        var made=new List<Object>();
        try
        {
            var input=JsonUtility.FromJson<InputDocument>(File.ReadAllText(Input));
            Need(input!=null&&input.format==1&&input.models?.Length==10&&input.license=="CC0-1.0"&&input.licenseURL=="https://polyhaven.com/license"&&!input.geometryReviewed&&!input.productionApproval&&!input.currentWorldChanged&&!input.sourceFilesChanged,"Complete explicitly unreviewed ten-model input required");
            void Pin(string path,string expected=null)
            {
                path=path.Replace('\\','/');string value=FileHash(path);Need(expected==null||value==expected,"Source/staged file differs: "+path);
                var previous=report.pins.FirstOrDefault(p=>p.path==path);Need(previous==null||previous.sha256==value,"Conflicting native source pin");
                if(previous==null)report.pins.Add(new Pin{path=path,sha256=value});
            }
            Pin(Input,report.inputSha256);Pin(input.generatorPath,input.generatorSha256);Pin("Assets/Editor/ModernCityExpansion20261116/NeonModernCityAssetPrepare.cs");
            foreach(var p in input.sourceModels){Need(p.license=="CC0-1.0"&&p.sourceUrl.StartsWith("https://polyhaven.com/a/",StringComparison.Ordinal),"Original CC0 source missing");Pin(p.path,p.sha256);}
            foreach(var p in input.texturePins){Pin(p.original,p.originalSha256);Pin(p.staged,p.stagedSha256);}
            Directory.CreateDirectory(Root+"/Meshes");Directory.CreateDirectory(Root+"/Prefabs");Directory.CreateDirectory(Root+"/Materials");AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            PrepareTextureImports(input.materials);
            var materials=new Dictionary<string,Material>(StringComparer.Ordinal);
            foreach(var source in input.materials)
            {
                Need(!materials.ContainsKey(source.key),"Duplicate source material");materials.Add(source.key,MakeMaterial(source));
            }
            var entries=new List<NeonMapExternalBuildingBank.Entry>();
            foreach(var model in input.models)
            {
                Need(model.license=="CC0-1.0"&&model.licenseURL=="https://polyhaven.com/license"&&model.sourceUrl.StartsWith("https://polyhaven.com/a/",StringComparison.Ordinal)&&!model.geometryReviewed&&!model.productionApproval,"Unreviewed CC0 model input required");
                Pin(model.meshPath,model.meshSha256);var owner=new GameObject(model.id);made.Add(owner);var levels=new List<LOD>();
                using(var reader=new BinaryReader(File.OpenRead(model.meshPath)))
                {
                    Need(Encoding.ASCII.GetString(reader.ReadBytes(6))=="NDMC01"&&reader.ReadUInt32()==4,"Four-level original modular mesh input required");
                    for(int level=0;level<4;level++)
                    {
                        int count=checked((int)reader.ReadUInt32());Need(count>0&&count<=12,"Finite shared material count required");var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var indices=new List<int[]>();var used=new List<Material>();
                        for(int part=0;part<count;part++)
                        {
                            string key=ReadText(reader);Need(materials.TryGetValue(key,out var material),"Original material missing: "+key);used.Add(material);
                            int points=checked((int)reader.ReadUInt32()),indexCount=checked((int)reader.ReadUInt32()),offset=vertices.Count;
                            Need(points>0&&points<2000000&&indexCount>0&&indexCount%3==0&&indexCount<6000000,"Unbounded/malformed source mesh");
                            for(int i=0;i<points;i++)
                            {
                                var p=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());var n=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());var t=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                                Need(float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&float.IsFinite(n.x)&&float.IsFinite(n.y)&&float.IsFinite(n.z)&&float.IsFinite(t.x)&&float.IsFinite(t.y)&&n.sqrMagnitude>.5f,"Nonfinite or unlit source vertex");vertices.Add(p);normals.Add(n);uv.Add(t);
                            }
                            var triangles=new int[indexCount];for(int i=0;i<indexCount;i++){int index=checked((int)reader.ReadUInt32());Need(index<points,"Source index outside actual mesh");triangles[i]=offset+index;}indices.Add(triangles);
                        }
                        var mesh=new Mesh{name=model.id+"_LOD"+level,indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                        mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.subMeshCount=count;
                        for(int part=0;part<count;part++)mesh.SetTriangles(indices[part],part);mesh.RecalculateBounds();mesh.RecalculateTangents();
                        string path=Root+"/Meshes/"+mesh.name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                        if(existing==null)AssetDatabase.CreateAsset(mesh,path);else{EditorUtility.CopySerialized(mesh,existing);Object.DestroyImmediate(mesh);mesh=existing;EditorUtility.SetDirty(mesh);}
                        var child=new GameObject("LOD"+level);child.transform.SetParent(owner.transform,false);child.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterials=used.ToArray();renderer.shadowCastingMode=level==3?ShadowCastingMode.Off:ShadowCastingMode.On;
                        levels.Add(new LOD(new[]{.36f,.16f,.055f,.009f}[level],new[]{renderer}){fadeTransitionWidth=.08f});
                    }
                    Need(reader.BaseStream.Position==reader.BaseStream.Length,"Trailing or unparsed model data");
                }
                var group=owner.AddComponent<LODGroup>();group.SetLODs(levels.ToArray());group.fadeMode=LODFadeMode.CrossFade;group.animateCrossFading=true;group.RecalculateBounds();
                var bounds=CombinedBounds(owner);var collider=owner.AddComponent<BoxCollider>();collider.center=bounds.center;collider.size=bounds.size;collider.isTrigger=false;
                string prefabPath=Root+"/Prefabs/"+model.id+".prefab";var prefab=PrefabUtility.SaveAsPrefabAsset(owner,prefabPath);Need(prefab!=null,"Prepared prefab was not saved");
                var proof=Measure(prefab);proof.id=model.id;proof.prefabPath=prefabPath;proof.meshInputSha256=model.meshSha256;proof.recipeSha256=model.recipeSha256;
                Need(proof.lodTriangles.SequenceEqual(model.lodTriangles)&&proof.rootSolidColliders==1&&proof.allFourLodsWithinRootCollider&&proof.grounded&&proof.centered,"Actual source model differs from input/solid/grounding contract: "+model.id);report.models.Add(proof);
                entries.Add(new NeonMapExternalBuildingBank.Entry{Id=model.id,Prefab=prefab,Size=proof.size,BoundsCenter=proof.boundsCenter,Front=Vector3.forward,
                    SourceSha256=model.meshSha256,OriginalSha256=model.originalSha256,GeometrySha256=proof.geometrySha256,License=model.license,LicenseURL=model.licenseURL,SourceUrl=model.sourceUrl,
                    Profiles=model.profiles,MaxInstances=model.maxInstances,MinimumSameTypeDistance=model.minimumSameTypeDistance,LodTriangles=proof.lodTriangles,LodMeshHashes=proof.lodMeshHashes,MaterialCount=proof.materials});
                foreach(string dependency in AssetDatabase.GetDependencies(prefabPath,true))if(File.Exists(dependency))Pin(dependency);
                Object.DestroyImmediate(owner);made.Remove(owner);
            }
            report.pins.Sort((a,b)=>StringComparer.Ordinal.Compare(a.path,b.path));foreach(var pin in report.pins)Need(FileHash(pin.path)==pin.sha256,"Source changed while preparing new source pack: "+pin.path);
            report.sourceManifestHash=TextHash(string.Join("\n",report.pins.Select(p=>p.path+"|"+p.sha256)));
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(BankPath);
            if(bank==null){bank=ScriptableObject.CreateInstance<NeonMapExternalBuildingBank>();AssetDatabase.CreateAsset(bank,BankPath);}
            bank.Format=3;bank.Entries=entries.ToArray();bank.SourceManifestHash=report.sourceManifestHash;bank.BakeHash=TextHash("UNREVIEWED-modern-modular-staging-v1|"+report.sourceManifestHash);EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
            report.bankSha256=FileHash(BankPath);report.allFourLodsMeasured=true;report.sourceFilesUnchanged=true;report.passed=true;report.completed=true;
            File.WriteAllText(Output,JsonUtility.ToJson(report,true),new UTF8Encoding(false));Debug.Log("MODERN CANDIDATE02 SOURCE PREPARED:10 modern forms,4 real LODs,genuine FBX apertures/hardware plus explicitly custom architecture and CC0 PBR; NO WORLD/PLAYER APPROVAL");return bank;
        }
        catch(Exception error){report.error=error.ToString();report.completed=true;File.WriteAllText(Output,JsonUtility.ToJson(report,true),new UTF8Encoding(false));throw;}
        finally{foreach(var item in made)if(item!=null)Object.DestroyImmediate(item);}
    }
    static string ReadText(BinaryReader reader){int count=checked((int)reader.ReadUInt32());Need(count>0&&count<256,"Invalid material key length");return Encoding.UTF8.GetString(reader.ReadBytes(count));}
    static void PrepareTextureImports(MaterialInput[] materials)
    {
        foreach(var input in materials)foreach(var entry in new[]{(path:input.albedo,normal:false,srgb:true),(path:input.normal,normal:true,srgb:false),(path:input.mask,normal:false,srgb:false)})
        {
            if(string.IsNullOrEmpty(entry.path))continue;Need(entry.path.StartsWith(Root+"/Textures/",StringComparison.Ordinal),"Only owned staged textures may be configured");
            var importer=AssetImporter.GetAtPath(entry.path) as TextureImporter;Need(importer!=null,"Staged original texture absent: "+entry.path);
            importer.textureType=entry.normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=entry.srgb;importer.mipmapEnabled=true;importer.streamingMipmaps=true;
            importer.maxTextureSize=2048;importer.anisoLevel=8;importer.wrapMode=TextureWrapMode.Repeat;importer.filterMode=FilterMode.Trilinear;importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings{name="Standalone",overridden=true,maxTextureSize=2048,format=entry.normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7,compressionQuality=100});importer.SaveAndReimport();
        }
    }
    static Material MakeMaterial(MaterialInput input)
    {
        var shader=Shader.Find("Universal Render Pipeline/Lit");Need(shader!=null&&shader.isSupported&&!ShaderUtil.ShaderHasError(shader),"Actual URP Lit shader required");
        string path=Root+"/Materials/"+input.key+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(material==null){material=new Material(shader){name=input.key};AssetDatabase.CreateAsset(material,path);}material.shader=shader;material.enableInstancing=true;
        Need(input.color!=null&&input.color.Length==4&&input.color.All(float.IsFinite),"Explicit finite modern material colour required");
        material.SetColor("_BaseColor",new Color(input.color[0],input.color[1],input.color[2],input.color[3]));material.SetFloat("_Metallic",input.metallic);material.SetFloat("_Smoothness",input.smoothness);
        material.SetFloat("_AlphaClip",0);material.DisableKeyword("_ALPHATEST_ON");material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetFloat("_Surface",input.transparent?1:0);material.SetFloat("_Blend",0);material.SetFloat("_ZWrite",input.transparent?0:1);material.SetFloat("_Cull",input.transparent?0:2);
        material.SetFloat("_SrcBlend",input.transparent?(float)BlendMode.SrcAlpha:(float)BlendMode.One);material.SetFloat("_DstBlend",input.transparent?(float)BlendMode.OneMinusSrcAlpha:(float)BlendMode.Zero);
        material.SetOverrideTag("RenderType",input.transparent?"Transparent":"Opaque");material.renderQueue=input.transparent?3000:2000;
        if(input.transparent)material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");else material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if(input.alphaClip){Need(!input.transparent,"Original alpha-cutout atlas cannot use transparent blending");material.SetFloat("_AlphaClip",1);material.SetFloat("_Cutoff",input.cutoff>0?input.cutoff:.32f);material.EnableKeyword("_ALPHATEST_ON");material.SetOverrideTag("RenderType","TransparentCutout");material.renderQueue=2450;}
        if(!input.glass)
        {
            material.SetTexture("_BaseMap",string.IsNullOrEmpty(input.albedo)?null:AssetDatabase.LoadAssetAtPath<Texture2D>(input.albedo));material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(input.normal));
            var mask=AssetDatabase.LoadAssetAtPath<Texture2D>(input.mask);material.SetTexture("_MetallicGlossMap",mask);material.SetTexture("_OcclusionMap",mask);material.SetFloat("_OcclusionStrength",.55f);material.SetFloat("_BumpScale",input.normalScale);material.EnableKeyword("_NORMALMAP");material.EnableKeyword("_METALLICSPECGLOSSMAP");material.EnableKeyword("_OCCLUSIONMAP");
        }
        EditorUtility.SetDirty(material);return material;
    }
    static Bounds CombinedBounds(GameObject prefab)
    {
        bool first=true;var result=new Bounds();foreach(var filter in prefab.GetComponentsInChildren<MeshFilter>(true))foreach(var vertex in filter.sharedMesh.vertices)
        {var p=prefab.transform.InverseTransformPoint(filter.transform.TransformPoint(vertex));if(first){result=new Bounds(p,Vector3.zero);first=false;}else result.Encapsulate(p);}Need(!first,"Prepared source model has no vertices");return result;
    }
    public static ModelMeasurement Measure(GameObject prefab)
    {
        var group=prefab.GetComponent<LODGroup>();Need(group!=null&&group.GetLODs().Length==4,"Four actual native source LODs required");var lods=group.GetLODs();var proof=new ModelMeasurement{lodTriangles=new int[4],lodMeshHashes=new string[4]};var materials=new HashSet<Material>();
        var bounds=CombinedBounds(prefab);proof.size=bounds.size;proof.boundsCenter=bounds.center;proof.grounded=Mathf.Abs(bounds.min.y)<.0001f;proof.centered=Mathf.Abs(bounds.center.x)<.0001f&&Mathf.Abs(bounds.center.z)<.0001f;
        var colliders=prefab.GetComponentsInChildren<Collider>(true);proof.rootSolidColliders=colliders.Length;var solid=prefab.GetComponent<BoxCollider>();proof.allFourLodsWithinRootCollider=solid!=null&&!solid.isTrigger&&solid.enabled&&colliders.Length==1;
        var solidBounds=solid!=null?new Bounds(solid.center,solid.size):default;
        for(int level=0;level<4;level++)using(var bytes=new MemoryStream())using(var w=new BinaryWriter(bytes))
        {
            foreach(var renderer in lods[level].renderers)
            {
                Need(renderer!=null,"Actual LOD renderer missing");var filter=renderer.GetComponent<MeshFilter>();Need(filter!=null&&filter.sharedMesh!=null,"Actual LOD mesh missing");var mesh=filter.sharedMesh;
                foreach(var vertex in mesh.vertices){var p=prefab.transform.InverseTransformPoint(filter.transform.TransformPoint(vertex));w.Write(p.x);w.Write(p.y);w.Write(p.z);if((solidBounds.ClosestPoint(p)-p).sqrMagnitude>1e-10f)proof.allFourLodsWithinRootCollider=false;}
                foreach(var n in mesh.normals){w.Write(n.x);w.Write(n.y);w.Write(n.z);}foreach(var uv in mesh.uv){w.Write(uv.x);w.Write(uv.y);}
                for(int part=0;part<mesh.subMeshCount;part++){var triangles=mesh.GetIndices(part);proof.lodTriangles[level]+=triangles.Length/3;foreach(int index in triangles)w.Write(index);}
                foreach(var material in renderer.sharedMaterials){Need(material!=null&&material.shader!=null&&!ShaderUtil.ShaderHasError(material.shader),"Actual source PBR material unsupported");materials.Add(material);w.Write(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material)));}
            }
            w.Flush();proof.lodMeshHashes[level]=Hash(bytes.ToArray());Need(proof.lodTriangles[level]>0,"Empty source LOD");
        }
        proof.materials=materials.Count;proof.geometrySha256=TextHash("modern-modular-native4-v1|"+string.Join("|",proof.lodMeshHashes));return proof;
    }
}
#endif
