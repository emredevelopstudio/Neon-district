using System.Collections.Generic;
using UnityEngine;

// Finishes remain separate from the structural meshes and colliders.  The
// imported maps are CC0; each room gets shared materials rather than copies.
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public sealed class NeonVillaArchitecturalFinish : MonoBehaviour
{
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Mesh> meshes = new List<Mesh>();
    private void Start()
    {
        Material plaster=Surface("white_stucco",new Color(.93f,.91f,.87f),new Vector2(6f,2f),.18f);
        Material wood=Surface("exterior_wall_cladding_02",new Color(.74f,.67f,.59f),new Vector2(5f,2f),.24f);
        if(plaster==null || wood==null) { Debug.LogWarning("Villa premium exterior textures unavailable"); return; }
        foreach(Transform item in GetComponentsInChildren<Transform>(true))
        {
            Renderer renderer=item.GetComponent<Renderer>(); if(renderer==null)continue;
            switch(item.name)
            {
                case "Villa lower exterior side":
                case "Villa lower exterior rear":
                case "Villa facade window sill wall":
                case "Villa facade window upper wall":
                case "Villa facade window pier":
                case "Villa upper bridge lintel":
                case "Villa residential roof overhang":
                case "Villa balcony canopy":
                case "Villa balcony support beam":
                case "Villa balcony support pier":
                case "Garage west wall":
                case "Garage east wall":
                    renderer.sharedMaterial=plaster; break;
                case "Media feature wall":
                case "Media low console":
                case "Villa right wall south":
                case "Villa right wall north":
                case "Private wing right wall":
                    renderer.sharedMaterial=wood; break;
            }
        }
        AddGarageCladding(wood);
        MoveIntersectingRoadsideTrees();
        ReplaceGaragePendants();
    }
    // The garage's visible outer side gets real textured facade panels.  The
    // interior red finish and all wall/vehicle colliders remain untouched.
    private void AddGarageCladding(Material wood)
    {
        foreach(float z in new[]{-9.5f,9.5f})
        {
            var panel=new GameObject("Villa garage exterior wood cladding");panel.transform.SetParent(transform,false);
            panel.transform.localPosition=new Vector3(16.16f,.38f,z-3.05f);
            var mesh=new Mesh{name="Villa exterior facade panel"};
            meshes.Add(mesh);
            mesh.vertices=new[]{new Vector3(0f,0f,0f),new Vector3(0f,4.45f,0f),new Vector3(0f,4.45f,6.1f),new Vector3(0f,0f,6.1f)};
            mesh.uv=new[]{new Vector2(0f,0f),new Vector2(0f,1f),new Vector2(1f,1f),new Vector2(1f,0f)};
            mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();
            panel.AddComponent<MeshFilter>().sharedMesh=mesh;panel.AddComponent<MeshRenderer>().sharedMaterial=wood;
        }
    }
    private void MoveIntersectingRoadsideTrees()
    {
        var environment=GameObject.Find("Neon District Environment"); if(environment==null)return;
        var garage=new Bounds(new Vector3(-26f,2.75f,2f),new Vector3(27.7f,5.4f,31.6f));
        foreach(Transform tree in environment.transform)
        {
            if(tree.name!="Roadside tree")continue;
            float minZ=float.PositiveInfinity;bool intersects=false;
            foreach(Renderer renderer in tree.GetComponentsInChildren<Renderer>())
            {
                if(renderer==null || !renderer.enabled || !renderer.bounds.Intersects(garage))continue;
                intersects=true;minZ=Mathf.Min(minZ,renderer.bounds.min.z);
            }
            if(!intersects)continue;
            float shift=18.3f-minZ;
            if(shift<=0f || shift>3f)continue;
            tree.position+=Vector3.forward*shift;
            Debug.Log("Villa: shifted adjacent roadside tree "+shift.ToString("F2")+" m out of garage wall");
        }
        Physics.SyncTransforms();
    }
    private void ReplaceGaragePendants()
    {
        var source=Resources.Load<GameObject>("SaCalaRoomDetails/modern_ceiling_lamp_01/modern_ceiling_lamp_01_1k");
        if(source==null)return;
        var placed=new List<GameObject>();
        // Suspend fixtures inside the open ceiling bays, clear of the new ribs.
        foreach(float x in new[]{-2.4f,2.4f}) foreach(float z in new[]{-10f,-2f,2f,10f})
        {
            var model=Instantiate(source,transform);model.name="Villa garage CC0 pendant";
            model.transform.localPosition=Vector3.zero;model.transform.localRotation=Quaternion.identity;
            foreach(Collider c in model.GetComponentsInChildren<Collider>(true))c.enabled=false;
            Renderer[] renderers=model.GetComponentsInChildren<Renderer>(true);
            if(renderers.Length==0) { Destroy(model); foreach(var p in placed)Destroy(p); return; }
            Bounds b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
            float factor=Mathf.Min(.94f/b.size.y,Mathf.Min(.9f/b.size.x,.9f/b.size.z));
            if(float.IsNaN(factor)||float.IsInfinity(factor)||factor<=0f)
            { Destroy(model); foreach(var p in placed)Destroy(p); return; }
            model.transform.localScale*=factor;b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
            Vector3 target=transform.TransformPoint(new Vector3(x,5.31f,z));
            model.transform.position+=new Vector3(target.x-b.center.x,target.y-b.max.y,target.z-b.center.z);
            placed.Add(model);
        }
        foreach(Transform child in transform)
            if(child.name=="Sa Cala pendant")
                foreach(Renderer renderer in child.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
    }
    private Material Surface(string id,Color tint,Vector2 repeat,float smooth)
    {
        string path="VillaPremiumAssets/"+id+"/"+id;
        var diffuse=Resources.Load<Texture2D>(path+"_diff_1k");
        var normal=Resources.Load<Texture2D>(path+"_nor_gl_1k");
        // A serialized template keeps the URP normal-map variant in Player
        // builds; enabling a stripped keyword on a new runtime shader does not.
        var template=Resources.Load<Material>("VillaPremiumAssets/"+(id=="white_stucco"?"VillaFacadeStucco":"VillaFacadeWood"));
        if(diffuse==null || template==null)return null;
        var m=new Material(template){name="Villa PBR "+id};materials.Add(m);
        m.SetColor("_BaseColor",tint);m.SetTexture("_BaseMap",diffuse);m.SetTextureScale("_BaseMap",repeat);
        if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smooth);
        if(normal!=null && m.HasProperty("_BumpMap"))
        {m.SetTexture("_BumpMap",normal);m.SetTextureScale("_BumpMap",repeat);m.SetFloat("_BumpScale",.28f);m.EnableKeyword("_NORMALMAP");}
        return m;
    }
    private void OnDestroy() { foreach(var m in materials)if(m!=null)Destroy(m); foreach(var m in meshes)if(m!=null)Destroy(m); }
}
