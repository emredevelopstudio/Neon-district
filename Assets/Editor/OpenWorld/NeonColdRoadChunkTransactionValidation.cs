#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Calls the ACTUAL private Source methods and cache. No geometry algorithm,
// mock source, replacement eligibility rule or test-only production hook.
public static class NeonColdRoadChunkTransactionValidation
{
    const string AsphaltPhase="Exact source asphalt partitions",SidewalkPhase="Exact source sidewalk partitions";
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static readonly Type Source=typeof(NeonExactRoadWorld).GetNestedType("Source",BindingFlags.NonPublic);
    static readonly Type Chunk=typeof(NeonExactRoadWorld).GetNestedType("ChunkPolygons",BindingFlags.NonPublic);
    static readonly string[] Lists={"Asphalt","Paving","Paint","Islands"};
    static readonly Vector2Int Cell=new Vector2Int(5,5);
    [Serializable] public sealed class Case
    {public string name,expectedPolygonSha256,actualPolygonSha256;public bool passed,callbackObjectIdentity,cacheObjectIdentity,sourceAsphaltReferencesPreserved;public int callbacks,moveNextCalls,cacheChecks,tupleStableRefreshes;public long polygonDoubleCoordinates;internal object checkedFinished;internal int[] checkedCounts;}
    [Serializable] public sealed class Report
    {
        public string utc,mapSha256,parserSha256,coreSourceSha256,preparerSourceSha256;
        public string scope="Four real manual iterator/cache interleavings using reflection into production Source.ChunkStreamed, unchanged Source.Chunk and Source.RefreshAccessCuts. All four ordered polygon lists, boundaries and every X/Z double bit are compared with a distinct fresh synchronous Source. No engine mesh/vehicle/FPS acceptance is implied.";
        public bool passed;public int cellX=5,cellZ=5;public List<Case> cases=new List<Case>();public List<string> failures=new List<string>();
    }
    sealed class Receipt{public int Count;public object Value;public void Accept(object value){Count++;Value=value;Require(Count==1,"Completion callback repeated");}}
    public static void Run(){try{var report=Export();if(Application.isBatchMode)EditorApplication.Exit(report.passed?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Export()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o")};bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();
            report.mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256;report.parserSha256=NeonExactRoadLayout.Shared.SourceParserSha256;
            report.coreSourceSha256=HashFile("Assets/Scripts/OpenWorld/NeonExactRoadWorld.cs");report.preparerSourceSha256=HashFile("Assets/Scripts/OpenWorld/NeonExactRoadWorld.ChunkPreparation.cs");
            Require(Source!=null&&Chunk!=null,"Actual production Source/Chunk types missing");
            RunCase(report,"synchronous finishing reader wins",FinishingReaderWins);
            RunCase(report,"two real refreshes with unchanged tuple restart",SameTupleRefreshRestarts);
            RunCase(report,"basic reader survives cancel then completes in place",BasicReaderCancelAndComplete);
            RunCase(report,"local cancel preserves another finished reader",CancelAfterFinishedReader);
            report.passed=report.failures.Count==0&&report.cases.Count==4;
        }
        catch(Exception e){report.failures.Add(e.ToString());}
        finally
        {
            NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;
            string output=Output();Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Cold-Chunk-Transaction-Proof.json"),JsonUtility.ToJson(report,true));
        }
        Debug.Log("COLD CHUNK real cache transactions "+(report.passed?"PASS":"FAIL")+" cases="+report.cases.Count);return report;
    }
    static void RunCase(Report report,string name,Action<Case,string> action)
    {
        var row=new Case{name=name};report.cases.Add(row);
        try
        {
            object independent=NewSource(),expected=Sync(independent,true);string ordered=OrderedBits(expected,out long coordinates);row.expectedPolygonSha256=HashText(ordered);row.polygonDoubleCoordinates=coordinates;
            Require(List(expected,"Asphalt").Count>0&&List(expected,"Paving").Count>0&&List(expected,"Paint").Count>0,"Real fixture cell must exercise asphalt, sidewalk and marking lists");
            action(row,ordered);row.passed=true;
        }
        catch(Exception e){report.failures.Add(name+": "+e);}
    }
    static object NewSource()
    {
        var constructor=Source.GetConstructor(Instance,null,new[]{typeof(IReadOnlyList<NeonExactRoadWorld.Piece>),typeof(bool)},null);Require(constructor!=null,"Actual source constructor missing");
        return constructor.Invoke(new object[]{NeonExactRoadWorld.Pieces(),true});
    }
    static object Sync(object source,bool finish)=>Source.GetMethod("Chunk",Instance).Invoke(source,new object[]{Cell.x,Cell.y,finish});
    static object Cache(object source)=>((IDictionary)Source.GetField("chunks",Instance).GetValue(source))[Cell];
    static bool Finished(object chunk)=>(bool)Chunk.GetField("Finished",Instance).GetValue(chunk);
    static IList List(object chunk,string name)=>(IList)Chunk.GetField(name,Instance).GetValue(chunk);
    static IEnumerator Prepare(object source,Receipt receipt)
    {
        // Contravariant reference binding: the real Action<ChunkPolygons>
        // callback accepts that actual private type via an object receiver.
        var callback=Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(Chunk),receipt,typeof(Receipt).GetMethod("Accept"));
        return (IEnumerator)Source.GetMethod("ChunkStreamed",Instance).Invoke(source,new object[]{Cell.x,Cell.y,.000001,callback});
    }
    static bool Step(IEnumerator work,object source,Case row,string expected)
    {
        Require(++row.moveNextCalls<2000000,"Transaction fixture runaway");bool more=work.MoveNext();CheckCache(source,row,expected);return more;
    }
    static void Pause(IEnumerator work,object source,Case row,string expected,string phase)
    {
        while(Step(work,source,row,expected))if(string.Equals(work.Current as string,phase,StringComparison.Ordinal))return;
        throw new InvalidOperationException("Actual preparation did not reach pause phase "+phase);
    }
    static void Drain(IEnumerator work,object source,Case row,string expected){while(Step(work,source,row,expected)){} }
    static void CheckCache(object source,Case row,string expected)
    {
        row.cacheChecks++;object current=Cache(source);if(current==null)return;
        if(Finished(current))
        {
            if(!ReferenceEquals(current,row.checkedFinished))
            {
                Require(OrderedBits(current,out _)==expected,"Shared cache exposed different or partial finished polygon data");row.checkedFinished=current;row.checkedCounts=new int[Lists.Length];for(int i=0;i<Lists.Length;i++)row.checkedCounts[i]=List(current,Lists[i]).Count;
            }
            // Check every yield without repeatedly allocating a complete
            // multi-megabyte bit string for the unchanged competing reader.
            // Every result is independently fully bit-compared again below.
            else for(int i=0;i<Lists.Length;i++)Require(List(current,Lists[i]).Count==row.checkedCounts[i],"Completed cache acquired partial appended/removed polygons");
        }
        else Require(List(current,"Paving").Count==0&&List(current,"Paint").Count==0,"Unfinished shared cache exposed staged Paving/Paint");
    }
    static void ValidateResult(object source,Receipt receipt,Case row,string expected)
    {
        row.callbacks=receipt.Count;Require(receipt.Count==1&&receipt.Value!=null,"Exactly one actual completion required");
        object cached=Cache(source);row.cacheObjectIdentity=ReferenceEquals(cached,receipt.Value);Require(row.cacheObjectIdentity&&Finished(cached),"Callback must return actual completed shared cache object");
        string actual=OrderedBits(receipt.Value,out _);row.actualPolygonSha256=HashText(actual);Require(actual==expected,"Full ordered polygon double bits differ from independent unchanged synchronous source");
    }
    static void FinishingReaderWins(Case row,string expected)
    {
        object source=NewSource();var receipt=new Receipt();var work=Prepare(source,receipt);
        try
        {
            Pause(work,source,row,expected,SidewalkPhase);Require(receipt.Count==0,"Callback before local preparation commit");
            object finished=Sync(source,true);Require(OrderedBits(finished,out _)==expected,"Independent real synchronous interleaving differs");
            Drain(work,source,row,expected);row.callbackObjectIdentity=ReferenceEquals(receipt.Value,finished);Require(row.callbackObjectIdentity,"Local iterator overwrote other reader's completed object");ValidateResult(source,receipt,row,expected);
        }
        finally{(work as IDisposable)?.Dispose();}
    }
    static object[] AccessReferences(object source)
    {var list=(IList)Source.GetField("AccessCuts",Instance).GetValue(source);var result=new object[list.Count];list.CopyTo(result,0);return result;}
    static string Tuple(object source)=>Source.GetField("mouthRevision",Instance).GetValue(source)+"|"+Source.GetField("mouthEnabled",Instance).GetValue(source)+"|"+Source.GetField("mouthMode",Instance).GetValue(source);
    static void SameTupleRefreshRestarts(Case row,string expected)
    {
        object source=NewSource();var receipt=new Receipt();var work=Prepare(source,receipt);
        try
        {
            Pause(work,source,row,expected,SidewalkPhase);string tuple=Tuple(source);var old=AccessReferences(source);Require(old.Length>0,"Real canonical private access polygons required");
            Source.GetMethod("RefreshAccessCuts",Instance).Invoke(source,null);Source.GetMethod("RefreshAccessCuts",Instance).Invoke(source,null);row.tupleStableRefreshes=2;
            Require(Tuple(source)==tuple,"Double-refresh fixture unexpectedly changed public mouth tuple");var current=AccessReferences(source);Require(current.Length==old.Length&&!ReferenceEquals(current[0],old[0]),"Real refresh did not replace actual access polygon identity");
            Require(Step(work,source,row,expected)&&string.Equals(work.Current as string,AsphaltPhase,StringComparison.Ordinal),"Same-tuple double refresh must restart asphalt phase before finishing stale local data");Require(receipt.Count==0,"Old preparation published after double refresh");
            Drain(work,source,row,expected);ValidateResult(source,receipt,row,expected);
        }
        finally{(work as IDisposable)?.Dispose();}
    }
    static void BasicReaderCancelAndComplete(Case row,string expected)
    {
        object source=NewSource(),basic=Sync(source,false);var asphalt=List(basic,"Asphalt");var islands=List(basic,"Islands");var references=new object[asphalt.Count+islands.Count];asphalt.CopyTo(references,0);islands.CopyTo(references,asphalt.Count);var receipt=new Receipt();var work=Prepare(source,receipt);
        try{Pause(work,source,row,expected,AsphaltPhase);Require(receipt.Count==0,"Cancelled preparation callback fired");}
        finally{(work as IDisposable)?.Dispose();}
        Require(ReferenceEquals(basic,Cache(source))&&!Finished(basic),"Cancellation changed basic cache object/finished state");CheckCache(source,row,expected);
        row.sourceAsphaltReferencesPreserved=ReferenceEquals(asphalt,List(basic,"Asphalt"))&&ReferenceEquals(islands,List(basic,"Islands"))&&references.Length==asphalt.Count+islands.Count;
        for(int i=0;row.sourceAsphaltReferencesPreserved&&i<asphalt.Count;i++)row.sourceAsphaltReferencesPreserved&=ReferenceEquals(references[i],asphalt[i]);for(int i=0;row.sourceAsphaltReferencesPreserved&&i<islands.Count;i++)row.sourceAsphaltReferencesPreserved&=ReferenceEquals(references[asphalt.Count+i],islands[i]);Require(row.sourceAsphaltReferencesPreserved,"Basic source polygon references changed on cancel");
        receipt=new Receipt();work=Prepare(source,receipt);try{Drain(work,source,row,expected);row.callbackObjectIdentity=ReferenceEquals(basic,receipt.Value);Require(row.callbackObjectIdentity,"Basic reader object was replaced during completion");ValidateResult(source,receipt,row,expected);}finally{(work as IDisposable)?.Dispose();}
    }
    static void CancelAfterFinishedReader(Case row,string expected)
    {
        object source=NewSource(),finished=null;var receipt=new Receipt();var work=Prepare(source,receipt);
        try{Pause(work,source,row,expected,SidewalkPhase);finished=Sync(source,true);}
        finally{(work as IDisposable)?.Dispose();}
        row.callbacks=receipt.Count;Require(receipt.Count==0,"Disposed local transaction fired completion");row.cacheObjectIdentity=ReferenceEquals(finished,Cache(source));Require(row.cacheObjectIdentity&&Finished(finished),"Disposal erased another reader's completed cache");string actual=OrderedBits(finished,out _);row.actualPolygonSha256=HashText(actual);Require(actual==expected,"Disposal altered another reader's real polygon double bits");CheckCache(source,row,expected);
    }
    static string OrderedBits(object chunk,out long coordinates)
    {
        var text=new StringBuilder();coordinates=0;
        foreach(string name in Lists)
        {
            var list=List(chunk,name);text.Append(name).Append(':').Append(list.Count).Append('|');
            foreach(IList polygon in list)
            {
                text.Append(polygon.Count).Append(':');foreach(object point in polygon){var type=point.GetType();double x=(double)type.GetField("X",Instance).GetValue(point),z=(double)type.GetField("Z",Instance).GetValue(point);text.Append(BitConverter.DoubleToInt64Bits(x).ToString("x16",CultureInfo.InvariantCulture)).Append(',').Append(BitConverter.DoubleToInt64Bits(z).ToString("x16",CultureInfo.InvariantCulture)).Append(';');coordinates+=2;}text.Append('|');
            }
        }
        return text.ToString();
    }
    static void Require(bool condition,string reason){if(!condition)throw new InvalidOperationException(reason);}
    static string HashText(string text){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();}
    static string HashFile(string file){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();}
    static string Output(){var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-upgrade-proof-output");if(at>=0&&at+1<args.Length){Require(Path.IsPathRooted(args[at+1]),"Absolute proof output expected");return args[at+1];}return "Projektmaterial/Strassenausbau/Stadtverbesserung20261112/Pruefungen";}
}
#endif
