#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Read-only measurement of an explicitly OLD, UNAPPROVED geometry container.
// This is never a current-producer recertification or a publication shortcut.
// The final new generation still needs every ordinary/physical native guard.
public static class NeonC2AccessProposalPreflight
{
    const string Candidate="Assets/Art/NeonMapBuildingVariants/RealisticFormat2/Generations/f5b888f62aeacb1cd5fb/Generated/Candidate.asset";
    const string ExpectedGeometry="1da3ddb409c91e8478d6d33bed065d0b7cdb8a8406395438663f292e6974a560";
    const string Plan="Tools/CityCompletion20261114/NextUpgrade/ModernArchitecture/ExpandedPhysical/C2AuthoredPavingProposal01/Physical-Reservations-Authored.UNAPPROVED.json";
    const string ExpectedPlan="f3e8e31f115bfb9a4f71308f3f0e2bfe09db346b822bb4e436bfd690653077ca";
    const string Output="Projektmaterial/Strassenausbau/CityCompletion20261115/AccessAuthoredPreflight01/Actual-Access.json";
    [Serializable] sealed class Pin {public string path,before,after;}
    [Serializable] sealed class Row {public string id,error;public bool passed;public NeonMapParcelFrontageBuilder.AccessProof proof;}
    [Serializable] sealed class Report
    {
        public string utc,finishedUtc,error,oldCandidateGeometry,oldCandidateProducer,currentProducer,planSha256;
        public string scope="Actual current native owner/neighbor pedestrian-band mesh/collider SAT against an explicitly old unpublished immutable geometry container. Runtime geometry producers are unchanged, proven by reconstruction of the original producer closure. No current bank, terrain-support, road-network, Windows, door/interior or publication acceptance.";
        public bool completed,allTestedAccessFeaturesClear,protectedInputsUnchanged,originalProducerReconstructed;
        public bool candidateCurrentProducerAccepted=false,bankWrites=false,pavingPublished=false,WindowsPassed=false,FPSMeasured=false,ordinaryInteriorsProven=false;
        public int tested,failed;public List<Row> rows=new List<Row>();public List<Pin> pins=new List<Pin>();
    }
    static string Hash(string p){using(var s=SHA256.Create())using(var f=File.OpenRead(p))return BitConverter.ToString(s.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
    static string TextHash(string v){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(v))).Replace("-","").ToLowerInvariant();}
    static void Need(bool v,string m){if(!v)throw new InvalidOperationException(m);}
    static Dictionary<string,string> AllowedBefore()
    {
        const string staged="Tools/CityCompletion20261115/AccessPedestrianBand01/Staged/";
        return new Dictionary<string,string>(StringComparer.Ordinal){
            {"Assets/Editor/OpenWorld/NeonMapParcelAccessGeometry.cs",staged+"NeonMapParcelAccessGeometry.cs.before.txt"},
            {"Assets/Editor/OpenWorld/NeonMapParcelFrontageBuilder.cs",staged+"NeonMapParcelFrontageBuilder.cs.before.txt"},
            {"Assets/Editor/OpenWorld/NeonMapPhysicalAccessRebind.cs",staged+"NeonMapPhysicalAccessRebind.cs.before.txt"},
            {"Assets/Editor/OpenWorld/NeonNativeLawnFarFadeValidation.cs","Tools/CityCompletion20261114/NextUpgrade/Root/BackupC1BeforeModernC2/Files/Assets/Editor/OpenWorld/NeonNativeLawnFarFadeValidation.cs"}};
    }
    static string Producer(Report r,bool reconstruct)
    {
        var paths=new SortedSet<string>(StringComparer.Ordinal){"Packages/manifest.json","Packages/packages-lock.json","ProjectSettings/GraphicsSettings.asset","ProjectSettings/QualitySettings.asset"};
        foreach(string d in new[]{"Assets/Scripts/OpenWorld","Assets/Editor/OpenWorld"})foreach(string p in Directory.GetFiles(d,"*.cs",SearchOption.TopDirectoryOnly))paths.Add(p.Replace('\\','/'));
        var allowed=AllowedBefore();var text=new StringBuilder();foreach(string p in paths){string read=reconstruct&&allowed.TryGetValue(p,out var old)?old:p;Need(File.Exists(read),"Missing explicit source closure: "+read);text.Append(p).Append('|').Append(Hash(read)).Append('|');if(!reconstruct)r.pins.Add(new Pin{path=p,before=Hash(p)});}return TextHash(text.ToString());
    }
    static void PinFile(Report r,string path){if(r.pins.Exists(v=>v.path==path))return;r.pins.Add(new Pin{path=path,before=Hash(path)});}
    static bool Same(Vector3 a,Vector3 b)=>BitConverter.SingleToInt32Bits(a.x)==BitConverter.SingleToInt32Bits(b.x)&&BitConverter.SingleToInt32Bits(a.y)==BitConverter.SingleToInt32Bits(b.y)&&BitConverter.SingleToInt32Bits(a.z)==BitConverter.SingleToInt32Bits(b.z);
    static void PinDependencies(Report r,string path){foreach(string p in AssetDatabase.GetDependencies(path,true)){if(File.Exists(p))PinFile(r,p);if(File.Exists(p+".meta"))PinFile(r,p+".meta");}if(File.Exists(path+".meta"))PinFile(r,path+".meta");}
    public static void Run()
    {
        Need(Application.isBatchMode&&!Application.isPlaying,"Owned non-PlayMode native batch only");NeonMapEditorProjectGuard.Require();Need(!File.Exists(Output),"Fresh evidence required");
        var r=new Report{utc=DateTime.UtcNow.ToString("o")};bool force=NeonExactRoadWorld.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();
            NeonMapExternalAssetBuilder.ValidateBank();var external=NeonMapExternalBuildingBank.Load();Need(external!=null,"Original external palette missing");foreach(var e in external.Entries){var colliders=e.Prefab.GetComponentsInChildren<Collider>(true);Need(colliders.Length==1&&colliders[0] is BoxCollider,"Actual original source solid kind/count changed");var box=(BoxCollider)colliders[0];Need(box.enabled&&!box.isTrigger&&box.transform==e.Prefab.transform&&Same(box.size,e.Size)&&Same(box.center,e.BoundsCenter),"Actual original source solid differs from original physical data");foreach(var renderer in e.Prefab.GetComponentsInChildren<Renderer>(true)){var tr=renderer.transform;var q=tr.localRotation;Need(tr.parent==e.Prefab.transform&&Same(tr.localPosition,Vector3.zero)&&Same(tr.localScale,Vector3.one)&&q.x==0&&q.y==0&&q.z==0&&q.w==1,"Original LOD hierarchy/transform changed");}PinDependencies(r,AssetDatabase.GetAssetPath(e.Prefab));}PinFile(r,"Assets/Resources/NeonMapExternal/Buildings.asset");PinFile(r,"Assets/Editor/CityCompletion20261115/NeonC2AccessProposalPreflight.cs");
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Candidate);Need(bank!=null&&!bank.GeometryReviewed&&!bank.PhysicalEnvelopesReviewed&&bank.GeometrySha256==ExpectedGeometry,"Explicit old unpublished candidate required");
            var hashMethod=typeof(NeonMapBuildingVariantsBake).GetMethod("BankHash",BindingFlags.Static|BindingFlags.NonPublic);Need(hashMethod!=null&&(string)hashMethod.Invoke(null,new object[]{bank})==bank.GeometrySha256,"Old immutable complete-data digest changed");
            r.oldCandidateGeometry=bank.GeometrySha256;r.oldCandidateProducer=bank.SourceProducerSha256;r.currentProducer=Producer(r,false);
            Need(Producer(r,true)==bank.SourceProducerSha256,"Original producer cannot be reconstructed from EXACTLY the three Editor access changes and separately bound Lawn QA literal; no Runtime geometry change is permitted");r.originalProducerReconstructed=true;
            foreach(var p in AllowedBefore())PinFile(r,p.Value);
            PinFile(r,Candidate);PinFile(r,"Assets/Resources/NeonMapBuildingVariants/Bank.asset");PinFile(r,"Assets/Resources/NeonMap/UrbanLayout.json");PinFile(r,"Assets/Resources/NeonMap/MasterPlan.txt");PinFile(r,Plan);
            foreach(var input in bank.InputProofs){string p=Path.Combine(bank.GenerationPath,input.RelativePath);Need(Hash(p)==input.Sha256,"Old immutable source/proof changed: "+p);PinFile(r,p);}
            var lodHash=typeof(NeonMapBuildingVariantsBake).GetMethod("LodHash",BindingFlags.Static|BindingFlags.NonPublic);Need(lodHash!=null,"Original pure native LOD fingerprint routine missing");
            foreach(var t in bank.Templates)
            {
                string p=AssetDatabase.GetAssetPath(t.Prefab),model=bank.GenerationPath+"/Models/"+t.Id+".glb";Need(Hash(p)==t.PrefabContentSha256&&Hash(model)==t.SourceSha256,"Actual persistent source prefab/model changed");PinFile(r,p);PinFile(r,model);PinDependencies(r,p);PinDependencies(r,model);
                var solids=t.Prefab.GetComponentsInChildren<Collider>(true);Need(solids.Length==1&&solids[0] is BoxCollider,"Actual source solid kind/count changed");var box=(BoxCollider)solids[0];Need(box.enabled&&!box.isTrigger&&box.transform==t.Prefab.transform&&Same(box.center,t.BoundsCenter)&&Same(box.size,t.Size),"Actual source solid bounds/transform changed");
                var group=t.Prefab.GetComponent<LODGroup>();Need(group!=null,"Actual source LODGroup missing");var lods=group.GetLODs();Need(lods.Length==3,"Actual three source LODs required");var renderers=new HashSet<Renderer>();bool first=true;Vector3 lo=default,hi=default;
                for(int i=0;i<3;i++){Need((string)lodHash.Invoke(null,new object[]{t.Prefab.transform,lods[i].renderers})==t.LodMeshHashes[i],"Actual imported vertices/UV/PBR/transforms differ from original native fingerprint");foreach(var renderer in lods[i].renderers){Need(renderer!=null&&renderers.Add(renderer)&&renderer.transform.IsChildOf(t.Prefab.transform),"Actual unique LOD renderer ownership changed");var filter=renderer.GetComponent<MeshFilter>();Need(filter!=null&&filter.sharedMesh!=null,"Actual source mesh missing");var matrix=t.Prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;foreach(var vertex in filter.sharedMesh.vertices){var v=matrix.MultiplyPoint3x4(vertex);if(first){lo=hi=v;first=false;}else{lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);}}}}
                Need(!first&&renderers.Count==t.Prefab.GetComponentsInChildren<Renderer>(true).Length&&Same(hi-lo,t.Size)&&Same((lo+hi)*.5f,t.BoundsCenter),"Actual all-LOD bounds differ from old physical container");
            }
            r.planSha256=Hash(Plan);Need(r.planSha256==ExpectedPlan,"Exact authored UNAPPROVED proposal changed");var inputPlan=JsonUtility.FromJson<NeonMapBuildingPhysicalEnvelopeBake.ReservationInput>(File.ReadAllText(Plan));Need(inputPlan!=null&&inputPlan.features!=null&&inputPlan.features.Length==3883&&inputPlan.mapSha256==bank.MapSha256&&inputPlan.buildingSha256==bank.BuildingSha256,"Explicit original-identity exterior proposal missing");Need(Hash(inputPlan.originalPlanPath)==inputPlan.originalPlanSha256&&inputPlan.originalPlanSha256==bank.PhysicalOriginalAccessPlanSha256,"Original feature identity source changed");PinFile(r,inputPlan.originalPlanPath);
            using(NeonMapBuildingVariants.UseAuditCandidate(bank))
            {
                var ids=new HashSet<string>(StringComparer.Ordinal);foreach(var f in inputPlan.features)
                {
                    Need(ids.Add(f.id),"Duplicate declared feature");if(f.kind!="doorstep-apron"&&f.kind!="entry-approach"&&f.kind!="loading-court")continue;
                    var row=new Row{id=f.id};r.rows.Add(row);row.error=NeonMapParcelFrontageBuilder.AccessFootprintClear(NeonMapUrbanLayout.Shared,f,.18f,out row.proof);row.passed=row.error==null;r.tested++;if(!row.passed)r.failed++;
                }
            }
            Need(r.tested==2642,"Complete declared owner-feature inventory required");r.completed=true;r.allTestedAccessFeaturesClear=r.failed==0;
        }
        catch(Exception e){r.error=e.ToString();Debug.LogException(e);}
        finally
        {
            NeonExactRoadWorld.AuditForce=force;r.protectedInputsUnchanged=true;foreach(var p in r.pins){p.after=Hash(p.path);if(p.before!=p.after)r.protectedInputsUnchanged=false;}
            r.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(Output));File.WriteAllText(Output,JsonUtility.ToJson(r,true),new UTF8Encoding(false));
        }
        EditorApplication.Exit(r.completed&&r.protectedInputsUnchanged&&r.allTestedAccessFeaturesClear?0:1);
    }
}
#endif
