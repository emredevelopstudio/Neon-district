using System.Collections.Generic;
using UnityEngine;

// Architectural finish for the existing Sa Cala-inspired living room. These
// local decorative pieces never replace floor, doors, glazing or collision.
[DisallowMultipleComponent]
public sealed class SaCalaLivingFinish : MonoBehaviour
{
    private Material wood,trim;
    private readonly List<Material> owned=new List<Material>();
    private void Start()
    {
        var template=Resources.Load<Material>("VillaPremiumAssets/VillaFacadeWood");
        var shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if(shader==null)return;
        wood=template!=null?new Material(template):new Material(shader);
        wood.name="Sa Cala living oak detail";wood.color=new Color(.53f,.43f,.32f);
        if(wood.HasProperty("_Smoothness"))wood.SetFloat("_Smoothness",.32f);
        owned.Add(wood);
        trim=new Material(shader){name="Sa Cala dark bronze detail",color=new Color(.16f,.14f,.11f)};
        if(trim.HasProperty("_Metallic"))trim.SetFloat("_Metallic",.55f);
        if(trim.HasProperty("_Smoothness"))trim.SetFloat("_Smoothness",.6f);owned.Add(trim);
        foreach(float z in new[]{15.7f,19.3f,28.7f,31.6f})
            Box("Living ceiling beam",new Vector3(0,5.22f,z),new Vector3(23.2f,.12f,.13f),wood);
        for(float x=-11.3f;x<=11.3f;x+=.56f)
        {
            if(Mathf.Abs(x)<1.65f)continue;
            Box("Living wood wall slat",new Vector3(x,2.85f,31.82f),new Vector3(.10f,4.8f,.055f),wood);
        }
        Box("Living bronze picture rail left",new Vector3(-6.8f,4.55f,31.78f),new Vector3(9.0f,.04f,.06f),trim);
        Box("Living bronze picture rail right",new Vector3(6.8f,4.55f,31.78f),new Vector3(9.0f,.04f,.06f),trim);
        foreach(float x in new[]{-8f,7f})foreach(float z in new[]{19.3f,28.7f})
        {
            var light=new GameObject("Living warm ceiling light");light.transform.SetParent(transform,false);
            light.transform.localPosition=new Vector3(x,4.9f,z);var l=light.AddComponent<Light>();
            l.type=LightType.Point;l.range=9.5f;l.intensity=2.8f;l.color=new Color(1f,.85f,.7f);l.shadows=LightShadows.None;
        }
    }
    private void Box(string name,Vector3 position,Vector3 size,Material material)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(transform,false);
        go.transform.localPosition=position;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;
        var collider=go.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
    }
    private void OnDestroy(){foreach(var material in owned)if(material!=null)Destroy(material);}
}
