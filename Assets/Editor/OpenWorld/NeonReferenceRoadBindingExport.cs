#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Prospective authoring export. Previous evidence is never relabelled as current.
// Unchanged components retain exact IDs; each changed/new command must be explicit.
public static class NeonReferenceRoadBindingExport
{
    [Serializable] sealed class Change {public string command,previousId,id,featureId,sourceKind,component,reason;}
    [Serializable] sealed class Authorship {public int format,expectedNativeLines;public string mapSha256,originalBindingsSha256;public Change[] changes;}
    [Serializable] sealed class Receipt
    {
        public string utc,mapSha256,parserSha256,authorshipSha256,originalBindingsSha256,outputSha256,error;
        public int nativeLines,unchanged,changed,added,protectedTracks;
        public bool completed,exactParserMultiset,allOriginalIdentitiesRetained,allTrackBitsRetained;
        public bool nativeMeshColliderReviewed=false,vehicleOrFpsApproval=false;
    }
    const string Target="Assets/Resources/NeonMap/ExactRoadBindings.json";
    static string Argument(string flag){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,flag);if(i<0||i+1>=a.Length)throw new InvalidOperationException("Required argument: "+flag);return a[i+1];}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Signature(NeonMasterPlan.Line line)
    {
        var s=new StringBuilder(line.cls.ToString());foreach(var p in line.points)s.Append('|').Append(NeonExactRoadLayout.Bits(p.x)).Append(',').Append(NeonExactRoadLayout.Bits(p.y));return s.ToString();
    }
    static string Signature(NeonExactRoadLayout.BindingLine line)
    {
        var s=new StringBuilder(line.@class);foreach(var p in line.worldPointBits)s.Append('|').Append(p.xBits).Append(',').Append(p.zBits);return s.ToString();
    }
    static NeonMasterPlan ParseIsolated(string command)
    {
        var plan=(NeonMasterPlan)Activator.CreateInstance(typeof(NeonMasterPlan),true);
        typeof(NeonMasterPlan).GetMethod("Parse",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(plan,new object[]{command});return plan;
    }
    static NeonExactRoadLayout.BindingLine Make(NeonMasterPlan.Line line,string id,string feature,string kind,string component)
    {
        var b=new NeonExactRoadLayout.BindingLine{id=id,featureId=feature,sourceKind=kind,component=component,@class=line.cls.ToString(),worldPointBits=new NeonExactRoadLayout.PointBits[line.points.Length]};
        for(int i=0;i<line.points.Length;i++)b.worldPointBits[i]=new NeonExactRoadLayout.PointBits{xBits=NeonExactRoadLayout.Bits(line.points[i].x),zBits=NeonExactRoadLayout.Bits(line.points[i].y)};return b;
    }
    public static void Run()
    {
        int exit=0;var r=new Receipt{utc=DateTime.UtcNow.ToString("o")};string receipt=Argument("-neon-reference-binding-receipt");
        try
        {
            // The old binding is intentionally stale before this export. Do not
            // call the current-layout project guard and initialize stale Shared.
            if(!File.Exists("ProjectSettings/ProjectVersion.txt")||!File.Exists("Assets/OpenWorld/NeonDistrictOpenWorld.unity")||!NeonReferenceWorldRevision.Enabled||Application.isPlaying)throw new InvalidOperationException("Explicit current reference revision and offline main project required");
            string authorshipPath=Argument("-neon-reference-binding-authorship"),oldPath=Argument("-neon-reference-original-bindings");
            var a=JsonUtility.FromJson<Authorship>(File.ReadAllText(authorshipPath));
            if(a==null||a.format!=1||a.changes==null||a.mapSha256!=Hash("Assets/Resources/NeonMap/MasterPlan.txt")||a.originalBindingsSha256!=Hash(oldPath))throw new InvalidOperationException("Authorship/current map/original binding provenance differs");
            var old=JsonUtility.FromJson<NeonExactRoadLayout.BindingDocument>(File.ReadAllText(oldPath));if(old==null||old.format!=1||old.lines==null)throw new InvalidOperationException("Complete original binding corpus required");
            var plan=NeonMasterPlan.Load();if(plan==null||plan.Lines.Count!=a.expectedNativeLines||a.expectedNativeLines<=0)throw new InvalidOperationException("Current native parser inventory differs from prospective authorship");
            var remaining=new Dictionary<string,Queue<NeonMasterPlan.Line>>(StringComparer.Ordinal);
            foreach(var line in plan.Lines){string key=Signature(line);if(!remaining.TryGetValue(key,out var q))remaining.Add(key,q=new Queue<NeonMasterPlan.Line>());q.Enqueue(line);}
            var oldById=new Dictionary<string,NeonExactRoadLayout.BindingLine>(StringComparer.Ordinal);var used=new HashSet<string>(StringComparer.Ordinal);var result=new List<NeonExactRoadLayout.BindingLine>();
            foreach(var b in old.lines)
            {
                if(b==null||string.IsNullOrEmpty(b.id)||oldById.ContainsKey(b.id))throw new InvalidOperationException("Invalid original source identity");oldById.Add(b.id,b);
                if(remaining.TryGetValue(Signature(b),out var q)&&q.Count>0){result.Add(Make(q.Dequeue(),b.id,b.featureId,b.sourceKind,b.component));used.Add(b.id);r.unchanged++;}
            }
            var commands=new Dictionary<string,int>(StringComparer.Ordinal);foreach(string raw in File.ReadAllLines("Assets/Resources/NeonMap/MasterPlan.txt")){string c=raw.Trim();if(!commands.ContainsKey(c))commands.Add(c,0);commands[c]++;}
            foreach(var c in a.changes)
            {
                if(c==null||string.IsNullOrWhiteSpace(c.reason)||string.IsNullOrEmpty(c.command)||!commands.TryGetValue(c.command,out int matches)||matches!=1||!c.command.StartsWith("road ",StringComparison.Ordinal)||c.sourceKind!="road"||c.component!="line"||c.id!=c.featureId+"/"+c.component||!c.id.StartsWith("map:",StringComparison.Ordinal)||!used.Add(c.id))throw new InvalidOperationException("Missing, duplicate or unsupported explicitly authored road change");
                if(!string.IsNullOrEmpty(c.previousId))
                {
                    if(c.previousId!=c.id||!oldById.TryGetValue(c.previousId,out var previous)||previous.sourceKind=="track")throw new InvalidOperationException("Changed source must preserve its declared original identity; tracks are immutable");r.changed++;
                }
                else{if(oldById.ContainsKey(c.id))throw new InvalidOperationException("New road reuses an original identity");r.added++;}
                var isolated=ParseIsolated(c.command);if(isolated.Lines.Count!=1)throw new InvalidOperationException("Explicit authored command must produce exactly one road component");
                var line=isolated.Lines[0];if(!remaining.TryGetValue(Signature(line),out var q)||q.Count!=1)throw new InvalidOperationException("Changed/new command has no unique unmatched current parser component");
                result.Add(Make(q.Dequeue(),c.id,c.featureId,c.sourceKind,c.component));
            }
            foreach(var q in remaining.Values)if(q.Count!=0)throw new InvalidOperationException("Current authored parser component lacks explicit provenance");
            foreach(var b in old.lines)
            {
                if(!used.Contains(b.id))throw new InvalidOperationException("Original source silently removed: "+b.id);
                if(b.sourceKind=="track")
                {
                    var retained=result.Find(x=>x.id==b.id);if(retained==null||Signature(retained)!=Signature(b))throw new InvalidOperationException("Existing track geometry changed: "+b.id);r.protectedTracks++;
                }
            }
            var doc=new NeonExactRoadLayout.BindingDocument{format=1,mapSha256=a.mapSha256,parserSha256=Hash("Assets/Scripts/OpenWorld/NeonMasterPlan.cs"),lines=result.ToArray()};
            string json=JsonUtility.ToJson(doc,false);var exact=NeonExactRoadLayout.Create(plan,json);if(exact.NativeLineCount!=a.expectedNativeLines||exact.SourceComponentCount!=a.expectedNativeLines)throw new InvalidOperationException("Independent exact full multiset roundtrip failed");
            r.mapSha256=a.mapSha256;r.parserSha256=doc.parserSha256;r.authorshipSha256=Hash(authorshipPath);r.originalBindingsSha256=Hash(oldPath);r.nativeLines=exact.NativeLineCount;r.exactParserMultiset=r.allOriginalIdentitiesRetained=r.allTrackBitsRetained=true;
            File.WriteAllText(Target,json,new UTF8Encoding(false));AssetDatabase.ImportAsset(Target,ImportAssetOptions.ForceSynchronousImport);r.outputSha256=Hash(Target);r.completed=true;
        }
        catch(Exception e){r.error=e.ToString();Debug.LogException(e);exit=1;}
        finally{Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(receipt)));File.WriteAllText(receipt,JsonUtility.ToJson(r,true),new UTF8Encoding(false));}
        if(Application.isBatchMode)EditorApplication.Exit(exit);
    }
}
#endif
