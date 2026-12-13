#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Source-palette extraction only. It does not inherit the old candidate's
// placement review, approve the new world, or change a source mesh/material.
public static class NeonReferenceModernPaletteBake
{
    const string Source="Assets/Art/NeonMapBuildingVariants/RealisticFormat2/Generations/f5b888f62aeacb1cd5fb/Generated/Candidate.asset";
    const string SourceSha="f2b84fbdd025c5937acb77737396594d3c3f4d910ebdfa893efb14bf2867cbdb";
    const string Resource="Assets/Resources/NeonReferenceWorld/ModernBuildings.asset";
    const string ReportPath="Projektmaterial/WorldReference20261115/ModernSourcePalette.json";
    static readonly string[] Accepted={"compact_modern_villa","mini_office_glass","modern_apartment_realproject","modern_house","residential_highrise_17floor","small_modern_house","small_warehouse_office"};
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class ModelProof
    {
        public string id,sourceSha256,originalSha256,license,sourceUrl,prefabPath,geometrySha256;
        public Vector3 size,boundsCenter;public int[] lodTriangles;public int materials,colliders;
    }
    [Serializable] public sealed class Report
    {
        public int format=1;public string utc,sourcePath,sourceSha256,bakeHash,sourceManifestHash,bankAssetSha256;
        public bool sourcePaletteMeasured,worldMeshReviewed=false,vehicleDrivePassed=false,fpsMeasured=false,productionApproval=false;
        public List<Pin> pins=new List<Pin>();public List<ModelProof> models=new List<ModelProof>();
    }
    [Serializable] sealed class Visual{public string id,originalSha256,modelSha256;public bool completed,pbrVisualPass;}
    public static void Run(){try{Bake();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Bake()
    {
        if(Application.isPlaying||!NeonReferenceWorldRevision.Enabled)throw new InvalidOperationException("Explicit reference-world Edit Mode required");
        if(Hash(Source)!=SourceSha)throw new InvalidOperationException("Pinned imported source candidate changed");
        var source=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Source);
        if(source==null||source.Format!=2||source.Templates==null||source.InputProofs==null)throw new InvalidOperationException("Actual imported format2 sources missing");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),sourcePath=Source,sourceSha256=SourceSha};var pins=new SortedDictionary<string,string>(StringComparer.Ordinal);
        void Pin(string path,string expected=null){path=path.Replace('\\','/');string sha=Hash(path);if(expected!=null&&sha!=expected)throw new InvalidOperationException("Source pin differs: "+path);if(pins.TryGetValue(path,out string previous)&&previous!=sha)throw new InvalidOperationException("Conflicting source pin");pins[path]=sha;if(File.Exists(path+".meta"))pins[path+".meta"]=Hash(path+".meta");}
        Pin(Source,SourceSha);
        foreach(string producer in new[]{"Assets/Editor/OpenWorld/NeonReferenceModernPaletteBake.cs","Assets/Scripts/OpenWorld/NeonMapExternalBuildingBank.cs","Assets/Scripts/OpenWorld/NeonMapUrbanLayout.cs","Assets/Scripts/OpenWorld/NeonMapUrbanLayout.Buildings.cs","Assets/Scripts/OpenWorld/NeonReferenceWorldRevision.cs","Assets/Scripts/OpenWorld/NeonReferenceWorldReservations.cs","Assets/Scripts/OpenWorld/NeonExactPoiLayout.cs","Assets/Scripts/OpenWorld/NeonDestinations.cs","Assets/Scripts/OpenWorld/NeonDestinations.Build.cs","Assets/Scripts/OpenWorld/NeonDestinations.Harbor.cs","Assets/Scripts/OpenWorld/NeonDestinations.Showrooms.cs","Assets/Scripts/OpenWorld/NeonDestinations.Stock.cs","Assets/Scripts/OpenWorld/NeonMapDestinationAccess.cs","Assets/Resources/NeonReferenceWorld/Definition.json"})Pin(producer);
        foreach(var input in source.InputProofs)
        {
            string path=Path.GetFullPath(Path.Combine(source.GenerationPath,input.RelativePath));string root=Path.GetFullPath(source.GenerationPath)+Path.DirectorySeparatorChar;
            if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Source proof escapes immutable generation");Pin(path,input.Sha256);
        }
        var entries=new List<NeonMapExternalBuildingBank.Entry>();
        foreach(string id in Accepted)
        {
            var t=Array.Find(source.Templates,v=>v.Id==id);if(t==null||t.Prefab==null||(t.License!="royalty_free"&&t.License!="cc_zero")||t.LicenseURL!="https://www.blendkit.com/docs/licenses/"||!t.SourceUrl.StartsWith("https://www.blendkit.com/asset-gallery-detail/",StringComparison.Ordinal))throw new InvalidOperationException("Approved modern source/provenance missing: "+id);
            string prefab=AssetDatabase.GetAssetPath(t.Prefab);Pin(prefab,t.PrefabContentSha256);Pin(source.GenerationPath+"/Models/"+id+".glb",t.SourceSha256);
            string visualPath=Path.Combine(source.GenerationPath,t.PreparedVisualProofRelativePath);Pin(visualPath,t.PreparedVisualProofSha256);var visual=JsonUtility.FromJson<Visual>(File.ReadAllText(visualPath));
            if(visual==null||!visual.completed||!visual.pbrVisualPass||visual.id!=id||visual.originalSha256!=t.OriginalSha256||visual.modelSha256!=t.SourceSha256)throw new InvalidOperationException("Prepared source visual identity missing");
            foreach(string dep in AssetDatabase.GetDependencies(prefab,true))if(File.Exists(dep))Pin(dep);
            var proof=Measure(t);report.models.Add(proof);
            entries.Add(new NeonMapExternalBuildingBank.Entry{Id=id,Prefab=t.Prefab,Size=proof.size,BoundsCenter=proof.boundsCenter,Front=Vector3.forward,SourceSha256=t.SourceSha256,OriginalSha256=t.OriginalSha256,GeometrySha256=proof.geometrySha256,License=t.License,LicenseURL=t.LicenseURL,SourceUrl=t.SourceUrl,LodMeshHashes=(string[])t.LodMeshHashes.Clone(),LodTriangles=(int[])proof.lodTriangles.Clone(),MaterialCount=proof.materials,Profiles=Profiles(id),MaxInstances=Budget(id),MinimumSameTypeDistance=Spacing(id)});
        }
        foreach(var p in pins)report.pins.Add(new Pin{path=p.Key,sha256=p.Value});
        var manifest=new StringBuilder("reference-modern-source-palette-v1");foreach(var p in report.pins)manifest.Append('|').Append(p.path).Append('|').Append(p.sha256);
        foreach(var e in entries)manifest.Append('|').Append(e.Id).Append('|').Append(e.GeometrySha256).Append('|').Append(string.Join(",",e.Profiles)).Append('|').Append(e.MaxInstances).Append('|').Append(NeonExactRoadLayout.Bits(e.MinimumSameTypeDistance));
        report.sourceManifestHash=Digest(manifest.ToString());report.bakeHash=Digest("reference-modern-native-source-bank-v1|"+report.sourceManifestHash);report.sourcePaletteMeasured=true;
        Directory.CreateDirectory(Path.GetDirectoryName(Resource));Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var target=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Resource);if(target==null){target=ScriptableObject.CreateInstance<NeonMapExternalBuildingBank>();AssetDatabase.CreateAsset(target,Resource);}
        target.Format=3;target.Entries=entries.ToArray();target.SourceManifestHash=report.sourceManifestHash;target.BakeHash=report.bakeHash;EditorUtility.SetDirty(target);AssetDatabase.SaveAssets();
        report.bankAssetSha256=Hash(Resource);
        File.WriteAllText(ReportPath,JsonUtility.ToJson(report,true),new UTF8Encoding(false));NeonMapExternalBuildingBank.ResetCached();NeonMapUrbanLayout.ResetForImportedBank();NeonMapBuildingVariants.ResetForPublishedBank();
        Debug.Log("REFERENCE MODERN SOURCE PALETTE: "+entries.Count+" actual three-LOD sources measured; fresh world parcel/mesh/vehicle/FPS review still required");
    }
    static string[] Profiles(string id)=>id=="small_warehouse_office"?new[]{"industry-hall"}:id=="residential_highrise_17floor"?new[]{"downtown-tower","urban-mixed"}:id=="mini_office_glass"?new[]{"downtown-block","urban-neighborhood","urban-mixed"}:id=="modern_apartment_realproject"?new[]{"downtown-block","urban-neighborhood","urban-mixed","residential"}:new[]{"residential","urban-mixed"};
    // Finite prospective district palette budgets, not claims about how many
    // buildings fit. Every placement still needs parcel/ROW/native-mesh proof.
    static int Budget(string id)=>id=="residential_highrise_17floor"?250:id=="small_warehouse_office"?450:id=="small_modern_house"?650:id=="compact_modern_villa"?650:id=="modern_apartment_realproject"?950:id=="mini_office_glass"?700:550;
    static float Spacing(string id)=>id=="residential_highrise_17floor"?110:id=="small_warehouse_office"?32:id=="small_modern_house"?15:id=="modern_apartment_realproject"?40:28;
    static ModelProof Measure(NeonMapBuildingVariantsBank.Template t)
    {
        var group=t.Prefab.GetComponent<LODGroup>();if(group==null||group.GetLODs().Length!=3||t.LodTriangles==null||t.LodTriangles.Length!=3)throw new InvalidOperationException("Exactly three real source LODs required");
        var proof=new ModelProof{id=t.Id,sourceSha256=t.SourceSha256,originalSha256=t.OriginalSha256,license=t.License,sourceUrl=t.SourceUrl,prefabPath=AssetDatabase.GetAssetPath(t.Prefab),lodTriangles=new int[3]};
        bool first=true;Vector3 lo=default,hi=default;var owned=new HashSet<Renderer>();var materials=new HashSet<Material>();var geometry=new StringBuilder("native-modern-all-lods-v1");
        var lods=group.GetLODs();for(int level=0;level<3;level++)foreach(var renderer in lods[level].renderers)
        {
            if(renderer==null||!owned.Add(renderer))throw new InvalidOperationException("LOD renderer missing or reused");var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("Actual source MeshFilter missing");
            var mesh=filter.sharedMesh;var matrix=t.Prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;geometry.Append('|').Append(level).Append('|').Append(renderer.name);
            for(int i=0;i<16;i++)geometry.Append('|').Append(NeonExactRoadLayout.Bits(matrix[i]));
            foreach(var v in mesh.vertices){var p=matrix.MultiplyPoint3x4(v);if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))throw new InvalidOperationException("Nonfinite source vertex");if(first){lo=hi=p;first=false;}else{lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);}geometry.Append('|').Append(NeonExactRoadLayout.Bits(p.x)).Append(',').Append(NeonExactRoadLayout.Bits(p.y)).Append(',').Append(NeonExactRoadLayout.Bits(p.z));}
            for(int s=0;s<mesh.subMeshCount;s++){var indices=mesh.GetIndices(s);proof.lodTriangles[level]+=indices.Length/3;foreach(int n in indices)geometry.Append(',').Append(n);}
            foreach(var material in renderer.sharedMaterials){if(material==null||material.shader==null||!material.shader.isSupported)throw new InvalidOperationException("Source PBR material missing/unsupported");materials.Add(material);geometry.Append('|').Append(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material)));}
        }
        var colliders=t.Prefab.GetComponentsInChildren<Collider>(true);proof.colliders=colliders.Length;if(colliders.Length!=1||!(colliders[0] is BoxCollider box)||box.transform!=t.Prefab.transform||!box.enabled||box.isTrigger)throw new InvalidOperationException("Actual source must own one solid root BoxCollider");
        if(first||lo.y<-.00001f||Mathf.Abs((lo.x+hi.x)*.5f)>.003f||Mathf.Abs((lo.z+hi.z)*.5f)>.003f)throw new InvalidOperationException("Source must be centered and grounded");
        proof.size=hi-lo;proof.boundsCenter=(lo+hi)*.5f;proof.materials=materials.Count;for(int i=0;i<3;i++)if(proof.lodTriangles[i]!=t.LodTriangles[i])throw new InvalidOperationException("Source native triangle counts changed");
        if(Vector3.Distance(proof.size,t.Size)>.003f||Vector3.Distance(proof.boundsCenter,t.BoundsCenter)>.003f||Vector3.Distance(box.size,t.Size)>.00001f||Vector3.Distance(box.center,t.BoundsCenter)>.00001f)throw new InvalidOperationException("Actual LOD/solid collider source envelope changed");
        geometry.Append('|').Append(JsonUtility.ToJson(proof.size)).Append('|').Append(JsonUtility.ToJson(proof.boundsCenter));proof.geometrySha256=Digest(geometry.ToString());return proof;
    }
    internal static void ValidatePublishedForBuild()
    {
        if (!NeonReferenceWorldRevision.Enabled) return;
        var bank = NeonMapExternalBuildingBank.Load();
        if (bank.Entries.Length > 7)
            NeonReferenceExpandedPaletteBake.ValidatePublishedBankInputs();
        else
            ValidateForBuild();
    }

    public static void ValidateForBuild()
    {
        if(!NeonReferenceWorldRevision.Enabled)return;
        if(NeonReferenceExpandedPaletteBake.IsExpanded){NeonReferenceExpandedPaletteBake.ValidateForBuild();return;}
        if(NeonReferenceExpandedPaletteBake.IsExpanded){NeonReferenceExpandedPaletteBake.ValidateForBuild();return;}
        var current=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Resource);if(current!=null&&current.Entries!=null&&Array.Exists(current.Entries,e=>e!=null&&e.LodTriangles!=null&&e.LodTriangles.Length==4)){NeonReferenceFarPaletteAdoption.ValidateForBuild();return;}
        if(!File.Exists(ReportPath))throw new BuildFailedException("Fresh measured reference source palette required");var report=JsonUtility.FromJson<Report>(File.ReadAllText(ReportPath));
        var bank=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Resource);if(report==null||!report.sourcePaletteMeasured||report.models.Count!=Accepted.Length||bank==null||bank.Format!=3||bank.BakeHash!=report.bakeHash||bank.SourceManifestHash!=report.sourceManifestHash||Hash(Resource)!=report.bankAssetSha256)throw new BuildFailedException("Reference source palette provenance differs");
        foreach(var pin in report.pins)if(Hash(pin.path)!=pin.sha256)throw new BuildFailedException("Reference source dependency changed: "+pin.path);
        if(bank.Entries.Length!=Accepted.Length)throw new BuildFailedException("Reference source palette inventory differs");foreach(var e in bank.Entries)if(Array.IndexOf(Accepted,e.Id)<0)throw new BuildFailedException("Unapproved architecture family in reference source palette");
    }
    static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Digest(string text){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();}
}
public sealed class NeonReferenceModernPaletteBuildGuard:IPreprocessBuildWithReport
{public int callbackOrder=>-11005;public void OnPreprocessBuild(BuildReport report)=>NeonReferenceModernPaletteBake.ValidatePublishedForBuild();}
#endif
