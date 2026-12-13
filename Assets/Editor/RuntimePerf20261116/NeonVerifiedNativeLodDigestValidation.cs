#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class NeonVerifiedNativeLodDigestValidation
{
    const string Current="Assets/Resources/NeonReferenceWorld/ModernBuildings.asset";
    const string Staging="Assets/Art/NeonModernCity20261116/ModernCity.Staging.UNAPPROVED.asset";
    const string OriginalReader="Assets/Editor/OpenWorld/NeonMapBuildingVariantsBake.cs";
    const string Self="Assets/Editor/RuntimePerf20261116/NeonVerifiedNativeLodDigestValidation.cs";
    static readonly string[] Ids={"compact_modern_villa","mini_office_glass","modern_apartment_realproject","modern_house","residential_highrise_17floor","small_modern_house","small_warehouse_office"};
    [Serializable] sealed class Pin{public string path,sha256;}
    [Serializable] sealed class Row{public string id,expected,actual;public int lod;public bool identical;}
    [Serializable] sealed class Report
    {
        public string utc,unityVersion,error,scope="Exact unchanged original canonical LodHash byte protocol: all28 installed family LOD digests compared with actual prior expected hashes; one compact new source compared against unchanged slow private reader. Explicit immutable scope independently re-reads all used disk files and unique native mesh/material digests. No asset, geometry, palette, world, visual or FPS approval.";
        public bool completed,passed,allOriginalLodsExactlyMatch,compactMatchesUnchangedSlowReader,scopeIndependentlyRechecked,inputsUnchanged;
        public bool sourceOrGeometryChanged=false,worldReviewed=false,windowsTested=false,fpsMeasured=false;
        public int originalFamilies,originalLods,uniqueNativeMeshes,uniqueNativeMaterials,uniqueDiskFiles,lodReads;
        public long uniqueDiskBytes;
        public double cachedReadScopeMilliseconds,compactSlowReaderMilliseconds;
        public string compactId,compactFastDigest,compactSlowDigest;public int compactLod;
        public List<Row> rows=new List<Row>();public Pin[] pins;
    }
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Hash(string path){using(var file=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();}
    static string Arg(string name){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,name);Need(i>=0&&i+1<args.Length,"Explicit output argument required: "+name);return args[i+1];}
    public static void Run(){try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Validate()
    {
        string output=Arg("-neon-native-lod-digest-output");Need(!File.Exists(output),"Fresh exact native reader review required");
        var r=new Report{utc=DateTime.UtcNow.ToString("o"),unityVersion=Application.unityVersion};
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline exact source read only");
            r.pins=new[]{Current,Staging,OriginalReader,Self,NeonVerifiedNativeLodDigest.SourcePath}.Select(p=>new Pin{path=p,sha256=Hash(p)}).ToArray();
            var current=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Current);var staged=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Staging);
            Need(current!=null&&staged!=null&&Ids.All(id=>current.Entries.Count(e=>e.Id==id)==1),"Actual installed original seven plus staged sources required");
            var compact=staged.Entries.Single(e=>e.Id=="neo_compact_townhomes");r.compactId=compact.Id;r.compactLod=3;
            var clock=System.Diagnostics.Stopwatch.StartNew();var scope=NeonVerifiedNativeLodDigest.BeginReadScope();
            using(scope)
            {
                foreach(string id in Ids)
                {
                    var source=current.Entries.Single(e=>e.Id==id);var lods=source.Prefab.GetComponent<LODGroup>().GetLODs();
                    Need(lods.Length==4&&source.LodMeshHashes.Length==4,"Four actual registered original LODs required");r.originalFamilies++;
                    for(int level=0;level<4;level++)
                    {
                        var actual=NeonVerifiedNativeLodDigest.LodHash(source.Prefab.transform,lods[level].renderers);
                        var row=new Row{id=id,lod=level,expected=source.LodMeshHashes[level],actual=actual,identical=actual==source.LodMeshHashes[level]};r.rows.Add(row);
                        Need(row.identical,"Unchanged original canonical digest differs: "+id+"/"+level);r.originalLods++;
                    }
                }
                r.compactFastDigest=NeonVerifiedNativeLodDigest.LodHash(compact.Prefab.transform,compact.Prefab.GetComponent<LODGroup>().GetLODs()[3].renderers);
            }
            clock.Stop();r.cachedReadScopeMilliseconds=clock.Elapsed.TotalMilliseconds;r.scopeIndependentlyRechecked=scope.IndependentlyRechecked;
            r.uniqueNativeMeshes=scope.UniqueNativeMeshes;r.uniqueNativeMaterials=scope.UniqueNativeMaterials;r.uniqueDiskFiles=scope.UniqueDiskFiles;r.uniqueDiskBytes=scope.UniqueDiskBytes;r.lodReads=scope.LodReads;
            clock.Restart();r.compactSlowDigest=NeonVerifiedNativeLodDigest.UnchangedSlowLodHashForReview(compact.Prefab.transform,compact.Prefab.GetComponent<LODGroup>().GetLODs()[3].renderers);clock.Stop();r.compactSlowReaderMilliseconds=clock.Elapsed.TotalMilliseconds;
            r.compactMatchesUnchangedSlowReader=r.compactFastDigest==r.compactSlowDigest;r.allOriginalLodsExactlyMatch=r.originalFamilies==7&&r.originalLods==28&&r.rows.All(row=>row.identical);
            r.inputsUnchanged=r.pins.All(p=>Hash(p.path)==p.sha256);
            Need(r.allOriginalLodsExactlyMatch&&r.compactMatchesUnchangedSlowReader&&r.scopeIndependentlyRechecked&&r.inputsUnchanged,"Complete exact native digest review failed");r.passed=true;
        }
        catch(Exception e){r.error=e.ToString();throw;}
        finally{r.completed=true;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(r,true),new UTF8Encoding(false));}
    }
}
public static class NeonRuntimePerformanceNativeValidation
{
    public static void Run()
    {
        try{NeonProducerHeaderCacheValidation.Validate();NeonVerifiedNativeLodDigestValidation.Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
}
#endif
