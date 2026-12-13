#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Targeted regeneration of two demonstrably failed derived import artifacts.
// Original source, importer settings, source-prefab references and Resources
// banks are immutable. No planner, bank publisher, cache deletion or PlayMode.
public static class NeonReferenceImportedMeshRepair
{
    const string Self="Assets/Editor/OpenWorld/NeonReferenceImportedMeshRepair.cs";
    const string Generation="Assets/Art/NeonMapBuildingVariants/RealisticFormat2/Generations/f5b888f62aeacb1cd5fb";
    const string Palette="Projektmaterial/WorldReference20261115/ModernSourcePalette.json";
    const string Bank="Assets/Resources/NeonReferenceWorld/ModernBuildings.asset";
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class Target{public string id,path,guid;public long[] expectedMeshLocalIds;}
    [Serializable] public sealed class Input
    {public int format;public string status,paletteSha256,bankSha256,failedLog,failedLogSha256;public List<Pin> pins=new List<Pin>();public List<Target> targets=new List<Target>();}
    [Serializable] public sealed class Slot
    {public string family,prefabPath,phase,rendererPath,meshPath,meshGuid,error;public int lod,vertices,triangles;public long meshLocalId;public bool rendererPresent,filterPresent,meshPresent,meshReadable;}
    [Serializable] public sealed class Import
    {public string id,path,guid,options,error;public bool attempted,completed,expectedMeshIdsPresent,originalBytesAndMetaUnchanged;public List<long> actualMeshIds=new List<long>();}
    [Serializable] public sealed class Report
    {
        public string utc,finishedUtc,inputPath,inputSha256,sourceSha256,error;
        public bool completed,passed,allPinnedFilesUnchanged,originalSettingsAndSourcesUnchanged,paletteUnchanged,allSevenOriginalSourceGeometryIdentical,allSevenClonesMeasured;
        public bool worldPublished=false,physicalWorldPassed=false,vehicleDrivePassed=false,fpsMeasured=false;
        public string scope="Targeted ForceUpdate|ForceSynchronousImport of exactly the two original GLBs whose native VirtualArtifacts reads failed. All original pinned source bytes/meta/importer settings and prefab/bank bytes must remain identical. Actual source PPtr/local file IDs, all seven original source geometry digests and seven full native clone-mesh checks run after reimport. This repairs derived Editor import cache only; no world or vehicle acceptance.";
        public List<Import> imports=new List<Import>();public List<Slot> slots=new List<Slot>();
        public List<NeonReferenceModernPaletteBake.ModelProof> sourceModels=new List<NeonReferenceModernPaletteBake.ModelProof>();
        public List<NeonReferenceUrbanPhysicalValidation.ModelProof> cloneModels=new List<NeonReferenceUrbanPhysicalValidation.ModelProof>();
    }
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Hash(string path){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);Require(i>=0&&i+1<a.Length,"Required argument: "+key);return a[i+1];}
    static void Verify(Input input){foreach(var pin in input.pins)Require(File.Exists(pin.path)&&Hash(pin.path)==pin.sha256,"Pinned original file changed: "+pin.path);Require(Hash(Palette)==input.paletteSha256&&Hash(Bank)==input.bankSha256,"Palette/report changed");}
    static string PathOf(Transform t,Transform root){string s=t.name;while(t!=root&&t.parent!=null){t=t.parent;s=t.name+"/"+s;}return s;}
    static void Inspect(Report report,NeonMapExternalBuildingBank bank,string phase)
    {
        foreach(var e in bank.Entries)
        {
            if(e==null||e.Prefab==null){report.slots.Add(new Slot{phase=phase,family=e?.Id,error="Prefab missing"});continue;}
            var group=e.Prefab.GetComponent<LODGroup>();if(group==null){report.slots.Add(new Slot{phase=phase,family=e.Id,error="LODGroup missing"});continue;}
            var lods=group.GetLODs();for(int i=0;i<lods.Length;i++)foreach(var renderer in lods[i].renderers)
            {
                var row=new Slot{phase=phase,family=e.Id,lod=i,prefabPath=AssetDatabase.GetAssetPath(e.Prefab),rendererPresent=renderer!=null};report.slots.Add(row);
                try
                {
                    if(renderer==null)continue;row.rendererPath=PathOf(renderer.transform,e.Prefab.transform);var filter=renderer.GetComponent<MeshFilter>();row.filterPresent=filter!=null;if(filter==null)continue;
                    var mesh=filter.sharedMesh;row.meshPresent=mesh!=null;if(mesh==null)continue;row.meshReadable=mesh.isReadable;row.meshPath=AssetDatabase.GetAssetPath(mesh);
                    Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh,out string guid,out long localId),"Actual mesh persistent identity unavailable");row.meshGuid=guid;row.meshLocalId=localId;row.vertices=mesh.vertexCount;
                    for(int j=0;j<mesh.subMeshCount;j++)row.triangles+=(int)mesh.GetIndexCount(j)/3;
                }
                catch(Exception ex){row.error=ex.ToString();}
            }
        }
    }
    public static void Run()
    {
        string output=Arg("-neon-reference-import-repair-output");var report=new Report{utc=DateTime.UtcNow.ToString("o"),sourceSha256=Hash(Self)};Input input=null;Scene scene=default;GameObject holder=null;bool writable=false;int exit=1;
        try
        {
            NeonMapEditorProjectGuard.Require();Require(!Application.isPlaying&&NeonReferenceWorldRevision.Enabled,"Explicit main-project offline reference revision required");Require(!File.Exists(output),"Fresh immutable output required");writable=true;
            report.inputPath=Arg("-neon-reference-import-repair-input");report.inputSha256=Arg("-neon-reference-import-repair-input-sha256");Require(Hash(report.inputPath)==report.inputSha256,"Repair input pin changed");input=JsonUtility.FromJson<Input>(File.ReadAllText(report.inputPath));
            Require(input!=null&&input.format==1&&input.status=="UNAPPROVED_TARGETED_DERIVED_IMPORT_REPAIR"&&input.targets.Count==2,"Exact reviewed two-target input required");Verify(input);
            Require(Hash(input.failedLog)==input.failedLogSha256,"Actual failed native log changed");string log=File.ReadAllText(input.failedLog);
            string[] ids={"residential_highrise_17floor","small_warehouse_office"};string[] guids={"f15bd57e4b704024eb10399aa35d1b8e","244df0cb7d21b5947a402dd91a6d64c1"};
            var seen=new HashSet<string>(StringComparer.Ordinal);foreach(var target in input.targets)
            {
                int index=Array.IndexOf(ids,target.id);Require(index>=0&&seen.Add(target.id)&&target.path==Generation+"/Models/"+target.id+".glb"&&target.guid==guids[index],"Unauthorized repair target");
                Require(log.Contains("Error loading the file 'VirtualArtifacts/Primary/"+target.guid+"'. File is either empty or corrupted"),"No original native artifact error for target");
                Require(File.ReadAllText(target.path+".meta").Contains("guid: "+target.guid)&&AssetDatabase.AssetPathToGUID(target.path)==target.guid,"Original target GUID changed");
            }
            // Backup real immutable original bytes before touching derived cache.
            string backup=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"Original-Target-Bytes");Require(!Directory.Exists(backup),"Fresh target byte backup required");Directory.CreateDirectory(backup);
            foreach(var target in input.targets)foreach(string suffix in new[]{"",".meta"}){string originalPath=target.path+suffix;string copy=Path.Combine(backup,Path.GetFileName(originalPath));File.Copy(originalPath,copy,false);Require(Hash(originalPath)==Hash(copy),"Target original backup differs");}
            var before=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Bank);Require(before!=null&&before.Entries.Length==7,"Actual seven-family bank missing");Inspect(report,before,"before-targeted-reimport");
            foreach(var target in input.targets)
            {
                var row=new Import{id=target.id,path=target.path,guid=target.guid,options="ForceUpdate|ForceSynchronousImport"};report.imports.Add(row);
                try
                {
                    row.attempted=true;AssetDatabase.ImportAsset(target.path,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);row.completed=true;
                    foreach(var asset in AssetDatabase.LoadAllAssetsAtPath(target.path))if(asset is Mesh mesh)
                    {Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh,out string guid,out long localId)&&guid==target.guid,"Imported native mesh GUID differs");row.actualMeshIds.Add(localId);}
                    Require(target.expectedMeshLocalIds!=null&&target.expectedMeshLocalIds.Length==3,"Three actual source LOD mesh references required");
                    foreach(long id in target.expectedMeshLocalIds)Require(row.actualMeshIds.Contains(id),"Original source mesh local ID missing after import: "+target.id+" / "+id);row.expectedMeshIdsPresent=true;
                    Verify(input);row.originalBytesAndMetaUnchanged=true;
                }
                catch(Exception ex){row.error=ex.ToString();throw;}
            }
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Bank);Inspect(report,bank,"after-targeted-reimport");
            foreach(var slot in report.slots)if(slot.phase=="after-targeted-reimport")Require(slot.rendererPresent&&slot.filterPresent&&slot.meshPresent&&slot.meshReadable&&slot.error==null,"Actual source mesh remains missing/unreadable: "+slot.family+" / "+slot.rendererPath);
            NeonReferenceModernPaletteBake.ValidateForBuild();var prior=JsonUtility.FromJson<NeonReferenceModernPaletteBake.Report>(File.ReadAllText(Palette));
            var source=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Generation+"/Generated/Candidate.asset");Require(source!=null,"Immutable original source bank missing");
            var measure=typeof(NeonReferenceModernPaletteBake).GetMethod("Measure",BindingFlags.NonPublic|BindingFlags.Static);Require(measure!=null,"Original measured source operation missing");
            var cloneMeasure=typeof(NeonReferenceUrbanPhysicalValidation).GetMethod("Measure",BindingFlags.NonPublic|BindingFlags.Static);Require(cloneMeasure!=null,"Original native clone-mesh operation missing");
            scene=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP targeted repaired import source clone proof");SceneManager.MoveGameObjectToScene(holder,scene);
            foreach(var entry in bank.Entries)
            {
                var template=Array.Find(source.Templates,t=>t.Id==entry.Id);Require(template!=null,"Original native template missing");
                var measured=(NeonReferenceModernPaletteBake.ModelProof)measure.Invoke(null,new object[]{template});report.sourceModels.Add(measured);
                var original=prior.models.Find(m=>m.id==entry.Id);Require(original!=null&&JsonUtility.ToJson(original)==JsonUtility.ToJson(measured),"Actual original source geometry/material/collider envelope differs after derived import: "+entry.Id);
                object clone=cloneMeasure.Invoke(null,new object[]{entry,holder.transform});var field=clone.GetType().GetField("proof",BindingFlags.Instance|BindingFlags.Public);Require(field!=null,"Actual clone source proof missing");
                var proof=(NeonReferenceUrbanPhysicalValidation.ModelProof)field.GetValue(clone);Require(proof!=null&&proof.id==entry.Id&&proof.allSourceLodVerticesInsideActualSolid&&proof.renderedTriangles>0,"Actual source clone mesh proof failed");report.cloneModels.Add(proof);
            }
            report.allSevenOriginalSourceGeometryIdentical=report.sourceModels.Count==7;report.allSevenClonesMeasured=report.cloneModels.Count==7;
            Verify(input);Require(Hash(Self)==report.sourceSha256&&Hash(report.inputPath)==report.inputSha256,"Repair helper/input changed during job");report.allPinnedFilesUnchanged=report.originalSettingsAndSourcesUnchanged=report.paletteUnchanged=true;
            report.passed=report.allSevenOriginalSourceGeometryIdentical&&report.allSevenClonesMeasured;exit=report.passed?0:1;
        }
        catch(Exception e){report.error=e.ToString();Debug.LogException(e);}
        finally
        {
            if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);
            if(input!=null)try{Verify(input);}catch(Exception e){report.passed=false;exit=1;report.error=(report.error??"")+"\nFinal immutable-byte verification: "+e;}
            report.completed=true;report.finishedUtc=DateTime.UtcNow.ToString("o");if(writable){Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(report,true),new UTF8Encoding(false));}if(Application.isBatchMode)EditorApplication.Exit(exit);
        }
    }
}
#endif
