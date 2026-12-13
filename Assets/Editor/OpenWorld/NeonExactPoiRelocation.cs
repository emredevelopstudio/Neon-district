#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicitly invoked only. No automatic editor hook and no prefab unpacking.
public static class NeonExactPoiRelocation
{
    const string ScenePath="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const string Output="Projektmaterial/Strassenausbau/ExakteKarte/Konflikte/POI";
    static readonly HashSet<string> HomeSceneNames=new HashSet<string>(StringComparer.Ordinal){
        "Garage floor","Garage driveway","Workshop back wall","Workshop north wall","Workshop south wall","Garage roof",
        "Garage front beam","Garage corner","Front sign panel","Front sign accent","Workshop sign","Cabinet","Cabinet door","Cabinet handle",
        "Lift post","Lift pad","Tool cabinet","Tool drawer","Tyre stack","Bay floor line","Ceiling strip","Garage fill light"
    };
    [Serializable] sealed class Move {public string name,globalObjectId,parentId;public Vector3 before,after;public Quaternion rotation;public Vector3 scale;}
    [Serializable] sealed class Manifest
    {
        public int revision=NeonExactPoiLayout.Revision;
        public string utc,sourceSceneSha256,sourceMapSha256,sourceParserSha256,referencesBeforeSha256,referencesAfterSha256,savedSceneSha256;
        public bool sceneSaved,prefabsUnpacked=false,objectIdsChanged=false,roadsMoved=false,alreadyApplied;
        public Vector3 homeOffset=NeonExactPoiLayout.ProposedHomeOffset,workshopOffset=NeonExactPoiLayout.ProposedWorkshopOffset;
        public Vector3 fontanellesOffset=NeonExactPoiLayout.ProposedFontanellesOffset,meditationOffset=NeonExactPoiLayout.ProposedMeditationOffset;
        public Rect fontanellesReservation=NeonExactPoiLayout.FontanellesReservation,meditationReservation=NeonExactPoiLayout.MeditationReservation;
        public Rect homeReservation=NeonExactPoiLayout.HomeReservation,workshopReservation=NeonExactPoiLayout.WorkshopReservation;
        public Vector3 homeRoadAnchor,workshopRoadAnchor,fontanellesRoadAnchor,meditationRoadAnchor;
        public List<Move> moves=new List<Move>();
        public string legacyPublicRoadReconciliation="RootReconciliationPending: retain source-map roads unchanged; retire legacycity:bypass:west x=-100,z=0..100 coherently in 3D/map/GPS/AI before acceptance";
        public string scope="Only existing direct-child home geometry is translated in the saved scene. Connected villa/interior, garage door, tuning workshop, Fontanelles and Meditation use gated source-coordinate hooks at runtime. Their original prefab assets, IDs, local room plans, references and native public road XZ remain unchanged.";
    }
    [Serializable] sealed class MeshRecord{public string name,owner;public bool active;public Vector3[] worldVertices;public int[] triangles;}
    [Serializable] sealed class CollisionRecord
    {
        public string name,owner,type;public bool enabled,active,trigger;public Bounds bounds;
        public Vector3[] worldBoxCorners,worldVertices;public int[] triangles;
    }
    [Serializable] sealed class RuntimeReport
    {
        public string utc,mapSha256;public bool actualRuntimeMeshes=true,physicalDrivingCertified=false;
        public Vector3 interiorOrigin,homeEntrance,workshopBay,workshopShowroom,workshopDyno,workshopPaint,homeRoadAnchor,workshopRoadAnchor;
        public int layoutRevision=NeonExactPoiLayout.Revision,propertyGroups=4;
        public string fontanellesPropertyId=NeonFontanellesHouse.PropertyId,meditationPropertyId=NeonMeditationVilla.PropertyId,fontanellesPrefabSha256,meditationPrefabSha256;
        public Vector3 fontanellesOrigin,meditationOrigin,fontanellesRoadAnchor,meditationRoadAnchor;
        public Vector3[] fontanellesParking,meditationParking;
        public List<MeshRecord> meshes=new List<MeshRecord>();public List<CollisionRecord> colliders=new List<CollisionRecord>();
    }
    public static void ExportPlan()
    {
        RequireProject();Scene preview=default(Scene);
        try{preview=EditorSceneManager.OpenPreviewScene(ScenePath);Write("Scene-Versetzungsplan.json",CreateManifest(preview));}
        finally{if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);}
        Debug.Log("EXACT POI PLAN EXPORTED; no scene saved");
    }
    public static void ApplyWithoutSaving()
    {
        RequireProject();if(Application.isPlaying)throw new InvalidOperationException("Edit Mode required");
        if(!NeonExactPoiLayout.Enabled)throw new InvalidOperationException("Scene remains unchanged until exact-road acceptance or explicit POI AuditForce");
        Scene scene=SceneManager.GetActiveScene();
        if(scene.path!=ScenePath)
        {
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Unsaved scene must not be replaced");
            scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        }
        var report=CreateManifest(scene);Write("Scene-Vor-Versetzung.json",report);
        if(!report.alreadyApplied)
        {
            var targets=Selected(scene);
            if(targets.Count!=report.moves.Count)throw new InvalidOperationException("Scene target count changed");
            for(int i=0;i<targets.Count;i++)
            {
                if(GlobalObjectId.GetGlobalObjectIdSlow(targets[i]).ToString()!=report.moves[i].globalObjectId)
                    throw new InvalidOperationException("Object identity changed before relocation");
                Undo.RecordObject(targets[i],"Exact map: relocate retained home object");
                targets[i].position=report.moves[i].after;
                if(PrefabUtility.IsPartOfPrefabInstance(targets[i]))PrefabUtility.RecordPrefabInstancePropertyModifications(targets[i]);
            }
            EditorSceneManager.MarkSceneDirty(scene);Physics.SyncTransforms();
        }
        report.referencesAfterSha256=ReferenceSignature(scene);
        if(report.referencesAfterSha256!=report.referencesBeforeSha256)throw new InvalidOperationException("Serialized object reference graph changed");
        Write("Scene-Nach-Versetzung-Ungespeichert.json",report);
        Debug.Log("EXACT POI SCENE TRANSLATED WITHOUT SAVING count="+report.moves.Count+" unchangedReferenceGraph="+report.referencesAfterSha256);
    }
    // Saving is intentionally a separate explicit root action after the plan
    // and before/after manifest have been inspected.
    public static void ApplyAndSave()
    {
        ApplyWithoutSaving();Scene scene=SceneManager.GetActiveScene();
        if(scene.path!=ScenePath||!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("POI scene save failed");
        string path=Path.Combine(ProjectRoot,Output,"Scene-Nach-Versetzung-Ungespeichert.json");
        var report=JsonUtility.FromJson<Manifest>(File.ReadAllText(path));report.sceneSaved=true;report.savedSceneSha256=Hash(Path.Combine(ProjectRoot,ScenePath));
        Write("Scene-Nach-Versetzung-Gespeichert.json",report);Debug.Log("EXACT POI SCENE SAVED sha256="+report.savedSceneSha256);
    }
    static Manifest CreateManifest(Scene scene)
    {
        var targets=Selected(scene);BoxCollider floor=null;
        foreach(var t in targets)if(t.name=="Garage floor"){if(floor!=null)throw new InvalidOperationException("Ambiguous garage floor");floor=t.GetComponent<BoxCollider>();}
        if(floor==null)throw new InvalidOperationException("Original garage floor missing");
        Vector3 oldCenter=new Vector3(-17.75f,-.015f,2),actual=floor.transform.TransformPoint(floor.center);
        bool original=Vector3.Distance(actual,oldCenter)<.025f;
        bool applied=Vector3.Distance(actual,oldCenter+NeonExactPoiLayout.ProposedHomeOffset)<.025f;
        if(!original&&!applied)throw new InvalidOperationException("Garage floor is neither frozen source nor approved target: "+actual);
        var m=new Manifest{utc=DateTime.UtcNow.ToString("o"),sourceSceneSha256=Hash(Path.Combine(ProjectRoot,ScenePath)),
            sourceMapSha256=Hash(Path.Combine(Application.dataPath,"Resources/NeonMap/MasterPlan.txt")),sourceParserSha256=Hash(Path.Combine(Application.dataPath,"Scripts/OpenWorld/NeonMasterPlan.cs")),
            referencesBeforeSha256=ReferenceSignature(scene),alreadyApplied=applied,homeRoadAnchor=NeonExactPoiLayout.HomeRoadAnchor,workshopRoadAnchor=NeonExactPoiLayout.WorkshopRoadAnchor,
            fontanellesRoadAnchor=NeonExactPoiLayout.FontanellesRoadAnchor,meditationRoadAnchor=NeonExactPoiLayout.MeditationRoadAnchor};
        foreach(var t in targets)m.moves.Add(new Move{name=t.name,globalObjectId=GlobalObjectId.GetGlobalObjectIdSlow(t).ToString(),parentId=t.parent!=null?GlobalObjectId.GetGlobalObjectIdSlow(t.parent).ToString():"",
            before=t.position,after=applied?t.position:t.position+NeonExactPoiLayout.ProposedHomeOffset,rotation=t.rotation,scale=t.localScale});
        return m;
    }
    static List<Transform> Selected(Scene scene)
    {
        var selected=new List<Transform>();Transform environment=null;
        foreach(var root in scene.GetRootGameObjects())if(root.name=="Neon District Environment")environment=root.transform;
        if(environment==null)throw new InvalidOperationException("Original environment root missing");
        foreach(Transform child in environment)if(HomeSceneNames.Contains(child.name))selected.Add(child);
        if(selected.Count<10)throw new InvalidOperationException("Incomplete original home group");return selected;
    }
    static string ReferenceSignature(Scene scene)
    {
        var rows=new List<string>();
        foreach(var root in scene.GetRootGameObjects())foreach(var c in root.GetComponentsInChildren<Component>(true))
        {
            if(c==null)continue;var so=new SerializedObject(c);var it=so.GetIterator();string id=GlobalObjectId.GetGlobalObjectIdSlow(c).ToString();
            while(it.Next(true))if(it.propertyType==SerializedPropertyType.ObjectReference)
                rows.Add(id+"|"+it.propertyPath+"="+(it.objectReferenceValue!=null?GlobalObjectId.GetGlobalObjectIdSlow(it.objectReferenceValue).ToString():"null"));
        }
        rows.Sort(StringComparer.Ordinal);using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",rows))));
    }
    public static void CaptureRuntimeGeometry()
    {
        RequireProject();if(!Application.isPlaying)throw new InvalidOperationException("Capture actual constructed POIs in Play Mode after all builders finish");
        var home=UnityEngine.Object.FindFirstObjectByType<VillaInteriorEnvironment>();var exterior=UnityEngine.Object.FindFirstObjectByType<NeonVillaExterior>();
        var workshop=UnityEngine.Object.FindFirstObjectByType<NeonTuningWorkshop>();var door=UnityEngine.Object.FindFirstObjectByType<NeonExteriorGarageDoor>();
        var fontanelles=UnityEngine.Object.FindFirstObjectByType<NeonFontanellesHouse>();var meditation=UnityEngine.Object.FindFirstObjectByType<NeonMeditationVilla>();
        var stations=workshop!=null?workshop.GetComponent<NeonWorkshopStations>():null;
        if(home==null||exterior==null||workshop==null||door==null||stations==null||!stations.StationsReady||fontanelles==null||meditation==null||fontanelles.GarageFloor==null||meditation.GarageFloor==null)throw new InvalidOperationException("Four-group POI construction incomplete");
        var r=new RuntimeReport{utc=DateTime.UtcNow.ToString("o"),mapSha256=Hash(Path.Combine(Application.dataPath,"Resources/NeonMap/MasterPlan.txt")),
            interiorOrigin=home.transform.position,homeEntrance=NeonVillaExterior.EntranceCenter,workshopBay=NeonTuningWorkshop.BayCenter,
            workshopShowroom=NeonWorkshopStations.ShowroomCenter,workshopDyno=NeonWorkshopStations.DynoCenter,workshopPaint=NeonWorkshopStations.PaintCenter,
            homeRoadAnchor=NeonExactPoiLayout.HomeRoadAnchor,workshopRoadAnchor=NeonExactPoiLayout.WorkshopRoadAnchor,
            fontanellesOrigin=fontanelles.transform.position,meditationOrigin=meditation.transform.position,
            fontanellesRoadAnchor=NeonExactPoiLayout.FontanellesRoadAnchor,meditationRoadAnchor=NeonExactPoiLayout.MeditationRoadAnchor,
            fontanellesParking=fontanelles.ParkingPlaces,meditationParking=meditation.ParkingPlaces,
            fontanellesPrefabSha256=Hash(Path.Combine(Application.dataPath,"Resources/FontanellesHouse/House.prefab")),
            meditationPrefabSha256=Hash(Path.Combine(Application.dataPath,"Resources/MeditationVillaV2/MeditationVilla.prefab"))};
        if(Vector3.Distance(r.interiorOrigin,NeonExactPoiLayout.Home(new Vector3(-26,0,2)))>.001f)throw new InvalidOperationException("Connected interior origin differs");
        if(Vector3.Distance(r.fontanellesOrigin,NeonFontanellesHouse.Origin)>.001f||Vector3.Distance(r.meditationOrigin,NeonMeditationVilla.Origin)>.001f)throw new InvalidOperationException("Additional property root differs from approved target");
        var roots=new List<Transform>{home.transform,exterior.transform,workshop.transform,door.transform,fontanelles.transform,meditation.transform};
        foreach(string name in new[]{"Garage floor","Garage driveway","Villa serviced garden court","Workshop side court - visual only"}){var go=GameObject.Find(name);if(go!=null)roots.Add(go.transform);}
        var seenMeshes=new HashSet<MeshFilter>();var seenColliders=new HashSet<Collider>();
        foreach(var owner in roots)
        {
            foreach(var f in owner.GetComponentsInChildren<MeshFilter>(true))
            {
                if(f.sharedMesh==null||!seenMeshes.Add(f))continue;
                NeonExactPoiPlayModeAudit.ReadWorldMesh(f.sharedMesh,f.transform,out var v,out var triangles);
                r.meshes.Add(new MeshRecord{name=f.name,owner=owner.name,active=f.gameObject.activeInHierarchy,worldVertices=v,triangles=triangles});
            }
            foreach(var c in owner.GetComponentsInChildren<Collider>(true))
            {
                if(!seenColliders.Add(c))continue;
                var record=new CollisionRecord{name=c.name,owner=owner.name,type=c.GetType().Name,enabled=c.enabled,active=c.gameObject.activeInHierarchy,trigger=c.isTrigger,bounds=c.bounds};
                if(c is BoxCollider b)
                {
                    record.worldBoxCorners=new Vector3[8];for(int i=0;i<8;i++)record.worldBoxCorners[i]=b.transform.TransformPoint(b.center+Vector3.Scale(b.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                }
                if(c is MeshCollider mc&&mc.sharedMesh!=null){NeonExactPoiPlayModeAudit.ReadWorldMesh(mc.sharedMesh,mc.transform,out var v,out var triangles);record.worldVertices=v;record.triangles=triangles;}
                r.colliders.Add(record);
            }
        }
        Write("Echte-Runtime-POI-Meshes-und-Collider.json",r);Debug.Log("EXACT POI RUNTIME GEOMETRY EXPORTED meshes="+r.meshes.Count+" colliders="+r.colliders.Count+"; driving not certified");
    }
    static string ProjectRoot=>Directory.GetParent(Application.dataPath).FullName;
    static void RequireProject(){NeonMapEditorProjectGuard.Require();}
    static void Write(string name,object value){string dir=Path.Combine(ProjectRoot,Output);Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,name),JsonUtility.ToJson(value,true),new UTF8Encoding(false));}
    static string Hash(string path){using(var h=SHA256.Create())return Hex(h.ComputeHash(File.ReadAllBytes(path)));}
    static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
}
#endif
