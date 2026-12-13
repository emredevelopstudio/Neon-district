using System;
using UnityEngine;

// Local, licensed furniture upgrades. A failed asset load leaves the existing
// lighting and walkways intact; collision blocks use separate invisible boxes.
[DisallowMultipleComponent]
public sealed class NeonVillaPremiumDetails : MonoBehaviour
{
    private const string Lamp="SaCalaRoomDetails/modern_ceiling_lamp_01/modern_ceiling_lamp_01_1k";
    private const string Chair="SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k";
    private const string Table="SaCalaFurniture/side_table_01/side_table_01_1k";
    private const string Cabinet="VillaPremiumAssets/modern_wooden_cabinet/modern_wooden_cabinet_1k";
    private const string DeskLamp="VillaPremiumAssets/desk_lamp_arm_01/desk_lamp_arm_01_1k";
    private void Start()
    {
        bool lamps=true;
        foreach(float x in new[]{-7f,0f,7f})
            lamps &= Place(Lamp,"Villa CC0 pendant",new Vector3(x,5.32f,23f),new Vector3(.7f,1f,.7f),true,Quaternion.identity);
        if(lamps)
            foreach(Transform child in transform)
                if(child.name=="Living ceiling light")
                    foreach(Renderer renderer in child.GetComponentsInChildren<Renderer>(true)) renderer.enabled=false;
        Place(Chair,"Balcony city chair",new Vector3(22f,.05f,22.4f),new Vector3(.95f,1f,.95f),false,Quaternion.Euler(0f,90f,0f),true);
        Place(Chair,"Balcony city chair",new Vector3(22f,.05f,24.2f),new Vector3(.95f,1f,.95f),false,Quaternion.Euler(0f,90f,0f),true);
        Place(Table,"Balcony side table",new Vector3(21f,.05f,23.3f),new Vector3(.58f,.65f,.58f),false,Quaternion.identity,true);
        // Matched lounge chairs complete the seating group while leaving the
        // central house-to-garage and balcony routes clear.
        foreach(float z in new[]{23.2f,25.2f})
            Place(Chair,"Villa lounge collection chair",new Vector3(-3.5f,.05f,z),new Vector3(1f,1f,1f),false,Quaternion.Euler(0f,-90f,0f),true);
        if(Place(Cabinet,"Villa detailed media cabinet",new Vector3(-11.25f,.06f,22f),new Vector3(1.02f,.72f,4.10f),false,Quaternion.Euler(0f,90f,0f)))
            HideOriginal("Media low console");
        if(Place(DeskLamp,"Villa detailed bedside lamp",new Vector3(-5.55f,.82f,40.75f),new Vector3(.38f,.58f,.38f),false,Quaternion.Euler(0f,165f,0f)))
            HideOriginal("Bedroom lamp");
    }
    private void HideOriginal(string name)
    {
        foreach(Transform child in transform)
            if(child.name==name)
                foreach(Renderer renderer in child.GetComponentsInChildren<Renderer>(true)) renderer.enabled=false;
    }
    private bool Place(string resource,string label,Vector3 local,Vector3 size,bool alignTop,Quaternion rotation,bool solid=false)
    {
        var source=Resources.Load<GameObject>(resource); if(source==null) { Debug.LogWarning("Villa asset missing: "+resource); return false; }
        var model=Instantiate(source,transform);model.name=label;model.transform.localPosition=Vector3.zero;model.transform.localRotation=rotation;
        foreach(Collider c in model.GetComponentsInChildren<Collider>(true))c.enabled=false;
        Renderer[] renderers=model.GetComponentsInChildren<Renderer>(true); if(renderers.Length==0){Destroy(model);return false;}
        Bounds bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        if(bounds.size.x<.001f||bounds.size.y<.001f||bounds.size.z<.001f){Destroy(model);return false;}
        bool swapped=Mathf.Abs(Vector3.Dot(transform.right,Vector3.forward))>.7f;
        float scale=Mathf.Min(size.y/bounds.size.y,Mathf.Min((swapped?size.z:size.x)/bounds.size.x,(swapped?size.x:size.z)/bounds.size.z));
        if(float.IsNaN(scale)||float.IsInfinity(scale)||scale<=0f){Destroy(model);return false;}
        model.transform.localScale*=scale;bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        Vector3 target=transform.TransformPoint(local);
        model.transform.position+=new Vector3(target.x-bounds.center.x,target.y-(alignTop?bounds.max.y:bounds.min.y),target.z-bounds.center.z);
        if(solid)
        {
            var guard=new GameObject(label+" collision");guard.transform.SetParent(transform,false);
            guard.transform.localPosition=local+Vector3.up*(size.y*.5f);guard.AddComponent<BoxCollider>().size=size*.88f;
        }
        return true;
    }
}
