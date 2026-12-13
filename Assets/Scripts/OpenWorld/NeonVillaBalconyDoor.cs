using UnityEngine;

// Sliding glass leaves are physically part of the real exterior opening.
// They open automatically for an approaching walker and never teleport them.
[DisallowMultipleComponent]
public sealed class NeonVillaBalconyDoor : MonoBehaviour
{
    private readonly Transform[] leaves = new Transform[2];
    private readonly BoxCollider[] solids = new BoxCollider[2];
    private readonly Collider[] hits = new Collider[64];
    private GarageFirstPerson walker;
    private Material frameMaterial;
    private float opening, holdUntil;
    public bool FullyOpen => opening >= .995f;

    private void Start()
    {
        Material glass = Resources.Load<Material>("NeonVillaOutlookGlass");
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (glass == null || shader == null) { Debug.LogError("Villa balcony glass resource unavailable."); enabled=false; return; }
        frameMaterial = new Material(shader) { name="Villa balcony dark bronze", color=new Color(.10f,.09f,.08f) };
        if(frameMaterial.HasProperty("_BaseColor")) frameMaterial.SetColor("_BaseColor",frameMaterial.color);
        for(int i=0;i<2;i++)
        {
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "Villa balcony sliding glass " + (i+1);
            leaf.transform.SetParent(transform,false);
            leaf.transform.localPosition = new Vector3(12f,2.04f,i==0?27.54f:29.46f);
            leaf.transform.localScale = new Vector3(.055f,3.78f,1.90f);
            leaf.GetComponent<Renderer>().sharedMaterial = glass;
            solids[i] = leaf.GetComponent<BoxCollider>(); leaves[i] = leaf.transform;
            foreach(float side in new[]{-1f,1f})
            {
                var edge=GameObject.CreatePrimitive(PrimitiveType.Cube); edge.name="Balcony door slim frame";
                edge.transform.SetParent(leaf.transform,false);
                edge.transform.localPosition=new Vector3(0f,0f,side*.49f);
                edge.transform.localScale=new Vector3(1.3f,1f,.025f);
                edge.GetComponent<Renderer>().sharedMaterial=frameMaterial;
                var collider=edge.GetComponent<Collider>(); collider.enabled=false; Destroy(collider);
            }
        }
    }

    private void Update()
    {
        if(NeonPauseMenu.IsPaused || Time.timeScale<=0f || leaves[0]==null) return;
        if(walker==null) walker=FindFirstObjectByType<GarageFirstPerson>();
        bool near=false;
        if(walker!=null && walker.IsOnFoot && walker.PlayerTransform!=null)
        {
            Vector3 p=transform.InverseTransformPoint(walker.PlayerTransform.position);
            near=Mathf.Abs(p.y)<2.5f && p.x>8.4f && p.x<16f && p.z>25.9f && p.z<31.1f;
        }
        if(near) holdUntil=Time.time+1.5f;
        float target=near || Time.time<holdUntil ? 1f : 0f;
        float next=Mathf.MoveTowards(opening,target,Time.deltaTime*1.25f);
        if(Mathf.Approximately(next,opening))return;
        for(int i=0;i<2;i++)
        {
            Vector3 local=new Vector3(12f,2.04f,(i==0?27.54f:29.46f)+(i==0?-1.85f:1.85f)*next);
            Vector3 world=transform.TransformPoint(local);
            int count=Physics.OverlapBoxNonAlloc(world,new Vector3(.06f,1.9f,.97f),hits,transform.rotation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count==hits.Length)return;
            for(int h=0;h<count;h++)
            {
                Collider item=hits[h];
                if(item==null || !item.enabled || item==solids[0] || item==solids[1])continue;
                if(item.attachedRigidbody==null && item.GetComponentInParent<CharacterController>()==null)continue;
                if(Physics.ComputePenetration(solids[i],world,transform.rotation,item,item.transform.position,item.transform.rotation,out _,out float depth) && depth>.001f)return;
            }
        }
        opening=next;
        for(int i=0;i<2;i++)
            leaves[i].localPosition=new Vector3(12f,2.04f,(i==0?27.54f:29.46f)+(i==0?-1.85f:1.85f)*opening);
    }
    private void OnDestroy() { if(frameMaterial!=null)Destroy(frameMaterial); }
}
