#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NeonDistrict.CityBuild.Editor
{
    // Full asset export: a managed assembly update cannot supply new Resources.
    public static class CityWindowsBuild
    {
        [Serializable] sealed class Report
        {
            public string utc, finishedUtc, error, result, output, buildGuid, exeSha256, flareSha256, mapSha256;
            public int errors; public ulong bytes; public double seconds;
            public bool passed, fullUnityAssetExport, reviewedMarkings, startupTestPassed=false, fpsMeasured=false;
        }
        static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        static string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);return i>=0&&i+1<a.Length?a[i+1]:null;}
        public static void Run()
        {
            var proof=new Report{utc=DateTime.UtcNow.ToString("o")};int exit=1;
            string reportPath=Arg("-neon-city-build-report");
            try
            {
                string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
                Need(Path.GetFullPath(Arg("-neon-city-marking-project")??"missing")==root,"Explicit integration target required");
                Need(reportPath!=null&&!File.Exists(reportPath),"Fresh build evidence required");
                Need(File.Exists("Assets/OpenWorld/NeonDistrictOpenWorld.unity") && File.Exists("ProjectSettings/ProjectVersion.txt"), "Existing game project required");
                Need(NeonExactRoadActivation.Enabled&&NeonReferenceWorldRevision.Enabled,"Existing reference-world activation required");
                foreach(string path in new[]{"NeonMap/MasterPlan","NeonReferenceWorld/Definition","NeonMap/ReferenceJunctionFlares","NeonMap/ExactRoadBindings","NeonMap/ExactNavigationInputs","NeonMap/UrbanLayout"})
                    Need(Resources.Load<TextAsset>(path)!=null,"Required shipped world data missing: "+path);
                NeonExactRoadProfiles.PrepareAcceptedBake();
                foreach(var cell in new[]{new Vector2Int(4,5),new Vector2Int(5,5)})
                    Need(NeonExactRoadWorld.CreateMeshData(cell.x,cell.y).Asphalt.Triangles.Length>0,"Actual startup road geometry unavailable");
                var markings=Resources.Load<CityJunctionMarkingBank>(CityJunctionMarkingBank.ResourcePath);
                proof.reviewedMarkings=markings!=null&&markings.ReadyForRuntime();
                Need(proof.reviewedMarkings,"Markings require separate successful native/visual publication");
                proof.output=Path.GetFullPath("Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe");
                proof.flareSha256=Hash("Assets/Resources/NeonMap/ReferenceJunctionFlares.json");
                proof.mapSha256=Hash("Assets/Resources/NeonMap/MasterPlan.txt");
                PlayerSettings.enableFrameTimingStats=true;
                var build=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                    locationPathName=proof.output,target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4});
                proof.result=build.summary.result.ToString();proof.errors=build.summary.totalErrors;proof.bytes=build.summary.totalSize;
                proof.seconds=build.summary.totalTime.TotalSeconds;proof.buildGuid=build.summary.guid.ToString();
                Need(build.summary.result==BuildResult.Succeeded&&build.summary.totalErrors==0,"Actual Windows asset export failed");
                proof.exeSha256=Hash(proof.output);proof.fullUnityAssetExport=proof.passed=true;exit=0;
                Debug.Log("CHAT1 FULL WINDOWS BUILD PASS "+proof.output);
            }
            catch(Exception error){proof.error=error.ToString();Debug.LogException(error);}
            finally
            {
                proof.finishedUtc=DateTime.UtcNow.ToString("o");
                if(reportPath!=null){Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));File.WriteAllText(reportPath,JsonUtility.ToJson(proof,true));}
                if(Application.isBatchMode)EditorApplication.Exit(exit);
            }
        }
    }
}
#endif
