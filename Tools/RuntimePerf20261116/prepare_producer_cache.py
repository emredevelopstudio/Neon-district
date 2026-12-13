"""Stage only: never edits Assets while another Unity operation owns it."""
from pathlib import Path
import hashlib, json, datetime

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
SOURCE=ROOT/'Assets/Scripts/OpenWorld/NeonMapParcelFrontageBank.cs'
old=SOURCE.read_text(encoding='utf-8-sig')
start=old.index('    // One startup call, not an Update or a placement/terrain rebuild.')
end=old.index('\n    // Shared with the offline builder;',start)
replacement='''    const string ProducerResource="NeonMap/UrbanLayout";
    static TextAsset cachedProducerSource;
    static string cachedProducerResource,cachedProducerRevision,cachedProducerHash,cachedTerrainProducer;
    static bool cachedProducerAvailable;
#if UNITY_EDITOR
    static int producerHeaderParses;
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRuntimeProducerHeader()
    {
        cachedProducerSource=null;cachedProducerResource=cachedProducerRevision=cachedProducerHash=cachedTerrainProducer=null;cachedProducerAvailable=false;
#if UNITY_EDITOR
        producerHeaderParses=0;
#endif
    }
    // The immutable packaged TextAsset is checked by identity on each request.
    // A newly streamed urban bank can verify the same pins without parsing the
    // complete multi-megabyte placement document again. Authoring always reads
    // current bytes, including a reimport that retains its native asset identity.
    public static string CurrentProducerPins(out string terrainProducer)
    {
        var text=Resources.Load<TextAsset>(ProducerResource);
        string revision=NeonReferenceWorldRevision.Enabled?NeonReferenceWorldRevision.Revision:"legacy";
#if UNITY_EDITOR
        return ReadProducerPins(text,ProducerResource,revision,false,out terrainProducer);
#else
        return ReadProducerPins(text,ProducerResource,revision,Application.isPlaying,out terrainProducer);
#endif
    }
    static string ReadProducerPins(TextAsset source,string resource,string revision,bool immutablePlayer,out string terrainProducer)
    {
        terrainProducer=null;if(source==null)return null;
        if(immutablePlayer&&cachedProducerAvailable&&ReferenceEquals(cachedProducerSource,source)&&cachedProducerResource==resource&&cachedProducerRevision==revision)
        {terrainProducer=cachedTerrainProducer;return cachedProducerHash;}
        var header=JsonUtility.FromJson<ProducerHeader>(source.text);
#if UNITY_EDITOR
        producerHeaderParses++;
#endif
        if(header?.producerPins!=null)foreach(var p in header.producerPins)if(p.path.Replace('\\\\','/')=="Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")terrainProducer=p.sha256;
        string producer=header?.producerPinsSha256;
        if(immutablePlayer)
        {
            cachedProducerSource=source;cachedProducerResource=resource;cachedProducerRevision=revision;cachedProducerHash=producer;cachedTerrainProducer=terrainProducer;cachedProducerAvailable=true;
        }
        return producer;
    }
#if UNITY_EDITOR
    // Native review calls the exact player-cache core with actual TextAssets.
    // Ordinary Edit/Play authoring calls above never use this review entry.
    public static string EditorReadProducerPinsPlayerPath(TextAsset source,string resource,string revision,out string terrainProducer)
        =>ReadProducerPins(source,resource,revision,true,out terrainProducer);
    public static void EditorResetProducerHeaderCache()=>ResetRuntimeProducerHeader();
    public static int EditorProducerHeaderParses=>producerHeaderParses;
#endif
'''
new=old[:start]+replacement+old[end:]
HERE.mkdir(parents=True,exist_ok=True)
staged=HERE/'NeonMapParcelFrontageBank.cs.pending.txt'
staged.write_text(new,encoding='utf-8',newline='\n')
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
(HERE/'Cache-Stage.json').write_text(json.dumps(dict(utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),source=SOURCE.relative_to(ROOT).as_posix(),sourceSha256=sha(SOURCE),staged=staged.relative_to(ROOT).as_posix(),stagedSha256=sha(staged),assetsChanged=False,scope='Immutable packaged player TextAsset header cache only; Editor authoring always parses fresh current bytes. No quality, geometry, placement or navigation change.'),indent=2)+'\n')
print(staged)
