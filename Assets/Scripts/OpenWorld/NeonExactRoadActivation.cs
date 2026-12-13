using System;
using System.Security.Cryptography;
using UnityEngine;

// A measured test candidate may run before vehicle/FPS acceptance. Its pending
// status is explicit; this loader never turns a failed audit into acceptance.
public static class NeonExactRoadActivation
{
    public const string Resource="NeonMap/ExactRoadAcceptance";
    [Serializable] public sealed class Manifest
    {
        public int format=2,nativeLines=275,additionLines;
        public string buildPurpose="candidate-test",sourceRevision,mapSha256,parserSha256,bindingSha256,navigationInputsSha256,terrainGeometryHash,urbanGeometryHash,buildingGeometryHash;
        public bool qaPending=true,nativeGeometryReviewed,urbanGeometryReviewed,terrainReviewed,windowsDrivingPassed,fpsCompared;
    }
    static bool? cached;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()=>cached=null;
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    static void Watch(){UnityEditor.EditorApplication.projectChanged-=Reset;UnityEditor.EditorApplication.projectChanged+=Reset;}
#endif
    public static bool Enabled
    {
        get
        {
            if(cached.HasValue)return cached.Value;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-exact-roads-off")>=0)return(cached=false).Value;
            var asset=Resources.Load<TextAsset>(Resource);if(asset==null)return(cached=false).Value;
            var m=JsonUtility.FromJson<Manifest>(asset.text);
            if(m==null||m.format!=2||(!NeonReferenceWorldRevision.Enabled?m.nativeLines!=275:m.nativeLines<=0)||m.additionLines!=0||!Hash(m.sourceRevision)||
               !(m.buildPurpose=="candidate-test"&&m.qaPending||m.buildPurpose=="validated-test"&&!m.qaPending&&m.windowsDrivingPassed&&m.fpsCompared&&m.nativeGeometryReviewed&&m.urbanGeometryReviewed&&m.terrainReviewed))
                throw new InvalidOperationException("Map world activation requires a pinned candidate or measured validated manifest");
            RequireBytes("NeonMap/MasterPlan",m.mapSha256);
            var bindings=RequireBytes(NeonExactRoadLayout.BindingResource,m.bindingSha256);var b=JsonUtility.FromJson<NeonExactRoadLayout.BindingDocument>(bindings.text);
            if(b==null||b.mapSha256!=m.mapSha256||b.parserSha256!=m.parserSha256||!Hash(m.parserSha256))throw new InvalidOperationException("Native map/parser binding changed");
            if(NeonReferenceWorldRevision.Enabled)
            {
                // Complete independent parser/binding multiset; a changed count alone never authorizes geometry.
                var actual=NeonExactRoadLayout.Create(NeonMasterPlan.Load(),bindings.text);
                if(m.nativeLines!=actual.NativeLineCount||actual.SourceComponentCount!=actual.NativeLineCount||actual.ExcludedCloverComponentCount!=0||actual.AdditionLineCount!=0)throw new InvalidOperationException("Reference revision activation lost an authored source component");
            }
            if(Resources.Load<TextAsset>("NeonMap/ExactStreetAdditions")!=null)throw new InvalidOperationException("Independent streets are not part of the reference map");
            RequireBytes("NeonMap/ExactNavigationInputs",m.navigationInputsSha256);
            return(cached=true).Value;
        }
    }
    static TextAsset RequireBytes(string path,string expected)
    {
        var asset=Resources.Load<TextAsset>(path);if(asset==null||!Hash(expected))throw new InvalidOperationException("Map world pinned resource missing: "+path);
        using(var sha=SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(asset.bytes)).Replace("-","").ToLowerInvariant()!=expected)throw new InvalidOperationException("Map world resource changed: "+path);
        return asset;
    }
    static bool Hash(string s){if(s==null||s.Length!=64)return false;foreach(char c in s)if(!((c>='0'&&c<='9')||(c>='a'&&c<='f')))return false;return true;}
}
