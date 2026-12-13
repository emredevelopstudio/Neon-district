using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Finishes and real furniture on the existing, playable OpenWorld roof.
// Preserve its floor, pool, arrival and independent safety colliders.
[DisallowMultipleComponent]
public sealed class SaCalaExteriorRoofDetails : MonoBehaviour
{
    public static readonly Vector3 CityFocus = new Vector3(175f, 26f, 210f);
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Light> roofLights = new List<Light>();
    private NeonCityLighting daylight;

    private void Start()
    {
        if (transform.Find("Roof pool water") == null || transform.Find("Roof terrace teak deck") == null) return;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return;
        Material stone = MakeMaterial(shader,"Villa outlook limestone",new Color(.91f,.89f,.84f),.25f);
        Material poolEdge = MakeMaterial(shader,"Pool limestone coping",new Color(.87f,.88f,.85f),.45f);
        Material rail = MakeMaterial(shader,"Outlook bronze metal",new Color(.16f,.15f,.13f),.55f);
        // Keep the transparent Lit variant serialized for Player shader stripping.
        // Shader.Find + a runtime keyword alone produced opaque panes in Windows.
        Material glassTemplate=Resources.Load<Material>("NeonVillaOutlookGlass");
        if(glassTemplate==null) { Debug.LogWarning("Villa outlook glass material is missing."); return; }
        Material glass=new Material(glassTemplate); materials.Add(glass);
        glass.SetFloat("_Surface",1f); glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
        glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha); glass.SetFloat("_ZWrite",0f);
        glass.SetFloat("_Cull",(float)CullMode.Off); glass.SetFloat("_SpecularHighlights",0f);
        glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); glass.renderQueue=(int)RenderQueue.Transparent;
        glass.SetOverrideTag("RenderType","Transparent");
        var marble=Resources.Load<Texture2D>("SaCalaRoomDetails/Marble01/marble_01_diff_1k");
        if(marble != null) { stone.mainTexture=marble; stone.mainTextureScale=new Vector2(6f,8f); }
        foreach(Transform child in transform)
        {
            if(child.name=="Roof terrace teak deck" || child.name=="Roof deck plank seam" ||
               child.name=="Roof terrace end parapet" || child.name=="Roof terrace front parapet" || child.name=="Roof terrace west parapet" ||
               child.name=="Roof terrace railing post" || child.name=="Roof terrace handrail")
            { var r=child.GetComponent<Renderer>(); if(r != null) r.enabled=false; }
            if(child.name=="Roof pool white coping")
            { var r=child.GetComponent<Renderer>(); if(r != null) r.sharedMaterial=poolEdge; }
        }
        Box("Roof terrace limestone paving",new Vector3(-18.7f,7.274f,.8f),new Vector3(11.5f,.014f,16.5f),stone);
        // Lower continuous shoe, structural glass panels and a narrow cap.
        // At seated eye level there is no broad opaque rail across the city.
        foreach(float z in new[]{-7.38f,8.98f})
        {
            Box("Outlook end stone plinth",new Vector3(-18.7f,7.34f,z),new Vector3(11.3f,.12f,.12f),poolEdge);
            Box("Outlook end handrail",new Vector3(-18.7f,8.36f,z),new Vector3(11.3f,.035f,.045f),rail);
            for(int i=0;i<5;i++)
            {
                float x=-23.22f+i*2.26f;
                Box("Outlook end glass",new Vector3(x,7.87f,z),new Vector3(2.23f,.96f,.025f),glass);
                Box("Outlook glass shoe",new Vector3(x,7.43f,z),new Vector3(.16f,.10f,.065f),rail);
            }
        }
        // Leave a physical opening for the level bridge to the living room.
        foreach (var segment in new[] { new Vector2(-1.625f,11.55f), new Vector2(7.725f,2.55f) })
        {
            Box("Outlook west plinth",new Vector3(-24.42f,7.34f,segment.x),new Vector3(.12f,.12f,segment.y),poolEdge);
            Box("Outlook west glass",new Vector3(-24.42f,7.87f,segment.x),new Vector3(.025f,.96f,segment.y),glass);
            Box("Outlook west rail",new Vector3(-24.42f,8.36f,segment.x),new Vector3(.045f,.035f,segment.y),rail);
        }
        Box("Outlook east stone plinth",new Vector3(-12.96f,7.34f,.8f),new Vector3(.12f,.12f,16.3f),poolEdge);
        Box("Outlook east handrail",new Vector3(-12.96f,8.36f,.8f),new Vector3(.045f,.035f,16.3f),rail);
        for(int i=0;i<7;i++)
        {
            float z=-6.18f+i*2.326f;
            Box("Outlook east glass",new Vector3(-12.96f,7.87f,z),new Vector3(.025f,.96f,2.296f),glass);
            Box("Outlook glass shoe",new Vector3(-12.96f,7.43f,z),new Vector3(.065f,.10f,.16f),rail);
        }
        foreach(float z in new[]{-5.9f,7.6f})
        {
            var fixture=new GameObject("Villa roof warm accent light"); fixture.transform.SetParent(transform,false);
            fixture.transform.position=NeonExactPoiLayout.Home(new Vector3(-23.6f,7.52f,z));
            var lamp=fixture.AddComponent<Light>(); lamp.type=LightType.Point; lamp.color=new Color(1f,.76f,.48f);
            lamp.intensity=.6f; lamp.range=3f; lamp.shadows=LightShadows.None; roofLights.Add(lamp);
        }
        Material diffuser=MakeMaterial(shader,"Outlook warm footlight",new Color(.72f,.48f,.24f),.20f);
        diffuser.EnableKeyword("_EMISSION"); diffuser.SetColor("_EmissionColor",new Color(.5f,.25f,.08f));
        foreach(float x in new[]{-19.3f,-16.7f})
        {
            Box("Outlook recessed footlight",new Vector3(x,7.41f,8.87f),new Vector3(.18f,.025f,.06f),diffuser);
            var fixture=new GameObject("Outlook lounge warm wash"); fixture.transform.SetParent(transform,false);
            fixture.transform.position=NeonExactPoiLayout.Home(new Vector3(x,7.57f,8.64f));
            var lamp=fixture.AddComponent<Light>(); lamp.type=LightType.Point; lamp.color=new Color(1f,.74f,.44f);
            lamp.intensity=.30f; lamp.range=3.2f; lamp.shadows=LightShadows.None; roofLights.Add(lamp);
        }
        // The central north route at z=5.3 stays clear. Seats look over the
        // open northeast corner toward the existing mixed-height city blocks.
        Place("SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k","City-facing lounge chair",
              new Vector3(-19.3f,7.29f,7.1f),new Vector2(1.20f,1.20f),true);
        Place("SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k","City-facing lounge chair",
              new Vector3(-16.7f,7.29f,7.1f),new Vector2(1.20f,1.20f),true);
        Place("SaCalaFurniture/side_table_01/side_table_01_1k","Outlook lounge side table",
              new Vector3(-18f,7.29f,7.35f),new Vector2(.58f,.58f),true);
        foreach(float z in new[]{-4.75f,-1.9f})
            Place("SaCalaTerraceFurniture/sun_lounger","City-facing pool lounger",
                  new Vector3(-14.65f,7.29f,z),new Vector2(1.80f,1.80f),true,1.82f);
        foreach(float z in new[]{-6.3f,8.05f})
            Place("SaCalaRoomDetails/potted_plant_04/potted_plant_04_1k","Outlook planted corner",
                  new Vector3(-23.45f,7.29f,z),new Vector2(.65f,.65f),true);
    }
    private void Update()
    {
        if(daylight==null) daylight=FindFirstObjectByType<NeonCityLighting>();
        bool night=daylight==null || daylight.IsNight;
        foreach(Light lamp in roofLights) if(lamp!=null && lamp.enabled!=night) lamp.enabled=night;
    }
    private Material MakeMaterial(Shader shader,string label,Color color,float smoothness)
    {
        var material=new Material(shader){name=label,color=color};
        if(material.HasProperty("_BaseColor")) material.SetColor("_BaseColor",color);
        if(material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness",smoothness);
        materials.Add(material); return material;
    }
    private void Box(string name,Vector3 position,Vector3 scale,Material material)
    {
        var item=GameObject.CreatePrimitive(PrimitiveType.Cube); item.name=name;
        item.transform.SetParent(transform,false); item.transform.position=NeonExactPoiLayout.Home(position); item.transform.localScale=scale;
        var collider=item.GetComponent<Collider>(); collider.enabled=false; Destroy(collider);
        var renderer=item.GetComponent<Renderer>(); renderer.sharedMaterial=material;
        renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
    }
    private void Place(string resource,string label,Vector3 position,Vector2 footprint,bool collision,float sourceLength=0f)
    {
        position=NeonExactPoiLayout.Home(position);
        GameObject source=Resources.Load<GameObject>(resource);
        if(source==null) { Debug.LogWarning("Villa outlook asset missing: "+resource); return; }
        var model=Instantiate(source,transform); model.name=label; model.transform.position=Vector3.zero;
        model.transform.rotation=Quaternion.LookRotation(new Vector3(CityFocus.x-position.x,0f,CityFocus.z-position.z));
        foreach(var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled=false;
        var renderers=model.GetComponentsInChildren<Renderer>(true);
        if(renderers.Length==0) { Destroy(model); return; }
        Bounds bounds=renderers[0].bounds;
        foreach(var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        if(bounds.size.x<.001f || bounds.size.z<.001f || bounds.size.y<.001f) { Destroy(model); return; }
        // Uniform scaling preserves the authored furniture proportions.
        float factor=Mathf.Min(footprint.x/bounds.size.x,footprint.y/bounds.size.z);
        if(sourceLength>0f) factor=Mathf.Min(factor,sourceLength/Mathf.Max(bounds.size.x,bounds.size.z));
        model.transform.localScale*=factor;
        bounds=renderers[0].bounds; foreach(var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        model.transform.position+=new Vector3(position.x-bounds.center.x,position.y-bounds.min.y,position.z-bounds.center.z);
        if(collision)
        {
            var solid=new GameObject(label+" safety footprint"); solid.transform.SetParent(transform,false);
            solid.transform.position=position+Vector3.up*Mathf.Min(bounds.size.y*.5f,.55f);
            solid.AddComponent<BoxCollider>().size=new Vector3(bounds.size.x*.88f,Mathf.Min(bounds.size.y,1.1f),bounds.size.z*.88f);
        }
    }
    private void OnDestroy() { foreach(var material in materials) if(material!=null) Destroy(material); }
}
