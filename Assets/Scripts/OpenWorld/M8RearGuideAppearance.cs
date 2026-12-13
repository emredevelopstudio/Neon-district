using System;
using System.Collections.Generic;
using UnityEngine;

// Re-use only the original M8 rear light-guide polygons and atlas island.
[DisallowMultipleComponent]
public sealed class M8RearGuideAppearance : MonoBehaviour
{
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<Material> materials = new List<Material>();
    NeonVehicleLightingSystem lights;
    Material guide;
    bool blendkitGuide;
    public bool Applied { get; private set; }
    public void Configure()
    {
        var template=Resources.Load<Material>("M8RearLampLens");
        if(template==null)return;
        foreach(var filter in GetComponentsInChildren<MeshFilter>(true))
        {
            // Blendkit supplies the light guides as dedicated original meshes.
            // Only recolour those tubes, leaving the lenses and body intact.
            var sourceRenderer=filter.GetComponent<Renderer>();
            if (filter.name=="Cube.012" && sourceRenderer!=null && sourceRenderer.enabled)
            {
                var reflectorSlots=sourceRenderer.sharedMaterials;bool reflectorChanged=false;
                for(int i=0;i<reflectorSlots.Length;i++)
                {
                    if(reflectorSlots[i]==null || !reflectorSlots[i].name.StartsWith("Tailight Led Tube",StringComparison.OrdinalIgnoreCase))continue;
                    var reflector=new Material(template){name="M8 Blendkit passive bumper reflector"};
                    reflector.SetColor("_BaseColor",new Color(.18f,.003f,.002f,.5f));
                    reflector.SetColor("_EmissionColor",Color.black);materials.Add(reflector);
                    reflectorSlots[i]=reflector;reflectorChanged=true;
                }
                if(reflectorChanged)sourceRenderer.sharedMaterials=reflectorSlots;
            }
            if(sourceRenderer!=null && sourceRenderer.enabled && filter.name!="Cube.012")
            {
                var sourceSlots=sourceRenderer.sharedMaterials;bool changed=false;
                for(int i=0;i<sourceSlots.Length;i++)
                {
                    var source=sourceSlots[i];
                    if(source==null || !source.name.StartsWith("Tailight Led Tube",StringComparison.OrdinalIgnoreCase))continue;
                    if(guide==null)
                    {
                        guide=new Material(template){name="Tailight Led Tube"};
                        guide.EnableKeyword("_EMISSION");materials.Add(guide);
                    }
                    sourceSlots[i]=guide;changed=true;Applied=true;blendkitGuide=true;
                }
                if(changed)sourceRenderer.sharedMaterials=sourceSlots;
            }
            if(filter.name!="Object_66")continue;
            var renderer=filter.GetComponent<Renderer>(); var mesh=filter.sharedMesh;
            if(renderer==null||mesh==null||!mesh.isReadable)continue;
            var slots=renderer.sharedMaterials;
            if(slots.Length!=1||slots[0]==null||!slots[0].name.Contains("2020LightA_Material"))continue;
            var uv=mesh.uv;var vertices=mesh.vertices;
            if(uv==null||uv.Length!=vertices.Length)continue;
            var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var original=new List<int>();var selected=new List<int>();var indices=mesh.GetTriangles(0); int left=0,right=0;
            for(int k=0;k+2<indices.Length;k+=3)
            {
                int a=indices[k],b=indices[k+1],c=indices[k+2];
                var center=matrix.MultiplyPoint3x4((vertices[a]+vertices[b]+vertices[c])/3f);
                var tex=(uv[a]+uv[b]+uv[c])/3f;
                bool part=center.z < -1.75f && center.y>.08f && center.y<.26f && Mathf.Abs(center.x)>.30f && tex.x>.92f && tex.y<.1f && (Mathf.Abs(center.x)>.70f || center.y<.18f);
                if(part){if(center.x<0)left++;else right++;}
                var dest=part?selected:original;dest.Add(a);dest.Add(b);dest.Add(c);
            }
            if(left==0||right==0||original.Count==0)continue;
            var copy=Instantiate(mesh);copy.name=mesh.name+" M8 rear original guide";copy.subMeshCount=2;
            copy.SetTriangles(original,0);copy.SetTriangles(selected,1);meshes.Add(copy);filter.sharedMesh=copy;
            guide=new Material(template){name="M8 original rear light guide"};
            guide.SetColor("_BaseColor",new Color(.26f,.004f,.004f,1f));
            guide.SetColor("_SpecColor",new Color(.08f,.08f,.08f,1f));
            guide.EnableKeyword("_EMISSION");materials.Add(guide);
            renderer.sharedMaterials=new[]{slots[0],guide}; Applied=true;
        }
        lights=GetComponentInParent<NeonVehicleLightingSystem>();
        UpdateGuide();
    }
    void LateUpdate(){UpdateGuide();}
    void UpdateGuide()
    {
        if(guide==null)return;
        bool brake=lights!=null&&lights.BrakeLightsOn;
        bool tail=lights!=null&&lights.PositionLightsOn;
        if (blendkitGuide)
        {
            // Brake regions are supplied separately by the shared light rig;
            // keep the decorative rear guides and bumper reflectors unchanged.
            guide.SetColor("_BaseColor",tail?new Color(.30f,.005f,.003f,1f):new Color(.17f,.003f,.003f,1f));
            guide.SetColor("_EmissionColor",tail?new Color(.14f,.002f,.001f,1f):Color.black);
        }
        else
        {
            guide.SetColor("_BaseColor",brake?new Color(.6f,.008f,.003f,1f):tail?new Color(.42f,.005f,.003f,1f):new Color(.22f,.003f,.003f,1f));
            guide.SetColor("_EmissionColor",brake?new Color(.75f,.008f,.002f,1f):tail?new Color(.25f,.003f,.001f,1f):Color.black);
        }
    }
    void OnDestroy(){foreach(var m in meshes)if(m!=null)Destroy(m);foreach(var m in materials)if(m!=null)Destroy(m);}
}
