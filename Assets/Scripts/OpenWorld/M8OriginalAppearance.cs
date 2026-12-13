using System;
using System.Collections.Generic;
using UnityEngine;

// Presentation-only adjustments for the existing Outlaw Games M8 export.
// Retain original model geometry, colour, PBR maps and dynamic light controls.
[DisallowMultipleComponent]
public sealed class M8OriginalAppearance : MonoBehaviour
{
    readonly Dictionary<Material,Material> copies=new Dictionary<Material,Material>();
    bool configured;
    public void Configure()
    {
        if(configured)return;configured=true;
        var glassTemplate=Resources.Load<Material>("M8RearLampLens");
        foreach(var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var slots=renderer.sharedMaterials;bool changed=false;
            for(int i=0;i<slots.Length;i++)
            {
                var source=slots[i];if(source==null)continue;
                string name=source.name;
                bool original=name.StartsWith("bBMW_M8RewardRecycled_2020",StringComparison.OrdinalIgnoreCase);
                bool palette=name.IndexOf("2020Coloured_Material",StringComparison.OrdinalIgnoreCase)>=0;
                bool paint=name.IndexOf("2020Paint_Material",StringComparison.OrdinalIgnoreCase)>=0;
                bool carbon=name.IndexOf("2020Carbon1_Material",StringComparison.OrdinalIgnoreCase)>=0;
                bool glass=name.Equals("glass",StringComparison.OrdinalIgnoreCase);
                if(original)
                {
                    ImproveTexture(source,"baseColorTexture",!palette);
                    ImproveTexture(source,"metallicRoughnessTexture",true);
                    ImproveTexture(source,"normalTexture",true);
                }
                if(!paint&&!carbon&&!glass)continue;
                if(!copies.TryGetValue(source,out var copy))
                {
                    if(glass)
                    {
                        if(glassTemplate==null)continue;
                        copy=new Material(glassTemplate){name=source.name};
                        copy.SetColor("_BaseColor",new Color(.25f,.30f,.34f,.12f));
                        copy.SetColor("_Color",new Color(.25f,.30f,.34f,.12f));
                        copy.SetColor("_SpecColor",new Color(.035f,.035f,.035f,1f));
                        copy.SetFloat("_Smoothness",.68f);copy.SetFloat("_Cull",0f);
                        copy.SetColor("_EmissionColor",Color.black);
                    }
                    else
                    {
                        copy=new Material(source){name=source.name};
                        if(copy.HasProperty("roughnessFactor"))copy.SetFloat("roughnessFactor",paint?.22f:.40f);
                    }
                    copies.Add(source,copy);
                }
                slots[i]=copy;changed=true;
            }
            if(changed)renderer.sharedMaterials=slots;
        }
    }
    static void ImproveTexture(Material material,string property,bool oblique)
    {
        if(!oblique||!material.HasProperty(property))return;
        var texture=material.GetTexture(property);if(texture==null||texture.mipmapCount<=1)return;
        texture.filterMode=FilterMode.Trilinear;texture.anisoLevel=Mathf.Max(texture.anisoLevel,8);texture.mipMapBias=-.25f;
    }
    void OnDestroy(){foreach(var m in copies.Values)if(m!=null)Destroy(m);copies.Clear();}
}
