using UnityEngine;

// The physical device stays an editable prefab. Only its read-only status,
// indicator brightness and left-anchored loading bar animate at runtime.
public sealed class NeonVillaTabletDeviceView : MonoBehaviour
{
    public Transform loadingFill;public TextMesh status,count;public Renderer accent;
    NeonVillaTablet owner;GarageVehicleCollection collection;float nextText;
    MaterialPropertyBlock block;
    void Awake(){block=new MaterialPropertyBlock();}
    void Update()
    {
        if(owner==null)owner=FindFirstObjectByType<NeonVillaTablet>();
        if(owner==null)return;
        float progress=owner.IsOpen?owner.LoadProgress:1f;
        if(loadingFill!=null)loadingFill.localScale=new Vector3(Mathf.Max(.015f,progress),1,1);
        if(accent!=null)
        {
            float pulse=owner.IsLoading?.85f+Mathf.Sin(Time.unscaledTime*4)*.25f:.65f;
            block.SetColor("_EmissionColor",new Color(.03f,.70f,.85f)*pulse);accent.SetPropertyBlock(block);
        }
        if(Time.unscaledTime<nextText)return;nextText=Time.unscaledTime+.3f;
        if(collection==null)collection=FindFirstObjectByType<GarageVehicleCollection>();
        bool current=owner.Tablet==transform.parent;
        if(status!=null)status.text=current&&owner.IsLoading?"SAMMLUNG WIRD GELADEN":current&&owner.NearTablet()?NeonInputBindings.Label(NeonInputBindings.Action.Interact)+"  /  FAHRZEUGE AUSWAEHLEN":"DEINE PRIVATE FAHRZEUGSAMMLUNG";
        if(count!=null)count.text=collection!=null?collection.OwnedVehicleIds.Count.ToString("00")+"  FAHRZEUGE":"NEON DISTRICT";
    }
}
