using System;
using System.Collections.Generic;
using UnityEngine;

// Placed by the existing kilometre chunk and POI owners. All mesh generation runs at import.
internal static class NeonQuartierArt
{
    const string Folder="QuartierFontanelles/";
    [Serializable] sealed class Site {public float x,z,w,d,yaw,height; public int kind;}
    [Serializable] sealed class Plan {public Site[] sites,crowns,plazas;}
    static Plan plan;
    static Plan boulevard;
    static readonly string[] BoulevardBuildings = { "HotelLumen", "BureauSilex", "HalleMercato" };
    static MeshRenderer[] boulevardFacade;
    static Material originalPlaster, scannedBrick;

    internal static void SetBoulevardNight(bool night)
    {
        if (boulevardFacade == null || boulevardFacade.Length == 0 || !boulevardFacade[0]) return;
        Material from = night ? scannedBrick : originalPlaster;
        Material to = night ? originalPlaster : scannedBrick;
        foreach (var renderer in boulevardFacade)
        {
            var slots = renderer.sharedMaterials;
            int slot = Array.IndexOf(slots, from);
            if (slot < 0) continue;
            slots[slot] = to;
            renderer.sharedMaterials = slots;
        }
    }
    internal static void Streetfronts(Transform parent,int x,int z)
    {
        if(!NeonMapRebuildMode.Enabled || x!=4 || z!=5)return;
        if(plan==null)plan=JsonUtility.FromJson<Plan>(Resources.Load<TextAsset>(Folder+"Strassenfronten").text);
        foreach(var s in plan.plazas)Place(parent,"Parvis"+s.kind,new Vector3(s.x,NeonExactMapTerrain.SurfaceHeight(s.x,s.z),s.z),0);
        foreach(var s in plan.sites){
            float ground=NeonExactMapTerrain.GroundHeight(s.x,s.z);
            var item=Place(parent,"Maison"+s.kind,new Vector3(s.x,ground,s.z),s.yaw);
            item.localScale=new Vector3(s.w/18,1,s.d/9);
        }
        foreach(var s in plan.crowns){
            var item=Place(parent,"Couronne"+s.kind,new Vector3(s.x,NeonExactMapTerrain.GroundHeight(s.x,s.z)+s.height-.12f,s.z),s.yaw);
            item.localScale=new Vector3(s.w*.075f,1,s.d*.08f);
            // This full-height architectural skin covers the underlying tower's PBR kit.
            if (s.kind == 2 && (new Vector2(s.x,s.z)-new Vector2(-929.147f,664.172f)).sqrMagnitude < 1f)
            {
                originalPlaster = Resources.Load<Material>("NeonCity50/PlasterCream");
                scannedBrick = Resources.Load<Material>("NeonMapFacade/FrontBrick");
                boulevardFacade = item.GetComponentsInChildren<MeshRenderer>(true);
                SetBoulevardNight(NeonCityLighting.NightActive);
            }
        }
        BuildBoulevard(parent);
    }

    static void BuildBoulevard(Transform parent)
    {
        if (boulevard == null)
            boulevard = JsonUtility.FromJson<Plan>(Resources.Load<TextAsset>(Folder + "Boulevard").text);

        var owner = new GameObject("Boulevard Fontanelles").transform;
        owner.SetParent(parent, false);
        var trees = new List<Matrix4x4>(boulevard.sites.Length);
        foreach (var site in boulevard.sites)
        {
            var origin = new Vector3(site.x, NeonExactMapTerrain.GroundHeight(site.x, site.z), site.z);
            var building = Place(owner, BoulevardBuildings[site.kind], origin, site.yaw);
            building.localScale = new Vector3(site.w / 24f, 1, site.d / 14f);
            // A tree grate at the end of each private pavement keeps the public footway free.
            var planter = building.TransformPoint(new Vector3(10.75f, .10f, -5.98f));
            var treeHeight = .40f + .05f * site.kind;
            trees.Add(Matrix4x4.TRS(planter, Quaternion.Euler(0, site.x + site.z, 0), Vector3.one * treeHeight));
        }
        if (Application.isPlaying)
            NeonNaturePresentation.RegisterCityTreeInstances(owner, trees);
    }
    internal static Transform Place(Transform parent,string name,Vector3 position,float yaw)
    {
        var prefab=Resources.Load<GameObject>(Folder+name);
        if(!prefab)throw new InvalidOperationException("Missing district model "+name);
        return UnityEngine.Object.Instantiate(prefab,position,Quaternion.Euler(0,yaw,0),parent).transform;
    }
}
