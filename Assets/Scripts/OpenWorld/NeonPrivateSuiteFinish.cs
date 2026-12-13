using System.Collections;
using UnityEngine;

// Saved furniture is authoritative. Only the explicitly replaced legacy
// visuals are hidden; their collision continues to protect the same footprints.
public sealed class NeonPrivateSuiteFinish : MonoBehaviour
{
    public bool meditation;
    public Material showerGlass;
    public bool keepSourceGlazing;
    private IEnumerator Start()
    {
        for(int i=0;i<5;i++)yield return null;
        if(!keepSourceGlazing)
        {
            var glass=showerGlass!=null?showerGlass:Resources.Load<Material>("NeonVillaOutlookGlass");
            if(glass!=null)foreach(var renderer in GetComponentsInChildren<Renderer>(true))
            {
                var materials=renderer.sharedMaterials;bool changed=false;
                for(int i=0;i<materials.Length;i++)if(materials[i]!=null && materials[i].name.Equals("glass",System.StringComparison.OrdinalIgnoreCase)){materials[i]=glass;changed=true;}
                if(changed)renderer.sharedMaterials=materials;
            }
        }
        Transform building=transform.parent;
        string[] names=meditation?new[]{"Meditation bathroom vanity","Meditation bathroom vanity top","Meditation bathroom tub"}:
            new[]{"Bedroom wardrobe","Wardrobe inset door","Wardrobe door handle","Bedroom bedside table","Bedside table drawer face","Bedside table drawer pull","Bedroom lamp","Villa detailed bedside lamp","Bedroom floor board joint",
            "Bathroom vanity","Bathroom counter","Bathroom basin","Bathroom basin rim","Bathroom faucet upright","Bathroom faucet spout","Bathroom faucet lever","Bathroom vanity front","Bathroom vanity handle","Bathroom mirror","Bathroom framed mirror","Bathroom mirror face","Bathroom mirror light",
            "Bathroom toilet base","Bathroom toilet cistern","Bathroom shower tray","Bathroom shower column","Bathroom shower head","Bathroom shower panel","Bathroom shower mixer","Bathroom towel rail","Bathroom folded towel"};
        foreach(var item in building.GetComponentsInChildren<Transform>(true))
        {
            if(item.IsChildOf(transform))continue;
            if(System.Array.IndexOf(names,item.name)<0)continue;
            foreach(var renderer in item.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
            if(meditation && (item.name=="Meditation bathroom vanity" || item.name=="Meditation bathroom vanity top"))
                foreach(var collider in item.GetComponentsInChildren<Collider>(true))collider.enabled=false;
        }
    }
}
