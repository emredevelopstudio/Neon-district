using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

// Shared translation of the existing connected home and the separate tuning
// workshop. Authored street XZ, property IDs, ownership and local room plans
// remain authoritative. Positions passed to Home/Workshop are source-world
// positions; dimensions, directions and already resolved world points are not.
public static class NeonExactPoiLayout
{
    public const int Revision=2;
    public static bool AuditForce;
    public static bool Enabled=>!NeonExactBuildingLayout.IsReplayingOriginalBuildings&&(AuditForce||NeonExactRoadWorld.Enabled);
    public static int ActiveRevision=>Enabled?Revision:0;
    public static readonly Vector3 ProposedHomeOffset=new Vector3(-78f,0,0);
    public static readonly Vector3 ProposedWorkshopOffset=new Vector3(165f,0,-40f);
    public static readonly Vector3 ProposedFontanellesOffset=new Vector3(0,0,-80);
    public static readonly Vector3 ProposedMeditationOffset=new Vector3(-305,0,111);
    public static Vector3 HomeOffset=>Enabled?ProposedHomeOffset:Vector3.zero;
    public static Vector3 WorkshopOffset=>Enabled?ProposedWorkshopOffset:Vector3.zero;
    public static Vector3 FontanellesOffset=>Enabled?ProposedFontanellesOffset:Vector3.zero;
    public static Vector3 MeditationOffset=>Enabled?ProposedMeditationOffset:Vector3.zero;
    public static Rect HomeReservation=>Rect.MinMaxRect(-148,-18,-84,35);
    public static Rect WorkshopReservation=>Rect.MinMaxRect(65,-165,150,-90);
    public static Rect HomeSourceReservation=>Rect.MinMaxRect(-70,-18,-6,35);
    public static Rect WorkshopSourceReservation=>Rect.MinMaxRect(-100,-125,-15,-50);
    public static Rect FontanellesBodyReservation=>Rect.MinMaxRect(-904,676,-846,732);
    public static Rect MeditationBodyReservation=>Rect.MinMaxRect(-177,162,-115,200);
    // Include complete private entry corridors plus the requested 3m buffer.
    public static Rect FontanellesReservation=>Rect.MinMaxRect(-904,642,-846,732);
    public static Rect MeditationReservation=>Rect.MinMaxRect(-204,162,-100,200);
    public static Rect FontanellesAccessReservation=>Rect.MinMaxRect(-902,642,-888,679);
    public static Rect MeditationAccessReservation=>Rect.MinMaxRect(-204,174,-171,188);
    public static IReadOnlyList<Rect> ProposedReservations {get;}=System.Array.AsReadOnly(new[]{HomeReservation,WorkshopReservation,FontanellesReservation,MeditationReservation});
    public static Vector3 Home(Vector3 sourceWorld)=>sourceWorld+HomeOffset;
    public static Vector3 HomeSource(Vector3 world)=>world-HomeOffset;
    public static Vector3 Workshop(Vector3 sourceWorld)=>sourceWorld+WorkshopOffset;
    public static Vector3 WorkshopSource(Vector3 world)=>world-WorkshopOffset;
    public static Vector3 Fontanelles(Vector3 sourceWorld)=>sourceWorld+FontanellesOffset;
    public static Vector3 Meditation(Vector3 sourceWorld)=>sourceWorld+MeditationOffset;
    public static Rect Fontanelles(Rect source){source.position+=new Vector2(FontanellesOffset.x,FontanellesOffset.z);return source;}
    public static Bounds Home(Bounds source){source.center+=HomeOffset;return source;}
    public static Bounds Workshop(Bounds source){source.center+=WorkshopOffset;return source;}
    public static bool ConflictsWithReservation(Rect area,float margin=2f)
    {
        foreach(var r in ProposedReservations)if(Expanded(r,margin).Overlaps(area))return true;return false;
    }
    static Rect Expanded(Rect r,float margin)=>Rect.MinMaxRect(r.xMin-margin,r.yMin-margin,r.xMax+margin,r.yMax+margin);
    public static Vector3 HomeRoadAnchor=>NeonExactRoadWorld.Point(NeonExactRoadLayout.Shared.Nearest(new Vector2(-75,2)).PositionXZ);
    public static Vector3 WorkshopRoadAnchor=>NeonExactRoadWorld.Point(NeonExactRoadLayout.Shared.Nearest(new Vector2(175,-115)).PositionXZ);
    public static Vector3 FontanellesRoadAnchor=>NeonExactRoadWorld.Point(NeonExactRoadLayout.Shared.Nearest(new Vector2(-895,645)).PositionXZ);
    public static Vector3 MeditationRoadAnchor=>NeonExactRoadWorld.Point(NeonExactRoadLayout.Shared.Nearest(new Vector2(-200,181)).PositionXZ);
    public static Vector3[] FontanellesAccessPoints=>new[]{NeonFontanellesHouse.Point(new Vector3(-20,.035f,-2)),NeonFontanellesHouse.Point(new Vector3(-20,.035f,-34)),FontanellesRoadAnchor};
    public static Vector3[] MeditationAccessPoints=>new[]{NeonMeditationVilla.Point(new Vector3(0,.035f,-16)),NeonMeditationVilla.Point(new Vector3(0,.035f,-32)),MeditationRoadAnchor};
    // These are private driveways, never replacements or lateral detours for a
    // master-plan street. Root's road builder owns their final colliders/kerbs.
    public static Vector3[] HomeAccessPoints=>new[]{Home(new Vector3(-16.8f,.035f,2)),Home(new Vector3(-7.75f,.03f,2)),HomeRoadAnchor};
    public static Vector3[] WorkshopAccessPoints
    {
        get
        {
            var p=new Vector3[44];p[0]=NeonTuningWorkshop.BayCenter;
            p[1]=Workshop(new Vector3(-30,.09f,-90));
            for(int i=1;i<=40;i++)
            {
                float t=i/40f,u=1-t;
                p[i+1]=Workshop(u*u*u*new Vector3(-30,.09f,-90)+3*u*u*t*new Vector3(-22,.09f,-90)+3*u*t*t*new Vector3(-23,.09f,-75)+t*t*t*new Vector3(-15,.09f,-75));
            }
            p[42]=Workshop(new Vector3(-8,.09f,-75));p[43]=WorkshopRoadAnchor;return p;
        }
    }
    public static Rect HomeAccessReservation=>Rect.MinMaxRect(-91,-4,-74,8);
    public static Rect WorkshopAccessReservation=>Rect.MinMaxRect(149,-121,176,-109);

