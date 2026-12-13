#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit native EditMode fixture, never a gameplay/FPS or whole-world proof.
// Actual published source prefabs and original tree meshes; temporary scenes
// only, no SaveAssets/SaveScene/importer/model/source changes.
public static class NeonNatureDiscoveryValidation
{
    const string PublishedBank="Assets/Resources/NeonMapBuildingVariants/Bank.asset";
    const string ExpectedPublishedBank="9b72a084b4f87399e54624ac66ead6abe758440c8cee7139c4b19369d3ff3766";
    [Serializable] sealed class Control {public string name;public bool passed;}
    [Serializable] sealed class Report
    {
        public string utc,scope="Native source/discovery fixture only; no Windows/FPS or full-world acceptance",error;
        public bool passed,sourceMeshesUnchanged,baselineSceneRestored;
        public int actualPublishedFamilies,actualOriginalTreeMeshParts,actualAssignedFamilies,actualAssignments;public long idleAllocatedBytes;
        public string publishedBankSha256;public bool publishedBankUnchanged;
        public List<string> templateIds=new List<string>();public List<string> assignedTemplateIds=new List<string>();
        public NeonNatureRendererDiscovery.Counters discovery;
        public List<Control> controls=new List<Control>();
    }
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static void Bits(List<int> values,Vector3 v){values.Add(BitConverter.SingleToInt32Bits(v.x));values.Add(BitConverter.SingleToInt32Bits(v.y));values.Add(BitConverter.SingleToInt32Bits(v.z));}
    static string MeshHash(Mesh mesh)
    {
        Require(mesh!=null&&mesh.isReadable,"Fixture needs actual readable published source geometry/normals");
        var values=new List<int>();foreach(var v in mesh.vertices)Bits(values,v);foreach(var v in mesh.normals)Bits(values,v);
        foreach(var t in mesh.tangents){values.Add(BitConverter.SingleToInt32Bits(t.x));values.Add(BitConverter.SingleToInt32Bits(t.y));values.Add(BitConverter.SingleToInt32Bits(t.z));values.Add(BitConverter.SingleToInt32Bits(t.w));}
        for(int sub=0;sub<mesh.subMeshCount;sub++)values.AddRange(mesh.GetIndices(sub));
        byte[] bytes=new byte[values.Count*4];Buffer.BlockCopy(values.ToArray(),0,bytes,0,bytes.Length);return Hash(bytes);
    }
    static string Relative(Transform node,Transform root)
    {string path="";for(var t=node;t!=root;t=t.parent){Require(t!=null,"Source escaped fixture owner");path=t.name+"/"+path;}return path;}
    static string Snapshot(Transform root,NeonNaturePresentation presenter)
    {
        var rows=new List<string>();
        foreach(var t in root.GetComponentsInChildren<Transform>(true))
        {
            var bits=new List<int>();for(int i=0;i<16;i++)bits.Add(BitConverter.SingleToInt32Bits(t.localToWorldMatrix[i]));
            rows.Add("pose|"+Relative(t,root)+string.Join(",",bits));
        }
        foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var filter=r.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;
            string meshId=mesh!=null?AssetDatabase.GetAssetPath(mesh)+"|"+mesh.GetEntityId()+"|"+MeshHash(mesh):"none";
            var mats=new List<string>();foreach(var material in r.sharedMaterials)mats.Add(material!=null?material.GetEntityId()+"|"+material.name+"|"+(material.shader!=null?material.shader.GetEntityId().ToString():"null"):"null");
            rows.Add("renderer|"+Relative(r.transform,root)+"|"+r.enabled+"|"+meshId+"|"+string.Join(";",mats));
        }
        foreach(var c in root.GetComponentsInChildren<Collider>(true))rows.Add("collider|"+Relative(c.transform,root)+"|"+c.GetType().Name+"|"+c.enabled);
        foreach(var lod in root.GetComponentsInChildren<LODGroup>(true))rows.Add("lod|"+Relative(lod.transform,root)+"|"+lod.enabled);
        rows.Add("groups|"+presenter.EditorDiscoveryGroups(root));rows.Sort(StringComparer.Ordinal);return Hash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",rows)));
    }
    static void Reference(NeonNaturePresentation owner,Transform root)
    {NeonNaturePresentation.EditorDiscoveryActive=owner;foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))owner.EditorVisitFrozenDiscoveryReference(r);}
    static void Drain(NeonNaturePresentation owner,GameObject root)
    {
        NeonNaturePresentation.EditorDiscoveryActive=owner;var witnesses=root.GetComponentsInChildren<MeshRenderer>(true);
        for(int i=0;i<20000;i++){owner.EditorTickDiscovery();bool all=true;foreach(var witness in witnesses)if(witness.gameObject.activeInHierarchy&&!owner.EditorDiscoverySaw(witness)){all=false;break;}if(all)return;}
        throw new InvalidOperationException("Bounded discovery did not reach actual late source renderer");
    }
    static MeshRenderer First(GameObject root)=>root.GetComponentInChildren<MeshRenderer>(true);
    static void AddControl(Report report,string name,bool passed){report.controls.Add(new Control{name=name,passed=passed});Require(passed,name);}
    public static void Run()
    {
        Require(!Application.isPlaying,"Read-only EditMode fixture only");var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-nature-discovery-proof-output");Require(at>=0&&at+1<args.Length,"Explicit fresh proof output required");
        string output=Path.GetFullPath(args[at+1]);string root=Directory.GetParent(Application.dataPath).FullName;Require(output.StartsWith(Path.Combine(root,"Projektmaterial")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&!File.Exists(output),"Fresh MAIN project-material proof file required");
        var report=new Report{utc=DateTime.UtcNow.ToString("o")};var savedScene=SceneManager.GetActiveScene();var savedActive=NeonNaturePresentation.EditorDiscoveryActive;
        Scene beforeScene=default,afterScene=default;GameObject corpus=null;NeonNaturePresentation before=null,after=null;var sourceHashes=new Dictionary<Mesh,string>();
        try
        {
            // Preview scenes also work when batch mode starts in an untitled,
            // unsaved scene. Never save or replace that existing scene setup.
            beforeScene=EditorSceneManager.NewPreviewScene();afterScene=EditorSceneManager.NewPreviewScene();
            report.publishedBankSha256=Hash(File.ReadAllBytes(PublishedBank));Require(report.publishedBankSha256==ExpectedPublishedBank,"Exact reviewed current published bank required; no old8-family result inheritance");
            var bank=Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath);
            Require(bank!=null&&bank.Format==NeonMapBuildingVariantsBank.CurrentFormat&&bank.GeometryReviewed&&bank.Templates!=null&&bank.Templates.Length>=2&&bank.Assignments!=null&&bank.Assignments.Length>0,"Actual reviewed current published bank/corpus required");
            var ids=new HashSet<string>(StringComparer.Ordinal);foreach(var template in bank.Templates){Require(template!=null&&!string.IsNullOrEmpty(template.Id)&&template.Prefab!=null&&ids.Add(template.Id),"Every published source template must be unique and instantiated");report.templateIds.Add(template.Id);}
            var assigned=new HashSet<string>(StringComparer.Ordinal);foreach(var assignment in bank.Assignments){Require(assignment!=null&&ids.Contains(assignment.TemplateId),"Actual assignment refers to an unavailable published source");assigned.Add(assignment.TemplateId);}
            report.assignedTemplateIds.AddRange(assigned);report.assignedTemplateIds.Sort(StringComparer.Ordinal);report.actualAssignedFamilies=assigned.Count;report.actualAssignments=bank.Assignments.Length;
            corpus=new GameObject("Actual source corpus");SceneManager.MoveGameObjectToScene(corpus,beforeScene);
            foreach(var template in bank.Templates){Require(template.Prefab!=null,"Actual published prefab missing");var clone=UnityEngine.Object.Instantiate(template.Prefab,corpus.transform,false);clone.name=template.Id;report.actualPublishedFamilies++;}
            var tree=new GameObject("City50 spreading lime native-source-fixture");tree.transform.SetParent(corpus.transform,false);tree.transform.localPosition=new Vector3(-1000,0,1700);
            foreach(string name in new[]{"Bark","Branches","Leaves"})
            {
                var mesh=Resources.Load<Mesh>("NeonNature/"+name+"0");var material=Resources.Load<Material>("NeonNature/"+name);Require(mesh!=null&&material!=null,"Actual original tree source missing");
                var part=new GameObject(name);part.transform.SetParent(tree.transform,false);part.AddComponent<MeshFilter>().sharedMesh=mesh;part.AddComponent<MeshRenderer>().sharedMaterial=material;report.actualOriginalTreeMeshParts++;
            }
            foreach(var f in corpus.GetComponentsInChildren<MeshFilter>(true))if(f.sharedMesh!=null&&!sourceHashes.ContainsKey(f.sharedMesh))sourceHashes.Add(f.sharedMesh,MeshHash(f.sharedMesh));
            var baseline=UnityEngine.Object.Instantiate(corpus);baseline.name="Initial";SceneManager.MoveGameObjectToScene(baseline,beforeScene);
            var candidate=UnityEngine.Object.Instantiate(corpus);candidate.name="Initial";SceneManager.MoveGameObjectToScene(candidate,afterScene);
            var a=new GameObject("Frozen reference policy");SceneManager.MoveGameObjectToScene(a,beforeScene);before=a.AddComponent<NeonNaturePresentation>();before.EditorPrepareDiscoveryAudit();
            var b=new GameObject("Bounded discovery candidate");SceneManager.MoveGameObjectToScene(b,afterScene);after=b.AddComponent<NeonNaturePresentation>();after.EditorPrepareDiscoveryAudit();after.EditorObserveDiscoveryScene(afterScene);
            Reference(before,baseline.transform);after.EditorQueueDiscoveryRoot(candidate.transform);Drain(after,candidate);
            for(int i=0;i<500;i++)after.EditorTickDiscovery();
            AddControl(report,"Initial actual source IDs/vertices/normals/material references/poses/LOD/collider/group matrices equivalent",Snapshot(baseline.transform,before)==Snapshot(candidate.transform,after));
            var lateBefore=UnityEngine.Object.Instantiate(bank.Templates[0].Prefab);lateBefore.name="Late outside chunk";SceneManager.MoveGameObjectToScene(lateBefore,beforeScene);
            var lateAfter=UnityEngine.Object.Instantiate(bank.Templates[0].Prefab);lateAfter.name="Late outside chunk";SceneManager.MoveGameObjectToScene(lateAfter,afterScene);
            // No Enqueue here: this explicitly exercises late nonchunk root reconciliation.
            Reference(before,lateBefore.transform);Drain(after,lateAfter);
            AddControl(report,"Late POI/villa-style root without publication event is reconciled",Snapshot(lateBefore.transform,before)==Snapshot(lateAfter.transform,after));
            var publishedBefore=UnityEngine.Object.Instantiate(bank.Templates[1].Prefab);publishedBefore.name="Published root";SceneManager.MoveGameObjectToScene(publishedBefore,beforeScene);
            var publishedAfter=UnityEngine.Object.Instantiate(bank.Templates[1].Prefab);publishedAfter.name="Published root";SceneManager.MoveGameObjectToScene(publishedAfter,afterScene);
            Reference(before,publishedBefore.transform);after.EditorQueueDiscoveryRoot(publishedAfter.transform);Drain(after,publishedAfter);
            AddControl(report,"Newly published actual chunk subtree equivalent",Snapshot(publishedBefore.transform,before)==Snapshot(publishedAfter.transform,after));
            UnityEngine.Object.DestroyImmediate(publishedBefore);UnityEngine.Object.DestroyImmediate(publishedAfter);
            var reloadBefore=UnityEngine.Object.Instantiate(bank.Templates[1].Prefab);reloadBefore.name="Published root";SceneManager.MoveGameObjectToScene(reloadBefore,beforeScene);
            var reloadAfter=UnityEngine.Object.Instantiate(bank.Templates[1].Prefab);reloadAfter.name="Published root";SceneManager.MoveGameObjectToScene(reloadAfter,afterScene);
            Reference(before,reloadBefore.transform);after.EditorQueueDiscoveryRoot(reloadAfter.transform);Drain(after,reloadAfter);
            AddControl(report,"Unload/reload discovers new source objects without stale-instance substitution",Snapshot(reloadBefore.transform,before)==Snapshot(reloadAfter.transform,after));
            var witness=First(lateAfter).transform;var originalScale=witness.localScale;witness.localScale=originalScale*1.01f;
            AddControl(report,"Negative pose mutation changes actual source snapshot",Snapshot(lateBefore.transform,before)!=Snapshot(lateAfter.transform,after));witness.localScale=originalScale;
            for(int i=0;i<1000;i++)after.EditorTickDiscovery();long allocationBefore=after.EditorDiscoveryCounters.allocatedBytesIdle,newBefore=after.EditorDiscoveryCounters.newRendererVisits;
            for(int i=0;i<1000;i++)after.EditorTickDiscovery();report.idleAllocatedBytes=after.EditorDiscoveryCounters.allocatedBytesIdle-allocationBefore;
            AddControl(report,"Warm idle bounded reconciliation allocates zero managed bytes",report.idleAllocatedBytes==0&&after.EditorDiscoveryCounters.newRendererVisits==newBefore);
            report.sourceMeshesUnchanged=true;foreach(var source in sourceHashes)report.sourceMeshesUnchanged&=MeshHash(source.Key)==source.Value;
            AddControl(report,"All actual original source vertices/normals/tangents/indices unchanged",report.sourceMeshesUnchanged);
            report.discovery=after.EditorDiscoveryCounters;report.passed=true;
        }
        catch(Exception error){report.error=error.ToString();report.passed=false;}
        finally
        {
            if(afterScene.IsValid())EditorSceneManager.ClosePreviewScene(afterScene);if(beforeScene.IsValid())EditorSceneManager.ClosePreviewScene(beforeScene);
            NeonNaturePresentation.EditorDiscoveryActive=savedActive;if(savedScene.IsValid()&&savedScene.isLoaded)SceneManager.SetActiveScene(savedScene);
            report.baselineSceneRestored=SceneManager.GetActiveScene()==savedScene;report.passed&=report.baselineSceneRestored;
            report.publishedBankUnchanged=File.Exists(PublishedBank)&&Hash(File.ReadAllBytes(PublishedBank))==report.publishedBankSha256;report.passed&=report.publishedBankUnchanged;
            Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
        }
        Debug.Log("NATURE DISCOVERY EQUIVALENCE "+(report.passed?"PASS":"FAIL")+" -> "+output);EditorApplication.Exit(report.passed?0:1);
    }
}
#endif
