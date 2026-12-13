#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NeonDistrict.CityBuild.Editor
{
    // Separate from candidate construction. A compiled/tested source module
    // and an interrupted Unity import are never runtime-release evidence.
    public static class CityJunctionMarkingPublish
    {
        [Serializable] sealed class Visual { public bool passed=false,actualEditorGpuRender=false; public string bankSha256=null; public View[] views=Array.Empty<View>(); }
        [Serializable] sealed class View { public string before=null,after=null,beforeSha256=null,afterSha256=null; public int changedPixels=0; }
        static string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);return i>=0&&i+1<a.Length?a[i+1]:null;}
        static void Need(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
        static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        public static void Run()
        {
            try
            {
                string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
                Need(Path.GetFullPath(Arg("-neon-city-marking-project")??"missing")==root,"Explicit authorized target project required");
                string nativePath=Arg("-neon-city-marking-native-proof"),visualPath=Arg("-neon-city-marking-visual-proof");
                string nativeHash=Arg("-neon-city-marking-native-proof-sha256"),visualHash=Arg("-neon-city-marking-visual-proof-sha256");
                Need(Hash(nativePath)==nativeHash&&Hash(visualPath)==visualHash,"Exact completed native/visual evidence required");
                var native=JsonUtility.FromJson<CityJunctionMarkingBake.Report>(File.ReadAllText(nativePath));
                var visual=JsonUtility.FromJson<Visual>(File.ReadAllText(visualPath));
                Need(native.passed&&native.actualAsphaltTriangleClipping&&native.actualNativeColliderRays&&native.actualSidewalkLandingsReviewed&&
                    native.sidewalkLandings==native.acceptedCrosswalks*2&&native.acceptedCrosswalks>0&&native.sidewalkNativeRaycasts>0&&
                    !native.publishedForRuntime&&native.artifacts.Count>0,"Completed physical candidate proof required");
                Need(visual.passed&&visual.actualEditorGpuRender&&visual.bankSha256==native.candidateAssetSha256&&visual.views!=null&&visual.views.Length>0,
                    "Actual candidate framebuffer comparison required");
                foreach(var view in visual.views)Need(view.changedPixels>200&&Hash(view.before)==view.beforeSha256&&Hash(view.after)==view.afterSha256,"Actual comparison frame changed or missing");
                foreach(var pin in native.inputs)Need(Hash(pin.path)==pin.sha256,"Candidate producer input changed: "+pin.path);
                foreach(var pin in native.artifacts)Need(pin.path.StartsWith("Assets/NeonCityChat1/Generated/",StringComparison.Ordinal)&&Hash(pin.path)==pin.sha256,"Actual candidate mesh changed");
                Need(Hash(CityJunctionMarkingBank.CandidatePath)==native.candidateAssetSha256,"Candidate bank changed since native test");
                var candidate=AssetDatabase.LoadAssetAtPath<CityJunctionMarkingBank>(CityJunctionMarkingBank.CandidatePath);
                Need(candidate!=null&&!candidate.runtimeApproved&&candidate.MatchesCurrentMap()&&candidate.geometrySha256==native.geometrySha256,"Stale/unreviewed candidate");
                Need(!File.Exists(CityJunctionMarkingBank.AssetPath),"Existing runtime marking bank is never overwritten");
                Directory.CreateDirectory(Path.GetDirectoryName(CityJunctionMarkingBank.AssetPath));AssetDatabase.Refresh();
                var bank=Object.Instantiate(candidate);bank.name="Reviewed exact-map city markings";
                bank.nativeProofSha256=nativeHash;bank.visualProofSha256=visualHash;bank.runtimeApproved=true;
                Need(bank.ReadyForRuntime(),"Runtime release contract failed");
                AssetDatabase.CreateAsset(bank,CityJunctionMarkingBank.AssetPath);AssetDatabase.SaveAssets();
                Debug.Log("CHAT1 CITY MARKINGS RELEASE PASS "+CityJunctionMarkingBank.AssetPath);
                if(Application.isBatchMode)EditorApplication.Exit(0);
            }
            catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
        }
    }
}
#endif
