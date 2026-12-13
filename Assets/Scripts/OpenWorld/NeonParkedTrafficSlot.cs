using UnityEngine;

/// <summary>A pre-existing, authored regional parking space, owned by its streamed frontage.</summary>
public sealed class NeonParkedTrafficSlot : MonoBehaviour
{
    private GameObject vehicle;
    private BoxCollider vehicleCollider;
    private Vector3 position;
    private float nextCheck;
    private readonly Collider[] overlaps = new Collider[32];
    private readonly Plane[] planes = new Plane[6];

    public void Configure(GameObject parked, BoxCollider shape)
    {
        vehicle = parked;
        vehicleCollider = shape;
        position = parked.transform.position;
    }

    public static bool Occupied(int density, Vector3 position)
    {
        uint hash=NeonRegionalPedestrian.StablePositionHash(position);
        int bucket=(int)(hash%4u);
        return density!=3 && (density==2 || (density==1 ? bucket<3 : bucket<1));
    }

    private void Update()
    {
        if(vehicle==null || vehicleCollider==null || Time.time<nextCheck)return;
        nextCheck=Time.time+1f;
        int density=NeonGameSettings.TrafficDensity;
        bool wanted=Occupied(density,position);
        if(wanted==vehicle.activeSelf)return;
        if(density!=3 && !OutsideView())return;
        if(wanted && !SpaceClear())return;
        vehicle.SetActive(wanted);
    }

    private bool OutsideView()
    {
        Camera camera=Camera.main;
        if(camera==null || !camera.isActiveAndEnabled)return false;
        float distance=(camera.transform.position-position).sqrMagnitude;
        if(distance>150f*150f)return true;
        if(distance<40f*40f)return false;
        GeometryUtility.CalculateFrustumPlanes(camera,planes);
        return !GeometryUtility.TestPlanesAABB(planes,new Bounds(position+Vector3.up,new Vector3(7f,4f,7f)));
    }

    private bool SpaceClear()
    {
        Transform t=vehicleCollider.transform;
        Vector3 scale=t.lossyScale;scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
        Vector3 half=Vector3.Scale(vehicleCollider.size*.45f,scale);
        int count=Physics.OverlapBoxNonAlloc(t.TransformPoint(vehicleCollider.center),half,overlaps,t.rotation,~0,QueryTriggerInteraction.Ignore);
        if(count>=overlaps.Length)return false;
        for(int i=0;i<count;i++)if(overlaps[i]!=null && !overlaps[i].transform.IsChildOf(vehicle.transform))return false;
        return true;
    }
}
