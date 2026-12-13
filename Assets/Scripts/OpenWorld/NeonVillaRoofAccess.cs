using UnityEngine;

// Collision for the existing physical rooftop. The living room now reaches it
// by a level bridge; this component never moves the player or fades the screen.
[DisallowMultipleComponent]
public sealed class NeonVillaRoofAccess : MonoBehaviour
{
    private void Start()
    {
        Solid("Villa roof walkable surface", new Vector3(-18.7f,7.245f,.8f), new Vector3(11.5f,.04f,16.5f));
        Solid("Villa roof east safety", new Vector3(-12.96f,8.42f,.8f), new Vector3(.14f,2.3f,16.4f));
        // Opening z=4.15..6.45 connects the bridge to the safe pool-side route.
        Solid("Villa roof west safety south", new Vector3(-24.42f,8.42f,-1.625f), new Vector3(.14f,2.3f,11.55f));
        Solid("Villa roof west safety north", new Vector3(-24.42f,8.42f,7.725f), new Vector3(.14f,2.3f,2.55f));
        Solid("Villa roof north safety", new Vector3(-18.7f,8.42f,9f), new Vector3(11.5f,2.3f,.14f));
        Solid("Villa roof south safety", new Vector3(-18.7f,8.42f,-7.4f), new Vector3(11.5f,2.3f,.14f));
        Solid("Villa roof pool boundary", new Vector3(-19f,7.55f,.6f), new Vector3(5.6f,.58f,7.2f));
    }
    private void Solid(string name,Vector3 center,Vector3 size)
    {
        var part=new GameObject(name); part.transform.SetParent(transform,false);
        part.transform.position=NeonExactPoiLayout.Home(center); part.AddComponent<BoxCollider>().size=size;
    }
    // Source compatibility for older diagnostics: physical traversal requires
    // walking the bridge, so a teleport request is intentionally rejected.
    public bool TryCross() => false;
}
