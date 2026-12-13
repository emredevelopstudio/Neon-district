using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Original downloaded props, owned exclusively by the streamed Suzuka circuit.</summary>
public sealed class NeonWorldLifeRuntime : MonoBehaviour
{
    // Original downloads and direct glTF mesh/material references are validated at build time.
    public const bool Enabled = true;
    public sealed class Placement
    {
        public readonly string AssetId;
        public readonly Vector3 Position;
        public readonly float Yaw;
        public readonly Vector2 Footprint;
        public readonly bool AlignToSurface;
        public Placement(string assetId, Vector3 position, float yaw, bool alignToSurface = false)
        { AssetId = assetId; Position = position; Yaw = yaw; Footprint = AssetFootprint(assetId); AlignToSurface = alignToSurface; }
    }

    public sealed class Group
    {
        public readonly string Id, Name;
        public readonly Vector3 Center;
        public readonly bool Suzuka = true;
        public readonly Placement[] Placements;
        public readonly Vector3 SurveyEye, SurveyTarget, SurveyCarPosition, SurveyHeading;
        public Group(string id, string name, Vector3 center, Placement[] placements,
            Vector3 eye, Vector3 target, Vector3 car, Vector3 heading)
        {
            Id = id; Name = name; Center = center; Placements = placements;
            SurveyEye = eye; SurveyTarget = target; SurveyCarPosition = car; SurveyHeading = heading;
        }
    }

    sealed class ActiveGroup
    {
        public Group definition;
        public GameObject root;
        public int spawned;
        public bool ready;
    }

    const float LoadDistance = 450f, UnloadDistance = 700f;
    static IReadOnlyList<Group> groups;
    public static IReadOnlyList<Group> Groups => groups ?? (groups = Array.AsReadOnly(CreateGroups()));
    public static NeonWorldLifeRuntime Instance { get; private set; }
    public int ActiveGroupCount { get { int n = 0; foreach (var s in active.Values) if (s.root != null && s.ready) n++; return n; } }
    public int ActiveInstanceCount { get { int n = 0; foreach (var s in active.Values) if (s.root != null) n += s.spawned; return n; } }
    public int MissingAssetCount => missing.Count;
    readonly Dictionary<string, ActiveGroup> active = new Dictionary<string, ActiveGroup>();
    readonly Dictionary<string, ResourceRequest> requests = new Dictionary<string, ResourceRequest>();
    readonly HashSet<string> missing = new HashSet<string>();
    readonly Dictionary<string, Vector3[]> supportFeet = new Dictionary<string, Vector3[]>();
    readonly List<string> removals = new List<string>();
    NeonWorldStreamer streamer;
    double nextSurvey;
    bool preparingScenery;
    Vector3 preparationFocus;

