using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Runs inside the existing unpublished chunk build, one block per slice. Only
// original downloaded props load asynchronously afterwards; no second streamer.
public static partial class NeonDowntownRealm
{
    public static IEnumerator BuildIncremental(Transform parent,int x,int z,List<NeonCityBuildings.BuildingSite> sites)
    {
        var root=new GameObject("Downtown serviced blocks").transform;root.SetParent(parent,false);
        var props=root.gameObject.AddComponent<NeonDowntownProps>();
        foreach(var block in NeonDowntownPlan.ForCell(x,z))
        {
            var owner=new GameObject($"Downtown {block.district} block {block.x},{block.z}").transform;owner.SetParent(root,false);
            var paving=new NeonPilotBatch(owner,"Downtown connected courtyard walks",NeonLandscapeSurface.Paving);
            var asphalt=new NeonPilotBatch(owner,"Downtown fuel service aprons",NeonRoadSurface.Shared);
            BuildForecourts(owner,props,block,paving,asphalt);
            foreach(var addition in block.additions)
            {
                // The three-metre access meets the original sidewalk elevation.
                ConnectedWalk(paving,new[]{addition.door,addition.street});
            }
            if(block.garden.width>0)
            {
                Rect g=block.garden;float y=Ground(g.center)+.018f;
                // Two intersecting paths leave four planted beds. The existing
                // ground/grass remains the garden surface, with no flat cover.
                paving.Horizontal(g.xMin,g.center.y-1.4f,g.xMax,g.center.y+1.4f,y);
                paving.Horizontal(g.center.x-1.4f,g.yMin,g.center.x+1.4f,g.center.y-1.4f,y);
                paving.Horizontal(g.center.x-1.4f,g.center.y+1.4f,g.center.x+1.4f,g.yMax,y);
                paving.Horizontal(g.center.x-6f,g.center.y+1.4f,g.center.x-1.4f,g.center.y+3.2f,y);
                paving.Horizontal(g.center.x+1.4f,g.center.y-3.2f,g.center.x+6f,g.center.y-1.4f,y);
                // Reuse the existing scanned broadleaf bank and instanced LODs.
                foreach(var offset in new[]{new Vector2(-3.9f,-3.9f),new Vector2(3.9f,3.9f)})
                {
                    Vector2 p=g.center+offset;
                    NeonCityVegetation.TryTree(owner,Point(p,Ground(p)),5.8f,block.x*37+block.z*71,p.x<0);
                }
                props.Add("StreetSeating",Point(g.center+new Vector2(-3.5f,2.3f),y),0);
                props.Add("MetalBin",Point(g.center+new Vector2(-5.4f,2.4f),y),90,"NeonStreetAssets/");
                props.Add("StreetSeating",Point(g.center+new Vector2(3.5f,-2.3f),y),180);
                ConnectedWalk(paving,block.gardenWalk);
            }
            foreach(var pad in block.servicePads)
            {
                ServicePad(paving,pad.bounds,pad.top);
                props.Add(pad.prop,Point(pad.position,pad.top),pad.prop=="UtilityBox"?180f:0f);
            }
            var surface=paving.Finish(false);
            if(surface!=null)
            {
                var walk=surface.gameObject.AddComponent<MeshCollider>();walk.sharedMesh=surface.GetComponent<MeshFilter>().sharedMesh;
                if(block.garden.width>0)
                {
                    Rect g=block.garden;float y=Ground(g.center)+.078f;
                    props.AddVisitor(owner,walk,new[]{new Vector3(g.xMin+1,y,g.center.y),new Vector3(g.xMax-1,y,g.center.y)},
                        Mathf.Abs(block.x*913+block.z*12229)%4);
                }
            }
            var drive=asphalt.Finish(false);
            if(drive!=null)
            {
                drive.gameObject.AddComponent<MeshCollider>().sharedMesh=drive.GetComponent<MeshFilter>().sharedMesh;
                drive.gameObject.AddComponent<NeonExpansionSurface>().AccessibleDriveway=true;
            }
            Vector2 drain=new Vector2(block.bounds.center.x+8f,block.bounds.yMin+3.6f);
            if(!new Rect(-160,-160,320,320).Contains(drain)&&!NeonFontanellesHouse.ReservedPlot.Contains(drain))
                foreach(var road in NeonOpenWorldRoads.GetMapRoadSurfaces())if(road.Contains(drain))
                {
                    // Original cast-iron top is 67.62mm above its ground pivot.
                    // Top sits 0.8mm over the asphalt, with no tyre collider.
                    props.Add("Manhole",Point(drain,NeonOpenWorldRoads.RoadHeight+.0008f-.06762f),0);break;
                }
            yield return null;
        }
    }
    static float Ground(Vector2 p)=>OpenWorldLandscape.GroundHeight(p.x,p.y);
    static Vector3 Point(Vector2 p,float y)=>new Vector3(p.x,y,p.y);
    static void ServicePad(NeonPilotBatch paving,Rect area,float height)
    {
        paving.Horizontal(area.xMin,area.yMin,area.xMax,area.yMax,height);
        var a=new Vector3(area.xMin,height,area.yMin);var b=new Vector3(area.xMin,height,area.yMax);
        var c=new Vector3(area.xMax,height,area.yMax);var d=new Vector3(area.xMax,height,area.yMin);
        Edge(a,b);Edge(b,c);Edge(c,d);Edge(d,a);
        void Edge(Vector3 start,Vector3 end)
        {
            var lo=new Vector3(start.x,Ground(new Vector2(start.x,start.z))-.006f,start.z);
            var hi=new Vector3(end.x,Ground(new Vector2(end.x,end.z))-.006f,end.z);
            paving.Quad(lo,hi,end,start);
        }
    }
    static void ConnectedWalk(NeonPilotBatch paving,Vector2[] route,float halfWidth=1.5f,float endHeight=.0935f)
    {
        if(route==null||route.Length<2)return;
        var left=new Vector3[route.Length];var right=new Vector3[route.Length];
        for(int i=0;i<route.Length;i++)
        {
            Vector2 before=(route[i]-route[Mathf.Max(0,i-1)]).normalized;
            Vector2 after=(route[Mathf.Min(route.Length-1,i+1)]-route[i]).normalized;
            if(i==0)before=after;if(i==route.Length-1)after=before;
            Vector2 n0=new Vector2(-before.y,before.x),n1=new Vector2(-after.y,after.x);
            Vector2 miter=(n0+n1).normalized*halfWidth/Mathf.Max(.7071f,Vector2.Dot((n0+n1).normalized,n1));
            float height=i==route.Length-1?endHeight:Ground(route[i])+.018f;
            left[i]=Point(route[i]+miter,height);right[i]=Point(route[i]-miter,height);
        }
        for(int i=1;i<route.Length;i++)
        {
            paving.UpQuad(left[i-1],left[i],right[i],right[i-1]);
            // Close the ramp skirts to terrain, rather than leaving a floating
            // raised sheet beside the original municipal sidewalk.
            Edge(left[i-1],left[i]);Edge(right[i],right[i-1]);
        }
        void Edge(Vector3 a,Vector3 b)
        {
            var aa=new Vector3(a.x,Ground(new Vector2(a.x,a.z))-.006f,a.z);
            var bb=new Vector3(b.x,Ground(new Vector2(b.x,b.z))-.006f,b.z);
            paving.Quad(aa,bb,b,a);
        }
    }
    static bool ClearProp(Vector2 p,float radius,int x,int z,List<NeonCityBuildings.BuildingSite> sites)
    {
        var area=new Rect(p-Vector2.one*radius,Vector2.one*(2*radius));
        if(area.Overlaps(Rect.MinMaxRect(-160,-160,160,160))||area.Overlaps(NeonFontanellesHouse.ReservedPlot))return false;
        foreach(var site in sites)if(area.Overlaps(NeonDowntownPlan.Bounds(site)))return false;
        foreach(var road in NeonOpenWorldRoads.GetMapRoadSurfaces())
            if(area.Overlaps(Rect.MinMaxRect(road.xMin-3,road.yMin-3,road.xMax+3,road.yMax+3)))return false;
        var cell=NeonWorldExpansionPlan.ForCell(x,z);
        foreach(var plot in cell.plots)
        {
            if(area.Overlaps(plot.bounds))return false;
            var a=plot.entry;var b=NeonWorldExpansionPlan.DriveEnd(plot);
            var access=Rect.MinMaxRect(Mathf.Min(a.x,b.x)-3.5f,Mathf.Min(a.z,b.z)-3.5f,Mathf.Max(a.x,b.x)+3.5f,Mathf.Max(a.z,b.z)+3.5f);
            if(area.Overlaps(access))return false;
        }
        foreach(var road in cell.roads)for(int i=1;i<road.points.Length;i++)
        {
            Vector3 a=road.points[i-1],b=road.points[i];float margin=road.width*.5f+3;
            if(area.Overlaps(Rect.MinMaxRect(Mathf.Min(a.x,b.x)-margin,Mathf.Min(a.z,b.z)-margin,Mathf.Max(a.x,b.x)+margin,Mathf.Max(a.z,b.z)+margin)))return false;
        }
        return true;
    }
}

