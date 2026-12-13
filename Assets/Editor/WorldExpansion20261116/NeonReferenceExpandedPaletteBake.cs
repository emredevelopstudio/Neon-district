#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Explicit modern architecture extension. It preserves the seven installed
// families and measures new, licensed closed buildings before world planning.
// A source palette/gallery is never a city, collision, driving or FPS approval.
public static class NeonReferenceExpandedPaletteBake
{
    public const string Published="Assets/Resources/NeonReferenceWorld/ModernBuildings.asset";
    public const string PublishedReport="Projektmaterial/WorldReference20261116/ExpandedModernPalette.json";
    const string Output="Assets/Art/NeonReferenceExpandedPalette20261116-02";
    const string ProofFolder="Projektmaterial/WorldReference20261116/ExpandedArchitecture02";
    const string Self="Assets/Editor/WorldExpansion20261116/NeonReferenceExpandedPaletteBake.cs";
    static readonly string[] OriginalIds={"compact_modern_villa","mini_office_glass","modern_apartment_realproject","modern_house","residential_highrise_17floor","small_modern_house","small_warehouse_office"};
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] sealed class SourcePin{public string path,sha256,sourceUrl,license,licenseUrl;}
    [Serializable] sealed class Ledger{public int format;public SourcePin[] sourceFiles;public Pin[] derivedFiles;}
    [Serializable] public sealed class Model
    {
        public string id,prefab,metadataSha256,geometrySha256;public bool originalRetained;
        public Vector3 size,center;public int[] triangles;public string[] canonicalLods;public int materials;
    }
    [Serializable] public sealed class Report
    {
        public int format=1;public string utc,ledgerPath,ledgerSha256,baseBankSha256,candidateBank,candidateBankSha256,bankSha256;
        public string sourceManifestHash,bakeHash,gallery,gallerySha256;
        public bool measured,originalSevenPreserved,actualGalleryRendered,published,worldReviewed=false,windowsTested=false,fpsMeasured=false;
        public List<Model> models=new List<Model>();public List<Pin> pins=new List<Pin>();
    }
    [Serializable] sealed class Review{public string decision,candidateReportSha256,gallerySha256;public string[] reviewedNewModels;}
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Sha(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static string Hash(string path)=>Sha(File.ReadAllBytes(path));
    static string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);Need(i>=0&&i+1<a.Length,"Explicit argument required: "+name);return a[i+1];}
    static string CandidateReport=>ProofFolder+"/Candidate-UNPUBLISHED.json";
    static string Metadata(NeonMapExternalBuildingBank.Entry e)
    {
        using(var data=new MemoryStream())using(var w=new BinaryWriter(data))
        {
            foreach(string s in new[]{e.Id,e.SourceSha256,e.OriginalSha256,e.GeometrySha256,e.License,e.LicenseURL,e.SourceUrl,AssetDatabase.GetAssetPath(e.Prefab),AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(e.Prefab))})w.Write(s??"");
            foreach(var v in new[]{e.Size,e.BoundsCenter,e.Front}){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
            w.Write(e.MaxInstances);w.Write(e.MinimumSameTypeDistance);w.Write(e.MaterialCount);
            foreach(string s in e.Profiles)w.Write(s);foreach(int n in e.LodTriangles)w.Write(n);foreach(string s in e.LodMeshHashes)w.Write(s);
            w.Flush();return Sha(data.ToArray());
        }
    }
    static string Canonical(Transform root,Renderer[] renderers)
    {
        return NeonVerifiedNativeLodDigest.LodHash(root,renderers);
    }
    static Model Measure(NeonMapExternalBuildingBank.Entry e,bool original)
    {
        Need(e!=null&&e.Prefab!=null&&NeonMapExternalBuildingBank.ValidReferenceLicense(e),"Licensed source prefab missing");
        Need(e.Profiles!=null&&e.Profiles.Length>0&&e.MaxInstances>0&&e.MinimumSameTypeDistance>=0&&float.IsFinite(e.MinimumSameTypeDistance),"Finite placement policy required");
        var group=e.Prefab.GetComponent<LODGroup>();var lods=group!=null?group.GetLODs():null;
        Need(lods!=null&&lods.Length==4,"All modern buildings require four actual LODs");
        var colliders=e.Prefab.GetComponentsInChildren<Collider>(true);
        Need(colliders.Length==1&&colliders[0] is BoxCollider&&colliders[0].transform==e.Prefab.transform&&colliders[0].enabled&&!colliders[0].isTrigger,"One solid actual root collider required");
        var box=(BoxCollider)colliders[0];var bounds=new Bounds(box.center,box.size);
        Need(box.size.x>0&&box.size.y>0&&box.size.z>0&&bounds.min.y>=-.001f&&Mathf.Abs(bounds.center.x)<.003f&&Mathf.Abs(bounds.center.z)<.003f,"Centered grounded physical source envelope required");
        Need(Vector3.Distance(box.size,e.Size)<.001f&&Vector3.Distance(box.center,e.BoundsCenter)<.001f,"Staged source/solid envelope differs");
        var result=new Model{id=e.Id,prefab=AssetDatabase.GetAssetPath(e.Prefab),originalRetained=original,size=box.size,center=box.center,triangles=new int[4],canonicalLods=new string[4]};
        var registered=new HashSet<Renderer>();var materials=new HashSet<Material>();
        for(int level=0;level<4;level++)
        {
            Need(lods[level].renderers!=null&&lods[level].renderers.Length>0,"Empty actual LOD");
            foreach(var renderer in lods[level].renderers)
            {
                Need(renderer!=null&&registered.Add(renderer),"Missing/reused LOD renderer");
                var mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;
                Need(mesh!=null&&mesh.isReadable&&mesh.subMeshCount==renderer.sharedMaterials.Length,"Readable source geometry/material cardinality required");
                var transform=e.Prefab.transform.worldToLocalMatrix*renderer.transform.localToWorldMatrix;
                foreach(var vertex in mesh.vertices)
                {
                    var p=transform.MultiplyPoint3x4(vertex);
                    Need(float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&Vector3.Distance(p,bounds.ClosestPoint(p))<=.001f,"Actual source vertex escapes physical envelope");
                }
                for(int s=0;s<mesh.subMeshCount;s++){Need(mesh.GetTopology(s)==MeshTopology.Triangles,"Source topology must be triangles");result.triangles[level]+=(int)mesh.GetIndexCount(s)/3;}
                foreach(var material in renderer.sharedMaterials){Need(material!=null&&material.shader!=null&&material.shader.isSupported&&!ShaderUtil.ShaderHasError(material.shader),"Actual source material/shader invalid");materials.Add(material);}
            }
            result.canonicalLods[level]=Canonical(e.Prefab.transform,lods[level].renderers);
            Need(result.triangles[level]>0,"Empty source mesh");
            if(original)Need(e.LodTriangles[level]==result.triangles[level]&&e.LodMeshHashes[level]==result.canonicalLods[level],"An installed original family changed: "+e.Id+"/"+level);
        }
        Need(registered.Count==e.Prefab.GetComponentsInChildren<Renderer>(true).Length,"Unregistered building renderer");
        if(!original)Need(result.triangles[3]<=result.triangles[0]/3,"New architecture requires a substantially simplified far representation");
        result.materials=materials.Count;
        result.geometrySha256=Sha(Encoding.UTF8.GetBytes("expanded-four-lod-v1|"+string.Join("|",result.canonicalLods)+"|"+JsonUtility.ToJson(box.size)+"|"+JsonUtility.ToJson(box.center)));
        result.metadataSha256=Metadata(e);return result;
    }
    [Serializable] sealed class PublishedWorldSnapshot
    {
        public Pin[] files;
    }
    internal static void ValidatePublishedBankInputs()
    {
        if (IsExpanded) { ValidateForBuild(); return; }
        var palette = NeonMapExternalBuildingBank.Load();
        var prefabs = palette.Entries.Select(entry => entry.Prefab).ToArray();
        var geometry = prefabs.SelectMany(prefab => prefab.GetComponentsInChildren<MeshFilter>(true))
            .Select(filter => filter.sharedMesh).Distinct();
        ValidateMeasuredGeometry(prefabs.Cast<Object>().Concat(geometry).Select(AssetDatabase.GetAssetPath).Append(Published));
        var materials = prefabs.SelectMany(prefab => prefab.GetComponentsInChildren<Renderer>(true))
            .SelectMany(renderer => renderer.sharedMaterials).Distinct();
        foreach (var material in materials)
            Need(material != null && material.shader != null && material.shader.isSupported &&
                !ShaderUtil.ShaderHasError(material.shader), "Unsupported published façade material: " + material);
    }
    internal static void ValidateMeasuredGeometry(IEnumerable<string> paths)
    {
        // The Ground02 world run recorded the installed 17-family palette and
        // its asset dependency closure before measuring the exact published city.
        const string snapshot = "Tools/WorldPipelineReview20261116/GroundNative/Ground02/Source-Before.json";
        const string sha = "21f4682ffab640839e4a8e2ea6702fb0d31ae51f4ece6c32e56ad20d5cee707f";
        var bytes = File.ReadAllBytes(snapshot);
        Need(Sha(bytes) == sha, "Published palette source snapshot differs from the Ground02 world run");
        var pins = JsonUtility.FromJson<PublishedWorldSnapshot>(Encoding.UTF8.GetString(bytes))
            .files.ToDictionary(pin => pin.path, pin => pin.sha256, StringComparer.Ordinal);
        foreach (string path in paths.SelectMany(path => new[] { path, path + ".meta" }).Distinct())
            Need(pins.TryGetValue(path, out string expected) && Hash(path) == expected,
                "Published asset geometry differs from the measured world: " + path);
    }
    public static void RunPrepare(){try{Prepare();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void RunPrepareSources()
    {
        try{Need(NeonReferenceCornerFlaresValidation.Validate(ProofFolder+"/CornerFlares"),"Native mapped corner geometry failed");NeonModernCityAssetPrepare.Prepare();Prepare();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void RunPrepareWithSources(){try{NeonModernCityAssetPrepare.Prepare();Prepare();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Prepare()
    {
        NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline source preparation required");
        Need(!File.Exists(CandidateReport),"Retain previous source/gallery evidence; use a new owned generation for another candidate");
        string stagedPath=Arg("-neon-expansion-bank"),ledgerPath=Arg("-neon-expansion-sources");
        var ledger=JsonUtility.FromJson<Ledger>(File.ReadAllText(ledgerPath));
        Need(ledger!=null&&ledger.format==1&&ledger.sourceFiles!=null&&ledger.sourceFiles.Length>1&&ledger.derivedFiles!=null&&ledger.derivedFiles.Length>0,"Complete source and derived recipe ledger required");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),ledgerPath=ledgerPath,ledgerSha256=Hash(ledgerPath),baseBankSha256=Hash(Published)};
        var pins=new SortedDictionary<string,string>(StringComparer.Ordinal);
        void PinFile(string path,string expected=null){path=path.Replace('\\','/');string hash=Hash(path);Need(expected==null||hash==expected,"Actual source bytes differ: "+path);pins[path]=hash;}
        foreach(var p in ledger.sourceFiles){Need(p.license=="CC0-1.0"&&p.licenseUrl=="https://polyhaven.com/license"&&p.sourceUrl.StartsWith("https://polyhaven.com/a/",StringComparison.Ordinal),"Explicit original CC0 provenance required");PinFile(p.path,p.sha256);}
        foreach(var p in ledger.derivedFiles)PinFile(p.path,p.sha256);
        PinFile(ledgerPath);PinFile(Self);PinFile("Assets/Scripts/OpenWorld/NeonMapExternalBuildingBank.cs");PinFile("Assets/Editor/OpenWorld/NeonReferenceModernPaletteBake.cs");
        PinFile("Assets/Editor/OpenWorld/NeonMapBuildingVariantsBake.cs");PinFile("Assets/Editor/RuntimePerf20261116/NeonVerifiedNativeLodDigest.cs");
        var current=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Published);var staged=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(stagedPath);
        Need(current!=null&&current.Entries.Length==7&&new HashSet<string>(current.Entries.Select(e=>e.Id)).SetEquals(OriginalIds),"Exact installed seven-family input must be preserved");
        Need(staged!=null&&staged.Entries.Length>=10,"At least ten different new modern forms required");
        var candidate=Object.Instantiate(current);candidate.name="Expanded modern licensed sources";var entries=new List<NeonMapExternalBuildingBank.Entry>(candidate.Entries);var ids=new HashSet<string>(OriginalIds,StringComparer.Ordinal);
        NeonVerifiedNativeLodDigest.PrewarmSources(entries.Concat(staged.Entries).Select(e=>e.Prefab));
        using(var immutableSource=NeonVerifiedNativeLodDigest.BeginReadScope())
        {
        foreach(var e in candidate.Entries)report.models.Add(Measure(e,true));
        foreach(var original in staged.Entries)
        {
            Need(ids.Add(original.Id),"Duplicate building family id");
            Need(ledger.sourceFiles.Any(s=>s.path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase)&&s.sourceUrl==original.SourceUrl&&s.sha256==original.OriginalSha256),"New model does not bind an actual original FBX/source file");
            // Deep clone serialized metadata; Unity preserves referenced prefab assets.
            var copy=JsonUtility.FromJson<NeonMapExternalBuildingBank.Entry>(JsonUtility.ToJson(original));copy.Prefab=original.Prefab;
            var measured=Measure(copy,false);copy.LodTriangles=measured.triangles;copy.LodMeshHashes=measured.canonicalLods;copy.GeometrySha256=measured.geometrySha256;copy.MaterialCount=measured.materials;
            measured.metadataSha256=Metadata(copy);report.models.Add(measured);entries.Add(copy);
        }
        foreach(var e in entries)foreach(string path in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(e.Prefab),true))if(File.Exists(path)){PinFile(path);if(File.Exists(path+".meta"))PinFile(path+".meta");}
        }
        Directory.CreateDirectory(Output);Directory.CreateDirectory(ProofFolder);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        candidate.Entries=entries.ToArray();candidate.Format=3;report.candidateBank=Output+"/Candidate.asset";
        Need(AssetDatabase.LoadAssetAtPath<Object>(report.candidateBank)==null,"Candidate asset already exists");
        foreach(var p in pins)report.pins.Add(new Pin{path=p.Key,sha256=p.Value});
        report.sourceManifestHash=Sha(Encoding.UTF8.GetBytes(string.Join("\n",report.pins.Select(p=>p.path+"|"+p.sha256))+"\n"+string.Join("|",report.models.Select(m=>m.id+"|"+m.metadataSha256))));
        report.bakeHash=Sha(Encoding.UTF8.GetBytes("native-expanded-modern-palette-v1|"+report.sourceManifestHash));candidate.SourceManifestHash=report.sourceManifestHash;candidate.BakeHash=report.bakeHash;
        AssetDatabase.CreateAsset(candidate,report.candidateBank);AssetDatabase.SaveAssets();report.candidateBankSha256=Hash(report.candidateBank);
        report.originalSevenPreserved=true;report.measured=true;
        report.gallery=ProofFolder+"/Actual-New-Architecture.png";RenderGallery(candidate.Entries.Where(e=>!OriginalIds.Contains(e.Id)).ToArray(),report.gallery);report.gallerySha256=Hash(report.gallery);report.actualGalleryRendered=true;
        File.WriteAllText(CandidateReport,JsonUtility.ToJson(report,true),new UTF8Encoding(false));
    }
    static void RenderGallery(NeonMapExternalBuildingBank.Entry[] entries,string output)
    {
        var scene=EditorSceneManager.NewPreviewScene();var objects=new List<Object>();RenderTexture rt=null;Texture2D tile=null,atlas=null;
        var ambient=RenderSettings.ambientMode;var ambientColor=RenderSettings.ambientLight;
        try
        {
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.36f,.39f,.43f);
            var lightObject=new GameObject("Architecture daylight");SceneManager.MoveGameObjectToScene(lightObject,scene);var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.25f;light.color=new Color(1,.96f,.9f);light.transform.rotation=Quaternion.Euler(38,-30,0);
            var go=new GameObject("Actual architecture camera");SceneManager.MoveGameObjectToScene(go,scene);var camera=go.AddComponent<Camera>();camera.scene=scene;camera.enabled=false;camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.14f,.17f,.20f);camera.allowHDR=false;camera.fieldOfView=32;camera.nearClipPlane=.1f;camera.farClipPlane=2000;go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
            rt=new RenderTexture(512,384,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};camera.targetTexture=rt;
            tile=new Texture2D(512,384,TextureFormat.RGB24,false,false);int rows=(entries.Length*2+3)/4;atlas=new Texture2D(2048,rows*384,TextureFormat.RGB24,false,false);
            for(int i=0;i<entries.Length;i++)
            {
                var e=entries[i];var subject=Object.Instantiate(e.Prefab);SceneManager.MoveGameObjectToScene(subject,scene);subject.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);subject.GetComponent<LODGroup>().ForceLOD(0);
                for(int view=0;view<2;view++)
                {
                    float radius=Mathf.Max(e.Size.x,e.Size.y,e.Size.z)*2.5f;var direction=(view==0?new Vector3(-1,.62f,1):new Vector3(1,.7f,-1)).normalized;
                    camera.transform.position=e.BoundsCenter+direction*radius;camera.transform.LookAt(e.BoundsCenter);camera.aspect=4f/3f;camera.Render();camera.Render();
                    var previous=RenderTexture.active;try{RenderTexture.active=rt;tile.ReadPixels(new Rect(0,0,512,384),0,0);tile.Apply();}finally{RenderTexture.active=previous;}
                    int slot=i*2+view;atlas.SetPixels((slot%4)*512,(rows-1-slot/4)*384,512,384,tile.GetPixels());
                }
                Object.DestroyImmediate(subject);
            }
            atlas.Apply();File.WriteAllBytes(output,atlas.EncodeToPNG());
        }
        finally{RenderSettings.ambientMode=ambient;RenderSettings.ambientLight=ambientColor;EditorSceneManager.ClosePreviewScene(scene);if(rt!=null){rt.Release();Object.DestroyImmediate(rt);}if(tile!=null)Object.DestroyImmediate(tile);if(atlas!=null)Object.DestroyImmediate(atlas);}
    }
    public static void RunPublish(){try{Publish();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Publish()
    {
        NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline explicit publication required");
        var r=JsonUtility.FromJson<Report>(File.ReadAllText(CandidateReport));var reviewPath=Arg("-neon-expansion-review");var review=JsonUtility.FromJson<Review>(File.ReadAllText(reviewPath));
        Need(r.measured&&r.originalSevenPreserved&&r.actualGalleryRendered&&!r.published&&review.decision=="APPROVE_MEASURED_MODERN_EXPANSION"&&review.candidateReportSha256==Hash(CandidateReport)&&review.gallerySha256==r.gallerySha256&&Hash(r.gallery)==r.gallerySha256,"Explicit actual source/gallery review required");
        Need(new HashSet<string>(review.reviewedNewModels).SetEquals(r.models.Where(m=>!m.originalRetained).Select(m=>m.id)),"Every new actual model must be reviewed");
        Need(Hash(Published)==r.baseBankSha256&&Hash(r.candidateBank)==r.candidateBankSha256,"Published baseline or actual candidate changed");
        ValidatePins(r);var candidate=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(r.candidateBank);ValidateModels(candidate,r);
        string archive=ProofFolder+"/Original-Seven-Bank.asset.txt";Need(!File.Exists(archive),"Retain original bank archive");File.Copy(Published,archive);
        var current=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Published);EditorUtility.CopySerialized(candidate,current);current.name="ModernBuildings";EditorUtility.SetDirty(current);AssetDatabase.SaveAssets();
        r.bankSha256=Hash(Published);r.published=true;r.pins.Add(new Pin{path=reviewPath,sha256=Hash(reviewPath)});File.WriteAllText(PublishedReport,JsonUtility.ToJson(r,true),new UTF8Encoding(false));
        NeonMapExternalBuildingBank.ResetCached();NeonMapUrbanLayout.ResetForImportedBank();NeonMapBuildingVariants.ResetForPublishedBank();ValidateForBuild();
    }
    static void ValidatePins(Report r){foreach(var p in r.pins)Need(Hash(p.path)==p.sha256,"Expanded architecture dependency changed: "+p.path);Need(Hash(r.ledgerPath)==r.ledgerSha256,"Source ledger changed");}
    static void ValidateModels(NeonMapExternalBuildingBank bank,Report r)
    {
        Need(bank!=null&&bank.Format==3&&bank.Entries.Length==r.models.Count&&bank.Entries.Length>=17&&bank.BakeHash==r.bakeHash&&bank.SourceManifestHash==r.sourceManifestHash,"Measured expanded source bank identity differs");
        NeonVerifiedNativeLodDigest.PrewarmSources(bank.Entries.Select(e=>e.Prefab));
        using(var immutableSource=NeonVerifiedNativeLodDigest.BeginReadScope())
        foreach(var e in bank.Entries){var expected=r.models.Single(m=>m.id==e.Id);Need(Metadata(e)==expected.metadataSha256,"Exact model metadata differs: "+e.Id);var actual=Measure(e,expected.originalRetained);Need(actual.canonicalLods.SequenceEqual(expected.canonicalLods)&&actual.triangles.SequenceEqual(expected.triangles),"Actual expanded source mesh/material differs");}
    }
    public static bool IsExpanded=>File.Exists(PublishedReport)&&AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Published)?.Entries?.Length>7;
    public static void ValidateForBuild()
    {
        var r=JsonUtility.FromJson<Report>(File.ReadAllText(PublishedReport));Need(r!=null&&r.format==1&&r.published&&r.measured&&r.originalSevenPreserved&&r.actualGalleryRendered&&Hash(Published)==r.bankSha256&&Hash(r.gallery)==r.gallerySha256,"Published measured/gallery-reviewed expanded architecture required");ValidatePins(r);ValidateModels(AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Published),r);
    }
}
#endif