    // Populate the visible approach under the travel cover. Survey uses the
    // destination while the gameplay controller is temporarily held elsewhere.
    public static bool PrepareAt(Vector3 position)
    {
        var runtime=Instance;
        if(runtime==null || !NeonSuzukaSite.Contains(position) || SourceOwner()==null) return true;
        if(!runtime.preparingScenery || (runtime.preparationFocus-position).sqrMagnitude>1f)
        {
            runtime.preparingScenery=true;
            runtime.preparationFocus=position;
            runtime.Survey(position);
        }
        foreach(var state in runtime.active.Values)
            if(state.root!=null && !state.ready && state.spawned<state.definition.Placements.Length &&
               !runtime.missing.Contains(state.definition.Placements[state.spawned].AssetId)) return false;
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState() { Instance = null; groups = null; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe() { SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initial() => Install(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    static void Install(Scene scene, LoadSceneMode mode)
    {
        if (!Enabled || scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" || Instance != null) return;
        var root = new GameObject("Suzuka original asset scenery streaming");
        SceneManager.MoveGameObjectToScene(root, scene);
        root.AddComponent<NeonWorldLifeRuntime>();
    }
    void Awake() { Instance = this; }

    public bool IsGroupReady(string id) => active.TryGetValue(id, out var state) && state.root != null && state.ready;
    public GameObject GetGroupRoot(string id) => active.TryGetValue(id, out var state) ? state.root : null;

    void Update()
    {
        if (streamer == null) streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.player == null) return;
        if(!NeonWorldLoading.IsLoading) preparingScenery=false;
        if (!preparingScenery && Time.realtimeSinceStartupAsDouble >= nextSurvey)
        {
            nextSurvey = Time.realtimeSinceStartupAsDouble + .35;
            Survey(streamer.player.position);
        }
        // One authored prop per frame avoids a burst of hierarchy creation at a chunk seam.
        foreach (var state in active.Values)
        {
            if (state.root == null || state.ready) continue;
            if (SpawnNext(state)) break;
        }
    }

    void Survey(Vector3 focus)
    {
        removals.Clear();
        foreach (var pair in active)
            if (pair.Value.root == null || FlatDistanceSquared(focus, pair.Value.definition.Center) > UnloadDistance * UnloadDistance)
                removals.Add(pair.Key);
        foreach (var id in removals)
        {
            var old = active[id];
            if (old.root != null)
            {
                old.root.SetActive(false);
                Destroy(old.root);
            }
            active.Remove(id);
        }
        float radius = preparingScenery ? 660f : LoadDistance;
        foreach (var group in Groups)
        {
            if (active.ContainsKey(group.Id) || FlatDistanceSquared(focus, group.Center) > radius * radius) continue;
            Transform owner = SourceOwner();
            if (owner == null) continue;
            foreach (var placement in group.Placements)
                if (!requests.ContainsKey(placement.AssetId))
                    requests.Add(placement.AssetId, Resources.LoadAsync<GameObject>("NeonWorldLife/Prefabs/" + placement.AssetId));
            var root = new GameObject("World life - " + group.Name);
            root.transform.SetParent(owner, false);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var state = new ActiveGroup { definition = group, root = root };
            active.Add(group.Id, state);
        }
    }

    static Transform SourceOwner()
        => NeonSuzukaRuntime.Instance != null && NeonSuzukaRuntime.Instance.Ready
            ? NeonSuzukaRuntime.Instance.Circuit.transform : null;

    bool SpawnNext(ActiveGroup state)
    {
        var group = state.definition;
        if (state.spawned >= group.Placements.Length)
        {
            state.ready = true;
            Debug.Log($"WORLD LIFE READY {group.Id}: {state.spawned} original Poly Haven assets on Suzuka; no generated models or terrain");
            return false;
        }
        Placement placement = group.Placements[state.spawned];
        ResourceRequest request = requests[placement.AssetId];
        if (!request.isDone) return false;
        var prefab = request.asset as GameObject;
        if (prefab == null)
        {
            if (missing.Add(placement.AssetId)) Debug.LogError("WORLD LIFE missing prefab: " + placement.AssetId);
            return false;
        }
        Vector3 foot = placement.Position;
        Quaternion rotation = Quaternion.Euler(0f, placement.Yaw, 0f);
        if (placement.AlignToSurface) FitOriginalToSurface(prefab, placement, ref foot, ref rotation);
        var prop = Instantiate(prefab, foot, rotation, state.root.transform);
        prop.name = placement.AssetId + " " + state.spawned.ToString("00");
        var placed = prop.AddComponent<NeonWorldLifePlaced>();
        placed.GroupId = group.Id; placed.AssetId = placement.AssetId;
        placed.ExpectedFootprint = placement.Footprint; placed.AuthoredPosition = placement.Position; placed.GroundY = foot.y;
        placed.GroundNormal = rotation * Vector3.up;
        state.spawned++;
        return true;
    }

    // Imported source meshes are read solely to find their original contact points.
    // Ground fitting changes the instance pose, never geometry or the existing world.
    void FitOriginalToSurface(GameObject prefab, Placement placement, ref Vector3 foot, ref Quaternion rotation)
    {
        if (!supportFeet.TryGetValue(placement.AssetId, out var feet))
        {
            var all = new List<Vector3>(); float low = float.PositiveInfinity;
            var lod = prefab.GetComponent<LODGroup>();
            Renderer[] renderers = lod != null ? lod.GetLODs()[0].renderers : prefab.GetComponentsInChildren<Renderer>();
            foreach (var renderer in renderers)
            {
                var filter = renderer.GetComponent<MeshFilter>(); if (filter == null || filter.sharedMesh == null) continue;
                Matrix4x4 matrix = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (Vector3 vertex in filter.sharedMesh.vertices)
                { Vector3 p = matrix.MultiplyPoint3x4(vertex); all.Add(p); low = Mathf.Min(low,p.y); }
            }
            var unique = new Dictionary<Vector2Int,Vector3>();
            foreach (Vector3 p in all) if (p.y <= low + .018f)
            {
                var key = new Vector2Int(Mathf.RoundToInt(p.x*10),Mathf.RoundToInt(p.z*10));
                if (!unique.TryGetValue(key,out var prior) || p.y < prior.y) unique[key] = p;
            }
            feet = new List<Vector3>(unique.Values).ToArray();supportFeet.Add(placement.AssetId,feet);
        }
        if (feet.Length == 0) return;
        float mx=0,mz=0,my=0;
        var targets=new Vector3[feet.Length];
        for(int i=0;i<feet.Length;i++)
        {
            Vector3 relative=rotation*feet[i], p=placement.Position+relative;
            float height=ExistingSurface(p,placement.Position.y);
            targets[i]=new Vector3(relative.x,height,relative.z);mx+=relative.x;mz+=relative.z;my+=height;
        }
        mx/=feet.Length;mz/=feet.Length;my/=feet.Length;
        float xx=0,xz=0,zz=0,xy=0,zy=0;
        foreach(var p in targets)
        {float x=p.x-mx,z=p.z-mz,y=p.y-my;xx+=x*x;xz+=x*z;zz+=z*z;xy+=x*y;zy+=z*y;}
        float determinant=xx*zz-xz*xz;
        if(Mathf.Abs(determinant)>.00001f)
        {
            float a=(xy*zz-zy*xz)/determinant,b=(zy*xx-xy*xz)/determinant;
            Vector3 normal=new Vector3(-a,1,-b).normalized;
            if(normal.y>.94f)rotation=Quaternion.FromToRotation(Vector3.up,normal)*rotation;
        }
        float minimum=float.PositiveInfinity,maximum=float.NegativeInfinity;
        foreach(Vector3 local in feet)
        {
            Vector3 relative=rotation*local,p=foot+relative;
            float supportedY=ExistingSurface(p,placement.Position.y)-relative.y;
            minimum=Mathf.Min(minimum,supportedY);maximum=Mathf.Max(maximum,supportedY);
        }
        foot.y=(minimum+maximum)*.5f;
        if(maximum-minimum>.11f)Debug.LogWarning($"WORLD LIFE uneven original support {placement.AssetId}: spread {maximum-minimum:F3}m at {foot}");
    }

    static float ExistingSurface(Vector3 point,float expected)
    {
        float nearest=float.PositiveInfinity,result=expected;
        foreach(var hit in Physics.RaycastAll(new Vector3(point.x,expected+2f,point.z),Vector3.down,8f,~0,QueryTriggerInteraction.Ignore))
        {
            if(hit.collider.attachedRigidbody!=null||hit.collider.GetComponentInParent<NeonWorldLifePlaced>()!=null||hit.normal.y<.65f)continue;
            if(hit.distance<nearest){nearest=hit.distance;result=hit.point.y;}
        }
        return result;
    }

    static float FlatDistanceSquared(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return x * x + z * z; }
    static Placement Local(string id, Vector3 center, float yaw, float x, float z, float extraYaw = 0f)
        => new Placement(id, center + Quaternion.Euler(0f, yaw, 0f) * new Vector3(x, 0f, z), yaw + extraYaw, true);
    static float Yaw(Vector3 forward) => Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up)).eulerAngles.y;

    static Group[] CreateGroups()
    {
        var result = new List<Group>();

        // Existing meadow between the catch fence and the main grandstand.
        // Small seating pockets leave a continuous middle passage.
        Vector3 main=MeadowPoint(125f,25f);float mainYaw=Yaw(-NeonSuzukaCircuit.Side(125f));
        result.Add(MeadowGroup("suzuka_main_plaza","Suzuka main grandstand coffee corner",125f,25f,main,mainYaw,new[] {
            Local("CoffeeCart_01",main,mainYaw,-4f,-1.8f,5),
            Local("outdoor_table_chair_set_01",main,mainYaw,-4f,1.1f,-12),
            Local("outdoor_table_chair_set_01",main,mainYaw,-2.4f,1.5f,18),
            Local("outdoor_table_chair_set_01",main,mainYaw,1.5f,1.9f,-22),
            Local("wooden_picnic_table",main,mainYaw,4.4f,-1f,9),
            Local("painted_wooden_bench",main,mainYaw,3.8f,3f,178),
            Local("planter_box_02",main,mainYaw,-6.2f,-1.1f,95),
            Local("planter_box_02",main,mainYaw,6f,2.1f,85),
            Local("metal_trash_can",main,mainYaw,-6.1f,2.8f,-9),
            Local("korean_fire_extinguisher_01",main,mainYaw,-5.4f,-2.6f,8)
        },new Vector3(12,7,13)));

        // The already inspected open meadow beyond the main grandstand. Tables
        // face different gathering spaces, with the cart's service side clear.
        Vector3 visitors=MeadowPoint(330f,87f);float visitYaw=Yaw(-NeonSuzukaCircuit.Side(330f));
        result.Add(MeadowGroup("suzuka_visitors","Suzuka visitor picnic and refreshments",330f,87f,visitors,visitYaw,new[] {
            Local("CoffeeCart_01",visitors,visitYaw,-5f,-2.6f,-8),
            Local("outdoor_table_chair_set_01",visitors,visitYaw,-5f,.8f,-15),
            Local("outdoor_table_chair_set_01",visitors,visitYaw,-3.4f,1f,16),
            Local("outdoor_table_chair_set_01",visitors,visitYaw,-6.5f,2.8f,8),
            Local("outdoor_table_chair_set_01",visitors,visitYaw,-3.6f,3.6f,-12),
            Local("wooden_picnic_table",visitors,visitYaw,1.2f,-1.9f,-10),
            Local("wooden_picnic_table",visitors,visitYaw,5.6f,-1.4f,13),
            Local("wooden_picnic_table",visitors,visitYaw,3.2f,3.3f,-8),
            Local("painted_wooden_bench",visitors,visitYaw,7.3f,3.6f,-50),
            Local("painted_wooden_bench",visitors,visitYaw,0f,4.8f,178),
            Local("planter_box_02",visitors,visitYaw,-7.3f,-2.4f,90),
            Local("planter_box_02",visitors,visitYaw,8.1f,.4f,82),
            Local("metal_trash_can",visitors,visitYaw,-8.1f,1f,-13),
            Local("plastic_crate_02",visitors,visitYaw,-5.7f,-3.7f,-15)
        },new Vector3(15,8,18)));

        Vector3 first=MeadowPoint(610f,25f);float firstYaw=Yaw(-NeonSuzukaCircuit.Side(610f));
        result.Add(MeadowGroup("suzuka_first_curve","Suzuka first curve spectator rest area",610f,25f,first,firstYaw,new[] {
            Local("wooden_picnic_table",first,firstYaw,-3.6f,-.6f,-9),
            Local("wooden_picnic_table",first,firstYaw,1f,-1f,11),
            Local("painted_wooden_bench",first,firstYaw,4.6f,1.6f,-25),
            Local("painted_wooden_bench",first,firstYaw,2.5f,2.7f,165),
            Local("outdoor_table_chair_set_01",first,firstYaw,3.5f,-1.8f,25),
            Local("planter_box_02",first,firstYaw,-6f,.7f,85),
            Local("metal_trash_can",first,firstYaw,-6.4f,-1.6f,8),
            Local("korean_fire_extinguisher_01",first,firstYaw,5.1f,-2.6f,7)
        },new Vector3(12,7,13)));

        // The outside of the hairpin avoids the returning leg of the circuit.
        // Tool storage and the seating rest pocket occupy separate sides.
        Vector3 hairpin=MeadowPoint(2690f,-25f);float hairpinYaw=Yaw(NeonSuzukaCircuit.Side(2690f));
        result.Add(MeadowGroup("suzuka_hairpin","Suzuka hairpin trackside support",2690f,-25f,hairpin,hairpinYaw,new[] {
            Local("tool_cart",hairpin,hairpinYaw,-3f,-1f,25),
            Local("korean_fire_extinguisher_01",hairpin,hairpinYaw,-4.1f,-.6f,-5),
            Local("portable_generator",hairpin,hairpinYaw,-4.2f,-2.1f,18),
            Local("wooden_crate_01",hairpin,hairpinYaw,-2.7f,-2.6f,-10),
            Local("plastic_crate_02",hairpin,hairpinYaw,-1.5f,-2.8f,14),
            Local("painted_wooden_bench",hairpin,hairpinYaw,3.4f,-.4f),
            Local("metal_trash_can",hairpin,hairpinYaw,5.3f,-1.9f,18),
            Local("outdoor_table_chair_set_01",hairpin,hairpinYaw,2.9f,1.9f,-15)
        },new Vector3(12,7,13)));

        Vector3 spoon=MeadowPoint(3560f,25f);float spoonYaw=Yaw(-NeonSuzukaCircuit.Side(3560f));
        result.Add(MeadowGroup("suzuka_spoon","Suzuka Spoon spectator and marshal corner",3560f,25f,spoon,spoonYaw,new[] {
            Local("wooden_picnic_table",spoon,spoonYaw,-3.1f,-.5f,13),
            Local("painted_wooden_bench",spoon,spoonYaw,1f,2.3f,170),
            Local("outdoor_table_chair_set_01",spoon,spoonYaw,2.8f,-1f,-17),
            Local("metal_trash_can",spoon,spoonYaw,-5.6f,1.8f,-10),
            Local("planter_box_02",spoon,spoonYaw,-5.7f,-1.1f,90),
            Local("korean_fire_extinguisher_01",spoon,spoonYaw,4.9f,-2.9f,-5),
            Local("wooden_crate_01",spoon,spoonYaw,5.4f,-1.9f,7),
            Local("portable_generator",spoon,spoonYaw,4f,-2.1f,8)
        },new Vector3(12,7,13)));
        return result.ToArray();
    }

    static Vector3 MeadowPoint(float station,float lateral)
    {
        Vector3 p=NeonSuzukaCircuit.Surface(station,lateral);
        p.y=NeonSuzukaCircuit.GroundHeight(p.x,p.z);
        return p;
    }

    static Group MeadowGroup(string id,string name,float station,float lateral,Vector3 center,float yaw,
        Placement[] placements,Vector3 localEye)
    {
        Vector3 car=NeonSuzukaCircuit.Point(station);
        return new Group(id,name,center,placements,center+Quaternion.Euler(0,yaw,0)*localEye,
            center+Vector3.up*.8f,car+Vector3.up*.9f,NeonSuzukaCircuit.Forward(station));
    }

    public static Vector2 AssetFootprint(string id)
    {
        // Original source dimensions in metres (Poly Haven API X/Y horizontal).
        switch(id)
        {
            case "outdoor_table_chair_set_01":return new Vector2(.776f,1.831f);
            case "wooden_picnic_table":return new Vector2(2.241f,3.022f);
            case "painted_wooden_bench":return new Vector2(1.165f,.497f);
            case "metal_trash_can":return new Vector2(1.847f,.557f);
            case "plastic_crate_02":return new Vector2(.506f,.406f);
            case "hand_truck":return new Vector2(.594f,.693f);
            case "CoffeeCart_01":return new Vector2(2.168f,1.074f);
            case "planter_box_02":return new Vector2(1.252f,.468f);
            case "portable_generator":return new Vector2(.819f,.564f);
            case "wooden_crate_01":return new Vector2(.826f,.409f);
            case "old_tyre":return new Vector2(.600f,.165f);
            case "korean_fire_extinguisher_01":return new Vector2(.280f,.367f);
            case "tool_cart":return new Vector2(1.273f,.754f);
            default:throw new ArgumentException("Unknown original world life asset "+id);
        }
    }

    void OnDestroy()
    {
        foreach(var state in active.Values)if(state.root!=null)Destroy(state.root);
        active.Clear();requests.Clear();if(Instance==this)Instance=null;
    }
}

/// <summary>Observable support metadata, also used by opt-in scene validation.</summary>
public sealed class NeonWorldLifePlaced : MonoBehaviour
{
    public string GroupId,AssetId;
    public Vector2 ExpectedFootprint;
    public Vector3 AuthoredPosition;
    public float GroundY;
    public Vector3 GroundNormal;
}
