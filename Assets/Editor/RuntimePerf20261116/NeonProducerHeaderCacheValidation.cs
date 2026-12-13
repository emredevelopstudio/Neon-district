#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

// Isolated native semantic/allocation/microbenchmark review. This is never an
// in-game FPS test and does not approve any changed urban geometry or source.
public static class NeonProducerHeaderCacheValidation
{
    const string Resource="NeonMap/UrbanLayout",Revision="native-player-cache-review";
    const string Urban="Assets/Resources/NeonMap/UrbanLayout.json";
    const string Producer="Assets/Scripts/OpenWorld/NeonMapParcelFrontageBank.cs";
    const string Self="Assets/Editor/RuntimePerf20261116/NeonProducerHeaderCacheValidation.cs";
    [Serializable] sealed class Pin{public string path,sha256;}
    [Serializable] sealed class FrozenPin{public string path,sha256;}
    [Serializable] sealed class FrozenHeader{public string producerPinsSha256;public FrozenPin[] producerPins;}
    [Serializable] sealed class Timing{public int calls;public double milliseconds,millisecondsPerCall;public long allocatedBytes,allocatedBytesPerCall;}
    [Serializable] sealed class Report
    {
        public string utc,unityVersion,scope="Actual loaded Unity TextAsset and JsonUtility; frozen prior reader compared with exact player-cache core. CPU-only synchronous method microbenchmark, excluding Resources.Load acquisition on both sides. Editor CurrentProducerPins remains fresh and uncached. No player/FPS/visual/world acceptance.",error;
        public bool completed,passed,actualHeaderBitIdentical,identityControl,resourceKeyControl,revisionKeyControl,resetControl,missingTerrainControl,nullControl,editorFreshControl,inputsUnchanged;
        public bool assetsOrGeometryChanged=false,windowsTested=false,fpsMeasured=false;
        public int sourceBytes,sourceProducerPins,controls;
        public string actualProducerPinsSha256,actualTerrainProducerSha256;
        public Timing originalReader,cachedReader;
        public Pin[] pins;
    }
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Arg(string key){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,key);Need(i>=0&&i+1<args.Length,"Explicit output argument required");return args[i+1];}
    // Literal prior production reader, independent of the new cache/core.
    static string Original(TextAsset text,out string terrain)
    {
        terrain=null;if(text==null)return null;
        var header=JsonUtility.FromJson<FrozenHeader>(text.text);
        if(header?.producerPins!=null)foreach(var pin in header.producerPins)
            if(pin.path.Replace('\\','/')=="Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")terrain=pin.sha256;
        return header?.producerPinsSha256;
    }
    static string Cached(TextAsset source,string resource,string revision,out string terrain)
        =>NeonMapParcelFrontageBank.EditorReadProducerPinsPlayerPath(source,resource,revision,out terrain);
    static void Equal(TextAsset source,string resource,string revision)
    {string wanted=Original(source,out string wt),actual=Cached(source,resource,revision,out string at);Need(wanted==actual&&wt==at,"Exact original producer/terrain strings changed");}
    static Timing Measure(TextAsset source,bool cached,int count,string producer,string terrain)
    {
        var result=new Timing{calls=count};long allocated=GC.GetAllocatedBytesForCurrentThread();
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        for(int i=0;i<count;i++)
        {
            string t;string p=cached?Cached(source,Resource,Revision,out t):Original(source,out t);
            Need(p==producer&&t==terrain,"Method changed outputs during microbenchmark");
        }
        result.milliseconds=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000d/System.Diagnostics.Stopwatch.Frequency;
        result.allocatedBytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        result.millisecondsPerCall=result.milliseconds/count;result.allocatedBytesPerCall=result.allocatedBytes/count;return result;
    }
    public static void Run()=>Execute(true);
    public static void Validate()=>Execute(false);
    static void Execute(bool exitWhenBatch)
    {
        string output=Arg("-neon-producer-cache-output");Need(!File.Exists(output),"Fresh native output required; retain previous review");
        var r=new Report{utc=DateTime.UtcNow.ToString("o"),unityVersion=Application.unityVersion};TextAsset first=null,second=null,noTerrain=null;int exit=1;
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline native method review only");
            r.pins=new[]{new Pin{path=Urban,sha256=Hash(Urban)},new Pin{path=Producer,sha256=Hash(Producer)},new Pin{path=Self,sha256=Hash(Self)}};
            var source=Resources.Load<TextAsset>(Resource);Need(source!=null,"Actual published urban TextAsset missing");r.sourceBytes=source.bytes.Length;
            var header=JsonUtility.FromJson<FrozenHeader>(source.text);r.sourceProducerPins=header.producerPins.Length;
            string wanted=Original(source,out string terrain);r.actualProducerPinsSha256=wanted;r.actualTerrainProducerSha256=terrain;
            Need(!string.IsNullOrEmpty(wanted)&&!string.IsNullOrEmpty(terrain),"Actual producer header must be nonempty");
            NeonMapParcelFrontageBank.EditorResetProducerHeaderCache();Equal(source,Resource,Revision);
            for(int i=0;i<64;i++)Equal(source,Resource,Revision);
            Need(NeonMapParcelFrontageBank.EditorProducerHeaderParses==1,"Same immutable source was parsed more than once");r.actualHeaderBitIdentical=true;r.controls++;
            first=new TextAsset("{\"producerPinsSha256\":\"first\",\"producerPins\":[{\"path\":\"Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs\",\"sha256\":\"terrain-first\"}]}");
            second=new TextAsset("{\"producerPinsSha256\":\"second\",\"producerPins\":[{\"path\":\"Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs\",\"sha256\":\"terrain-second\"}]}");
            noTerrain=new TextAsset("{\"producerPinsSha256\":\"no-terrain\",\"producerPins\":[]}");
            Equal(first,Resource,Revision);Equal(second,Resource,Revision);Need(NeonMapParcelFrontageBank.EditorProducerHeaderParses==3,"Changed TextAsset identity reused another header");r.identityControl=true;r.controls++;
            Equal(second,Resource+"-different",Revision);Need(NeonMapParcelFrontageBank.EditorProducerHeaderParses==4,"Different resource key did not invalidate");r.resourceKeyControl=true;r.controls++;
            Equal(second,Resource+"-different",Revision+"-different");Need(NeonMapParcelFrontageBank.EditorProducerHeaderParses==5,"Different revision key did not invalidate");r.revisionKeyControl=true;r.controls++;
            NeonMapParcelFrontageBank.EditorResetProducerHeaderCache();Equal(second,Resource,Revision);Need(NeonMapParcelFrontageBank.EditorProducerHeaderParses==1,"Runtime reset failed to clear stale header");r.resetControl=true;r.controls++;
            Equal(noTerrain,Resource,Revision);Need(Cached(noTerrain,Resource,Revision,out string absent)=="no-terrain"&&absent==null,"Missing optional terrain semantics changed");r.missingTerrainControl=true;r.controls++;
            Equal(null,Resource,Revision);r.nullControl=true;r.controls++;
            NeonMapParcelFrontageBank.EditorResetProducerHeaderCache();string a=NeonMapParcelFrontageBank.CurrentProducerPins(out string ta),b=NeonMapParcelFrontageBank.CurrentProducerPins(out string tb);
            Need(a==wanted&&b==wanted&&ta==terrain&&tb==terrain&&NeonMapParcelFrontageBank.EditorProducerHeaderParses==2,"Ordinary Editor reader unexpectedly cached or changed outputs");r.editorFreshControl=true;r.controls++;
            // Warm both readers; then measure unfiltered whole method calls.
            Original(source,out _);NeonMapParcelFrontageBank.EditorResetProducerHeaderCache();Cached(source,Resource,Revision,out _);
            r.originalReader=Measure(source,false,16,wanted,terrain);r.cachedReader=Measure(source,true,512,wanted,terrain);
            Need(r.cachedReader.allocatedBytes==0,"Warm player cache allocated managed memory");
            r.inputsUnchanged=true;foreach(var pin in r.pins)r.inputsUnchanged&=Hash(pin.path)==pin.sha256;
            Need(r.inputsUnchanged,"Actual urban source/review bytes changed");
            r.passed=r.actualHeaderBitIdentical&&r.identityControl&&r.resourceKeyControl&&r.revisionKeyControl&&r.resetControl&&r.missingTerrainControl&&r.nullControl&&r.editorFreshControl&&r.inputsUnchanged;exit=r.passed?0:1;
        }
        catch(Exception e){r.error=e.ToString();Debug.LogException(e);}
        finally
        {
            NeonMapParcelFrontageBank.EditorResetProducerHeaderCache();if(first!=null)Object.DestroyImmediate(first);if(second!=null)Object.DestroyImmediate(second);if(noTerrain!=null)Object.DestroyImmediate(noTerrain);
            r.completed=true;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(r,true),new UTF8Encoding(false));if(exitWhenBatch&&Application.isBatchMode)EditorApplication.Exit(exit);
        }
        if(exit!=0&&(!exitWhenBatch||!Application.isBatchMode))throw new InvalidOperationException(r.error??"Native producer-header cache review failed");
    }
}
#endif
