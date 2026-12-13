using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Presentation-only treatment for the supplied Audi R8 glTF.
// Preserve the source geometry and texture maps; each copy is instance-local.
[DisallowMultipleComponent]
public sealed class AudiOriginalAppearance : MonoBehaviour
{
    readonly Dictionary<Material,Material> copies = new Dictionary<Material,Material>();
    public void Configure()
    {
        Material template=Resources.Load<Material>("NeonVillaOutlookGlass");
        Material redLens=Resources.Load<Material>("M8RearLampLens");
        foreach(var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var slots=renderer.sharedMaterials; bool changed=false;
            for(int i=0;i<slots.Length;i++)
            {
                var source=slots[i]; if(source==null)continue;
                string name=source.name.ToLowerInvariant();
                bool glass=name.Contains("window_material");
                bool lens=name=="red_glass";
                bool paint=name.Contains("paint_material") || name=="carpaint";
                bool carbon=name.Contains("carbon1");
                foreach(string key in new[]{"baseColorTexture","metallicRoughnessTexture","normalTexture"})
                {
                    if(!source.HasProperty(key))continue;
                    var tex=source.GetTexture(key);if(tex==null||tex.mipmapCount<=1)continue;
                    tex.filterMode=FilterMode.Trilinear;tex.anisoLevel=Mathf.Max(tex.anisoLevel,8);tex.mipMapBias=-.25f;
                }
                if(!glass&&!paint&&!carbon&&!lens)continue;
                if(!copies.TryGetValue(source,out var material))
                {
                    if(lens && redLens!=null)
                    {
                        // Preserve the source glTF red transparent cover while keeping the optics visible.
                        material=new Material(redLens){name=source.name};
                        material.SetColor("_BaseColor",new Color(.48f,.006f,.004f,.48f));
                        material.SetColor("_Color",new Color(.48f,.006f,.004f,.48f));
                        material.SetFloat("_Smoothness",.92f);material.SetFloat("_Cull",(float)CullMode.Off);
                    }
                    else if(glass && template!=null)
                    {
                        material=new Material(template){name=source.name};
                        material.SetColor("_BaseColor",new Color(.25f,.30f,.34f,.14f));
                        material.SetFloat("_Surface",1);material.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
                        material.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);material.SetFloat("_ZWrite",0);
                        material.SetFloat("_Cull",(float)CullMode.Off);material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        material.SetOverrideTag("RenderType","Transparent");material.renderQueue=(int)RenderQueue.Transparent;
                    }
                    else
                    {
                        material=new Material(source){name=source.name};
                        if(material.HasProperty("roughnessFactor")) material.SetFloat("roughnessFactor",paint ? .24f : .38f);
                    }
                    copies.Add(source,material);
                }
                slots[i]=material;changed=true;
                if(glass)renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            if(changed)renderer.sharedMaterials=slots;
        }
    }
    void OnDestroy(){foreach(var m in copies.Values)if(m!=null)Destroy(m);copies.Clear();}
}