    // The original scene stays intact until accepted. During an accepted build
    // or an explicit audit, translate its retained private garage parts before
    // the runtime builders run. A later baked scene is detected, never moved twice.
    public static readonly string[] HomeSceneObjectNames={"Garage floor","Garage driveway","Workshop back wall","Workshop north wall","Workshop south wall","Garage roof",
        "Garage front beam","Garage corner","Front sign panel","Front sign accent","Workshop sign","Cabinet","Cabinet door","Cabinet handle",
        "Lift post","Lift pad","Tool cabinet","Tool drawer","Tyre stack","Bay floor line","Ceiling strip","Garage fill light"};
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void SubscribeSceneLoads(){SceneManager.sceneLoaded-=OnSceneLoaded;SceneManager.sceneLoaded+=OnSceneLoaded;}
    static void OnSceneLoaded(Scene scene,LoadSceneMode mode){ApplySceneObjects(scene);}
    public static bool ApplySceneObjects(Scene scene)
    {
        if(!Enabled||scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return false;
        Transform environment=null;
        foreach(var root in scene.GetRootGameObjects())if(root.name=="Neon District Environment")environment=root.transform;
        if(environment==null)return false;
        Transform floor=environment.Find("Garage floor");if(floor==null)return false;
        var collider=floor.GetComponent<BoxCollider>();if(collider==null)return false;
        Vector3 source=new Vector3(-17.75f,-.015f,2),current=collider.transform.TransformPoint(collider.center);
        if(Vector3.Distance(current,Home(source))<.025f)return false;
        if(Vector3.Distance(current,source)>.025f){Debug.LogError("EXACT POI: retained garage is outside both frozen source and target; relocation rejected");return false;}
        var names=new System.Collections.Generic.HashSet<string>(HomeSceneObjectNames,System.StringComparer.Ordinal);
        foreach(Transform child in environment)if(names.Contains(child.name))child.position+=HomeOffset;
        Physics.SyncTransforms();return true;
    }

    // Called once when reading pre-relocation snapshots. Public street
    // checkpoints outside the old private plots and all other property IDs are
    // preserved. The caller records Revision so this can never apply twice.
    public static Vector3 MigrateLegacyOutsidePosition(Vector3 p,int sourceRevision=0)
    {
        if(!Enabled)return p;var xz=new Vector2(p.x,p.z);
        if(sourceRevision<1)
        {
            if(p.y>=-2&&p.y<30&&HomeSourceReservation.Contains(xz))return Home(p);
            if(p.y>=-2&&p.y<12&&WorkshopSourceReservation.Contains(xz))return Workshop(p);
        }
        if(sourceRevision<2)
        {
            if(p.y>=-2&&p.y<15&&NeonFontanellesHouse.OriginalReservedPlot.Contains(xz))return Fontanelles(p);
            if(p.y>=-2&&p.y<4&&Vector2.Distance(xz,new Vector2(-895,750))<4)return FontanellesRoadAnchor+Vector3.up*p.y;
            if(p.y>=-2&&p.y<15&&Rect.MinMaxRect(123,51,190,89).Contains(xz))return Meditation(p);
        }
        return p;
    }
    public static VillaGarageTransition.SavedInteriorState MigrateInterior(VillaGarageTransition.SavedInteriorState source)
    {
        if(!Enabled||source==null||source.poiLayoutRevision>=Revision)return source;
        var state=JsonUtility.FromJson<VillaGarageTransition.SavedInteriorState>(JsonUtility.ToJson(source));
        if(string.IsNullOrEmpty(state.homeId)&&state.poiLayoutRevision<1)
        {
            // Former y=1000 villas use the existing safe-bay migration.
            if(state.carPosition.y<900)state.carPosition=Home(state.carPosition);
            if(state.onFoot&&state.playerPosition.y<900)state.playerPosition=Home(state.playerPosition);
        }
        if(state.poiLayoutRevision<2&&state.homeId==NeonFontanellesHouse.PropertyId)
        {state.carPosition=Fontanelles(state.carPosition);if(state.onFoot)state.playerPosition=Fontanelles(state.playerPosition);}
        if(state.poiLayoutRevision<2&&state.homeId==NeonMeditationVilla.PropertyId)
        {state.carPosition=Meditation(state.carPosition);if(state.onFoot)state.playerPosition=Meditation(state.playerPosition);}
        state.poiLayoutRevision=Revision;return state;
    }
}
