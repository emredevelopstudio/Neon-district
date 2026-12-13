#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace NeonDistrict.CityBuild.Editor
{
    public static class CityNavigationExport
    {
        [Serializable] sealed class Evidence { public Row[] reports; }
        [Serializable] sealed class Row { public string path; }
        [Serializable] sealed class Report
        {
            public string utc,error,oldDigest,newDigest,sourceRevision,mapBefore,mapAfter;
            public int roads,lanes,movements;
            public bool passed,allGraphPointBitsUnchanged,actualCurrentNativeNavigationReviewed,qaPending=true,acceptedNavigationAudit=false,fpsMeasured=false;
            public string scope="Actual existing native asphalt/collider and directed-network validation, followed by the standard candidate exporter; prior and current failures retained, no implied navigation acceptance.";
        }
        static string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
        static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static void Need(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
        public static void Run()
        {
            string output=Arg("-neon-city-navigation-output");var report=new Report{utc=DateTime.UtcNow.ToString("o")};
            bool previous=NeonExactRoadWorld.AuditForce;int exit=1;
            try
            {
                string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
                Need(Path.GetFullPath(Arg("-neon-city-marking-project")??"missing")==root,"Explicit integration target required");
                Need(output!=null&&!Directory.Exists(output),"Fresh navigation output required");Directory.CreateDirectory(output);
                const string map="Assets/Resources/NeonMap/MasterPlan.txt",activation="Assets/Resources/NeonMap/ExactRoadAcceptance.json";
                var old=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
                Need(old!=null&&old.candidateTest&&old.qaPending&&!old.acceptedNavigationAudit,"Preserve the existing explicit candidate scope");
                report.oldDigest=NeonExactNavigationBakeTool.GeometrySha256(NeonEuropeanRoadNetwork.RestoreExactBake(old));
                report.mapBefore=Hash(map);
                var previousEvidence=JsonUtility.FromJson<Evidence>(File.ReadAllText("Assets/Resources/NeonMap/ExactNavigationCandidateEvidence.json"));
                Need(previousEvidence!=null&&previousEvidence.reports!=null&&previousEvidence.reports.Length>0,"Retain complete prior audit inventory");
                var actualReports=new List<string>();foreach(var row in previousEvidence.reports)actualReports.Add(row.path);
                // Run the existing complete native audit, including its measured
                // turn/closed-seam certification. Raw Build() is not the same
                // pipeline as the production candidate and is never repinned.
                foreach(var row in previousEvidence.reports)
                    if(File.Exists(row.path))
                    {
                        string retained=Path.Combine(output,"Previous-Evidence",actualReports.IndexOf(row.path)+"-"+Path.GetFileName(row.path));
                        Directory.CreateDirectory(Path.GetDirectoryName(retained));File.Copy(row.path,retained);actualReports.Add(retained);
                    }
                NeonExactRoadProfiles.PrepareAcceptedBake();NeonExactRoadWorld.AuditForce=true;
                NeonExactNavigationValidation.Validate();
                var preview=AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactPreviewPath);
                Need(preview!=null&&preview.sourceRevision==NeonExactNavigationBakeTool.CreateInputManifest().sourceRevision,"Actual current native navigation audit snapshot required");
                var network=NeonEuropeanRoadNetwork.RestoreExactBake(preview);
                report.newDigest=NeonExactNavigationBakeTool.GeometrySha256(network);
                report.allGraphPointBitsUnchanged=report.newDigest==report.oldDigest;
                report.actualCurrentNativeNavigationReviewed=true;
                report.roads=network.Roads.Count;report.lanes=network.Lanes.Count;report.movements=network.Movements.Count;
                string fresh=Path.Combine(output,"Fresh-Graph.json");File.WriteAllText(fresh,JsonUtility.ToJson(report,true));actualReports.Add(fresh);
                var exported=NeonExactNavigationBakeTool.ExportCandidateForWindows(network,actualReports.ToArray());
                var manifest=JsonUtility.FromJson<NeonExactRoadActivation.Manifest>(File.ReadAllText(activation));
                Need(manifest.buildPurpose=="candidate-test"&&manifest.qaPending,"No implicit promotion to validated navigation");
                manifest.sourceRevision=exported.sourceRevision;manifest.navigationInputsSha256=exported.navigationInputsSha256;
                File.WriteAllText(activation,JsonUtility.ToJson(manifest,true),new UTF8Encoding(false));AssetDatabase.ImportAsset(activation,ImportAssetOptions.ForceSynchronousImport);AssetDatabase.SaveAssets();
                NeonExactRoadWorld.AuditForce=previous;
                NeonExactNavigationBakeTool.ValidateForBuild();
                report.mapAfter=Hash(map);Need(report.mapAfter==report.mapBefore,"Map changed during graph export");
                report.sourceRevision=exported.sourceRevision;report.passed=true;exit=0;
                Debug.Log("CHAT1 NATIVE REVIEWED NAV RECAPTURE PASS digest="+report.newDigest+" lanes="+report.lanes+"; QA_PENDING retained");
            }
            catch(Exception e){report.error=e.ToString();Debug.LogException(e);}
            finally
            {
                NeonExactRoadWorld.AuditForce=previous;
                if(output!=null){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Report.json"),JsonUtility.ToJson(report,true));}
                if(Application.isBatchMode)EditorApplication.Exit(exit);
            }
        }
    }
}
#endif