public sealed class NeonDowntownProps : MonoBehaviour
{
    struct Placement {public string key,folder;public Vector3 position;public float yaw;}
    struct Visitor {public Transform owner;public Collider walk;public Vector3[] route;public int variant;}
    readonly List<Placement> placements=new List<Placement>();
    readonly List<Visitor> visitors=new List<Visitor>();
    static readonly Dictionary<string,ResourceRequest> requests=new Dictionary<string,ResourceRequest>();
    public int Expected=>placements.Count;
    public int Spawned {get;private set;}
    public int Missing {get;private set;}
    public bool Ready {get;private set;}
    public void Add(string key,Vector3 position,float yaw,string folder="NeonDowntown/Props/")
        =>placements.Add(new Placement{key=key,folder=folder,position=position,yaw=yaw});
    public void AddVisitor(Transform owner,Collider walk,Vector3[] route,int variant)
        =>visitors.Add(new Visitor{owner=owner,walk=walk,route=route,variant=variant});
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRequests()=>requests.Clear();
    IEnumerator Start()
    {
        // Start() may run while the incremental streamer is preparing this
        // root. Wait until publication, so no renderer escapes its hide pass.
        while(NeonWorldStreamer.IsPreparingTransform(transform))yield return null;
        foreach(var visitor in visitors)
            if(visitor.owner!=null&&visitor.walk!=null)
                visitor.owner.gameObject.AddComponent<NeonRegionalPedestrian>().Configure(visitor.walk,visitor.route,visitor.variant);
        foreach(var item in placements)
        {
            string path=item.folder+item.key;
            if(!requests.ContainsKey(path))requests.Add(path,Resources.LoadAsync<GameObject>(path));
        }
        foreach(var item in placements)
        {
            var request=requests[item.folder+item.key];yield return request;
            if(!(request.asset is GameObject prefab))
            {Missing++;Debug.LogError("DOWNTOWN ASSET MISSING: "+item.folder+item.key);continue;}
            var instance=Object.Instantiate(prefab,item.position,Quaternion.Euler(0,item.yaw,0),transform);
            instance.name="Downtown original "+item.key;
            if(instance.GetComponent<LODGroup>()==null)
            {
                var renderers=instance.GetComponentsInChildren<Renderer>();
                var lod=instance.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.035f,renderers)});lod.RecalculateBounds();
                foreach(var renderer in renderers)renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            Spawned++;yield return null;
        }
        Ready=true;
        Debug.Log($"DOWNTOWN PROPS READY: {Spawned}/{Expected}; missing={Missing}; async shared prefabs, one instance per frame");
    }
}
