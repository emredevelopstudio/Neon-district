using UnityEngine;
using UnityEngine.Rendering;

/// <summary>World-depth-tested font atlas. Text cannot show through another tunnel bore.</summary>
public sealed class NeonAutobahnDepthText : MonoBehaviour
{
    Font font;Material material;
    bool ownsMaterial;
    public void Configure(TextMesh label,NeonPhase5A3HighwayOwner owner = null)
    {
        font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");label.font=font;
        font.RequestCharactersInTexture(label.text,label.fontSize,FontStyle.Normal);
        material=new Material(Resources.Load<Shader>("NeonAutobahnWorldText")){name="Depth-tested world text",mainTexture=font.material.mainTexture};
        ownsMaterial=owner==null;
        if(owner!=null)owner.Own(material);
        var renderer=GetComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
    }
    void OnEnable(){Font.textureRebuilt-=AtlasChanged;Font.textureRebuilt+=AtlasChanged;if(font!=null)AtlasChanged(font);}
    void OnDisable(){Font.textureRebuilt-=AtlasChanged;}
    void AtlasChanged(Font changed){if(changed==font&&material!=null)material.mainTexture=font.material.mainTexture;}
    void OnDestroy(){Font.textureRebuilt-=AtlasChanged;if(ownsMaterial&&material!=null)Destroy(material);}
}
